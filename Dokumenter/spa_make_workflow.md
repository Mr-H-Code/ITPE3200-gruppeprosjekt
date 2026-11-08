# Run Subapp 2 with Make on Windows, macOS, and Linux

The root Makefile now handles the React frontend as well as the existing backend
helper. The same targets work on all three operating systems. It delegates paths,
environment variables, deletion, and process management to `spa/local.py`, using
only Python's standard library. Application/backend source is unchanged.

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

## Exact commands

From the **repository root**:

```text
make setup
make run
```

From **spa/**, the same operations are:

```text
make -C .. setup
make -C .. run
```

`-C ..` tells Make to use the repository root, where the Makefile lives. It works
the same in Windows terminals, macOS, Linux, and Git Bash; it does not depend on
`cd ... && ...`, a particular shell, or backslash paths. Use these commands rather
than `make -f ../Makefile`, which would keep the wrong working directory.

Setup installs the frontend's locked dependencies with `npm ci`, then calls the
existing backend setup helper. That helper creates missing JWT configuration,
migrates its separate `subapp2-automated.db`, and on first setup creates
`admin@example.test` with a random password printed once. **Save that password.**
Repeating setup keeps existing accounts/passwords. npm ci replaces generated
`node_modules`, so stop development servers before running setup again.

Run starts both servers in the same terminal:

- React: <http://localhost:5173>
- API: <http://localhost:5080>

Open the React address and sign in with your account. The helper keeps the Vite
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
| `make setup` | Install frontend dependencies and run the existing backend setup. |
| `make setup-frontend` | Run frontend `npm ci` only. |
| `make setup-backend` | Run the existing backend setup only. |
| `make run` | Run backend and frontend together; Ctrl+C stops both. |
| `make run-backend` | Run only the backend, using the existing helper/database. |
| `make run-frontend` | Run only Vite; start your backend separately. |
| `make test` | Run frontend unit tests, build the React app, and run Python tooling tests. |
| `make test-frontend` | Run frontend unit tests only; no live API/database required. |
| `make test-tools` | Test command construction, cleanup, and process supervision. |
| `make build` | Produce `spa/frontend/dist` with Vite. |
| `make clean` | Remove generated frontend directories, including all installed packages. |

The frontend's `npm test` command is also available. It uses Node's built-in
`node:test` runner, so there are no new testing packages or dependency changes.
The frontend tests cover request/JSON/JWT handling, 204 responses, validation and
conflict errors, network failures, cancellation, filters, and saved-session behavior.
The Python tests cover Windows npm command resolution, paths containing spaces,
port/address configuration, cleanup scope, and both shutdown strategies.

`make test` does **not** run the existing MVC tests under `tests/`, and these are
not browser/component or live API tests. Building the app verifies JSX/CSS/module
compilation in addition to the unit tests. It does not prove the UI visually.

## Clean means all generated frontend files

Stop your dev servers with Ctrl+C, then run:

```text
make clean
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
make setup-frontend
make test
make run
```

Backend setup does not need to be repeated just because frontend packages were
removed.

## Different ports

Pass Make variables without shell-specific environment syntax:

```text
make run API_PORT=5081 FRONTEND_PORT=5174
```

Both the proxy target and activation-link origin follow those ports. For separate
run-backend/run-frontend terminals use the same variable values in each. The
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
| `backend_command` | Use this Python interpreter to call the existing backend helper with the selected port and optional setup flag. |
| `vite_command` | Check dependencies exist and launch Vite directly; fewer wrapper processes simplify shutdown. |
| `check_port` | Check for an existing server before launching; no existing server is killed. |
| `run_servers` | Start each server in its own process group and watch for exits. Its `finally` block runs on interruption or startup failure. |
| `stop_process` | Send a group signal on macOS/Linux; use a Windows console-break event and, if necessary, taskkill for the started process tree. |
| `remove_readonly` | Retry removal of read-only generated files rather than relying on shell deletion commands. |
| `clean` | Delete a small explicit list under the frontend path; it has no recursive search over your whole repository. |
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

Implementation references: Python's official [subprocess documentation](https://docs.python.org/3/library/subprocess.html)
and Node's [test runner documentation](https://nodejs.org/api/test.html).
