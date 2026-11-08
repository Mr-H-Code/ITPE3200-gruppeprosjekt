import argparse
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen
import xml.etree.ElementTree as ET


API_DIRECTORY = Path(__file__).resolve().parent / "ITPE3200.Api"
PROJECT = API_DIRECTORY / "ITPE3200.Api.csproj"
DATABASE = API_DIRECTORY / "subapp2-automated.db"
DLL = API_DIRECTORY / "bin" / "Debug" / "net10.0" / "ITPE3200.Api.dll"


def configure_secrets() -> None:
    secret_id = ET.parse(PROJECT).findtext(".//UserSecretsId")
    if not secret_id:
        raise RuntimeError("The API project has no UserSecretsId.")
    if os.name == "nt":
        secret_directory = Path(os.environ["APPDATA"]) / "Microsoft" / "UserSecrets"
    else:
        secret_directory = Path.home() / ".microsoft" / "usersecrets"
    secret_file = secret_directory / secret_id / "secrets.json"
    configuration = {}
    if secret_file.exists():
        configuration = json.loads(secret_file.read_text(encoding="utf-8-sig"))
    if not isinstance(configuration, dict):
        raise ValueError("Local User Secrets must be a JSON object.")

    missing = {}
    for name, default in {
        "Jwt:Issuer": "ITPE3200.Subapp2",
        "Jwt:Audience": "ITPE3200.Subapp2.Frontend",
        "Jwt:Key": secrets.token_urlsafe(48),
    }.items():
        value = configuration.get(name)
        if value is None or (isinstance(value, str) and not value.strip()):
            missing[name] = default
        elif not isinstance(value, str):
            raise ValueError(f"Local {name} must be a string.")
        elif name == "Jwt:Key" and len(value.encode("utf-8")) < 32:
            raise ValueError("Existing Jwt:Key must contain at least 32 UTF-8 bytes.")
    if missing:
        subprocess.run(
            ["dotnet", "user-secrets", "set", "--project", str(PROJECT)],
            input=json.dumps(missing),
            text=True,
            stdout=subprocess.DEVNULL,
            check=True,
        )


def request_json(
    url: str, body: dict[str, str] | None = None, token: str | None = None
) -> tuple[int, object]:
    headers = {"Accept": "application/json"}
    data = None
    if body is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(body).encode("utf-8")
    if token:
        headers["Authorization"] = f"Bearer {token}"
    request = Request(url, data=data, headers=headers)
    with urlopen(request, timeout=2 if url.endswith("/api/setup") else 10) as response:
        content = response.read()
        return response.status, json.loads(content) if content else None


def setup(command: list[str], base_url: str) -> None:
    environment = os.environ.copy()
    environment["InitialSetup__Key"] = secrets.token_urlsafe(48)
    with tempfile.TemporaryFile(mode="w+b") as log:
        process = subprocess.Popen(
            command, cwd=API_DIRECTORY, env=environment, stdout=log, stderr=log
        )
        try:
            status = None
            deadline = time.monotonic() + 60
            while time.monotonic() < deadline:
                if process.poll() is not None:
                    log.seek(0)
                    raise RuntimeError(
                        "API exited during startup:\n"
                        + log.read().decode("utf-8", errors="replace")
                    )
                try:
                    _, status = request_json(f"{base_url}/api/setup")
                    break
                except HTTPError:
                    raise
                except (URLError, TimeoutError):
                    time.sleep(0.5)
            if not isinstance(status, dict) or not isinstance(status.get("available"), bool):
                raise RuntimeError("API did not return valid setup status within 60 seconds.")
            request_json(f"{base_url}/openapi/v1.json")
            if status["available"]:
                email = "admin@example.test"
                password = secrets.token_urlsafe(48)
                code, _ = request_json(
                    f"{base_url}/api/setup",
                    {
                        "email": email,
                        "password": password,
                        "confirmPassword": password,
                        "setupKey": environment["InitialSetup__Key"],
                    },
                )
                if code != 204:
                    raise RuntimeError(f"Unexpected administrator setup status: {code}.")
                print(f"New local administrator: {email}")
                print(f"Password (save privately; do not commit): {password}", flush=True)
                _, login = request_json(
                    f"{base_url}/api/auth/login", {"email": email, "password": password}
                )
                if not isinstance(login, dict):
                    raise RuntimeError("Administrator login returned an invalid response.")
                token = login.get("token")
                user = login.get("user")
                if (
                    not isinstance(token, str)
                    or not token
                    or not isinstance(user, dict)
                    or not isinstance(user.get("roles"), list)
                    or "Admin" not in user["roles"]
                ):
                    raise RuntimeError("Administrator login verification failed.")
                request_json(f"{base_url}/api/rooms", token=token)
                _, completed = request_json(f"{base_url}/api/setup")
                if not isinstance(completed, dict) or completed.get("available") is not False:
                    raise RuntimeError("Initial administrator setup did not close.")
                print("Verified: admin login, protected room list, and closed initial setup.")
            else:
                print("Existing accounts and passwords were not changed.")
                print("Verified: API startup and OpenAPI. Existing account login was not tested.")
            print(f"Database: {DATABASE}")
            print("Setup server will now stop. Start with make run or python spa\\backend\\local.py.")
        finally:
            if process.poll() is None:
                process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()


def main() -> None:
    parser = argparse.ArgumentParser(description="Set up or run the local Subapp 2 API.")
    parser.add_argument("--setup", action="store_true", help="Create local secrets and first admin.")
    parser.add_argument("--port", type=int, default=5080)
    args = parser.parse_args()
    if not 1024 <= args.port <= 65535:
        parser.error("--port must be between 1024 and 65535.")
    if not shutil.which("dotnet"):
        raise RuntimeError("Install the .NET 10 SDK before running this script.")
    with socket.socket() as connection:
        connection.settimeout(1)
        if connection.connect_ex(("localhost", args.port)) == 0:
            raise RuntimeError(
                f"Port {args.port} is already in use. Stop your API with Ctrl+C "
                "or use --port with another port."
            )
    if args.setup:
        configure_secrets()
    subprocess.run(["dotnet", "build", str(PROJECT)], check=True)
    base_url = f"http://localhost:{args.port}"
    command = [
        "dotnet", str(DLL),
        "--environment", "Development",
        "--urls", base_url,
        "--ConnectionStrings:DefaultConnection", f"Data Source={DATABASE}",
    ]
    if args.setup:
        setup(command, base_url)
    else:
        print(f"Using local database: {DATABASE}", flush=True)
        subprocess.run(command, cwd=API_DIRECTORY, check=True)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        print("\nAPI stopped.")
    except (OSError, ValueError, RuntimeError, subprocess.CalledProcessError, ET.ParseError) as error:
        print(f"Error: {error}", file=sys.stderr)
        sys.exit(1)
