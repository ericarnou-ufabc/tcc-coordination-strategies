# 0010. Domain rules for the six steps (M1)

- Status: Accepted (Tech Lead, 2026-11-26). Business values marked **[approved by the author on 2026-11-27]** must be confirmed by the TCC author against the methodology text; changing them later requires a superseding ADR and regenerating test data.
- Date: 2026-11-26

## Context
TECH_LEAD.md §3 defines the six steps and their outcomes but not the business rules behind them. Two constraints shape every rule below:

1. **Determinism across strategies.** The equivalence test (QA.md §5) requires the *same business outcome* for the same input in E1, E2 and E3. A rule whose outcome depends on *when* or *in which order* a step runs (wall-clock time, processing order under concurrency N > 1) would make outcomes differ between strategies under load and would invalidate the comparison.
2. **Single clock (ADR 0008).** The domain never reads `DateTime.UtcNow`.

## Decision

### R1. Intake payload (`POST /fines` → `POST /intake`)
JSON, camelCase, System.Text.Json with the shared options (EQ3). All fields required unless noted.

| Field | Type | Rule |
|---|---|---|
| `noticeNumber` | string | Notice (auto de infração) number; 1–20 chars, `[A-Z0-9]` after trimming/uppercasing |
| `issuingAuthority` | string | Authority code (órgão autuador); 1–10 chars, `[A-Z0-9]` |
| `licensePlate` | string | See R3 |
| `infractionCode` | string | Code present in `infraction_type` (format `NNNN-N`, e.g. `7455-0`) |
| `occurredAt` | ISO-8601 with offset | Instant of the infraction |
| `location` | string | 1–200 chars |
| `notifiedAt` | ISO-8601 with offset | Instant of the official notice of infraction (notificação da autuação); starts the nomination deadline |
| `deliveredAt` | ISO-8601 with offset | Instant the notice was delivered to the company, as stated by the sender; `deliveredAt ≥ notifiedAt`. Reference instant of DeadlineCheck (R6) |

`occurredAt ≤ notifiedAt ≤ deliveredAt` is required.

### R2. Validation split between `/intake` and Step 1 — **superseded by ADR 0015**
- `/intake` runs the full payload validator (`FineIntakeValidator`, FluentValidation): required fields, formats of R1/R3 and the ordering of instants. Invalid → **400**, nothing persisted (F-07). Valid → insert `fine` with `received_at = clock_timestamp()`, raw payload, and the columns `notice_number`, `issuing_authority`, then **202**.
- Step 1 (`Capture`) runs the same validator through the validation decorator (defense in depth) and checks the infraction code exists. A validation failure in Step 1 is a **defect**, not a business outcome (it cannot happen for data accepted by `/intake`): it throws, E1 logs it and leaves the fine incomplete, E2/E3 let the message go to the DLQ. Step 1 outcomes stay `Registered | Duplicate`.
- Consequence for the TCC: syntactic validation happens before `received_at`, i.e. outside the measured latency, identically in E1/E2/E3. **[approved by the author on 2026-11-27]** if the TCC text says validation is part of Step 1's measured time.

### R3. License plate
Normalize: trim, uppercase, remove `-` and spaces. Valid if it matches `^[A-Z]{3}[0-9][A-Z0-9][0-9]{2}$`, which accepts both the old Brazilian format (`ABC1234`) and Mercosul (`ABC1D23`). The value object `LicensePlate` stores the 7-character normalized form; equality is on that form.

### R4. Duplicate (Step 1)
Key: `(issuing_authority, notice_number)`. A fine is **Duplicate** iff another fine with the same key has an earlier `(received_at, id)`, ordering by `received_at` then `id`. This makes the decision independent of the order in which Step 1 runs under concurrency; it depends only on arrival order. A partial-uniqueness pre-check without this ordering is not allowed.
- Data generator obligation (M2): a duplicate is placed at least 1 000 positions after its original in `fines.jsonl`, so arrival order equals file order in practice. Residual risk recorded as a validity threat in DEV_REPORT §9.

### R5. Classification (Step 4)
`infraction_type(code, description, severity, multiplier)`. Points and base amount by severity, per CTB arts. 258 and 259 (values of Lei 13.281/2016) **[approved by the author on 2026-11-27]**:

| `Severity` | Points | Base amount (BRL) |
|---|---|---|
| `Light` (leve) | 3 | 88.38 |
| `Medium` (média) | 4 | 130.16 |
| `Serious` (grave) | 5 | 195.23 |
| `VerySerious` (gravíssima) | 7 | 293.47 |

`amount = base × multiplier`, `multiplier ∈ {1, 2, 3, 5, 10, 20}` (CTB factor for some very serious infractions; 1 for all others). Amounts are `decimal`, stored as `numeric(10,2)`; no rounding needed because all products are exact to the cent. The severity table lives in the domain (`SeverityPolicy`); `infraction_type` holds only severity and multiplier. Outcome: `Classified`.

### R6. Deadline check (Step 5)
- `deadline = notifiedAt + 30 days` (exact instant, calendar days, no business-day or holiday adjustment) **[approved by the author on 2026-11-27]**.
- `remaining = deadline − deliveredAt`.
- `Expired` if `remaining ≤ 0`; `NearDeadline` if `0 < remaining ≤ 5 days`; `WithinDeadline` otherwise. Boundaries: exactly 5 days → `NearDeadline`; exactly 0 → `Expired`.
- **Reference instant is the payload's `deliveredAt`, not the current time.** Reason: with "now", the outcome would depend on how long the fine waited in queues (strategy-dependent under load) and on the date the experiment runs (a fixed `fines.jsonl` would drift to `Expired`). This is a deliberate modelling choice for determinism → recorded in DEV_REPORT §8.

### R7. Driver identification (Step 3) boundary (F-08)
A rental is active at instant `t` iff `start_at ≤ t < end_at` (half-open; `end_at IS NULL` = ongoing). The rule is implemented by Rental Service (M2) and tested there; Step 3 receives "active rental or none" through `IRentalClient`. `NoActiveRental` if none, or if User Service has no driver for the rental's `driver_id` (treated as data inconsistency, routed to manual review).

### R8. Routing (Step 6)
Step 6 reads the fine's own recorded state (not message content), so the decision is identical in all strategies:

| Fine state | Routing |
|---|---|
| `Duplicate` (Step 1) | `ManualReview` |
| `NotInFleet` (Step 2) | `ManualReview` |
| `NoActiveRental` (Step 3) | `ManualReview` |
| `WithinDeadline` (Step 5) | `DriverNomination` |
| `NearDeadline` (Step 5) | `DriverNomination` |
| `Expired` (Step 5) | `Billing` (deadline lost: amount charged to the renter under the rental contract) |

**[approved by the author on 2026-11-27]** for `NearDeadline` and `Expired`.

### R9. `completed_at` — **superseded by ADR 0013**
Written by the Step 6 handler, in its transaction, with `clock_timestamp()` (via repository SQL). `StepExecutor` writes only `processing_history`. A fine is complete iff `completed_at IS NOT NULL`.

### R10. Transition table (`StepTransition.Next`)
`Capture:Registered→VehicleIdentification`, `Capture:Duplicate→Routing`, `VehicleIdentification:Identified→DriverIdentification`, `VehicleIdentification:NotInFleet→Routing`, `DriverIdentification:Identified→Classification`, `DriverIdentification:NoActiveRental→Routing`, `Classification:Classified→DeadlineCheck`, `DeadlineCheck:*→Routing`, `Routing:*→(end)`. One table, used by E1, E2 and by E3 consumers to choose the event type.

### R11. Entity invariants
`Fine` enforces step order: each step method throws `InvalidOperationException` if called out of order (e.g. `Classify` before a successful driver identification), and step methods are not re-entrant on an already-decided step (idempotency is guaranteed by `processing_history`/Inbox, the entity just refuses inconsistent transitions). Business outcomes are returned as enums, never as exceptions.

## Consequences
- Every outcome is a pure function of the payload plus reference data plus arrival order; this is what makes E1 = E2 = E3 testable.
- Expected outcome composition of the load (SENIOR_DEVELOPER.md §7) has no `Expired` fines; `Expired` is exercised only by tests. Recorded in DEV_REPORT §8.
- `/intake` does more work than "format check" (full syntactic validation); same in the three strategies.

## Alternatives
- "Now" from `clock_timestamp()` as DeadlineCheck reference: rejected (non-determinism across strategies and over the campaign).
- Duplicate by DB unique constraint at Capture time: rejected (which fine wins would depend on processing order).
- Business-day deadline with holiday calendar: rejected for M1 (adds reference data without affecting coordination); can be added by a superseding ADR.

## Clarifications (no change of decision)

| Date | Clarification | Source |
|---|---|---|
| 2026-11-27 | R1: `InfractionType.Create` also validates the `NNNN-N` code format, so malformed reference data is rejected when the generator (M2) builds it. | M1-SD-02 review, `c5daf11` |
| 2026-11-27 | R3: "trim" means `string.Trim()` (all leading/trailing whitespace, including tab and CR/LF); inner spaces and `-` are removed; any other character is rejected. | M1-SD-02 review, `c5daf11` |
| 2026-11-27 | Patterns are anchored with `\z` (not `$`, which in .NET also matches before a trailing `\n`). | M1-SD-02 review, follow-up |
| 2026-11-27 | R7: `IdentifyDriver(rental, null)` → `NoActiveRental` keeping `RentalId` (helps manual review); `(null, driver)` is an impossible combination → `ArgumentException`; "none" is `null`, `Guid.Empty` is rejected for any id. | M1-SD-03 review, `472efd2` |
| 2026-11-27 | R1 ordering (`occurredAt ≤ notifiedAt ≤ deliveredAt`) is also an invariant of `Fine.Receive`, not only of the intake validator. | M1-SD-03 review, `472efd2` |
| 2026-11-27 | R1/R2: `FineIntakeValidator` is synchronous and format-only (shared by `/intake` and Step 1); `/intake` does no database read before `received_at`. The existence of `infractionCode` in `infraction_type` is checked by the Capture handler (`IInfractionTypeRepository.FindAsync`); not found = defect (`InvalidOperationException`), since load and reference data come from the same seed. Step 1 receives the raw payload as `CaptureCommand(Guid FineId, FineIntake Intake)`, read by the shared `StepExecutor` through `IFineIntakeReader` inside the timed step transaction. | Senior Dev question on SD-06, decided by Tech Lead |
| 2026-11-27 | All values formerly marked **[author review]** (R2 note, R5 table, R6 30 calendar days and 5-day threshold, R8 routing of `NearDeadline`/`Expired`) were approved by the author; the marks now read "[approved by the author on 2026-11-27]". R2 is superseded by ADR 0015 (validation inside Step 1). | Author, via Supervisor; confirmed to the Tech Lead |
