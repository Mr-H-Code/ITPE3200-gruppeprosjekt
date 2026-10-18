SEC-01  Given a visitor
        When they request the dashboard directly
        Then they are sent to login

SEC-02  Given a student
        When they submit the create-account request
        Then access is denied and no account is created

SEC-03  Given an admin
        When they create a student account
        Then the new account has no admin privilege

SEC-04  Given Student A owns a booking
        When Student B requests or cancels that booking
        Then access is denied and the booking is unchanged

SEC-05  Given a signed-in student
        When a forged booking POST lacks a valid antiforgery token
        Then no booking is created

SEC-06  Given a activated student account
        When the student signs in with correct credentials
        Then the student can open the dashboard

SEC-07  Given an invalid password or an unknown email
        When someone attempts to sign in
        Then the same generic error is shown and no session is created

SEC-08  Given a signed-in student
        When the student signs out
        Then the dashboard requires login again

SEC-09  Given a visitor
        When they submit the logout request directly
        Then they are sent to login

SEC-10  Given a visitor
        When they submit the create-account request
        Then they are sent to login and no account is created

SEC-11  Given an admin
        When they submit account creation without a valid antiforgery token
        Then the request is rejected and no account is created

SEC-12  Given an admin
        When they create a student account and supply additional role,
             password, or email-confirmation fields
        Then those fields are ignored
        And the account has no roles, no password, and an unconfirmed email

SEC-13  Given a fresh local installation
        When the operator creates the first administrator
        Then the administrator is signed in and can access admin functions

SEC-14  Given initial setup has completed
        When the app restarts or the administrator is removed
        Then initial setup remains unavailable

SEC-15  Given two concurrent initial-setup submissions
        When both attempt to create the first administrator
        Then exactly one administrator is created

SEC-16  Given initial setup is available
        When account creation or role assignment fails
        Then no account, role assignment, or completion record is committed

SEC-17  Given a production installation
        When initial setup is attempted without the correct configured operator key
        Then no administrator is created

SEC-18  Given initial setup is available
        When its POST lacks a valid antiforgery token
        Then the request is rejected and nothing is created



SEC-19  Given a student account without a password
        When the student submits a valid setup link and valid password
        Then their password is set
        And the account remains standard with an unconfirmed email
        And they can sign in through the normal login page

SEC-20  Given an invalid, expired, missing, or mismatched setup link
        When someone opens or submits it
        Then the same generic link error is shown
        And no password is set

SEC-21  Given a setup link has already been used
        When someone submits it again
        Then the password remains unchanged

SEC-22  Given an account without a password
        When an admin issues a replacement setup link
        Then the previous link becomes invalid
        And the replacement link activates the same account

SEC-23  Given a valid setup link
        When the chosen password is invalid or confirmation differs
        Then no password is set
        And the link remains usable

SEC-24  Given a valid setup link
        When its POST lacks a valid antiforgery token
        Then the request is rejected and no password is set

SEC-25  Given two concurrent submissions of the same valid setup link
        When both attempt to set different passwords
        Then exactly one password is committed

SEC-26  Given an account already has a password
        When activation is attempted, even with a valid reset token
        Then activation is rejected and the password remains unchanged

SEC-27  Given an admin request contains a forged hostname
        When a setup link is issued
        Then the link uses the configured HTTPS origin

SEC-28  Given a successful sign-in
        When the authentication cookie is issued
        Then it is Secure, HttpOnly, SameSite=Lax, and nonpersistent

SEC-29  Given a newly issued login session
        When more than one hour passes, with or without browsing
        Then the dashboard requires login again

SEC-30  Given an account has existing login sessions
        When its security stamp changes
        Then those sessions require login on their next request

SEC-31  Given a signed-in account
        When its password is reset through Identity in the test fixture
        Then its existing session is rejected on the next request
        And its old password no longer works
        And its new password allows sign-in

SEC-32  Given a signed-in account
        When that account is deleted
        Then its existing session is rejected on the next request

SEC-33  Given a signed-in administrator
        When their Admin role is removed
        Then their next admin request is denied
        And ordinary authenticated access remains available

SEC-34  Given an authentication cookie has been tampered with
        When it is submitted to a protected endpoint
        Then no authenticated access is granted

SEC-35  Given initial setup or a valid student activation link
        When a new password is shorter than 15 or longer than 128 characters
        Then no administrator or password is created
        And a valid activation link remains usable

SEC-36  Given a valid student activation link
        When a 15–128 character passphrase is chosen
        Then no uppercase, lowercase, number, or symbol combination is required
        And spaces and Unicode are preserved when signing in

SEC-37  Given an account created under an earlier password policy
        When its correct existing password is shorter than 15 characters
        Then it can still sign in

SEC-38  Given an account has a password
        When login receives a password longer than 128 characters
        Then no session is created
        And the password is not checked or counted as a failed sign-in

SEC-39  Given one IP has used 30 authentication requests in the current window
        When another request reaches login, initial setup, or activation
        Then it receives HTTP 429 and Retry-After
        And another browser or forged forwarding headers do not bypass the budget
        And a different connection IP has its own budget

SEC-40  Given an IP's authentication budget is exhausted
        When a valid login, initial-setup, or activation POST arrives
        Then it is rejected without creating a session or account
        And no password is set or activation token consumed

SEC-41  Given a signed-in student whose IP has exhausted the authentication budget
        When they browse the dashboard or submit a valid logout
        Then those actions remain available


SEC-31 covers Identity directly. ManualPasswordTests additionally cover the implemented
admin-issued MVC recovery flow. Recovery does not send email or bypass 2FA.

SEC-42  Given the current MVC application
        When its anonymous action metadata is reviewed
        Then only Home.Index, Home.Privacy, Home.Error, Account.Login,
             Account.TwoFactor, Password.Reset, Setup.Index, and Activation.Index are anonymous MVC actions
        And published static assets are a separate public exception

SEC-43  Given a new MVC action without an authorization attribute
        When a visitor requests it
        Then they are sent to login
        And a signed-in student can reach an ordinary authenticated action

SEC-44  Given a request routed to a MVC controller action
        When a page, redirect, closed-setup response, antiforgery rejection,
             rate-limit rejection, or handled Production error is returned
        Then its response forbids caching and sends no referrer
        And a controller cache attribute cannot weaken that policy
        And public static assets retain their framework cache policy

SEC-45  Given a visitor opens the login form over HTTPS
        When its antiforgery cookie is issued
        Then the cookie is Secure, HttpOnly, and SameSite=Strict

SEC-46  Given initial setup rejects the submitted operator key
        When the form is returned with its error
        Then neither the password nor submitted/configured operator key
             is echoed into the HTML

SEC-47  Given correct login credentials
        When a local return URL is supplied
        Then it is used
        But an external or disguised external URL falls back to the dashboard

SEC-48  Given an exception occurs in Production
        When the error page is returned
        Then its body is generic and does not expose exception details

SEC-04 and SEC-05 are covered by the booking integration tests.

SEC-49  Given an activated student and an administrator
        When the admin issues or replaces a private reset link
        Then earlier links and existing sessions are revoked
        And the link uses PublicOrigin and expires after one hour

SEC-50  Given a valid admin-issued reset link
        When a new valid password is submitted with antiforgery protection
        Then exactly one redemption succeeds, including concurrent submissions
        And normal sign-in is required afterward
        And roles, unverified email, suspension, and 2FA are preserved

SEC-51  Given expired, mismatched, reused, or invalid reset input
        When recovery is attempted
        Then no password is changed
        And ordinary input validation failures leave the link usable
        And a pending account cannot use recovery as activation

SEC-52  Given a signed-in student with two browser sessions
        When they change their password using the correct current password
        Then both old sessions are rejected and only the new password works

SEC-53  Given a signed-in user and their current password
        When they begin authenticator enrollment
        Then a local QR code and manual setup link contain the same TOTP secret
        And enrollment requires a valid generated code
        And refreshing the security page does not reveal the secret or recovery codes

SEC-54  Given an account with 2FA enabled
        When its password is verified
        Then no application session exists until authenticator/recovery verification succeeds
        And password reset does not disable the second factor

SEC-55  Given a password-verified temporary sign-in ticket
        When five minutes elapse or the security stamp changes
        Then authenticator and recovery-code completion are rejected

SEC-56  Given valid recovery codes
        When one is used or the set is replaced
        Then consumed or replaced codes no longer grant sign-in
        And sensitive 2FA changes require current password and second-factor proof

SEC-57  Given a student with active and pending login sessions
        When an admin suspends them
        Then all access is rejected, including recovery-code completion
        And reactivation requires a new login and preserves 2FA

SEC-58  Given student account management
        When a visitor/student submits it or antiforgery protection is absent
        Then no account state changes
        And administrator accounts cannot be targeted by the student-management forms

SEC-59  Given an operator with the installation's database and keys
        When the host-only admin recovery command runs
        Then it issues a redeemable administrator reset link without starting HTTP
        And no roles are granted and initial setup remains closed

SEC-60  Given password reset and 2FA routes
        When the shared authentication request budget is exhausted
        Then HTTP 429 and sensitive response headers are returned

