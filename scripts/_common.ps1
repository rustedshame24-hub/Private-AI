# Shared helpers for the Private AI scripts.
# Dot-source it at the top of a script:  . "$PSScriptRoot\_common.ps1"

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot     = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$InfraDir     = Join-Path $RepoRoot 'infrastructure'
$ComposeFile  = Join-Path $InfraDir 'docker-compose.yml'
$EnvFile      = Join-Path $InfraDir '.env'
$EnvTemplate  = Join-Path $InfraDir 'env.template'

function Get-DotEnv {
    # Reads infrastructure/.env into a hashtable. Values are never printed.
    if (-not (Test-Path -LiteralPath $EnvFile)) {
        throw "File infrastructure\.env belum ada. Jalankan dulu: powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1"
    }
    $values = @{}
    foreach ($line in Get-Content -LiteralPath $EnvFile) {
        if ($line -match '^\s*(#|$)' -or $line -notmatch '=') { continue }
        $key, $value = $line -split '=', 2
        $values[$key.Trim()] = $value.Trim()
    }
    return $values
}

function Invoke-Compose {
    # Runs "docker compose" against the project's compose file; throws on failure.
    & docker compose --file $ComposeFile @args
    if ($LASTEXITCODE -ne 0) {
        throw "Perintah 'docker compose $($args -join ' ')' gagal (exit code $LASTEXITCODE)."
    }
}
