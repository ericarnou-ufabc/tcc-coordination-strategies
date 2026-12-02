# 0012. Acceptance criteria carried forward to M2, M3 and M4

- Status: Accepted
- Date: 2026-11-27
- Deciders: Tech Lead (requested by the Supervisor in the M0 review)

## Context
Some properties required by the experimental design can only be proven once later components exist. The Supervisor asked that these criteria be written in the repository before the corresponding milestone starts, not just promised. Also, the business values marked **[author review]** in ADR 0010 (D-01..D-03, T-02 in DEV_REPORT) are escalated to the author, so test data must not freeze them yet.

## Decision

### M2 (auxiliary services + data generator)
1. `tools/datagen` takes as **parameters**, with the current values as defaults and recorded in the output manifest next to the seed and SHA-256 hashes: nomination period (30 days), `NearDeadline` threshold (5 days), and the outcome composition, including the share of `Expired` (default 0%). Changing a parameter changes the hash, so EQ8 still holds within a campaign.
2. Each duplicate is placed at least 1 000 positions after its original in `fines.jsonl` (ADR 0010 R4; threat T-01).

### M3 (E1 end to end)
3. **Single transition table.** An architecture test fails if any type other than `Fines.Application.Pipeline.StepTransition` maps a step outcome to a next step. It must be shown to fail on a deliberate violation, as A-01..A-05 were. `SyncOrchestrator` must use `StepTransition.Next`.
4. An integration test shows that every early outcome (`Duplicate`, `NotInFleet`, `NoActiveRental`) goes to `Routing` in E1, and `processing_history` contains exactly the expected steps.

### M4 (Outbox/Inbox, E2, E3)
5. `AsyncOrchestrator` (E2) and the E3 consumers use `StepTransition` (E3 chooses the event type from it); criterion 3 keeps holding.
6. **Equivalence E1 = E2 = E3** compares, fine by fine, the outcome of each step, the final routing and the **set of executed steps** (from `processing_history`); 100% agreement is required (QA.md §5).
7. The message count per fine is checked against D11 (**corrected on 2026-11-27, see Corrections**): E1 = 0; E2 = 2 × executed steps; E3 = 1 × executed steps, in publications and in deliveries.

## Consequences
Each of these is an acceptance criterion of its milestone, so the milestone can't close without it. The milestone task lists (`docs/tasks/M2.md`, `M3.md`, `M4.md`) copy them when they are written.

## Alternatives
Promising them in messages only: rejected (not durable, not verifiable by the Supervisor).

## Corrections

### 2026-11-27 — item 7 (message count), reported by the Supervisor
The original text ("E3 = 1 per executed step plus the initial event") gives 7 publications on the complete path and contradicts D11 / TECH_LEAD.md §3 (E3 = 6 + 6). In E3 the initial event `Event.FineReceived` is the message that triggers Step 1, so it is already one of the per-step messages. Step 6 (`Routing`) is terminal and publishes nothing. Corrected rule, for publications and for deliveries:

- E1 = 0
- E2 = 2 × executed steps (`Command.Step{n}` + `Response.Step{n}` for each executed step)
- E3 = 1 × executed steps (`Event.FineReceived`, then `Event.Step{n}Completed` for each non-terminal step that continues, or `Event.EarlyTermination` to reach Step 6)

| Path | Executed steps | E1 | E2 | E3 (messages) |
|---|---|---|---|---|
| Complete | 1, 2, 3, 4, 5, 6 | 0 | 12 | 6: `FineReceived`, `Step1..5Completed` |
| `Duplicate` | 1, 6 | 0 | 4 | 2: `FineReceived`, `EarlyTermination` |
| `NotInFleet` | 1, 2, 6 | 0 | 6 | 3: `FineReceived`, `Step1Completed`, `EarlyTermination` |
| `NoActiveRental` | 1, 2, 3, 6 | 0 | 8 | 4: `FineReceived`, `Step1Completed`, `Step2Completed`, `EarlyTermination` |

Added acceptance test (M4): a complete-path fine produces exactly 12 publications / 12 deliveries in E2 and 6 / 6 in E3, and each early path matches its row above.
QA.md §5 has the same ambiguous wording ("mais o evento inicial"). It is the author's specification, and the Supervisor has raised it with the author; this ADR is the rule the tests follow.

## Addition — M5 (2026-12-01, Supervisor review of v0 slice 3a; threat T-08)
8. **Effective concurrency per execution.** EQ2 sets the same N for the E1 worker pool and for the concurrent handlers **per queue** in E2/E3. So the total parallel work can differ: E1 ≤ N fines in steps, while E2/E3 allow up to N per queue (7 queues in E2, 6 in E3). The runner reports, per execution and from `processing_history` alone (database clock, identical in the three strategies, no extra instrumentation):
   - `max_concurrent_steps_total`: the maximum number of step intervals `[started_at, finished_at)` open at the same instant (sweep over all fines);
   - `max_concurrent_steps_by_step[1..6]`: the same, per step;
   - the time-weighted mean of both over the measurement window.
   These columns go into `docs/results-schema.md`, so the text can quantify the difference in effective parallelism between strategies at each load level. The E2 orchestrator's own response handling has no `processing_history` row; its concurrency is coordination work and is reported separately only if the pilot shows it matters.
