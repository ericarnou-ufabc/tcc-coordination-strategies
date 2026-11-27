# 0002. EventBridge → SQS as the message path for E2 and E3

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
E2 (asynchronous orchestration) and E3 (asynchronous choreography) must differ only in who controls the flow. If they used different brokers or different delivery paths, the E2 × E3 comparison would mix control-flow effects with transport effects.

## Decision
Both E2 and E3 publish with `PutEvents` to a single custom bus (`fines-bus`). EventBridge rules match on `detail-type` and target SQS queues (`cmd-step-{n}`, `orchestrator-responses` for E2; `evt-step-{n}` for E3). Consumers read from SQS. All queues are created by one Terraform module with identical attributes (EQ6).

## Consequences
- Each coordination hop costs one `PutEvents` + rule evaluation + SQS delivery in both strategies; E2 does 12 hops per complete fine, E3 does 6.
- In E3 the flow order lives in EventBridge rules (Terraform), not in code.
- Requires the calibration probe P1 (PutEvents → rule → SQS → Receive) in scenario A to quantify emulator fidelity.

## Alternatives
- SQS only (E2) vs. SNS/EventBridge fan-out (E3): rejected, different transports.
- Kafka/RabbitMQ: rejected, outside the AWS-managed scope of the study and harder to provision identically in A and B.
