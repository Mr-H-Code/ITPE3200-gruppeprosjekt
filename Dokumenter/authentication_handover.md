# MVC auth status og mer eller mindre ferdig
### Kjøre det vi har nå lokalt

```bash
dotnet restore 
dotnet dev-certs https --trust
dotnet run --project mvc/ITPE3200.Web/ITPE3200.Web.csproj --launch-profile https
```

Åpne **https://localhost:7207**

Det lages en SQLLite database i `mvc/ITPE3200.Web/itpe3200-development.db`

Du kan når du kjører lage en eksplisitt ny database for å kjøre som første gang igjen ved å spesifikt navngi databasen i kommandoen

```bash
ConnectionStrings__DefaultConnection='Data Source=itpe3200-assessment.db'     dotnet run --project mvc/ITPE3200.Web/ITPE3200.Web.csproj --launch-profile https
```

## 3. Hvordan innloggingen fungerer

1. Første gang appen starter med en tom database, oppretter du administratoren og blir logget inn.
2. Administrator åpner **Student accounts**, skriver studentens e-post og får en lneke.
3. Administrator deler lenken utenfor appen. Den varer i en time og kan brukes EN gang.
4. Studenten åpner lenken, velger et passord på 15–128 tegn og logger inn.
5. Studenten kommer til dashboardet. Utlogging gjør at beskyttede sider krever innlogging igjen.

Førstegangsoppsettet skjer bare en gang per database. (med første admin oppsett altså)

## 4. Koble på features og frontend

**Nye MVC-controllere krever allerede innlogging.** Du burde altså ikke trenge å legge til `[Authorize]` så lenge jeg ikke har tullet noe til.

For en controller eller handling som bare administrator skal bruke:

```csharp
[Authorize(Policy = "AdminOnly")]
```

Innlogget bruker er tilgjengelig gjennom `User`. Hent brukerens ID fra innloggingen i backend, sånn som de sier i ITPE3100, ALDRI stol på frontend

I Razor kan du vise innhold etter rolle:

```cshtml
@if (User.IsInRole("Admin"))
{
    <a asp-controller="StudentAccounts" asp-action="Create">
        Studentkontoer
    </a>
}
```

Å skjule en knapp erstatter ikke tilgangssjekken i controlleren.

Bruk vanlige MVC-skjemaer:

```cshtml
<form asp-controller="StudentAccounts" asp-action="Create" method="post">
    <!-- Felter og send-knapp -->
</form>
```

Disse får automatisk en skjult sikkerhetstoken. JavaScript som sender POST-forespørsler må også sende tokenet. Nettleseren sender innloggingscookien automatisk ved forespørsler til samme app.

## 5. Koble på databasen

En database er allerede koblet til gjennom [ApplicationDbContext] i mvc/ITPE3200.Infrastructure/Data/ApplicationDbContext.cs. Den inneholder kontoene og kan også inneholde dataene til features.

Men, vil vi kanskje på et senere tidspunkt koble til en dedikert MySQL database??? Men det kan være til etter MVC i verste fall, tenker jeg,

For eksempel med en `Room`-modell:

1. Legg modellen i Core-prosjektet.
2. Legg til denne egenskapen i `ApplicationDbContext`:

```csharp
public DbSet<Room> Rooms => Set<Room>();
```
3. Bruk denne contexten i databasekoden til featuren.
4. Lag en migrasjon som beskriver de nye tabellene.

Start appen igjen. Ved lokal kjøring oppdateres databasen automatisk med migrasjonene.

Hvilken SQLite-fil som brukes, styres av `ConnectionStrings:DefaultConnection` i mvc/ITPE3200.Web/appsettings.Development.json.

## Finding your study groups

- **Groups** in the main menu contains two tabs: **Open groups** and **My groups**.
- **Open groups** lists open study sessions that have not ended.
- If a group becomes full, private or ended before you press **Join**, you return to the updated group list with a one-time warning. No membership is created.
- Group cards show the full date (weekday, day, month and year) and time. **Ongoing** marks sessions that have started but not ended, as of the page load.
- If a group list cannot be loaded, the app returns HTTP 503 with a retry message instead of showing an empty list. Database details remain in the server logs.
- **My groups** lists sessions you own or have joined, including private and ended sessions, with links back to their chats.
- **My bookings** remains the place to manage bookings you created.
- Editing a booking requires a room with enough seats for the owner and all existing participants. A rejected edit leaves the booking and membership unchanged.
- The cancellation confirmation shows how many other students will lose their spot. Opening the confirmation does not cancel the booking; cancellation happens only after submitting the form.

## MVC authentication additions

Manual invitations remain supported. Email delivery and email verification are not configured.

- Student accounts now lists pending/active/suspended students, with suspend/reactivate and reset-link actions.
- Verify the student's identity outside the app before privately sharing a password-reset link.
- Issuing a reset link revokes previous links and existing sessions. The student's old password remains usable until changed.
- Links last one hour. Activation works only before the first password; recovery works only after activation.
- Change password requires the current password and signs the user out afterward.
- Account security supports optional authenticator 2FA through QR scanning, manual secret entry, or the displayed otpauth setup link.
- Save recovery codes when they are displayed. They cannot be displayed again; replacing them invalidates the old set.
- Password reset preserves 2FA. Losing an authenticator requires a saved recovery code; losing both requires separate operator intervention.

An operator can recover an administrator password from the `mvc/` directory:

```bash
dotnet run --project ITPE3200.Web --launch-profile https -- --issue-admin-reset admin@example.test
```

Use the affected installation's database, PublicOrigin and Data Protection keys. The command prints a private one-hour reset link and exits without starting the web server. It does not disable 2FA, create accounts, grant roles, or reopen setup. Open the link while the normal web app is running.

The six-step replay bundle is in `Dokumenter/mvc-auth-steps/`. Its commands apply patches to a copy of the starting version; this workspace already contains the implementation.

Run the integration suite from `mvc/`:

```bash
DOTNET_USE_POLLING_FILE_WATCHER=1 DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false dotnet test ../tests/subapp1testing/ITPE3200.IntegrationTests/Subapp1.IntegrationTests.csproj -m:1 -nr:false
```

The two environment settings avoid local Linux file-watcher exhaustion; they do not change the application security policy. Unit and acceptance test projects remain separate from these integration tests.

## Subapp 2: JWT configuration (first step)

### Automated local setup (Windows, macOS, Linux)

Install Python 3.10 or newer and the .NET 10 SDK, then open a terminal at the repository root.
With GNU Make and Node.js/npm installed, `make setup` sets up both the API and
React frontend; `make run` starts both. To use only the backend, run
`make setup-backend` once, then `make run-backend`. See
[`spa_make_workflow.md`](spa_make_workflow.md) for frontend tests, cleanup, ports,
and commands from `spa/`.
The Make setup targets create missing JWT configuration, prepare/print a private
first-admin setup key, and build the API. They create no user. On a fresh database,
create the first admin yourself through React's setup form, using that key and your
own email/password. To delete local test data, reinstall/build, and start both apps
for a fresh manual setup, use `make clean-run` (or `make -C .. clean-run` from `spa/`).
`make reset` deletes only the separate local test database and its SQLite sidecars;
stop the running app first. Other databases and User Secrets are preserved.

Windows does not include Make by default. The original direct backend-only
commands below are still available, but **their --setup creates an admin
automatically**, unlike the Make workflow:

```powershell
python spa\backend\local.py --setup
python spa\backend\local.py
```

The direct `spa/backend/local.py --setup` builds the API, creates missing JWT configuration in your local User
Secrets without replacing valid existing keys, and migrates a separate
`spa/backend/ITPE3200.Api/subapp2-automated.db` database. Existing databases are
not deleted or modified. On the first setup, it creates `admin@example.test`,
prints a random password once, and tests login and authenticated room access.
Save that password privately. Do not commit passwords, tokens, or setup keys
to `api.http`. Repeating setup preserves accounts and does not reset passwords;
it checks API startup and OpenAPI instead of testing existing account login.
The setup key is passed only to the temporary setup process.

Setup stops its temporary API. The run command starts the same database at
`http://localhost:5080`; leave the terminal open and stop with Ctrl+C.
If the port is occupied, stop the existing server or pass `--port 5081` to
either Python command. No third-party Python packages are required.
For HTTP testing, use the same port in `api.http`,
log in with the printed credentials, and copy the response token into `@token`.
The React UI is available at `http://localhost:5173` when started with the new
combined Make command. There is no interactive Swagger UI; `/openapi/v1.json` is JSON.

### Manual configuration

The API now validates HS256 bearer tokens. Configure `Jwt:Issuer`, `Jwt:Audience`
and `Jwt:Key` in .NET User Secrets for local Development, or environment variables
on the deployed server. The signing key must contain at least 32 UTF-8 bytes;
generate a random key and never commit it. The UserSecretsId in the API project
is only a store identifier, not the secret itself.

From the repository root, configure each development installation:

```text
dotnet user-secrets set "Jwt:Issuer" "ITPE3200.Subapp2" --project spa\backend\ITPE3200.Api
dotnet user-secrets set "Jwt:Audience" "ITPE3200.Subapp2.Frontend" --project spa\backend\ITPE3200.Api
dotnet user-secrets set "Jwt:Key" "<your-random-signing-key>" --project spa\backend\ITPE3200.Api
```

Keep the existing Development start command and separate database configuration.
Missing or invalid JWT configuration prevents startup with an explicit error.
`GET /api/auth/me` returns token identity claims with a valid bearer token;
missing, expired or invalid tokens receive 401 without a login-page redirect.
Authenticated requests also check the current account and security stamp.
Room endpoints require a valid JWT.
There is no public registration endpoint; account creation will
follow the admin-managed workflow from Subapp 1.

### Subapp 2: first administrator

Configure a private, randomly generated `InitialSetup:Key` in the API's User
Secrets (or `InitialSetup__Key` environment variable). Unlike MVC, the API
requires this key in Development too. Do not commit the key or passwords.

```text
dotnet user-secrets set "InitialSetup:Key" "<your-random-setup-key>" --project spa\backend\ITPE3200.Api
```

Restart the API. `GET /api/setup` returns `{"available":true}` only when the key
is configured, no users exist, and setup has never completed. Send the JSON
request shown in the API's `api.http` with your chosen email, matching passwords
(15-128 characters), and setup key. Use a private HTTP client environment for
real credentials, or revert local substitutions before committing.

`POST /api/setup` returns 204 on success, without a token or cookie.
The user, Admin role assignment and completion marker are saved in one
transaction. Further setup attempts return 404, including after account
deletion; concurrent requests cannot create a second initial administrator.
An incorrect key or invalid input returns 400. Setup requests are limited to
30 per connection IP per minute (429 beyond that).
Remove the setup key from configuration after completion.

### Subapp 2: JWT login

After setup, send `POST /api/auth/login` with `email` and `password`, as shown
in `api.http`. A successful response contains `token`, `expiresAtUtc` and `user`
(userId, email and roles). Copy the token into the local `@token` variable to
call `GET /api/auth/me`. Never commit tokens, passwords or setup keys.

Tokens expire one hour after login; browsing does not extend the deadline.
Login does not create an authentication cookie. Wrong passwords, unknown users,
unactivated accounts and locked accounts receive the same generic 401 response.
Five failed password attempts lock an account for ten minutes. Login and setup
share the 30 requests/IP/minute limit. Invalid DTOs receive 400.

JWT validation rejects deleted accounts, changed security stamps and suspended
accounts. Roles are reloaded from Identity on each authenticated request.
Temporary failed-login lockouts prevent new logins but do not revoke issued
tokens. Password-only login is rejected for 2FA-enabled accounts; an API 2FA
flow is not implemented yet.

There is no server-side JWT logout endpoint yet. Removing a token from a client
does not revoke a copied token; it remains valid until expiry or account/stamp
invalidation.

### Subapp 2: students and room administration

Configure the future React origin locally (HTTPS on deployed installations;
HTTP is accepted only for loopback development):

```text
dotnet user-secrets set "Frontend:Origin" "http://localhost:5173" --project spa\backend\ITPE3200.Api
dotnet user-secrets set "Cors:AllowedOrigins:0" "http://localhost:5173" --project spa\backend\ITPE3200.Api
```

An Admin token can call `GET /api/admin/students` and
`POST /api/admin/students` with `{"email":"student@example.test"}`.
The POST returns 200 with a private `activationUrl`, not an automatically sent
email. A repeated POST for the same pending account replaces its link and
invalidates the previous one. Activated, locked and Admin accounts cannot
receive activation links. The request cannot assign roles; standard users
have no Admin role, as in MVC.

The link points to the future React `/activate` page, which is not built yet.
For manual API testing, extract `userId` and URL-decode `token` from its query
parameters, then POST them with matching `password`/`confirmPassword` to
`/api/auth/activate`. Do not send the percent-encoded token literally.
Activation returns 204, does not sign in or confirm email ownership, and is
single-use. Links expire after one hour. Invalid, replaced and used links
return 400. Activation and link issuance use the authentication rate limit.
Students can sign in through the existing login endpoint after activation.

All room endpoints now require a bearer token. Only Admin can POST, PUT or
DELETE rooms; a signed-in student receives 403 for these operations.
POST returns 201 with a Location header, PUT returns 200, DELETE returns 204.
Missing rooms return 404, invalid fields 400, and conflicting changes 409.
Upcoming session owners count toward capacity when reducing room size.
Rooms with bookings or study sessions cannot be deleted; disable them instead.
Checks and writes share a SQLite transaction. Existing domain entities and
MVC files have not changed. API requests are demonstrated in `api.http`.

### Subapp 2: bookings, sessions and chat

The `bookings.http` request file demonstrates the authenticated workflow.
POST/PUT `/api/bookings` accepts roomId, date, timeSlot (1-5), subject, topic
and allowParticipants. Slots start at 08:00, 10:00, 12:00, 14:00 and 16:00
in the server's local timezone and last two hours, matching Subapp 1.
The response includes the date, slot and timezone; message timestamps use UTC.
Use a future date when testing.

Only the booking owner can GET, PUT or DELETE an individual booking, including
when another user is Admin. GET `/api/bookings` lists the current user's own
bookings with page/pageSize. Create returns 201 and a Location header; update
returns 200, cancellation returns 204. Room/time conflicts return 409 and
past/invalid input returns 400. Booking writes update the associated StudySession
in the same transaction. Cancellation cascades to its participants and messages.

GET `/api/sessions` supports combined subject, roomId, floor, from/to (inclusive
dates), minFreeSeats and pagination filters on upcoming sessions. Closed sessions
are visible only to their owner/members. A free-seat filter requires the room
and session to permit joining. There is no building filter because the existing
Room model has no building field. No domain entities have been added or renamed.
GET `/api/sessions/{id}` provides session details and membership flags.

POST `/api/sessions/{id}/participants` joins; DELETE
`/api/sessions/{id}/participants/me` leaves. Owners count toward capacity and
cannot leave without cancelling their booking. Joining twice does not add a
duplicate participant. Closed, expired, disabled-room or full sessions reject
new participants with 409. Capacity/overlap checks and writes share SQLite
transactions to serialize competing changes.

Members, including the owner, can list/create messages at
`/api/sessions/{id}/messages` and GET an individual message by appending its ID.
POST returns 201 with Location. Only the author, while still a member, can
PUT or DELETE a message (200/204). Admin status does not bypass membership
or authorship. Missing/inaccessible resources return 404. Content is trimmed,
required and limited to 1000 characters. Message lists use an ascending ID
cursor: afterId (default 0), take (1-100, default 100). Responses include
isMine for frontend edit/delete controls. No frontend or live polling exists yet.
