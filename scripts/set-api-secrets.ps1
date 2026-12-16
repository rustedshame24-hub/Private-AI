<#
.SYNOPSIS
    Copies the chat database connection string from infrastructure/.env into .NET user-secrets for the API.
.DESCRIPTION
    The password is never printed and never put on a command line (where other programs could see it):
    the value is piped to "dotnet user-secrets set" through standard input as JSON.
    User-secrets are stored outside the repo (%APPDATA%\Microsoft\UserSecrets) and are only read
    by the API when ASPNETCORE_ENVIRONMENT=Development. Safe to run again: it overwrites the old value.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\set-api-secrets.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

$ApiProject = Join-Path $RepoRoot 'src\PrivateAI.API'
$envValues  = Get-DotEnv

foreach ($name in 'APP_DB_NAME', 'APP_DB_USER', 'APP_DB_PASSWORD') {
    if (-not $envValues.ContainsKey($name) -or [string]::IsNullOrWhiteSpace($envValues[$name])) {
        throw "Nilai $name tidak ada di infrastructure\.env."
    }
}

$port = if ($envValues.ContainsKey('POSTGRES_PORT')) { $envValues['POSTGRES_PORT'] } else { '5432' }

# DbConnectionStringBuilder quotes values correctly even if they contain ';' or '='.
$builder = New-Object System.Data.Common.DbConnectionStringBuilder
$builder['Host']     = '127.0.0.1'
$builder['Port']     = $port
$builder['Database'] = $envValues['APP_DB_NAME']
$builder['Username'] = $envValues['APP_DB_USER']
$builder['Password'] = $envValues['APP_DB_PASSWORD']

$json = @{ 'ConnectionStrings:ChatDb' = $builder.ConnectionString } | ConvertTo-Json -Compress
$json | & dotnet user-secrets set --project $ApiProject | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "dotnet user-secrets set gagal (exit code $LASTEXITCODE)."
}

Write-Host "Connection string 'ChatDb' disimpan ke user-secrets API (database '$($envValues['APP_DB_NAME'])', user '$($envValues['APP_DB_USER'])')." -ForegroundColor Green
Write-Host 'Password tidak ditampilkan. Cek daftar key (tanpa isi) dengan: dotnet user-secrets list --project src\PrivateAI.API | ForEach-Object { ($_ -split "=")[0] }'
