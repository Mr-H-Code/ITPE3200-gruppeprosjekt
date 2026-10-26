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

MVC account recovery:
- Invitations remain manually shared. No email sender or email-confirmation flow is configured.
- Email remains an unverified account identifier; neither activation nor recovery confirms ownership.
- An admin checks a student's identity outside the app, then issues a private reset link for an activated, unsuspended student.
- Reset links expire after one hour. Issuance rotates the security stamp, revoking previous links and existing sessions on their next request. The old password remains usable until changed.
- Redemption is single-use, does not sign the user in, assign roles, clear suspension, or disable 2FA.
- Activation remains first-password setup only. Recovery requires an account that already has a password.
- Signed-in users can change their password by supplying their current password. Success signs out the current browser and revokes other sessions.
- The normal admin interface cannot reset or suspend administrator accounts.
- An operator can issue an admin password-reset link with `--issue-admin-reset <email>` using that installation's configuration, database, and Data Protection keys. This starts no HTTP server and never reopens initial setup.
- The host command preserves 2FA. Loss of both the authenticator and every recovery code requires separate operator intervention; password recovery alone cannot bypass 2FA.

Authenticator 2FA:
- Optional for students and administrators; mandatory admin enrollment is not implemented.
- Enrollment requires the current password and a valid code before enabling 2FA.
- A locally generated QR code and a manual secret/otpauth link configure the same six-digit, 30-second TOTP authenticator. Identity applies its normal clock-skew tolerance.
- The QR code, secret, and setup link are displayed only after current-password verification and are never sent to a remote QR service.
- Ten recovery codes are shown once when generated. Replacement invalidates earlier codes; each recovery code can be redeemed once after password verification.
- Disabling/resetting the authenticator or replacing recovery codes requires the current password and authenticator/recovery proof. Disabling clears old recovery codes and replaces the authenticator key.
- Password-only sign-in for a 2FA account issues a five-minute temporary ticket, not an application session.
- Temporary tickets are Secure, HttpOnly, nonpersistent, and tied to the security stamp. Suspension, stamp changes, and account deletion reject pending sign-in on its next request, including the recovery-code path.
- Persistent login and remembered-browser bypass are not offered.
- Refreshing this browser after enrollment/security changes preserves its original application-ticket deadline.

Student suspension:
- Admins can list students and suspend/reactivate them through antiforgery-protected POST actions.
- `LockoutEnd = DateTimeOffset.MaxValue` with lockout enabled denotes suspension. Other future lockout dates remain temporary failed-login lockouts.
- Suspension and security-stamp rotation are committed together. Reactivation never restores old sessions.
- Suspended accounts cannot receive/redeem activation or password-reset links or complete sign-in.
- These features use existing Identity columns; no account-schema migration is required.

Passwords:
- Newly chosen passwords require at least 15 characters, using Identity's built-in length check.
- MVC password and confirmation inputs accept at most 128 characters.
- No uppercase, lowercase, number, or symbol combination is required.
- Spaces and Unicode are accepted; the app does not trim or truncate passwords.
- The creation minimum does not prevent sign-in with an existing shorter password.
- This pass does not implement a common/compromised-password blocklist or claim full NIST conformance.

Authentication request limits:
- Login, initial setup, activation, password reset/change, and account security/2FA routes share a budget of 30 requests per connection IP per one-minute fixed window.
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
- Account.TwoFactor (GET and POST), requiring a valid password-verified temporary ticket to complete sign-in.
- Password.Reset (GET and POST), requiring an eligible account and valid token.
- Setup.Index (GET and POST), subject to installation state and the configured operator key outside Development.
- Activation.Index (GET and POST), subject to a valid, unused setup token.
- Public static assets are an explicit separate exception.
- A new MVC action without authorization attributes requires login through the fallback policy.
- Account creation and link issuance require AdminOnly; normal account forms cannot grant Admin.

BDD scope:
- SEC-31 verifies Identity's underlying reset behavior; ManualPasswordTests also exercise the actual MVC recovery flow.
- Booking ownership is implemented and covered by BookingMvpTests and BookingUpdateTests.
- Session participation/chat and room-management authorization must be implemented with their future feature endpoints.

