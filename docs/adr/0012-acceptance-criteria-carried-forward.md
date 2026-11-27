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
7. The message count per fine is checked against D11/EQ: E1 = 0; E2 = 2 publications per executed step; E3 = 1 per executed step plus the initial event.

## Consequences
Each of these is an acceptance criterion of its milestone, so the milestone can't close without it. The milestone task lists (`docs/tasks/M2.md`, `M3.md`, `M4.md`) copy them when they are written.

## Alternatives
Promising them in messages only: rejected (not durable, not verifiable by the Supervisor).
