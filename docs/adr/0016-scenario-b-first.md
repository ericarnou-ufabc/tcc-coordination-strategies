# 0016. Scenario B (real AWS) first; scenario A measurement and P1–P3 deferred

- Status: Accepted
- Date: 2026-12-01
- Deciders: author (relayed by the Supervisor and confirmed directly to the Tech Lead on 2026-12-01)
- Changes: D16 (scenario A is measured) and D18 (fidelity calibration P1–P3). Amends ADR 0007 only in priority (ECS on Fargate stays). Divergence D-05 in DEV_REPORT §8.

## Context
Measuring scenario A needs a dedicated host. The development machine is unfit (7.7 GB RAM, i5-1235U laptop CPU; T-07). The AWS host for A plus scenario B did not fit in US$ 100 (`docs/cost/aws-budget-2026-12.md` §5), and the Azure for Students option depended on an unverified vCPU quota. The author will have **US$ 200 of AWS credit**, which covers scenario B on its own (§9 of the cost document).

## Decision
1. **Scenario B (real AWS, D17) is the main path** of the experiment: pilot PI1–PI8 and the D19 campaign run on AWS.
2. **Scenario A measurement (LocalStack on a dedicated host) and calibration P1–P3 are deferred and optional, not cancelled.** They can come back if time and credit allow. The Terraform of scenario A (`tflocal`, former M5) leaves the critical path.
3. **LocalStack stays** in development and CI (Compose, integration tests). Code portability (rule 4, A-04) is unchanged.
4. **No Azure host** is contracted.
5. **Single source of queue definitions (EQ6), option (a):** the Terraform `messaging` module of scenario B is the only definition of bus, rules, queues and DLQs. Development Compose and CI apply **the same module** to LocalStack through `tflocal`. The PR that adds the module also removes `infra/localstack/init/ready.d/10-messaging.sh`, so the two never coexist. CI therefore exercises the module that goes to AWS.
   - Known gap: LocalStack does not enforce the SQS queue policy that lets EventBridge deliver to a queue. The module must declare it (`aws_sqs_queue_policy` for `events.amazonaws.com`), and only smoke test S-03 on AWS proves it.

## Consequences
- The TCC loses, for now, the v1 (LocalStack) results and the fidelity factor. The author adjusts the text.
- New milestone order (`docs/tasks/PLAN.md`): CODE (up to v0) → INFRASTRUCTURE (Terraform of scenario B) → TEST (k6, runner, smoke S-01..S-06, pilot on AWS, D19 campaign).
- Threat T-07 (unfit host for A) has no effect while A stays deferred.

## Alternatives
- Keep A as the main path on an Azure host: rejected for the unverified quota and because B alone fits the US$ 200.
- Option (b) for EQ6 (script and Terraform reading one attribute file, plus a divergence test): rejected, because CI would still test a different artifact than the one deployed.
