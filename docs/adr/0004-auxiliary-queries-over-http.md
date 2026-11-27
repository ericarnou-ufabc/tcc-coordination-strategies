# 0004. Auxiliary-service queries over HTTP in all strategies

- Status: Accepted (decided before M0; recorded retroactively)
- Date: 2026-11-26

## Context
Steps 2 and 3 query Vehicle, Rental and User services. If E2/E3 queried them through the broker, the number of messages and the processing cost would change with the strategy.

## Decision
Queries are always synchronous HTTP via the internal ALB, through typed `IHttpClientFactory` clients with identical timeout (5 s) and retry policy in E1, E2 and E3. The broker carries only step-to-step coordination. No caching.

## Consequences
3 HTTP calls per complete fine in every strategy; their cost is part of "processing", constant across strategies. Probe P3 calibrates ALB latency in scenario A.

## Alternatives
Request/response over the broker for E2/E3: rejected, confounds coordination with querying.
