# 0011. Toolchain and build rules

- Status: Accepted
- Date: 2026-11-26
- Deciders: Tech Lead

## Context
TECH_LEAD.md rule 7 requires pinned versions. M0 requires `Nullable`, analyzers, `TreatWarningsAsErrors` and CI. The development machine had only .NET SDK 8.0.427.

## Decision
1. **SDK pinned to 10.0.404** in `global.json` with `rollForward: disable` (exact version; CI installs it from `global.json`). Runtime: .NET 10 (LTS), `net10.0`, C# 14.
2. **Build rules in `Directory.Build.props`**: `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, .NET analyzers with `AnalysisLevel=10.0-recommended`, `EnforceCodeStyleInBuild=true`, `Deterministic=true`, `InvariantGlobalization=true`, `ContinuousIntegrationBuild` on GitHub Actions.
3. **Code style in `.editorconfig`**, enforced in build and by `dotnet format --verify-no-changes` in CI.
4. **Central package management** (`Directory.Packages.props`) with transitive pinning, and **NuGet lock files** (`packages.lock.json`, committed); CI restores with `--locked-mode`.
5. **Tests**: xUnit v3 (`xunit.v3` 4.0.3) on **Microsoft.Testing.Platform**, enabled in `global.json` (`"test": {"runner": "Microsoft.Testing.Platform"}`). The .NET 10 SDK refuses the VSTest bridge for MTP-based test projects ("Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK"), so `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` are not used. Assertions: xUnit `Assert`. `NetArchTest.Rules` 1.3.2 (MIT) for architecture tests.
6. **Licensing gate**: no package with a commercial or source-available license. Explicitly excluded: MediatR ≥ 13 (ADR 0009), FluentAssertions ≥ 8 (Xceed commercial license). Any new package requires its license to be stated in the PR.
7. **CI** (`.github/workflows/ci.yml`): `ubuntu-24.04`, `actions/checkout@v4`, `actions/setup-dotnet@v4`; restore (locked) → format check → build Release → test. Triggers: PRs and pushes to `main`.
8. **Branching**: `main` is protected by convention; work goes through branches `feat/…`, `fix/…`, `test/…`, `infra/…`, `docs/…`, `chore/…` merged by PR with Conventional Commits.

## Consequences
- Anyone replicating the build needs exactly SDK 10.0.404 (installable with `dotnet-install --version 10.0.404`). Bumping the SDK is a deliberate commit that updates this ADR and DEV_REPORT §6.
- Test projects without tests fail under MTP (exit code 8). During M0 only, `Fines.Domain.Tests` and `Fines.Application.Tests` pass `--ignore-exit-code 8`; this must be removed with their first test (M1 task list).
- GitHub Actions are pinned by major tag, not by commit SHA. Accepted for M0; revisit before publication.

## Alternatives
- `rollForward: latestPatch`: rejected, the build would silently change with SDK patches.
- VSTest with xUnit v2: rejected, xUnit v2 is in maintenance mode and the .NET 10 direction is MTP.
- Third-party analyzer packs (StyleCop, Roslynator): not added in M0 to keep dependencies minimal; can be added by PR with license check.
