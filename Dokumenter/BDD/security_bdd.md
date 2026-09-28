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