# Develop MVC and SPA with Make

The root Makefile has separate development commands for MVC and SPA.
Run these commands from the repository root. Use `make -C ..` from `mvc/` or `spa/`.

| Operation | MVC | SPA |
| --- | --- | --- |
| Set up | `make setup-mvc` | `make setup-spa` |
| Start | `make run-mvc` | `make run-spa` |
| Build | `make build-mvc` | `make build-spa` |
| Clean generated output | `make clean-mvc` | `make clean-spa` |
| Delete the default local database | `make reset-mvc` | `make reset-spa` |
| Delete local data, rebuild, and start | `make clean-run-mvc` | `make clean-run-spa` |

Unqualified targets such as `make run` are aliases for SPA. The original
`setup-backend`, `setup-frontend`, `run-backend`, and `run-frontend` names
are aliases for the corresponding scoped SPA targets.

## MVC

`make setup-mvc` restores and builds the MVC project. Run
`dotnet dev-certs https --trust` separately if your local HTTPS certificate
needs to be trusted. `make run-mvc` uses the MVC HTTPS launch profile. Open
<https://localhost:7207>. Normal Development startup migrates the chosen
database and seeds the rooms. `make clean-mvc` cleans .NET build output and
preserves your local data.

Stop the server before using `make reset-mvc` or `make clean-run-mvc`. They
delete `mvc/ITPE3200.Web/itpe3200-development.db` and its SQLite sidecars.
`clean-run-mvc` checks the launch ports and builds before resetting, then
starts MVC so you can create the first administrator in the browser. These
targets use the default Development connection. To run with an alternate
database, use `make run-mvc` with your connection override.

## Prerequisites

- **GNU Make** (`make`, not Microsoft's `nmake`). Windows does not include it by
  default; some macOS installations also need developer tools or Make installed.
- **Python 3.10+**. The Makefile selects `python` on Windows and `python3` on
  macOS/Linux. If your executable has another name, set `PYTHON`, for example
  `make PYTHON=py setup` on Windows. `PYTHON` accepts one executable name/path,
  not a string of shell arguments.
- **.NET 10 SDK**, as already required by `spa/backend/local.py`.
- **Node.js 22.12+ with npm**, or Node 20.19+ within major version 20, matching
  the frontend's existing engine requirement. On Windows use a standard Node/npm
  installation with `npm-cli.js` alongside Node/npm; opaque custom npm shims may
  require making the underlying Node/npm installation available on PATH.

Make does not install operating-system prerequisites. Reopen your terminal after
installing them so the commands can be found on PATH.

## Start SPA

From the **repository root**:

```text
make setup-spa
make run-spa
```

From **spa/**, the same operations are:

```text
make -C .. setup-spa
make -C .. run-spa
```

`-C ..` tells Make to use the repository root, where the Makefile lives. It works
the same in Windows terminals, macOS, Linux, and Git Bash; it does not depend on
`cd ... && ...`, a particular shell, or backslash paths. Use these commands rather
than `make -f ../Makefile`, which would keep the wrong working directory.

Setup installs the frontend's locked dependencies with `npm ci`, prepares missing
JWT configuration using the existing backend helper, prepares a private
`InitialSetup:Key` in User Secrets, and builds the API. **It creates no user.**
The private setup key is printed in your terminal; keep it for the first-admin
form. A valid existing key is preserved, and the JWT signing key is never printed.
An existing `InitialSetup__Key` environment override takes precedence; setup
prints that effective key so the form receives the value the API expects.
Repeating setup keeps existing accounts/passwords. npm ci replaces generated
`node_modules`, so stop development servers before running setup again.

Run starts both servers in the same terminal:

- React: <http://localhost:5173>
- API: <http://localhost:5080>

On a fresh database, API startup applies migrations and seeds rooms, leaving the
user list empty. Open React, select **Set up the first administrator**, and enter
your chosen email/password/confirmation and the printed private setup key. Submit
that form, then sign in. Setup closes after the first administrator is created.
For an existing database, simply sign in with your existing account.

The helper keeps the Vite
proxy target and the backend's student-activation-link origin in sync using
child-process environment variables; it does not edit backend files or persist
new secrets for those public addresses. Always use the printed `localhost` URL
when opening activation links. Ctrl+C stops the server processes it started. If
one server exits or cannot start, the helper also stops the other.

## Targets

Add `-C ..` after `make` for each command below when working from `spa/`.

| Command | What it does |
| --- | --- |
| `make` / `make help` | Print the available commands without starting anything. |
| `make setup-spa` | Install frontend dependencies and prepare the API for manual first-admin creation. |
| `make setup-spa-frontend` | Run frontend `npm ci` only. |
| `make setup-spa-backend` | Prepare JWT/setup-key configuration and build the API; create no user. |
| `make run-spa` | Run backend and frontend together; Ctrl+C stops both. |
| `make run-spa-backend` | Run only the backend, using the existing helper/database. |
| `make run-spa-frontend` | Run only Vite; start your backend separately. |
| `make test` | Run the SPA checks, then all MVC unit, integration, and Playwright browser tests. |
| `make test-spa` | Run frontend tests/build, Python tooling, and Subapp 2 unit, integration, and browser tests. |
| `make test-spa-unit` | Run only `tests/subapp2testing/ITPE3200.UnitTests/Subapp2.UnitTests.csproj`. |
| `make setup-mvc-browser` | Build the MVC browser-test project and install its matching Chromium browser using Node.js. |
| `make test-mvc` | Run MVC unit, integration, and browser tests sequentially. |
| `make test-mvc-browser` | Run only the five MVC Playwright browser tests. |
| `make test-frontend` | Run frontend unit tests only; no live API/database required. |
| `make test-tools` | Test command construction, cleanup, and process supervision. |
| `make build-spa` | Produce `spa/frontend/dist` with Vite. |
| `make clean-spa` | Remove generated frontend directories, including all installed packages. |
| `make reset-spa` | Delete only the separate local test database and its SQLite sidecar files. |
| `make clean-run-spa` | Reset local data, clean generated React and API output, install/build/configure, and start both for manual admin creation. |

The frontend's `npm test` command is also available. It uses Node's built-in
`node:test` runner, so there are no new testing packages or dependency changes.
The frontend tests cover request/JSON/JWT handling, 204 responses, validation and
conflict errors, network failures, cancellation, filters, and saved-session behavior.
The Python tests cover Windows npm command resolution, paths containing spaces,
port/address configuration, cleanup scope, and both shutdown strategies.

The direct `python spa/local.py test` command runs the frontend tests, build,
and tooling tests. `make test-spa` adds the backend unit and integration suites
and the Playwright suite. Use `make test-spa-integration` or
`make test-spa-browser` to run one of the new suites directly.

Run `make setup-spa-frontend` to install frontend dependencies and
`make setup-spa-browser` to build the SPA acceptance project and install Chromium.
`make setup-mvc-browser` installs the matching Chromium for MVC. The two
Playwright projects currently use the same browser version.

`make test` reports nine groups with elapsed time and results such as `44/44 PASS`
or `43/44 FAIL`. Skipped cases are counted in the total and shown separately.
The frontend build has a status and elapsed time. The summary is followed by
failure details grouped by suite, including paths to any Playwright artifacts
reported by failed tests. Build and startup failures show their diagnostics.
Checks run sequentially, even with `make -j`. The runner continues after a failed
group and returns a nonzero exit code after printing the summary.

See [`../tests/subapp1testing/ITPE3200.AcceptanceTests/README.md`](../tests/subapp1testing/ITPE3200.AcceptanceTests/README.md)
for the browser-test scope and failure artifacts.

## Clean means all generated frontend files

Stop your dev servers with Ctrl+C, then run:

```text
make clean-spa
```

This removes `spa/frontend/node_modules`, `dist`, `coverage`, `.vite`, `.cache`,
and `test-results`, if present. A repeated clean is a no-op. Symlinks are removed
without following them into other directories. Read-only npm files can be retried
on Windows; files still held open by another process can require stopping it first.

Source, tests, package.json, package-lock.json, `.env.local`, backend build output,
databases/accounts, User Secrets, and global npm caches are retained. In this
workflow, “everything” means everything generated for the frontend, not deleting
the frontend implementation or your application data. Browser sessionStorage is
browser-owned and is not affected by filesystem cleanup.

To reinstall everything needed by the frontend after clean:

```text
make setup-spa-frontend
make test-spa
make run-spa
```

Backend setup does not need to be repeated just because frontend packages were
removed.

## Start completely fresh in one command

Stop your current run with Ctrl+C. From **spa/**:

```text
make -C .. clean-run-spa
```

From the root, use `make clean-run-spa`. This command performs the following operations
sequentially, including when Make was invoked with `-j`:

1. Check that the configured API/frontend ports are free and that Node/npm/.NET
   are available. An active server or missing prerequisite prevents deletion.
2. Delete `spa/backend/ITPE3200.Api/subapp2-automated.db` and exactly its `-wal`,
   `-shm`, and `-journal` sidecars. **All accounts, bookings, sessions, and messages
   in that database are removed.** Other databases and backups are preserved.
3. Remove generated frontend dependencies/output/caches, and `bin`/`obj` under
   the three known SPA backend projects. Source, MVC, and User Secrets are kept.
4. Install the locked frontend dependencies, prepare the backend configuration
   and private setup key, and build the API. No account is created automatically.
5. Start the API and Vite. Create the first admin manually through the React form using
   the key printed by setup and your own chosen email and password.

To remove only the local database without reinstalling or starting anything:

```text
make -C .. reset-spa
```

`reset` is repeatable when the files are already absent. It requires the servers
to be stopped, but does not require Node/npm to be installed. Then use
`make -C .. setup-spa-backend` to prepare/redisplay the private setup key and
`make -C .. run-spa` to start both apps. Filesystem reset does not clear browser
sessionStorage; a saved JWT for a deleted account is rejected by the backend and
the React app returns to sign-in.

These targets deliberately preserve User Secrets, including valid JWT settings
and the private setup key. Only `reset` and `clean-run` delete local database data;
ordinary `clean`, `setup`, and `run` preserve it. Stopping an older run is done
with Ctrl+C; these targets check the selected ports and do not kill a process
merely because it happens to occupy one. Use the same port overrides as the run
you are resetting.

The original direct `python spa/backend/local.py --setup` command retains its
older behavior of creating an admin automatically. The Make targets use only its
JWT-configuration routine and normal run command, so **use the Make targets for
manual admin creation**.

## Different ports

Pass Make variables without shell-specific environment syntax:

```text
make run-spa API_PORT=5081 FRONTEND_PORT=5174
```

Both the proxy target and activation-link origin follow those ports. For separate
`run-spa-backend`/`run-spa-frontend` terminals use the same variable values in each. The
helper checks both IPv4 and IPv6 loopback for an occupied port, and reports an
error instead of stopping an unrelated process or silently choosing another port.

## Without Make

Run the Python helper directly. From the repository root:

```text
python spa/local.py setup
python spa/local.py run
python spa/local.py test
python spa/local.py clean
```

Use `python3` instead of `python` on systems that name it that way. From `spa/`,
the helper path is just `local.py`. These direct commands use the same code as Make.

## What the code means

The Makefile intentionally contains no shell loops, background operators, `rm`,
`rmdir`, `export`, or Windows `set` commands.

| Makefile construct | Why it exists |
| --- | --- |
| `ifeq ($(OS),Windows_NT)` | Select the normal Python command name for Windows. |
| `PYTHON ?= ...` | Set a default while allowing `make PYTHON=...`. |
| `API_PORT ?= ...`, `FRONTEND_PORT ?= ...` | Give both servers explicit overridable addresses. |
| `RUNNER = ...` | Quote the Python executable and invoke the same helper for every recipe. |
| `PORTS = ...` | Pass server ports as arguments, without OS-specific environment syntax. |
| `.DEFAULT_GOAL := help` | Make an argument-free `make` informative rather than starting setup. |
| `.PHONY: ...` | Run a target even if a file happens to have the same name. |
| A tab before a recipe | Required Make syntax: the line is a command, not another target definition. |

`spa/local.py` performs the actual operations:

| Function | What it does and why |
| --- | --- |
| `executable` | Find an installed tool on PATH; fail with a readable prerequisite error. |
| `node_command` | Check the Node version against Vite's supported engine range. |
| `npm_command` | Locate npm's JS entry point and run it with Node. This avoids `.cmd`/shell invocation differences on Windows. Standard POSIX npm launchers also work. |
| `environment` | Copy the current environment, add public development addresses, and set the existing file-watcher workarounds for the child API process. |
| `backend_command` | Use this Python interpreter to run the existing backend helper with the selected port, without its automatic-admin flag. |
| `load_backend_helper` | Import the existing helper without running its main/automatic-admin setup routine. |
| `setup_backend` | Prepare JWT settings and a private first-admin setup key, then build. Secret-list JSON markers are stripped before parsing; the signing key is never printed. |
| `vite_command` | Check dependencies exist and launch Vite directly; fewer wrapper processes simplify shutdown. |
| `check_port` | Check for an existing server before launching; no existing server is killed. |
| `run_servers` | Start each server in its own process group and watch for exits. Its `finally` block runs on interruption or startup failure. |
| `stop_process` | Send a group signal on macOS/Linux; use a Windows console-break event and, if necessary, taskkill for the started process tree. |
| `remove_readonly` | Retry removal of read-only generated files rather than relying on shell deletion commands. |
| `clean` | Delete a small explicit list under the frontend path; it has no recursive search over your whole repository. |
| `reset_database` | Remove only the named local SQLite database and its three explicit sidecars; refuse unexpected directories before deleting anything. |
| `clean_backend_build` | Remove bin/obj only from the three known SPA backend projects. |
| `main` | Parse the requested action and ports, then run only that action's prerequisites and commands. |
| `interrupt` | Turn SIGTERM into normal Python interruption so the process cleanup still runs. |

`Path(__file__).resolve()` anchors the Python helper to its own location; `/`
joins Path objects using the current OS's rules. Subprocess commands are argument
lists, not shell command strings, so quoted shell paths and slash replacement are
not needed. Setup, build, and test commands fail if their subprocess fails. No new pip packages
are required.

## Verification and limits

Linux checks cover the real frontend installation/build/tests, clean/reinstall,
Make invocations from the root and `spa/`, and portable-helper unit tests.
An actual Vite server and disposable HTTP backend fixture were also started
together: the configured proxy worked, and Ctrl+C stopped both child processes
and released their ports. This process test did not create real application users
or modify the API database.
Windows-specific npm/shutdown logic is exercised with mocks; native Windows and
macOS execution are not claimed. Their command paths still need a native smoke
run on those machines before claiming full platform verification.

Reset tests use temporary fixture files, never your application database. They
check exact deletion scope, repeated reset, occupied-port refusal, clean-run
ordering/failure handling, and configuration preparation without creating an admin.

Implementation references: Python's official [subprocess documentation](https://docs.python.org/3/library/subprocess.html)
and Node's [test runner documentation](https://nodejs.org/api/test.html).
