# Subapp 2 tests

The xUnit integration tests send HTTP requests to the actual API backed by a
temporary SQLite database. The API uses the normal auth and service pipeline.
The fixture applies real migrations and sets a fixed booking clock so the
tests can use consistent times.

- Account tests cover first-admin setup, bearer validation, CORS, throttling,
  invitation replacement, password reset, and suspension/reactivation.
- Booking tests cover persistence, ownership, conflict handling, room search,
  and competing reservations.
- Group tests cover the My Groups membership list, chat access and message
  ownership, last-seat contention, and cleanup when an owner cancels.

The Chromium suite starts an isolated API and the React app via Vite. Five
journeys cover tab restoration and session revocation, activation, editing and
cancellation, recovery from stale room availability, and joining a group,
sharing a message, and leaving via My Groups. Browser failures save a
screenshot and trace under the acceptance project's ignored `test-results/`.

From the repo root, install frontend dependencies and Chromium if needed:

```bash
make setup-frontend
make setup-spa-browser
```

```bash
make test-spa-integration
make test-spa-browser
make test-spa
```

`make test` also includes MVC and prints nine group results. The browser suite
uses Node on PATH by default. Set `SPA_TEST_NODE` to select a Node executable
or `SPA_PLAYWRIGHT_HEADED=1` to see the browser.
