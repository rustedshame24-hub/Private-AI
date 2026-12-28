<#
.SYNOPSIS
    Creates a random secret for each simulator and stores it in .NET user-secrets on both sides:
    - maintenance: the simulator (Maintenance:ApiToken) and the API (Connectors:maintenance:Token);
    - HR: the simulator (Hr:ApiKey) and the API, for its two connectors (Connectors:attendance:Token and
      Connectors:employees:Token).
.DESCRIPTION
    The secrets are never printed and never put on a command line (where other programs could see them): they are piped
    to "dotnet user-secrets set" through standard input as JSON. Other user-secrets are kept.
    Safe to run again: both sides get the same new secrets. Restart the simulators and the API afterwards.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\set-connector-secrets.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

$Maintenance = Join-Path $RepoRoot 'simulators\MaintenanceSimulator\src\MaintenanceSimulator'
$Hr          = Join-Path $RepoRoot 'simulators\HrSimulator\src\HrSimulator'
$Api         = Join-Path $RepoRoot 'backend\src\PrivateAI.API'

# 32 random bytes as 64 hexadecimal characters.
function New-Secret {
    $bytes = New-Object byte[] 32
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $random.GetBytes($bytes)
    }
    finally {
        $random.Dispose()
    }
    -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

$maintenanceToken = New-Secret
$hrKey = New-Secret
$targets = @(
    @{ Project = $Maintenance; Secrets = @{ 'Maintenance:ApiToken' = $maintenanceToken } },
    @{ Project = $Hr;          Secrets = @{ 'Hr:ApiKey' = $hrKey } },
    @{ Project = $Api;         Secrets = @{
        'Connectors:maintenance:Token' = $maintenanceToken
        'Connectors:attendance:Token'  = $hrKey
        'Connectors:employees:Token'   = $hrKey
    } }
)
foreach ($target in $targets) {
    ($target.Secrets | ConvertTo-Json -Compress) | & dotnet user-secrets set --project $target.Project | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet user-secrets set gagal untuk $($target.Project) (exit code $LASTEXITCODE)."
    }
}

Write-Host "Token maintenance disimpan di user-secrets simulator ('Maintenance:ApiToken') dan API ('Connectors:maintenance:Token')." -ForegroundColor Green
Write-Host "API key HR disimpan di user-secrets simulator ('Hr:ApiKey') dan API ('Connectors:attendance:Token' untuk absensi, 'Connectors:employees:Token' untuk karyawan)." -ForegroundColor Green
Write-Host 'Nilainya tidak ditampilkan. Restart kedua simulator dan API supaya nilai baru terbaca.'
