# MVC browser tests

Five xUnit + Playwright tests exercise the real MVC app in Chromium. The BDD
scenarios remain [documentation](../../../Dokumenter/BDD/security_bdd.md).

| Flow | Browser coverage |
| --- | --- |
| Sign in / sign out | Protected-page redirect, invalid credentials, successful login, refresh, logout, and loss of access |
| Student activation | An admin issues a link through the UI; a separate student browser session sets a password and signs in |
| Create booking | Room-link preselection, representative client validation, details, and My Bookings after reload |
| Edit / cancel | Prefilled values, saved room/date/slot/details/privacy changes, confirmation, Keep booking, and removal after cancellation |
| Conflict | Visible server error, preserved input, and successful resubmission for another slot |

Keep detailed overlap/input permutations, authorization and antiforgery attacks,
token expiry/reuse, session revocation, transaction rollback, migrations, and
concurrency in the unit/integration suites. These browser tests complement
SEC-01, SEC-03, SEC-06, SEC-07, SEC-08, and SEC-19; they do not automate every BDD
scenario. Group/chat flows, broader account administration, 2FA/recovery UI,
visual baselines, accessibility audits, performance, and other browser/device
configurations are outside this five-flow suite.

Each test starts Kestrel on a random loopback HTTPS port with a temporary
self-signed certificate, its own in-memory SQLite database, and ephemeral
data-protection keys. Normal migrations, seeding, Identity, authorization,
antiforgery, and rate limiting stay enabled. Fixture accounts/reservations are
seeded directly; actions under test use browser forms and real requests.
Contexts are isolated, including the admin/student activation sessions; the
Chromium process is reused. External requests, including Google Fonts, are
blocked. No running development app, User Secrets, or local database is needed.

## Install and run

From the repository root, using the .NET 10 SDK, Node.js, and GNU Make:

```sh
make setup-mvc-browser
make test-mvc-browser
```

`make test-mvc` also runs MVC unit/integration tests. `make test` additionally runs
the SPA checks (install their frontend dependencies with `make setup-frontend`
first). Setup installs the matching Chromium version; repeat after upgrading
Playwright. Missing browser installations cause failures, rather than skips.

The direct commands, using PowerShell (`pwsh`) to run Playwright's installer, are:

```sh
dotnet build tests/subapp1testing/ITPE3200.AcceptanceTests/Subapp1.AcceptanceTests.csproj
pwsh tests/subapp1testing/ITPE3200.AcceptanceTests/bin/Debug/net10.0/playwright.ps1 install chromium
dotnet test tests/subapp1testing/ITPE3200.AcceptanceTests/Subapp1.AcceptanceTests.csproj --no-build
```

Without PowerShell, the installer can also be invoked with Node.js:

```sh
node tests/subapp1testing/ITPE3200.AcceptanceTests/bin/Debug/net10.0/.playwright/package/cli.js install chromium
```

On a supported Linux distribution, use
`make setup-mvc-browser PLAYWRIGHT_INSTALL_ARGS="--with-deps chromium"` if browser
system libraries are missing; this may require administrator access. See the
[Playwright installation guide](https://playwright.dev/dotnet/docs/intro).

Set `MVC_PLAYWRIGHT_HEADED=1` for a visible browser. Tests have the
`Category=Browser` trait; `dotnet test ITPE3200.slnx --filter 'Category!=Browser'`
runs the other .NET tests without launching Chromium.

## Failure artifacts

Failures save screenshots and traces under this project's ignored
`test-results/<test-name>-<unique-id>/` directory. The test output prints the
absolute path. Open a trace with:

```sh
pwsh tests/subapp1testing/ITPE3200.AcceptanceTests/bin/Debug/net10.0/playwright.ps1 show-trace <path-to-trace.zip>
```

Traces contain synthetic test credentials, cookies, and activation links; treat
shared failure artifacts as private. Browser selectors use accessible roles and
labels where possible, and assertions wait for state rather than fixed sleeps.
