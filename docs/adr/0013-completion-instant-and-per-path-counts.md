# 0013. Completion instant, duplicate key at intake, and per-path counts

- Status: Accepted
- Date: 2026-11-27
- Deciders: Tech Lead
- Supersedes: ADR 0010 R9 (who writes `completed_at`)

## Context
Reviewing M1-SD-06 (PR #11) surfaced two properties that the M3 persistence layer must guarantee and that the M1 code alone cannot:

1. With R9 as written ("the Step 6 handler writes `completed_at`"), the handler runs inside the `StepExecutor` window, so `completed_at < finished_at(6)`. That breaks QA's temporal check V-03 (`… ≤ finished_at(6) ≤ completed_at`) and makes the decomposition processing + coordination = end-to-end (V-04, QP4) count the end of Step 6 inconsistently.
2. R4 decides `Duplicate` from an earlier `(received_at, id)` with the same `(issuing_authority, notice_number)`. If those columns were first written by `IFineRepository.Register` in Step 1, an original whose Step 1 has not run yet would be invisible to its duplicate, and the outcome would depend on processing order, i.e. on the strategy under load.

The Supervisor also recorded the unit the TCC text uses for messages: "messages on the network" = publications + deliveries (e.g. "8 messages on the network for 2 steps" in E2, 4 in E3).

## Decision

### 1. Completion instant (supersedes ADR 0010 R9)
`fine.completed_at` is written by the `StepExecutor` when it closes Step 6 (`Routing`), **in the same SQL statement** that sets `processing_history.finished_at` for step 6, with the **same** `clock_timestamp()` value (one value, assigned to both columns). Hence `completed_at = finished_at(6)` exactly. The Routing handler only decides the routing; `IFineRepository.MarkCompletedAsync` is removed or becomes a no-op in M3. The M3 implementation must keep this single-writer rule (StepExecutor is already the only writer of `processing_history`, ADR 0008).

### 2. Duplicate key written at intake (reaffirms ADR 0010 R2) — **amended by ADR 0015 §2** (`/intake` no longer validates; it stores the normalized key, or NULL when the notice does not normalize)
`/intake` inserts `notice_number` and `issuing_authority` together with `received_at`, in the same insert, **already normalized by `InfractionNotice.TryCreate`** (the same rule Step 1 uses), so differently spelled notices compare equal no matter which fine was captured first (QA review of PR #11). `Register` in Step 1 may write the remaining parsed columns but never the key. M3 acceptance test: an original and its duplicate are both received, then the duplicate's Step 1 runs **before** the original's; the duplicate must still be `Duplicate` and the original `Registered`, also when the two notices are spelled differently (e.g. lowercase or surrounding whitespace in one of them).

### 3. Per-path counts (reference for QA and for the TCC tables)
HTTP calls to auxiliary services (same in E1, E2, E3): Step 2 calls Vehicle Service; Step 3 calls Rental Service, and User Service only when a rental exists.

Messages: E1 = 0; E2 = 2 × executed steps; E3 = 1 × executed steps, counted separately as publications and as deliveries (ADR 0012, Corrections). TCC unit: **messages on the network = publications + deliveries**.

| Path | Executed steps | HTTP calls | E2 publications / deliveries / network | E3 publications / deliveries / network |
|---|---|---|---|---|
| Complete | 1–6 | 3 | 12 / 12 / 24 | 6 / 6 / 12 |
| `Duplicate` | 1, 6 | 0 | 4 / 4 / 8 | 2 / 2 / 4 |
| `NotInFleet` | 1, 2, 6 | 1 | 6 / 6 / 12 | 3 / 3 / 6 |
| `NoActiveRental` (no rental) | 1, 2, 3, 6 | 2 | 8 / 8 / 16 | 4 / 4 / 8 |
| `NoActiveRental` (rental, no driver) | 1, 2, 3, 6 | 3 | 8 / 8 / 16 | 4 / 4 / 8 |

The `Duplicate` row reproduces the TCC example (2 steps: E2 = 8, E3 = 4 messages on the network).

### 4. Exposure in tests and results
The M4 message-count test and `docs/results-schema.md` (M5) expose **publications, deliveries and their sum** as separate fields, so the TCC tables come straight from the data.

## Consequences
- V-03 holds by construction for the last step; V-04 closes exactly.
- The equivalence test can check HTTP and message counts per fine against the table above.

## Alternatives
- `completed_at` written by the handler, and V-03 relaxed to `completed_at ≥ started_at(6)`: rejected, because the end-to-end latency would then end before Step 6's own work is committed.
- A separate `UPDATE fine` after `finished_at`: rejected, because two `clock_timestamp()` calls give two different instants.

## M3 acceptance criteria added by the Supervisor's M1 review (2026-11-27)
1. `IFineRepository.MarkCompletedAsync` is **removed** from the port (not made a no-op), so no second writer of `completed_at` can exist. `RoutingCommandHandler` only decides the routing; its comment citing R9 is corrected; the test `Routing_decides_from_recorded_state_and_marks_fine_completed` is renamed so it no longer claims completion.
2. Integration test: for **every** completed fine, `completed_at = finished_at(6)` with exact equality (not a tolerance).
3. `Fines.Api` enters the coverage gate in M3 (it gains `/intake` and the composition root).
4. Until M3, the M1 code still contains `MarkCompletedAsync`; this is a known, accepted gap (no persistence exists yet), recorded in DEV_REPORT §9 T-06.
