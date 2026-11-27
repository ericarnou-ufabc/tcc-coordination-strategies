# 0009. No workflow engines or saga frameworks

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
Step Functions, Temporal, MassTransit sagas, NServiceBus, etc. have internal batching, caching and persistence that would differ between strategies and hide the coordination mechanism being measured.

## Decision
Coordinators, Outbox, Inbox and the SQS consumer are implemented in the project, minimal and identical in configuration for E2 and E3. A project-owned dispatcher (`ICommandDispatcher`) replaces MediatR (also avoids its commercial license in recent versions).

## Consequences
More code to write and test; full control and transparency over what is measured. Findings apply to hand-built coordination, not to specific engines (scope limitation for the TCC).

## Alternatives
Managed workflow (Step Functions) as E2: rejected, different runtime and billing model.
