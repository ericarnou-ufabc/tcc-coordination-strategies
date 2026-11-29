#!/usr/bin/env python3
"""Coverage gate over the merged Cobertura report (docs/tasks/M1.md, M2.md, V0.md).

coverlet.MTP thresholds apply per test project, and a project such as Architecture.Tests loads every
assembly but executes little of it, so the gate must read the report merged by ReportGenerator.
Standard library only. Exit code 0 = all thresholds met, 1 = at least one violated, 2 = bad input.
"""
import sys
import xml.etree.ElementTree as ET

# package -> (minimum line rate, minimum branch rate). Packages not listed are reported, not gated.
THRESHOLDS = {
    "Fines.Domain": (0.90, 1.00),
    "Fines.Application": (0.90, 1.00),
    "BuildingBlocks": (0.90, 0.00),
    "datagen": (0.90, 0.00),
    "BuildingBlocks.Web": (0.90, 0.00),
    "Fines.Infrastructure": (0.90, 0.00),
    "Vehicles.Api": (0.90, 0.00),
    "Rentals.Api": (0.90, 0.00),
    "Users.Api": (0.90, 0.00),
    # Vehicles.Domain, Rentals.Domain, Users.Domain: data-only classes with no logic; queries project
    # straight to DTOs and data is bulk-loaded with COPY, so they are never instantiated (0% is expected).
    # Fines.Api: gated once /intake and the composition root land (v0 slice 2).
}

# (package, class-name prefix) -> minimum line rate over the classes under that namespace (QA-010).
NAMESPACE_THRESHOLDS = {
    ("Fines.Application", "Fines.Application.Steps."): 0.90,
}


def line_rate_under(package: ET.Element, prefix: str) -> tuple[int, int]:
    covered = valid = 0
    for cls in package.iter("class"):
        if not (cls.get("name") or "").startswith(prefix):
            continue
        for line in cls.iter("line"):
            valid += 1
            covered += int(line.get("hits", "0")) > 0
    return covered, valid


def main(path: str) -> int:
    try:
        packages = {p.get("name"): p for p in ET.parse(path).getroot().iter("package")}
    except (OSError, ET.ParseError) as error:
        print(f"coverage-gate: cannot read {path}: {error}")
        return 2

    failed = False
    for name, (min_line, min_branch) in THRESHOLDS.items():
        package = packages.get(name)
        if package is None:
            print(f"FAIL {name}: package missing from the report")
            failed = True
            continue
        line, branch = float(package.get("line-rate")), float(package.get("branch-rate"))
        ok = line >= min_line and branch >= min_branch
        failed |= not ok
        print(f"{'PASS' if ok else 'FAIL'} {name}: lines {line:.2%} (min {min_line:.0%}), "
              f"branches {branch:.2%} (min {min_branch:.0%})")

    for (name, prefix), min_line in NAMESPACE_THRESHOLDS.items():
        package = packages.get(name)
        covered, valid = line_rate_under(package, prefix) if package is not None else (0, 0)
        if valid == 0:
            print(f"FAIL {prefix}*: no classes found in the report")
            failed = True
            continue
        rate = covered / valid
        ok = rate >= min_line
        failed |= not ok
        print(f"{'PASS' if ok else 'FAIL'} {prefix}*: lines {rate:.2%} ({covered}/{valid}, min {min_line:.0%})")

    for name in sorted(set(packages) - set(THRESHOLDS)):
        print(f"INFO {name}: lines {float(packages[name].get('line-rate')):.2%} (not gated)")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "coverage-report/Cobertura.xml"))
