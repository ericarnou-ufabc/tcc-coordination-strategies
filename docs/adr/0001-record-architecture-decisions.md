# 0001. Record architecture decisions

- Status: Accepted
- Date: 2026-11-26
- Deciders: Tech Lead

## Context
The code is the measurement instrument of a scientific experiment and will be published for replication. Readers (reviewers, replicators, the TCC text) need to know why each technical choice was made and what it implies for validity.

## Decision
Every architectural or experimental-design decision is recorded as an ADR in `docs/adr/NNNN-title.md` (English), with Status, Context, Decision, Consequences and Alternatives. ADRs 0002–0009 record, retroactively, the decisions already taken before M0 (TECH_LEAD.md §11). An accepted decision is only changed by a new ADR that supersedes it. Each ADR that affects the TCC methodology is also summarized in `docs/DEV_REPORT.md` §2 and, if it diverges, in §8.

## Consequences
Decisions are traceable to a date and commit. Changes to the experimental design cannot happen silently.

## Alternatives
Decisions only in chat/PR descriptions: rejected, not durable nor citable.
