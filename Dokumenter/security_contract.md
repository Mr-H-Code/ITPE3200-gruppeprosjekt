| Actor | Meaning |
|---|---|
| Visitor | Has no valid sign-in session |
| Student | Has a standard account created by an admin, can login, create and join bookings|
| Admin | Has the Admin role and can manage accounts and rooms |
| Booking owner | The student whose ID is recorded on a booking |
| Session participant | A student who has joined a study session |



Access rules, to be changed later probably as the app grows and features are set

| Action | Visitor | Student | Admin |
|---|---:|---:|---:|
| View front page, generic error page, and login | Yes | Yes | Yes |
| View dashboard, search rooms, browse sessions | No | Yes | Yes |
| Make a booking | No | Yes | Yes |
| View or cancel **own booking** | No | Yes | Yes |
| View or cancel another student’s booking | No | No | **default No, but maybe** |
| Read or post in a session chat | No | Only if participant | Only if participant, for now |
| Create a standard student account | No | No | Yes |
| Assign the `Admin` role | No | No | No, through the normal account form |
| Manage rooms | No | No | Yes |



How do admins create user accounts? My preposition for now:
1. An admin enters the student’s email and creates a standard account.
2. The student receives a short-lived, single-use link to set their own password.
3. The admin never sees or chooses that password.
4. The account form cannot accept a role supplied by the browser.
5. The first admin account is created through a controlled, one-time setup process, with no password committed.

The app does not send account invitations by email.
An admin manually shares a short-lived, single-use setup link outside the app.
The student chooses their own password through that link.
Possession of this link activates the account; it does not verify email ownership.

Student activation:
- Setup links expire after one hour.
- Issuing a replacement link invalidates earlier links for that account.
- Activation is available only while the account has no password.
- Successful activation sets the student's password without assigning roles
  or confirming email ownership.
- The student signs in through the normal login page afterward.


Sessions:
- Newly issued login sessions expire one hour after sign-in.
- Browsing does not extend that deadline.
- Authentication cookies are Secure, HttpOnly, SameSite=Lax,
  and nonpersistent browser cookies.
- Password resets, security-stamp changes, and account deletion
  invalidate existing sessions on their next authenticated request.
- Role changes affect authorization on the next authenticated request.
- Normal sign-out clears the current browser's authentication cookie.

MVP scope:
- This is a controlled assessment MVP using password sign-in.
- Two-factor authentication (2FA) and forgotten-password recovery are deferred until after the MVP.
- Activation is first-time password setup only; it cannot recover an account that already has a password.
- There is no supported in-app recovery process for a forgotten student or administrator password.
- Session-invalidation tests exercise Identity's reset machinery directly; no password-recovery page is implemented.

Passwords:
- Newly chosen passwords require at least 15 characters, using Identity's built-in length check.
- MVC password and confirmation inputs accept at most 128 characters.
- No uppercase, lowercase, number, or symbol combination is required.
- Spaces and Unicode are accepted; the app does not trim or truncate passwords.
- The creation minimum does not prevent sign-in with an existing shorter password.
- This pass does not implement a common/compromised-password blocklist or claim full NIST conformance.

Authentication request limits:
- Login, initial setup, and student activation share a budget of 30 requests per connection IP per one-minute fixed window.
- Both GET and POST requests count; budgets are shared across browsers and these routes within the same app process.
- Requests above the budget receive HTTP 429, a generic response, and a Retry-After header.
- Rejected requests do not create sessions or accounts, set passwords, or consume setup links.
- Dashboard access and sign-out remain available when this budget is exhausted.
- Identity's separate per-account lockout remains five failed sign-ins for ten minutes.
- The app does not trust client-supplied forwarding headers to identify an IP.
- The budget is a starting policy for a single-instance assessment MVP. Shared campus IPs, trusted reverse proxies, and multiple instances need deployment-specific review.

Response protection:
- Responses from selected MVC controller actions use Cache-Control: no-store and Referrer-Policy: no-referrer.
- This applies to normal pages, redirects, closed setup, antiforgery failures, rate-limit rejections, and handled Production errors.
- The central response policy runs before rate limiting and sets headers immediately before they are sent.
- Published static assets retain the framework's cache policy.
- Antiforgery cookies are Secure, HttpOnly, and SameSite=Strict; hidden form tokens remain required for state-changing requests.
- Passwords and the initial setup key are not echoed into returned HTML form values.
- Production exception responses do not expose exception messages, types, or stack traces.
- Login uses only a valid local return URL; other destinations fall back to the dashboard.

Reviewed anonymous MVC actions:
- Home.Index, Home.Privacy, and Home.Error.
- Account.Login (GET and POST).
- Setup.Index (GET and POST), subject to installation state and the configured operator key outside Development.
- Activation.Index (GET and POST), subject to a valid, unused setup token.
- Public static assets are an explicit separate exception.
- A new MVC action without authorization attributes requires login through the fallback policy.
- Account creation and link issuance require AdminOnly; normal account forms cannot grant Admin.

BDD scope:
- SEC-31 already verifies session invalidation by exercising Identity's password-reset machinery in a test fixture. It does not promise an implemented recovery page.
- SEC-04 and SEC-05 require the actual booking feature before they can be verified.
- Booking ownership, session participation, and room-management authorization remain Stage 3.4 work on the feature endpoints.

