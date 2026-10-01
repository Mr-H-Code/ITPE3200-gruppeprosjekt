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