# 0005. Database per service (four PostgreSQL instances)

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
A shared database would make auxiliary reads contend with FineServiceDB writes (Outbox, Inbox, history), adding a strategy-dependent contention effect, and would not reflect the microservice pattern under study.

## Decision
`fine_service_db`, `vehicle_service_db`, `rental_service_db`, `user_service_db`, each owned by one service. Cross-service references are logical IDs resolved through the owner's API.

## Consequences
Four RDS instances in scenario B (cost); four PostgreSQL containers in scenario A (host memory, see PI8).

## Alternatives
Single instance with four schemas: rejected for contention and realism.
