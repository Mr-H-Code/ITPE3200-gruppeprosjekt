"""Portable development commands; the Makefile is only a convenient entry point."""

import argparse
import importlib.util
import json
import os
from pathlib import Path
import secrets
import shutil
import signal
import socket
import stat
import subprocess
import sys
import time
from urllib.parse import urlsplit


ROOT = Path(__file__).resolve().parent.parent
MVC_WEB = ROOT / "mvc" / "ITPE3200.Web"
MVC_DATABASE_NAME = "itpe3200-development.db"
FRONTEND = ROOT / "spa" / "frontend"
BACKEND_HELPER = ROOT / "spa" / "backend" / "local.py"
# Match the separate database selected by backend/local.py, not an appsettings DB.
LOCAL_DATABASE = BACKEND_HELPER.parent / "ITPE3200.Api" / "subapp2-automated.db"
BACKEND_PROJECTS = ("ITPE3200.Api", "ITPE3200.Core", "ITPE3200.Infrastructure")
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


def backend_command(api_port: int) -> list[str]:
    return [sys.executable, str(BACKEND_HELPER), "--port", str(api_port)]


def load_backend_helper():
    # Importing does not execute its main() or its automatic-admin setup routine.
    spec = importlib.util.spec_from_file_location("backend_local", BACKEND_HELPER)
    helper = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(helper)
    return helper


def setup_backend() -> None:
    dotnet = executable("dotnet")
    backend = load_backend_helper()
    # Reuse JWT configuration only. backend.setup() would create an admin for us.
    backend.configure_secrets()
    project = str(backend.PROJECT)
    result = subprocess.run(
        [dotnet, "user-secrets", "list", "--project", project, "--json"],
        capture_output=True, text=True, check=True,
    )
    # Capture secret values privately; never print the JWT signing key.
    payload = result.stdout
    # dotnet wraps --json output in //BEGIN and //END marker lines.
    if "//BEGIN" in payload:
        payload = payload.split("//BEGIN", 1)[1].rsplit("//END", 1)[0]
    configuration = json.loads(payload)
    if not isinstance(configuration, dict):
        raise RuntimeError("Expected a JSON object from dotnet user-secrets list.")
    # The API gives environment variables precedence over User Secrets.
    environment_key = next((value for name, value in os.environ.items() if name.lower() == "initialsetup__key"), None)
    setup_key = environment_key if environment_key is not None else configuration.get("InitialSetup:Key", "")
    if not setup_key and environment_key is None:
        setup_key = secrets.token_urlsafe(32)
        subprocess.run(
            [dotnet, "user-secrets", "set", "--project", project],
            input=json.dumps({"InitialSetup:Key": setup_key}), text=True,
            stdout=subprocess.DEVNULL, check=True,
        )
    if not isinstance(setup_key, str) or not setup_key.strip() or len(setup_key) > 256:
        raise RuntimeError("InitialSetup:Key must be a nonempty string of at most 256 characters.")
    subprocess.run([dotnet, "build", project], check=True)
    print("No administrator was created. On a fresh database, open React's first-administrator setup screen.")
    print(f"Private setup key (paste into that form; do not commit): {setup_key}", flush=True)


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


def reset_database(database: Path | None = None) -> None:
    if database is None:
        database = LOCAL_DATABASE
    # SQLite can leave write-ahead-log, shared-memory, or rollback-journal files.
    # Name each file explicitly so other databases and backups are never matched.
    paths = [Path(str(database) + suffix) for suffix in ("", "-wal", "-shm", "-journal")]
    for path in paths:
        if path.is_dir() and not path.is_symlink():
            raise RuntimeError(f"Expected a SQLite file, but found a directory: {path}")
    for path in paths:
        if path.exists() or path.is_symlink():
            path.unlink()
            print(f"Removed {path}")
    print(f"Local database reset: {database}")


def mvc_action(action: str, dotnet: str) -> None:
    project = str(MVC_WEB / "ITPE3200.Web.csproj")
    run = [dotnet, "run", "--project", project, "--launch-profile", "https"]
    if action == "run-mvc":
        subprocess.run(run, check=True)
        return

    # The reset is specifically for the checked-in Development database.
    settings = json.loads((MVC_WEB / "appsettings.Development.json").read_text(encoding="utf-8-sig"))
    default = f"Data Source={MVC_DATABASE_NAME}"
    if settings.get("ConnectionStrings", {}).get("DefaultConnection") != default:
        raise RuntimeError(f"MVC reset expects the default Development connection {default}.")
    settings = json.loads((MVC_WEB / "Properties" / "launchSettings.json").read_text(encoding="utf-8-sig"))
    profile = settings["profiles"]["https"]
    environment = {**os.environ, **profile.get("environmentVariables", {})}
    for key, value in environment.items():
        key = key.lower()
        name = key.removeprefix("aspnetcore_").removeprefix("dotnet_").replace("__", ":")
        is_connection = name == "connectionstrings:defaultconnection" or name.endswith("connstr_defaultconnection")
        if is_connection and value != default:
            raise RuntimeError("Clear the MVC database override before resetting the default development database.")
        if key in ("dotnet_environment", "aspnetcore_environment") and value.lower() != "development":
            raise RuntimeError("MVC reset expects the Development environment.")

    ports = [urlsplit(url).port for url in profile["applicationUrl"].split(";")]
    for port in ports:
        if port is not None:
            check_port(port)
    if action == "clean-run-mvc":
        # Restore and build first so a build failure leaves the database intact.
        subprocess.run([dotnet, "clean", project], check=True)
        subprocess.run([dotnet, "build", project], check=True)
        for port in ports:
            if port is not None:
                check_port(port)
    reset_database(MVC_WEB / MVC_DATABASE_NAME)
    if action == "clean-run-mvc":
        subprocess.run([*run, "--no-build"], check=True)


def clean_backend_build() -> None:
    # Restrict build cleanup to the three known SPA projects; keep MVC untouched.
    for project in BACKEND_PROJECTS:
        for name in ("bin", "obj"):
            path = BACKEND_HELPER.parent / project / name
            if path.is_symlink():
                path.unlink()
            elif path.is_dir():
                shutil.rmtree(path, onerror=remove_readonly)
            else:
                continue
            print(f"Removed {path}")


def main() -> None:
    mvc_actions = ("run-mvc", "reset-mvc", "clean-run-mvc")
    actions = ("help", "setup", "setup-backend", "setup-frontend", "run", "run-backend", "run-frontend", "test", "test-frontend", "test-tools", "build", "clean", "reset", "clean-run", *mvc_actions)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=actions, nargs="?", default="help")
    parser.add_argument("--api-port", type=int, default=5080)
    parser.add_argument("--frontend-port", type=int, default=5173)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    action = args.action
    if action in mvc_actions:
        mvc_action(action, args.dotnet)
        return
    if not all(1024 <= port <= 65535 for port in (args.api_port, args.frontend_port)):
        parser.error("Ports must be between 1024 and 65535.")
    if args.api_port == args.frontend_port:
        parser.error("Backend and frontend must use different ports.")
    if action == "help":
        print("From the repository root: make <command>. From mvc/ or spa/: make -C .. <command>.")
        print("MVC: setup-mvc, run-mvc (https://localhost:7207), build-mvc, clean-mvc.")
        print("SPA: setup-spa, run-spa (API and Vite), build-spa (Vite), clean-spa (generated frontend files).")
        print("SPA components: setup-spa-backend, setup-spa-frontend, run-spa-backend, run-spa-frontend.")
        print("reset-mvc and reset-spa DELETE the selected app's default local database.")
        print("clean-run-mvc and clean-run-spa rebuild, DELETE the selected app's local data, and start the app.")
        print("Unqualified setup, run, build, clean, reset, and clean-run are SPA aliases.")
        print("make test: SPA checks + all MVC tests; make test-spa: frontend tests + build + tooling + SPA unit/integration/browser tests.")
        print("Aggregate Make targets print a final result table and continue after a failed check.")
        print("make setup-spa-browser: build browser tests and install Chromium. Use make test-spa-integration or make test-spa-browser for one layer.")
        print("make test-spa-unit: only the SPA backend unit tests under tests/subapp2testing.")
        print("make setup-mvc-browser: build browser tests + install Chromium; make test-mvc: all MVC tests; make test-mvc-browser: browser tests only.")
        print("test-frontend: frontend tests; test-tools: Python tooling tests. Direct local.py test runs only the SPA checks.")
        print("SPA port overrides: API_PORT=5081 FRONTEND_PORT=5174. SPA development requires Node.js and npm.")
        return
    if action == "clean":
        clean()
        return
    if action in ("reset", "clean-run"):
        # Stop the current make run with Ctrl+C before deleting SQLite files.
        # Checking first also protects data if a selected port is already occupied.
        check_port(args.api_port)
        check_port(args.frontend_port)
    if action == "reset":
        reset_database()
        return
    if action == "test-tools":
        subprocess.run([sys.executable, "-B", "-m", "unittest", "discover", "-s", str(ROOT / "spa" / "tooling_tests"), "-v"], check=True)
        return

    values = environment(args.api_port, args.frontend_port)
    node = node_command() if action not in ("setup-backend", "run-backend") else []
    if action == "clean-run":
        # Check installed prerequisites before deleting any files or local data.
        executable("dotnet")
        npm_command(node)
        reset_database()
        clean()
        clean_backend_build()
    # Keep cleanup, dependency installation, manual-account setup, and startup
    # sequential in one Python command, including when Make uses parallel jobs.
    if action in ("setup", "setup-frontend", "clean-run"):
        subprocess.run([*npm_command(node), "ci"], cwd=FRONTEND, check=True)
    if action in ("setup", "setup-backend", "clean-run"):
        setup_backend()
    if action in ("run", "run-backend", "run-frontend", "clean-run"):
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
