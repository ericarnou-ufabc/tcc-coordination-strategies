# 0003. All six steps inside a single Fine Service; E1 by direct invocation

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
The research question isolates coordination. If each step were a separate deployable, E1 would need remote calls and stop being a "direct invocation" baseline; deployment topology would also differ between strategies.

## Decision
The six step handlers live in the Fine Service, in one image. E1 calls them as methods (`SyncOrchestrator`, N in-process workers). E2/E3 run the same handlers behind SQS consumers inside the same service.

## Consequences
- E1 × E2 isolates the invocation medium (method call × broker); E2 × E3 isolates flow control.
- Results do not generalize to topologies where steps are separate services with independent scaling; this is a scope limitation to state in the TCC.

## Alternatives
One service per step: rejected, adds network hops that are not coordination and makes E1 non-direct.
