"""Run test groups in order and print counts and failure details."""

import argparse
from dataclasses import dataclass
from functools import partial
from pathlib import Path
import re
import subprocess
import sys
from tempfile import TemporaryDirectory
from textwrap import dedent
import time
from xml.etree import ElementTree


ROOT = Path(__file__).resolve().parents[1]


@dataclass
class TestReport:
    passed: int
    total: int
    skipped: int
    failures: list[str]


@dataclass
class CheckResult:
    name: str
    status: str
    elapsed: str = "-"
    report: TestReport | None = None
    detail: str = ""

    @property
    def label(self):
        if self.report is None:
            return self.status
        label = f"{self.report.passed}/{self.report.total} {self.status}"
        if self.report.skipped:
            label += f" ({self.report.skipped} skipped)"
        return label


def node_report(output):
    # Node's test runner uses TAP when its output is redirected to a pipe.
    counts = dict(re.findall(r"^# (tests|pass|skipped) (\d+)$", output, re.M))
    if len(counts) != 3:
        return None
    failures = []
    failed_case = r"((?:^ *\# [^\n]*\n)*)^( *)not ok \d+ - ([^\n]+)\n(.*?)^\2  \.\.\.$"
    for case in re.finditer(failed_case, output, re.M | re.S):
        comments, _, name, diagnostics = case.groups()
        if "failureType: 'subtestsFailed'" in diagnostics:
            continue
        detail = [name, dedent(diagnostics).strip()]
        if re.search(r"^ +exitCode:", diagnostics, re.M):
            # When a test file fails to load, Node puts the original error in TAP comments.
            crash = re.sub(r"^ *# (?:Subtest: .*\n)?", "", comments, flags=re.M).strip()
            if crash:
                detail.append(crash)
        failures.append("\n".join(detail))
    return TestReport(int(counts["pass"]), int(counts["tests"]), int(counts["skipped"]), failures)


def unittest_report(output):
    total = re.search(r"^Ran (\d+) tests? in ", output, re.M)
    if total is None:
        return None
    # Count successful tests directly. Multiple subtest errors can belong to one test.
    passed = len(re.findall(r"^\S.* \.\.\. ok$", output, re.M))
    skipped = len(re.findall(r"^\S.* \.\.\. skipped .+$", output, re.M))
    failure = re.search(r"^={10,}\n(?=(?:FAIL|ERROR|UNEXPECTED SUCCESS): )", output[:total.start()], re.M)
    failures = []
    if failure:
        failures.append(re.sub(r"\n-{10,}\s*$", "", output[failure.end():total.start()]).rstrip())
    return TestReport(passed, int(total[1]), skipped, failures)


def trx_report(path, output):
    if not path.is_file():
        # An explicit caller-supplied TRX logger can replace the internal logger.
        reported = re.search(r"^Results File: (.+\.trx)$", output, re.M)
        if reported is None:
            return None
        path = ROOT / reported[1]
    try:
        report = ElementTree.parse(path)
    except (OSError, ElementTree.ParseError):
        return None

    counts = report.find("{*}ResultSummary/{*}Counters")
    if counts is None:
        return None
    failures = []
    skipped = 0
    for case in report.findall("{*}Results/{*}UnitTestResult"):
        outcome = case.get("outcome")
        if outcome == "NotExecuted":
            skipped += 1
        if outcome in ("Passed", "NotExecuted"):
            continue
        detail = [case.get("testName", "Unnamed test")]
        for field in ("{*}ErrorInfo/{*}Message", "{*}ErrorInfo/{*}StackTrace", "{*}StdOut", "{*}StdErr"):
            value = case.findtext(f"{{*}}Output/{field}")
            if value and value.strip():
                detail.append(value.strip())
        failures.append("\n".join(detail))
    for info in report.findall("{*}ResultSummary/{*}RunInfos/{*}RunInfo"):
        message = info.findtext("{*}Text")
        if info.get("outcome") == "Error" and message:
            failures.append(message.strip())
    return TestReport(int(counts.get("passed", 0)), int(counts.get("total", 0)), skipped, failures)


def run_checks(checks):
    results = []
    for index, (name, command, read_report) in enumerate(checks):
        print(f"\n=== {name} ===", flush=True)
        started = time.monotonic()
        try:
            process = subprocess.run(command, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                     text=True, errors="replace", check=False)
            code, output = process.returncode, process.stdout
        except OSError as error:
            code, output = 127, f"Could not start {name}: {error}"
        except KeyboardInterrupt:
            results.append(CheckResult(name, "INTERRUPTED", f"{time.monotonic() - started:.1f}s"))
            results.extend(CheckResult(pending, "NOT RUN") for pending, _, _ in checks[index + 1:])
            break
        status = "PASS" if code == 0 else "FAIL"
        report = read_report(output) if read_report else None
        detail = ""
        if code:
            failure_details = report.failures if report else []
            detail = "\n\n".join(failure_details) or output.strip() or "The command produced no output."
        results.append(CheckResult(name, status, f"{time.monotonic() - started:.1f}s", report, detail))

    name_width = max(len(result.name) for result in results)
    label_width = max(len(result.label) for result in results)
    print("\nTest summary")
    print(f"{'Check':<{name_width}}  {'Result':<{label_width}}  {'Time':>8}")
    for result in results:
        print(f"{result.name:<{name_width}}  {result.label:<{label_width}}  {result.elapsed:>8}")

    statuses = [result.status for result in results]
    print(f"\nChecks: {statuses.count('PASS')} passed, {statuses.count('FAIL')} failed, "
          f"{statuses.count('INTERRUPTED')} interrupted, {statuses.count('NOT RUN')} not run.", flush=True)
    if "FAIL" in statuses:
        print("\nFailure details")
        for result in results:
            if result.detail:
                print(f"\n=== {result.name} ===\n{result.detail}", flush=True)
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

    with TemporaryDirectory(prefix="itpe3200-tests-") as reports:
        def project(name, path):
            report = Path(reports) / f"{name}.trx"
            command = [args.dotnet, "test", path, "--logger", f"trx;LogFileName={report}", *dotnet_args]
            return name, command, partial(trx_report, report)

        local = [sys.executable, "-B", str(ROOT / "spa" / "local.py")]
        spa = [
            ("SPA frontend tests", [*local, "test-frontend"], node_report),
            ("SPA production build", [*local, "build"], None),
            ("Python tooling tests", [*local, "test-tools"], unittest_report),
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
