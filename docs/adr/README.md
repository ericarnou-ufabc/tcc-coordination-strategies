# Architecture Decision Records

Format: `NNNN-title.md` with Status, Context, Decision, Consequences, Alternatives.
An accepted ADR is changed only by a new ADR that supersedes it.

| ADR | Title | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [0002](0002-eventbridge-to-sqs-for-e2-and-e3.md) | EventBridge → SQS as the message path for E2 and E3 | Accepted |
| [0003](0003-steps-inside-single-fine-service.md) | All six steps inside a single Fine Service; E1 by direct invocation | Accepted |
| [0004](0004-auxiliary-queries-over-http.md) | Auxiliary-service queries over HTTP in all strategies | Accepted |
| [0005](0005-database-per-service.md) | Database per service (four PostgreSQL instances) | Accepted |
| [0006](0006-strategy-selected-at-deploy.md) | Strategy selected at deploy time via `STRATEGY` | Accepted |
| [0007](0007-ecs-fargate.md) | ECS on Fargate as the compute platform | Accepted |
| [0008](0008-single-clock-clock-timestamp.md) | Single clock: `clock_timestamp()` in FineServiceDB | Accepted |
| [0009](0009-no-workflow-engines-or-saga-frameworks.md) | No workflow engines or saga frameworks | Accepted |
| [0010](0010-domain-rules-m1.md) | Domain rules for the six steps (M1) | Accepted |
| [0011](0011-toolchain-and-build-rules.md) | Toolchain and build rules | Accepted |
| [0012](0012-acceptance-criteria-carried-forward.md) | Acceptance criteria carried forward to M2, M3 and M4 | Accepted |
| [0013](0013-completion-instant-and-per-path-counts.md) | Completion instant, duplicate key at intake, and per-path counts | Accepted (supersedes 0010 R9) |
| [0014](0014-no-overlapping-rentals.md) | Overlapping rentals are rejected by the database | Accepted |
| [0015](0015-format-validation-inside-step-1.md) | Format validation happens inside Step 1 (D-02, option B) | Accepted (supersedes 0010 R2) |
| [0016](0016-scenario-b-first.md) | Scenario B first; scenario A measurement and P1–P3 deferred | Accepted (changes D16, D18) |
| [0017](0017-scenario-b-topology.md) | Scenario B topology: workloads in one AZ, k6 in a public subnet | Accepted (changes D17 wording) |
