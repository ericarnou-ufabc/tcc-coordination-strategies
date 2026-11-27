# 0006. Strategy selected at deploy time via `STRATEGY`

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
Selecting the strategy per request would leave consumers, pools and outbox publishers of other strategies running and competing for resources.

## Decision
`STRATEGY=E1|E2|E3` is read once at startup. The composition root (`Fines.Api/Program.cs` and `Fines.Api/Composition/**`) registers one `IPipelineCoordinator` implementation and only the consumers of that strategy. No other code may read `STRATEGY` (EQ1; enforced by architecture test A-03).

## Consequences
One image digest serves the three strategies (EQ1, verified by QA per campaign). Switching strategy requires a redeploy, which the runner does per execution.

## Alternatives
Runtime flag or one image per strategy: rejected (contamination / risk of divergent builds).
