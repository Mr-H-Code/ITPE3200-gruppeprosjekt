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
| View front page and login | Yes | Yes | Yes |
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

Two-factor authentication and passwords resetss after MVP