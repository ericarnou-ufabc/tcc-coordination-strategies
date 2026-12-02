# 0017. Scenario B topology: workloads in one AZ, k6 in a public subnet

- Status: Accepted (approved by the author on 2026-12-02, (a) and (b); answered directly to the Tech Lead and relayed by the Supervisor)
- Date: 2026-12-02
- Deciders: author (D17 wording); Tech Lead (topology)
- Changes: the wording of D17 "one AZ" becomes "every workload in one AZ". It replaces the PLAN.md validation `length(var.availability_zones) == 1` with a single `var.workload_az` plus the placement check of item 2. The author adjusts the TCC text, as with ADR 0016.

## Context
D17 asks for scenario B in **one AZ**. PLAN.md turned that into a Terraform validation requiring exactly one AZ. Three AWS constraints, verified by the Tech Lead and independently by the Supervisor, make that wording impossible to meet with the architecture of TECH_LEAD.md §3:
1. An **Application Load Balancer** requires subnets in at least two AZs.
2. An **RDS DB subnet group** requires subnets in at least two AZs, even for a single-AZ instance (`multi_az = false`).
3. An **API Gateway HTTP API** has no private endpoint type. k6 must therefore reach a public endpoint, and the VPC has no NAT (cost plan).

## Decision
1. **D17 becomes "every workload in one AZ"** (`var.workload_az`, a single value).
   - In `workload_az`: ECS tasks, RDS instances (fixed `availability_zone`, `multi_az = false`), the k6 EC2 instance, the interface VPC endpoints, and the API Gateway VPC link (its only subnet).
   - A second private subnet, in another AZ, exists **only** to satisfy constraints 1 and 2. **No workload ENI is ever placed there:** no ECS task, no RDS instance, no k6 instance, no VPC endpoint, no VPC link. The ALB has nodes (ENIs) there by AWS design. Its targets live only in `workload_az`, so no request crosses zones between the ALB and a target, except when traffic arrives at the second-AZ node. The VPC link uses only the workload-AZ subnet, so that does not happen through API Gateway.
2. **Proof, not a comment:**
   - (a) A Terraform check (`terraform test` with assertions, plus `validation` on the variables) that every ECS service, RDS instance, EC2 instance, VPC endpoint and VPC link references only `workload_az` subnets.
   - (b) A smoke check on the real environment, **S-08**: each RDS instance's `AvailabilityZone == workload_az`, the AZ of every running ECS task (from its attachment) `== workload_az`, and the k6 instance's AZ `== workload_az`.
3. **k6 in a public subnet of `workload_az`** with an internet gateway and a public IPv4 address. It has no inbound security-group rule and is operated through SSM over the internet. Everything else stays in private subnets with no NAT. The public IPv4 address (about US$ 0.005/h) enters the session cost.
4. **No code change (rule 4):**
   - Database passwords come from RDS `manage_master_user_password` (Secrets Manager) and reach each service as `PGPASSWORD` through the task definition `secrets`. Npgsql uses `PGPASSWORD` when the connection string has no password.
   - Images are built for `linux/amd64` from the existing `Dockerfile`, stored in ECR with immutable tags equal to the commit SHA, and pushed by a script the author runs with their own credentials. No AWS credentials go into GitHub.

## Consequences
- D17 no longer reads "one AZ" but "all workloads in one AZ". Network latency between components stays intra-AZ, which is what D17 protects.
- The second subnet costs nothing on its own. Its ALB node is billed inside the ALB hours already in the cost document.
- One more smoke check (S-08) and one more Terraform assertion suite.

## Alternatives
- **NLB instead of ALB** (an NLB can run in one AZ): rejected. It has no path routing for `/intake`, `/vehicles`, `/rentals` and `/drivers`, and TECH_LEAD §3 fixes the ALB.
- **Service discovery (Cloud Map) instead of the ALB for auxiliaries:** rejected. It changes the architecture of §3 and would still need the ALB for API Gateway.
- **NAT gateway for k6:** rejected. It costs about US$ 0.045/h plus data processing for nothing a public subnet does not already give.
- **k6 outside AWS:** rejected. It adds internet latency to every measurement.
