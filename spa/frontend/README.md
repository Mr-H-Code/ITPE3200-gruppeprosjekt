# Study room React frontend

A small click-through client for the existing Subapp 2 API. No backend source or
configuration files were changed. It uses JavaScript, React, Vite, native forms,
and CSS; there is no router, state library, or component framework to learn first.

## Start the frontend

The root Makefile can set up and run the SPA API and frontend together. From `spa/`, use
`make -C .. setup-spa`, then `make -C .. run-spa`. Use `make -C .. test-spa` for the frontend
tests/build, tooling tests, and SPA backend unit, integration, and browser tests, or `make -C .. clean-spa` to remove all generated
frontend dependencies/output. See
[`../../Dokumenter/spa_make_workflow.md`](../../Dokumenter/spa_make_workflow.md)
for cross-platform prerequisites, individual targets, and cleanup details.

`make -C .. test` also runs the MVC unit, integration, and Playwright browser
tests. Run `make -C .. setup-mvc-browser` once to install their Chromium browser.

To start with empty local data and reinstall and rebuild the API and frontend, stop any running
instance with Ctrl+C, then use `make -C .. clean-run-spa` from `spa/`. This deletes the
local test database and its accounts. Setup prints a private setup key; create
the first administrator yourself through React's setup form. `make -C .. reset-spa`
deletes just that test database. Other databases, User Secrets, and source stay.

The direct frontend commands remain available:

Install Node.js 22.12+ (or a newer supported release) with npm. From `spa/`:

```bash
npm --prefix frontend ci
npm --prefix frontend run dev
```

Open the printed URL, normally <http://localhost:5173>.

Start your already-configured backend in a **second terminal**, also from `spa/`:

```bash
dotnet run --project backend/ITPE3200.Api --no-launch-profile --environment Development --urls http://localhost:5080
```

This uses your API's existing User Secrets/environment settings and database.
The frontend never needs your JWT signing key. If the backend is not configured
yet, follow the configuration section in
[`../../Dokumenter/authentication_handover.md`](../../Dokumenter/authentication_handover.md#subapp-2-jwt-configuration-first-step).
The database connection string is also required. See the full bundle README for
commands that set it without editing backend files.

Vite forwards `/api` requests to `http://127.0.0.1:5080`. This avoids a CORS change
to the backend. For a different backend address, set `API_PROXY_TARGET` before
starting the frontend. Bash/Git Bash example:

```bash
API_PROXY_TARGET=http://127.0.0.1:5090 npm --prefix frontend run dev
```

PowerShell equivalent:

```powershell
$env:API_PROXY_TARGET = 'http://127.0.0.1:5090'
npm --prefix frontend run dev
```

## What to click

1. Sign in. On a fresh database with `InitialSetup:Key` configured, use **Set up
   the first administrator**, then sign in with that account.
2. **Rooms**: search, press **Book**, enter a future date and slot, and submit.
3. **My bookings**: inspect, edit, or cancel your own bookings.
4. **Sessions**: search, open a session, join/leave, and use the chat.
5. **Admin**: create/edit/disable/delete rooms and issue student activation links.
   Links are shared manually; the app does not send email.
6. Open a student's activation link, set the password, then sign in as that student
   to test joining another user's session. A separate browser profile helps when
   testing two accounts side by side.

Signed-in sessions survive refresh through `sessionStorage`. On reload the app
checks `/api/auth/me` before displaying protected screens. Sign-out clears the
saved session; the API's one-hour token expiry remains unchanged. Closing the tab
normally ends its storage session (browser restore features can restore tabs).
No JWTs or refresh tokens are added to a database. If browser storage is blocked,
the login still works in memory until refresh. Clearing a local token does not
revoke a copied token on the server.

## Deliberate limits of this testing frontend

- Chat updates when you press **Refresh messages**. The chat history uses pages
  of 100; sending a message jumps to that message, and **First messages** returns
  to the start of the history.
- Navigation uses React state. Refresh keeps your login and returns to Rooms;
  the activation link is the only dedicated URL.
- Room search displays up to 100 matches. Bookings and sessions use pages of 50.
- Dates/slots follow the server's local timezone. The server validates availability,
  capacity, ownership, and permissions; hiding buttons is only a convenience.
- Account recovery, 2FA, token refresh, and server-side JWT logout are not added.
- `npm --prefix frontend run build` creates `frontend/dist`. The development
  proxy is **not** part of those static files. `vite preview` does not configure
  that proxy either; use `run dev` for this local API click-through.

## Read the code

Start with [`../react-frontend-steps/README.md`](../react-frontend-steps/README.md),
then [`../react-frontend-steps/WALKTHROUGH.md`](../react-frontend-steps/WALKTHROUGH.md).
The walkthrough covers each authored source line and the apply script. The lockfile
is generated by npm and explained as a dependency record rather than hand-written code.
