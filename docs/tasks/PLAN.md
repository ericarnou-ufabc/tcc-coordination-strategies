# Milestone plan after ADR 0016 (scenario B first)

Owner: Tech Lead. Date: 2026-12-01. Replaces the order M5 → M6 → M7 of TECH_LEAD.md §9 (the content of each item is unchanged unless stated).

| Phase | Scope | Status / source |
|---|---|---|
| **1. CODE** | v0: auxiliaries, Fine Service + E1, messaging + E2/E3, Compose + E1 = E2 = E3 equivalence | `docs/tasks/V0.md`; slices 1, 2, 3a merged; 3b and 4 in progress |
| **2. INFRASTRUCTURE** | Terraform of scenario B (former M6): modules `network`, `api-entry` (HTTP API + VPC link + internal ALB), `ecs-service`, `rds`, `messaging`, `loadgen`; `envs/aws.tfvars`; VPC endpoints, no NAT | Task list written when phase 1 closes |
| **3. TEST** | k6 scripts (constant and ramping arrival rate); runner (RMIT order, prepare → warm 1 min → measure 5 min → drain → CSV; V-01..V-10 incl. the ADR 0015 V-01 rule; T-08 concurrency columns, ADR 0012 item 8); `docs/results-schema.md`; smoke S-01..S-06 on AWS; pilot PI1–PI8 on AWS (C_ref, N, repetitions); D19 campaign | After phase 2 |
| Deferred, optional | Scenario A measurement (former M5: `tflocal` of the full stack, cAdvisor + Prometheus) and calibration P1–P3 | ADR 0016; may return if time and credit allow |

## Rules carried into phase 2 (binding)
- **EQ6, single queue definition (ADR 0016 §5):** the `messaging` module is the ONLY definition of bus, rules, queues and DLQs. The same PR (a) adds the module, (b) switches development Compose and CI to apply it to LocalStack through `tflocal`, and (c) deletes `infra/localstack/init/ready.d/10-messaging.sh`. Shared queue attributes stay in ONE place inside the module (visibility 30 s, `maxReceiveCount` 3, long polling 20 s; batch 10 in the consumer). The module declares the SQS queue policy for EventBridge (`events.amazonaws.com`), which LocalStack does not enforce; S-03 on AWS verifies it.
- No code change to go to AWS (rule 4; the code stays identical; environment differences live in `envs/aws.tfvars`).
- Versions pinned: Terraform CLI and AWS provider (exact versions, ≥ 2 weeks old), `tflocal` version, LocalStack image `2026.10.7`.
- `.tfstate` never versioned; remote state outside the repo.
- **AWS Budget in Terraform (Supervisor):** the budget is an `aws_budgets_budget` resource in the root module (US$ 200, with alerts at 50/80/100% actual and 100% forecast to the author's e-mail, which comes from a variable and never sits in the repo). No apply creates infrastructure without it, because it is part of the same plan. Smoke S-07 checks that the budget exists. A budget only alerts; `terraform destroy` runs at the end of each campaign session.
- **D17 as validations, not comments (Supervisor):** `envs/aws.tfvars` and the modules expose and **validate** (Terraform `validation` blocks): exactly one AZ (`length(var.availability_zones) == 1`); no Spot (ECS capacity provider `FARGATE` only, `FARGATE_SPOT` rejected; k6 EC2 `market_type` not `spot`); no autoscaling (no `aws_appautoscaling_*`, ECS service `desired_count` fixed); no burstable instance families (instance and RDS classes rejected when they match `^(db.)?t[0-9]`). An invalid value fails `terraform plan`.
- **No autoscaling resources, checked in CI (Supervisor):** a `validation` block only constrains variables and cannot forbid a resource declaration. A CI step therefore scans `infra/**/*.tf` and fails if any `resource "aws_appautoscaling_` (target or policy), `aws_autoscaling_` or `FARGATE_SPOT` occurs. One deliberate-violation case (a planted `aws_appautoscaling_target` in a test fixture) proves the step fails.
