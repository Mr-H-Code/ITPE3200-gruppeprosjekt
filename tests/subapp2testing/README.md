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

From the repository root, run `npm test` (or `make test`). This installs frontend dependencies and Chromium and runs both applications’ full suites.

For the SPA integration tests alone, run `dotnet test tests/subapp2testing/ITPE3200.IntegrationTests`. For browser tests alone after setup, run `dotnet test tests/subapp2testing/ITPE3200.AcceptanceTests`. Set `SPA_TEST_NODE` to select a Node executable or `SPA_PLAYWRIGHT_HEADED=1` to see the browser.
