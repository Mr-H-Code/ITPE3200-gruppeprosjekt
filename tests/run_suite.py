"""Run test groups in order and print a summary without hiding test output."""

import argparse
from pathlib import Path
import subprocess
import sys
import time


ROOT = Path(__file__).resolve().parents[1]


def run_checks(checks):
    results = []
    for index, (name, command) in enumerate(checks):
        print(f"\n=== {name} ===", flush=True)
        started = time.monotonic()
        try:
            code = subprocess.run(command, cwd=ROOT, check=False).returncode
        except OSError as error:
            print(f"Could not start {name}: {error}", flush=True)
            code = 127
        except KeyboardInterrupt:
            results.append((name, "INTERRUPTED", f"{time.monotonic() - started:.1f}s"))
            results.extend((pending, "NOT RUN", "-") for pending, _ in checks[index + 1:])
            break
        status = "PASS" if code == 0 else "FAIL"
        results.append((name, status, f"{time.monotonic() - started:.1f}s"))

    width = max(len(name) for name, _, _ in results)
    print("\nTest summary")
    print(f"{'Check':<{width}}  {'Result':<11}  {'Time':>8}")
    for name, status, elapsed in results:
        print(f"{name:<{width}}  {status:<11}  {elapsed:>8}")

    statuses = [status for _, status, _ in results]
    print(f"\nChecks: {statuses.count('PASS')} passed, {statuses.count('FAIL')} failed, "
          f"{statuses.count('INTERRUPTED')} interrupted, {statuses.count('NOT RUN')} not run.", flush=True)
    if "INTERRUPTED" in statuses:
        return 130
    return int("FAIL" in statuses)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--scope", choices=("all", "spa", "mvc"), required=True)
    parser.add_argument("--dotnet", required=True)
    for app in ("spa", "mvc"):
        for layer in ("unit", "integration", "browser"):
            parser.add_argument(f"--{app}-{layer}-project", required=True)
    parser.add_argument("dotnet_args", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    dotnet_args = args.dotnet_args[1:] if args.dotnet_args[:1] == ["--"] else args.dotnet_args

    def project(name, path):
        return name, [args.dotnet, "test", path, *dotnet_args]

    local = [sys.executable, "-B", str(ROOT / "spa" / "local.py")]
    spa = [
        ("SPA frontend tests", [*local, "test-frontend"]),
        ("SPA production build", [*local, "build"]),
        ("Python tooling tests", [*local, "test-tools"]),
        project("SPA backend unit tests", args.spa_unit_project),
        project("SPA integration tests", args.spa_integration_project),
        project("SPA browser tests", args.spa_browser_project),
    ]
    mvc = [
        project("MVC unit tests", args.mvc_unit_project),
        project("MVC integration tests", args.mvc_integration_project),
        project("MVC browser tests", args.mvc_browser_project),
    ]
    return run_checks({"all": spa + mvc, "spa": spa, "mvc": mvc}[args.scope])


if __name__ == "__main__":
    sys.exit(main())
