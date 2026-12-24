<#
.SYNOPSIS
    Creates one random token and stores it in .NET user-secrets on both sides of the maintenance connector:
    the simulator (Maintenance:ApiToken) and the API (Connectors:maintenance:Token).
.DESCRIPTION
    The token is never printed and never put on a command line (where other programs could see it): it is piped
    to "dotnet user-secrets set" through standard input as JSON. Other user-secrets are kept.
    Safe to run again: both sides get the same new token. Restart the simulator and the API afterwards.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\set-connector-secrets.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

$Simulator = Join-Path $RepoRoot 'simulators\MaintenanceSimulator\src\MaintenanceSimulator'
$Api       = Join-Path $RepoRoot 'backend\src\PrivateAI.API'

# 32 random bytes as 64 hexadecimal characters.
$bytes = New-Object byte[] 32
$random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $random.GetBytes($bytes)
}
finally {
    $random.Dispose()
}
$token = -join ($bytes | ForEach-Object { $_.ToString('x2') })

$targets = @(
    @{ Project = $Simulator; Key = 'Maintenance:ApiToken' },
    @{ Project = $Api;       Key = 'Connectors:maintenance:Token' }
)
foreach ($target in $targets) {
    (@{ $target.Key = $token } | ConvertTo-Json -Compress) | & dotnet user-secrets set --project $target.Project | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet user-secrets set gagal untuk $($target.Project) (exit code $LASTEXITCODE)."
    }
}

Write-Host "Token connector maintenance disimpan di user-secrets simulator ('Maintenance:ApiToken') dan API ('Connectors:maintenance:Token')." -ForegroundColor Green
Write-Host 'Nilainya tidak ditampilkan. Restart simulator dan API supaya token baru terbaca.'
