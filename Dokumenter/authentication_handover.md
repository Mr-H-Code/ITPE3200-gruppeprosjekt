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