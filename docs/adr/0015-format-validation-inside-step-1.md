# 0015. Format validation happens inside Step 1 (D-02, option B)

- Status: Accepted
- Date: 2026-11-27
- Deciders: author (decision D-02, option B, confirmed directly to the Tech Lead on 2026-11-27); design by the Tech Lead
- Supersedes: ADR 0010 R2 (validation split between `/intake` and Step 1); amends ADR 0013 §2 (how `/intake` stores the duplicate key)

## Context
ADR 0010 R2 ran the full format validation in `/intake`, before `received_at`, so that work stayed outside the measured latency (divergence D-02). The author decided that this must follow design decision D5 ("Step 1 only validates and persists"): format validation belongs to Step 1, inside its measured window `started_at(1)..finished_at(1)`, identically in E1, E2 and E3.

Two constraints remain:
- **Determinism of `Duplicate` (ADR 0010 R4, ADR 0013 §2, T-01):** the duplicate key must exist for every fine from the moment it is received, not only after its Step 1 has run.
- **No partial effects for invalid payloads (F-07).**

## Decision
1. **`/intake` does the minimum.** It reads the body. If the body isn't a JSON object, it answers **400** and stores nothing, because without a parseable body there is no fine to store. Otherwise it inserts `fine` with `received_at = clock_timestamp()` and the raw payload, then answers **202**. It runs **no** format validation and rejects nothing else.
2. **Duplicate key at intake, normalized, never rejecting.** In the same insert, `/intake` stores `issuing_authority`/`notice_number` normalized by `InfractionNotice.TryCreate` when the two fields normalize. Otherwise it stores **NULL** in both. This is the same normalization rule Step 1 uses, so R4 stays a function of arrival order only. A fine whose notice doesn't normalize is invalid: it never completes Step 1, and a NULL key can never be the "earlier fine" of another one. The normalization is a pure string operation with no I/O, done before the insert. It costs the same in all strategies and doesn't validate the payload.
3. **Step 1 validates.** `CaptureCommand(FineId, FineIntake)` is validated by `FineIntakeValidator` through the validation decorator, inside the `StepExecutor` window, so the time counts in `processing_history` for step 1. This is the M1 code (PR #11) unchanged; only its use at `/intake` is dropped.
4. **Invalid payload = defect, no new outcome** (author's choice). On a validation failure, Step 1 throws `ValidationException` and the step transaction rolls back. Nothing persists beyond the intake row: no `processing_history` row, no parsed columns, `completed_at` stays NULL. E1 logs the failure at Error level and the worker moves on; E2/E3 don't delete the message, so after `maxReceiveCount = 3` it goes to the DLQ. The outcome table (`Registered | Duplicate`) and the path table of the TCC are unchanged.
5. **Measurement.** The load has no invalid payload (D-03; `tools/datagen` generates only valid payloads), so no measured number depends on point 4. A Step 1 validation failure during a measured run means a defect: that run fails V-01 and is discarded.

## Consequences
- D-02 is closed: validation time now belongs to Step 1's processing time, as D5 states, identically in E1/E2/E3.
- `/intake` answers 202 to a syntactically valid JSON object even if its content is invalid. Accepted: the webhook is fire-and-forget, and the TCC describes this behaviour.
- **M3 acceptance criteria (added):**
  (a) `/intake` integration tests: non-JSON body → 400 and no row; JSON object with invalid fields → 202, row with `received_at`, and a key that is normalized or NULL as in point 2.
  (b) An invalid fine through E1 → no `processing_history` row and no parsed column, `completed_at` NULL, error logged.
  (c) The out-of-order duplicate test of ADR 0013 §2 still passes.
- **M4 acceptance criterion (added):** in E2/E3, an invalid fine's message ends in the DLQ after 3 receives, without effects.
- **M5 acceptance criterion (added, Supervisor review of this ADR):** the defect path is handled differently per strategy (E1 logs it and moves on; E2/E3 retry until the DLQ, with a 30 s visibility timeout). That is acceptable only because the path never occurs in a measured run. So the runner's V-01 check **fails the execution** if, after draining, (a) any fine received in the run has no `processing_history` row for step 1, or (b) any DLQ holds at least one message. The check is implemented in `tools/runner` and documented in `docs/results-schema.md`. QA.md is the author's specification and is not edited by the Tech Lead; this ADR is the binding rule.
- **F-07** is now verified in two places: `FineIntakeValidator` cases (M1, unchanged) and the M3/M4 pipeline tests above.

## Alternatives
- New outcome `Rejected` → Routing → `ManualReview`: rejected by the author. It would change the outcome and path tables of the TCC.
- Validating at `/intake` (ADR 0010 R2): superseded by the author's decision (D5).
- `/intake` storing the raw (non-normalized) key: rejected, because then the duplicate decision would depend on Step 1 timing (T-01).
