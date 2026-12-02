# Phase 2 — INFRASTRUCTURE (Terraform, scenario B)

> **PAUSED by the author on 2026-12-02** (relayed by the Supervisor). No phase 2 work starts until he resumes it. The decisions recorded here (ADR 0017, drain timeout 240 s, push approval) stay valid.

Owner: Tech Lead. Date: 2026-12-02. Baseline: `main` at `c44af62` (v0 closed, run 46905265145). Former M6 (TECH_LEAD.md §9), ordered by ADR 0016 and `docs/tasks/PLAN.md`. The binding rules of PLAN.md ("Rules carried into phase 2") apply to every task below. This list does not repeat them.

## Acceptance of phase 2
1. **Without AWS credentials (CI):** `terraform fmt -check`, `terraform validate` and `terraform test` pass for every root and module. `terraform test` uses `mock_provider "aws"`. Each D17 validation and the budget have at least one passing case and one failing case. The CI scan for autoscaling/Spot is green, and its deliberate-violation fixture is shown failing.
2. **EQ6:** the `messaging` module is the only queue definition. Compose and the CI LocalStack fixtures apply it with `tflocal`, and `10-messaging.sh` is deleted in the same PR. The `equivalence` job is green again. Its per-step outcomes, routing, message counts, HTTP counts and V-03 must equal run 46905265145. Drain times are recorded, not compared.
3. **On AWS (one short session, author's account and credentials, after the author approves it):**
   - the account checks of `docs/cost/aws-budget-2026-12.md` §7 are done first;
   - `terraform apply -var-file=envs/aws.tfvars` succeeds with the same images and code as `main`;
   - smoke S-01..S-08 pass;
   - `terraform destroy` leaves no billable resource (S-06).
   - Cost of the session is recorded in DEV_REPORT.

Nobody runs `apply` on AWS without the author's explicit go-ahead for that session. Claude sessions never hold AWS credentials in files. Credentials come only from the author's environment (`aws login`/SSO).

## Status (2026-12-02, Supervisor)
Structure approved by the Supervisor. **ADR 0017 accepted by the author on 2026-12-02**: D17 = every workload in one AZ, and k6 in a public subnet. No task is blocked any more. The placement check (`terraform test`) and S-08 are conditions of acceptance.
- **Push/PR approval:** the author extended the v0 approval to phase 2 for the Senior Dev and QA (2026-12-02). Only the Tech Lead merges, after CI is green. Nobody runs `apply` on AWS without the author's go-ahead for that session.
- **v0 drain timeout (author, 2026-12-02): stays at 240 s.** A timing-only failure is investigated and reported with its cause, never fixed by raising the timeout.
- **Versions** (Senior Dev, release dates checked 2026-12-02, cut-off 2026-11-18): Terraform CLI `1.17.2` (2026-11-11), `hashicorp/aws` `6.73.0` (2026-11-11), `terraform-local` (tflocal) `0.27.0` from PyPI (2026-10-21). Pinned with `required_version = "= 1.17.2"`, `version = "= 6.73.0"` and a committed `.terraform.lock.hcl`. tflocal 0.27.0 against Terraform 1.17.2 and LocalStack 2026.10.7 is unverified; INF-SD-02 checks it first.

## Design points decided by ADR 0017
These constraints only show up in AWS itself, and D17 as worded in PLAN.md ("exactly one AZ") cannot be met literally:
- **An ALB requires subnets in at least two AZs.** So does an RDS DB subnet group, even for a single-AZ instance. Proposal: D17 becomes "**every workload in one AZ**". ECS services, RDS instances (`availability_zone` fixed, `multi_az = false`), the k6 EC2 instance and the interface endpoints run in `var.workload_az`. A second subnet in another AZ only satisfies the ALB and the DB subnet group, and no task, instance or endpoint is ever placed there. The validations then check `var.workload_az` (one value) and that every placement references it. ALB cross-zone traffic stays zero because targets live in one AZ. The ALB node in the second AZ is idle, except for requests the VPC link sends to it, so the VPC link uses only the workload-AZ subnet.
- **k6 must reach API Gateway's public endpoint.** A private HTTP API endpoint does not exist, and there is no NAT. Proposal: the k6 EC2 instance sits in a **public subnet** of the workload AZ, with an internet gateway and a public IPv4 address (about US$ 0.005/h). It has no inbound rules and is operated through SSM over the internet, so it needs no SSM endpoints. Everything else stays private, with no NAT.
- **Database passwords:** RDS `manage_master_user_password` (Secrets Manager). The password reaches each service as `PGPASSWORD` from the task definition `secrets`. Npgsql reads `PGPASSWORD` when the connection string has no password, so **no code change** is needed (rule 4). Connection strings without passwords come from task environment variables.
- **Images:** ECR repositories with immutable tags. The tag is the git commit SHA of `main`. Images are built for `linux/amd64` (the cost doc prices Fargate x86) with the existing `Dockerfile`. They are pushed by a script the author runs (`tools/infra/push-images.sh`) with their own credentials. No AWS credentials go into GitHub (OIDC is out of scope).

## Tasks — Senior Dev

| Id | Task | Done when |
|---|---|---|
| INF-SD-01 | **Layout and pinning.** Create `infra/terraform/{modules,envs,roots}`, with `versions.tf` pinning the Terraform CLI and the `hashicorp/aws` provider to exact versions released ≥ 2 weeks ago (record version and release date in §6), plus the `tflocal` version. The S3 backend uses `use_lockfile = true` and a **partial configuration**: bucket and key come from `-backend-config` with a file outside the repo, and the author creates the state bucket once (documented command). `.gitignore`: `*.tfstate*`, `.terraform/`, `*.local.tfvars`, `crash.log`. | `terraform init -backend=false && terraform validate` passes. |
| INF-SD-02 | **`messaging` module + EQ6 switch (one PR).** Bus `fines-bus`, the rules by `source` + `detail-type`, the queues and DLQs of E2 and E3. Shared attributes live in ONE `locals` block (visibility 30 s, `maxReceiveCount` 3, receive wait 20 s). `aws_sqs_queue_policy` lets `events.amazonaws.com` send, restricted with `aws:SourceArn` to its rule. A `roots/localstack-messaging` root applies the module through `tflocal`. Compose gets a one-shot `messaging-init` service (pinned image with Terraform + `tflocal`); LocalStack goes back to the plain pinned image; the healthcheck waits for `messaging-init` to complete. The CI LocalStack fixtures of `Fines.IntegrationTests` use the same root. `10-messaging.sh` and `infra/localstack/Dockerfile` are deleted. | Acceptance item 2; `build-test` 0 failures. |
| INF-SD-03 | **`network` module.** VPC; private subnet in `workload_az` plus a placement-only private subnet in a second AZ (ADR 0017); public subnet in `workload_az` for k6; IGW; **no NAT**; S3 gateway endpoint; interface endpoints in `workload_az` only: `events`, `sqs`, `ecr.api`, `ecr.dkr`, `logs`, `secretsmanager` (6, as in the cost doc). Security groups: one per service, and each RDS accepts only its own service's SG (S-04). | `terraform test` asserts SG rules, endpoint list, no NAT, and that no workload (ECS service, RDS, EC2, VPC endpoint, VPC link) references a subnet outside `workload_az` (ADR 0017). |
| INF-SD-04 | **`rds` module** (called 4×): PostgreSQL 17.11 to match Compose (if RDS lacks 17.11, stop and report), class `db.m7g.large`, gp3 20 GB, `multi_az = false`, fixed AZ, managed master password, no public access, `skip_final_snapshot = true`, deletion protection off (so destroy leaves no orphan, S-06). | `terraform test`; class validation rejects `^(db\.)?t[0-9]`. |
| INF-SD-05 | **`ecs-service` module + cluster.** Fargate `X86_64`; capacity provider `FARGATE` only; `desired_count` fixed by variable; Container Insights on; Fine Service 2 vCPU/4 GB, auxiliaries 0.5/1; env identical to Compose except endpoints/hosts; `STRATEGY` and `Pipeline__Concurrency` as variables (the same image in all three). No `AWS_ENDPOINT_URL` in any task definition (S-05). ECR repositories (immutable tags) and `tools/infra/push-images.sh`. | `terraform test`; S-05 assertion over rendered task definitions. |
| INF-SD-06 | **`api-entry` module.** HTTP API with `POST /fines` → VPC link (workload-AZ subnet) → internal ALB listener; ALB path rules `/intake`, `/vehicles*`, `/rentals*`, `/drivers*` → target groups (S-02); auxiliaries reached by the Fine Service through the ALB (TECH_LEAD §3). | `terraform test` asserts the routes. |
| INF-SD-07 | **`loadgen` module.** EC2 `c7g.xlarge` (validation: not burstable, `market_type` not `spot`), public subnet of `workload_az`, no inbound SG rules, SSM instance profile, k6 version pinned and installed by user data. Phase 3 writes the scripts; this module only provides the host. | `terraform test`. |
| INF-SD-08 | **`roots/aws` + `envs/aws.tfvars`.** Composes all modules, plus the `aws_budgets_budget` (PLAN.md: US$ 200, 50/80/100% actual, 100% forecast, e-mail from `var.budget_email` passed via `TF_VAR_budget_email`, never in a file). One "prepare" ECS task definition runs `datagen generate` + `datagen load` inside the VPC (data never leaves AWS; the 5 data-file hashes are logged for EQ8). | `terraform plan` (author, real account) succeeds; `terraform test` with mocks in CI. |
| INF-SD-09 | **DEV_REPORT** §3/§6: modules, versions with dates, topology, how to apply/destroy; §10 rows per PR. | — |

## Tasks — QA

| Id | Task | Done when |
|---|---|---|
| INF-QA-01 | **`terraform test` suites for the guards:** one failing case per D17 validation (second workload AZ, `FARGATE_SPOT`, spot `market_type`, `t4g`/`db.t4g` class, non-fixed `desired_count`) and for the budget (missing e-mail, amount ≠ 200, missing alert). | Green in CI; each case named after its rule. |
| INF-QA-02 | **Smoke S-01..S-08** as one script (`tools/smoke/`), run by the author after `apply`: S-01 one fine per strategy reaches `completed_at` (by redeploying `STRATEGY`); S-02 ALB routes; S-03 one message per `detail-type` arrives in its queue (proves the queue policy); S-04 each RDS unreachable from other services' SGs; S-05 no `AWS_ENDPOINT_URL` in running tasks; S-06 after `destroy`, Resource Groups Tagging API shows no resource with the project tag (tag every resource via provider `default_tags`); S-07 the budget exists with its 4 notifications; **S-08 (ADR 0017)** every RDS instance, running ECS task and the k6 instance is in `workload_az`. | Script reviewed; runs read-only except S-01. |
| INF-QA-03 | **EQ6 regression:** after INF-SD-02, compare the `equivalence` job numbers with run 46905265145 field by field (drain times excluded). | Recorded in §5. |
| INF-QA-04 | **DEV_REPORT** §5, §10. | — |

## Tasks — Tech Lead

| Id | Task | Done when |
|---|---|---|
| INF-TL-01 | **ADR 0017** (topology): the four design points above; it reformulates the D17 "one AZ" validation as "every workload in one AZ" and documents why. Supervisor review before INF-SD-03. | Accepted. |
| INF-TL-02 | **CI job `infra`:** `hashicorp/setup-terraform` pinned by SHA (Node 24), Terraform version from `versions.tf`; `fmt -check`, `validate`, `test` for every root/module; the **autoscaling/Spot scan** of `infra/**/*.tf` (`resource "aws_appautoscaling_`, `resource "aws_autoscaling_`, `FARGATE_SPOT`), excluding only its fixture directory, plus a step proving the scan fails on the planted `aws_appautoscaling_target` fixture. | Negative case shown in the PR. |
| INF-TL-03 | **Cost doc update:** public IPv4 for k6, the second (idle) subnet (free), S3 gateway endpoint (free), ECR storage, Secrets Manager (4 secrets × US$ 0.40/month prorated), first-apply session. | Numbers with sources and dates. |
| INF-TL-04 | Review and merge per PR (by branch name); before the AWS session, the author's go-ahead and the §7 account checks; at the end, DEV_REPORT §1/§8/§9 and the phase report to the Supervisor. | — |

## Order
INF-TL-01 (ADR 0017), INF-SD-01 and INF-TL-02 → INF-SD-02 (EQ6, most risk for v0) → INF-SD-03..08 with INF-QA-01 in parallel → INF-QA-02 → AWS session (author) → phase report.

## v0 drain margin (decided)
The E2 drain took 214.0 s of 240 s (89%) in run 46905265145. INF-SD-02 reruns the `equivalence` job, and a timing-only failure there is possible. The author decided on 2026-12-02 to keep 240 s: a failed rerun is investigated and reported with its cause, and the timeout is not raised.
