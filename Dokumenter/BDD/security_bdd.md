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

SEC-06  Given a confirmed student account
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

