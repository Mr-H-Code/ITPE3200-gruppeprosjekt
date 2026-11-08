"""Portable development commands; the Makefile is only a convenient entry point."""

import argparse
import os
from pathlib import Path
import shutil
import signal
import socket
import stat
import subprocess
import sys
import time


ROOT = Path(__file__).resolve().parent.parent
FRONTEND = ROOT / "spa" / "frontend"
BACKEND_HELPER = ROOT / "spa" / "backend" / "local.py"
WINDOWS = os.name == "nt"
# Only generated frontend directories belong in clean. Never delete source or data.
GENERATED = ("node_modules", "dist", "coverage", ".vite", ".cache", "test-results")


def executable(name: str) -> str:
    found = shutil.which(name)
    if not found:
        raise RuntimeError(f"Cannot find {name}. Install it and reopen your terminal.")
    return found


def node_command() -> list[str]:
    node = executable("node")
    version = subprocess.check_output([node, "-p", "process.versions.node"], text=True)
    major, minor, *_ = map(int, version.strip().split("."))
    if not (major > 22 or major == 22 and minor >= 12 or major == 20 and minor >= 19):
        raise RuntimeError("Install Node.js 22.12+ (or Node 20.19+ in major 20), with npm.")
    return [node]


def npm_command(node: list[str]) -> list[str]:
    npm = Path(executable("npm"))
    # npm.cmd cannot be launched like a native executable on Windows. Run its
    # JavaScript entry point with Node instead; this also handles spaces in paths.
    candidates = (
        npm.resolve(),
        npm.parent / "node_modules" / "npm" / "bin" / "npm-cli.js",
        Path(node[0]).parent / "node_modules" / "npm" / "bin" / "npm-cli.js",
    )
    for candidate in candidates:
        if candidate.name == "npm-cli.js" and candidate.is_file():
            return [*node, str(candidate)]
    if not WINDOWS:
        return [str(npm)]
    raise RuntimeError("Cannot locate npm-cli.js. Install the standard Node.js distribution with npm.")


def environment(api_port: int, frontend_port: int) -> dict[str, str]:
    values = os.environ.copy()
    # These are public development addresses, not JWT signing keys.
    values["API_PROXY_TARGET"] = f"http://127.0.0.1:{api_port}"
    values["Frontend__Origin"] = f"http://localhost:{frontend_port}"
    # Avoid exhausting file watchers on Linux; the same settings work elsewhere.
    values["DOTNET_USE_POLLING_FILE_WATCHER"] = "1"
    values["DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE"] = "false"
    return values


def backend_command(api_port: int, setup: bool = False) -> list[str]:
    command = [sys.executable, str(BACKEND_HELPER), "--port", str(api_port)]
    if setup:
        command.append("--setup")
    return command


def vite_command(node: list[str], *arguments: str) -> list[str]:
    vite = FRONTEND / "node_modules" / "vite" / "bin" / "vite.js"
    if not vite.is_file():
        raise RuntimeError("Frontend dependencies are missing. Run make setup-frontend first.")
    # Run Vite directly to avoid an extra npm shell/process between us and Node.
    return [*node, str(vite), *arguments]


def check_port(port: int) -> None:
    # Try both loopback families because localhost can resolve to either one.
    for address in ("127.0.0.1", "::1"):
        family = socket.AF_INET6 if ":" in address else socket.AF_INET
        try:
            with socket.socket(family) as connection:
                connection.settimeout(0.2)
                occupied = connection.connect_ex((address, port)) == 0
        except OSError:
            continue  # A machine without IPv6 can still use IPv4.
        if occupied:
            raise RuntimeError(f"Port {port} is already in use. Stop that server or choose another port.")


def stop_process(process: subprocess.Popen) -> None:
    if WINDOWS:
        if process.poll() is not None:
            return
        try:
            process.send_signal(signal.CTRL_BREAK_EVENT)
            process.wait(timeout=5)
        except (OSError, subprocess.TimeoutExpired):
            subprocess.run(
                ["taskkill", "/PID", str(process.pid), "/T", "/F"],
                stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False,
            )
            try:
                process.wait(timeout=5)
            except subprocess.TimeoutExpired as error:
                raise RuntimeError(f"Could not stop server process {process.pid}.") from error
    else:
        try:
            # Each server has its own group, including the Python/.NET children.
            os.killpg(process.pid, signal.SIGTERM)
        except ProcessLookupError:
            return
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()


def run_servers(commands: list[list[str]], values: dict[str, str]) -> None:
    processes = []
    try:
        for command in commands:
            options = {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP} if WINDOWS else {"start_new_session": True}
            processes.append(subprocess.Popen(command, cwd=FRONTEND, env=values, **options))
        print("Press Ctrl+C to stop the started server(s).", flush=True)
        while True:
            for process in processes:
                code = process.poll()
                if code is not None:
                    raise RuntimeError(f"A server stopped (exit code {code}); stopping the other server too.")
            time.sleep(0.2)
    finally:
        # This also runs if the second process fails to start or the user interrupts.
        errors = []
        for process in reversed(processes):
            try:
                stop_process(process)
            except (OSError, RuntimeError) as error:
                errors.append(str(error))
        if errors:
            raise RuntimeError("Server cleanup failed: " + "; ".join(errors))


def remove_readonly(function, path, error) -> None:
    # npm packages can contain read-only files on Windows. Permit their removal.
    if not isinstance(error[1], PermissionError):
        raise error[1]
    os.chmod(path, stat.S_IWRITE | stat.S_IREAD)
    function(path)


def clean() -> None:
    for name in GENERATED:
        path = FRONTEND / name
        if path.is_symlink():
            path.unlink()  # Remove the link, never follow it into another folder.
        elif path.is_dir():
            shutil.rmtree(path, onerror=remove_readonly)
        elif path.exists():
            path.unlink()
        else:
            continue
        print(f"Removed {path}")
    print("Frontend dependencies, build output, and caches removed. Source, lockfile, settings, and databases kept.")


def main() -> None:
    actions = ("help", "setup", "setup-backend", "setup-frontend", "run", "run-backend", "run-frontend", "test", "test-frontend", "test-tools", "build", "clean")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=actions, nargs="?", default="help")
    parser.add_argument("--api-port", type=int, default=5080)
    parser.add_argument("--frontend-port", type=int, default=5173)
    args = parser.parse_args()
    if not all(1024 <= port <= 65535 for port in (args.api_port, args.frontend_port)):
        parser.error("Ports must be between 1024 and 65535.")
    if args.api_port == args.frontend_port:
        parser.error("Backend and frontend must use different ports.")
    action = args.action
    if action == "help":
        print("From the repository root: make <command>. From spa/: make -C .. <command>.")
        print("setup: install frontend and set up backend; run: start both; clean: remove generated frontend files.")
        print("test: frontend tests + build + tooling tests; test-frontend: frontend tests; test-tools: Python tooling tests.")
        print("Also: setup-backend, setup-frontend, run-backend, run-frontend, build.")
        print("Optional: API_PORT=5081 FRONTEND_PORT=5174. Prerequisites: GNU Make, Python 3.10+, .NET 10 SDK, Node.js + npm.")
        return
    if action == "clean":
        clean()
        return
    if action == "test-tools":
        subprocess.run([sys.executable, "-B", "-m", "unittest", "discover", "-s", str(ROOT / "spa" / "tooling_tests"), "-v"], check=True)
        return

    values = environment(args.api_port, args.frontend_port)
    node = node_command() if action not in ("setup-backend", "run-backend") else []
    if action in ("setup", "setup-frontend"):
        subprocess.run([*npm_command(node), "ci"], cwd=FRONTEND, check=True)
    if action in ("setup", "setup-backend"):
        subprocess.run(backend_command(args.api_port, setup=True), cwd=ROOT, env=values, check=True)
    if action in ("run", "run-backend", "run-frontend"):
        commands = []
        if action != "run-frontend":
            check_port(args.api_port)
            commands.append(backend_command(args.api_port))
        if action != "run-backend":
            check_port(args.frontend_port)
            commands.append(vite_command(node, "--port", str(args.frontend_port), "--strictPort"))
        print(f"Backend: http://localhost:{args.api_port} | Frontend: http://localhost:{args.frontend_port}", flush=True)
        run_servers(commands, values)
    if action in ("test", "test-frontend"):
        subprocess.run([*node, "--test", "tests/api.test.js", "tests/session.test.js"], cwd=FRONTEND, check=True)
    if action in ("test", "build"):
        subprocess.run(vite_command(node, "build"), cwd=FRONTEND, check=True)
    if action == "test":
        subprocess.run([sys.executable, "-B", str(Path(__file__).resolve()), "test-tools"], check=True)


def interrupt(signum, frame) -> None:
    # Give finally blocks a chance to stop the child process groups on SIGTERM too.
    raise KeyboardInterrupt


if __name__ == "__main__":
    signal.signal(signal.SIGTERM, interrupt)
    try:
        main()
    except KeyboardInterrupt:
        print("\nServers stopped.")
        sys.exit(130)
    except (OSError, RuntimeError, ValueError, subprocess.CalledProcessError) as error:
        print(f"Error: {error}", file=sys.stderr)
        sys.exit(1)
