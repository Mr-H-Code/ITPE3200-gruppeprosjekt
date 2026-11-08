param(
    [switch]$Setup,
    [ValidateRange(1024, 65535)]
    [int]$Port = 5080
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'ITPE3200.Api\ITPE3200.Api.csproj'
$apiDirectory = Split-Path $project
$database = Join-Path $apiDirectory 'subapp2-automated.db'
$baseUrl = "http://localhost:$Port"

function New-LocalSecret {
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 48
    try {
        $random.GetBytes($bytes)
        return [Convert]::ToBase64String($bytes)
    }
    finally {
        $random.Dispose()
    }
}

function Set-LocalSecret([string]$Name, [string]$Value) {
    & dotnet user-secrets set $Name $Value --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Could not save local configuration: $Name."
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK before running this script.'
}

if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) {
    throw "Port $Port is already in use. Stop your API with Ctrl+C, or use -Port with a different port."
}

if ($Setup) {
    [xml]$projectXml = Get-Content $project
    $secretId = [string]$projectXml.Project.PropertyGroup.UserSecretsId
    $secretPath = Join-Path $env:APPDATA "Microsoft\UserSecrets\$secretId\secrets.json"
    $secrets = @{}
    if (Test-Path $secretPath) {
        $configuration = Get-Content $secretPath -Raw | ConvertFrom-Json
        foreach ($property in $configuration.PSObject.Properties) {
            $secrets[$property.Name] = $property.Value
        }
    }

    foreach ($entry in @{
        'Jwt:Issuer' = 'ITPE3200.Subapp2'
        'Jwt:Audience' = 'ITPE3200.Subapp2.Frontend'
    }.GetEnumerator()) {
        if ([string]::IsNullOrWhiteSpace($secrets[$entry.Key])) {
            Set-LocalSecret $entry.Key $entry.Value
        }
    }
    if ([string]::IsNullOrWhiteSpace($secrets['Jwt:Key'])) {
        Set-LocalSecret 'Jwt:Key' (New-LocalSecret)
    }
    elseif ([Text.Encoding]::UTF8.GetByteCount([string]$secrets['Jwt:Key']) -lt 32) {
        throw 'Your existing Jwt:Key is too short. Replace it with a random key of at least 32 UTF-8 bytes.'
    }

    & dotnet build $project
    if ($LASTEXITCODE -ne 0) {
        throw 'Backend build failed.'
    }
}

$arguments = @(
    '--environment', 'Development',
    '--urls', $baseUrl,
    '--ConnectionStrings:DefaultConnection', "Data Source=$database"
)

if (-not $Setup) {
    Write-Host "Using local database: $database"
    & dotnet run --project $project --no-launch-profile -- @arguments
    if ($LASTEXITCODE -ne 0) {
        throw 'API stopped with an error. If this is your first run, run this script with -Setup first.'
    }
    return
}

$setupKey = New-LocalSecret
$previousSetupKey = $env:InitialSetup__Key
$stdout = [IO.Path]::GetTempFileName()
$stderr = [IO.Path]::GetTempFileName()
$process = $null
try {
    $env:InitialSetup__Key = $setupKey
    $dll = Join-Path $apiDirectory 'bin\Debug\net10.0\ITPE3200.Api.dll'
    $commandArguments = @(
        "`"$dll`"",
        '--environment Development',
        "--urls $baseUrl",
        "--ConnectionStrings:DefaultConnection `"Data Source=$database`""
    )
    $process = Start-Process dotnet -ArgumentList $commandArguments -WorkingDirectory $apiDirectory `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru

    $status = $null
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    while ([DateTime]::UtcNow -lt $deadline) {
        if ($process.HasExited) {
            throw "API exited during startup.`n$(Get-Content $stderr -Raw)`n$(Get-Content $stdout -Raw)"
        }
        try {
            $status = Invoke-RestMethod "$baseUrl/api/setup" -TimeoutSec 2
            break
        }
        catch [System.Net.WebException] {
            if ($_.Exception.Response) {
                throw
            }
            Start-Sleep -Milliseconds 500
        }
    }
    if ($null -eq $status) {
        throw "API did not become ready within 60 seconds.`n$(Get-Content $stderr -Raw)"
    }

    $null = Invoke-RestMethod "$baseUrl/openapi/v1.json" -TimeoutSec 10
    if ($status.available) {
        $password = New-LocalSecret
        $email = 'admin@example.test'
        $body = @{
            email = $email
            password = $password
            confirmPassword = $password
            setupKey = $setupKey
        } | ConvertTo-Json
        $created = Invoke-WebRequest "$baseUrl/api/setup" -Method Post -ContentType 'application/json' `
            -Body $body -UseBasicParsing -TimeoutSec 10
        if ($created.StatusCode -ne 204) {
            throw "Unexpected administrator setup status: $($created.StatusCode)."
        }
        Write-Host "New local administrator: $email"
        Write-Host "Password (save privately; do not commit): $password"

        $loginBody = @{ email = $email; password = $password } | ConvertTo-Json
        $login = Invoke-RestMethod "$baseUrl/api/auth/login" -Method Post -ContentType 'application/json' `
            -Body $loginBody -TimeoutSec 10
        if (-not $login.token -or $login.user.roles -notcontains 'Admin') {
            throw 'Administrator login verification failed.'
        }
        $headers = @{ Authorization = "Bearer $($login.token)" }
        $null = Invoke-RestMethod "$baseUrl/api/rooms" -Headers $headers -TimeoutSec 10
        $completed = Invoke-RestMethod "$baseUrl/api/setup" -TimeoutSec 10
        if ($completed.available) {
            throw 'Initial administrator setup did not close.'
        }
        Write-Host 'Verified: admin login, protected room list, and closed initial setup.'
    }
    else {
        Write-Host 'This database already has completed setup or existing users. Accounts and passwords were not changed.'
        Write-Host 'Verified: API startup and OpenAPI. Existing account login was not tested.'
    }
    Write-Host "Database: $database"
    Write-Host 'Setup server will now stop. Start the API with make run, or run this script without -Setup.'
}
finally {
    $env:InitialSetup__Key = $previousSetupKey
    if ($null -ne $process -and -not $process.HasExited) {
        Stop-Process -Id $process.Id
        $process.WaitForExit()
    }
    Remove-Item -LiteralPath $stdout, $stderr
}
