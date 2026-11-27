# 0008. Single clock: `clock_timestamp()` in FineServiceDB

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
Latency decomposition (processing + coordination = end-to-end) needs instants that are comparable across tasks and containers. Container clocks may drift; `now()` in PostgreSQL returns the transaction start.

## Decision
`fine.received_at`, `fine.completed_at`, `processing_history.started_at` and `finished_at` are written by FineServiceDB with `clock_timestamp()` in SQL. Application code never uses `DateTime.UtcNow`/`DateTimeOffset.UtcNow`/`now()`/`CURRENT_TIMESTAMP` for these columns (enforced by architecture test A-05). `StepExecutor` is the only writer of `processing_history`.

## Consequences
- All metric instants come from one clock.
- Each instant costs a database round trip already present in the step transaction.
- Domain rules that need "the current instant" must not read the wall clock either; see ADR 0010 (DeadlineCheck reference instant).

## Alternatives
NTP-synchronized application clocks: rejected, drift between containers is of the same order as the coordination overhead being measured.
