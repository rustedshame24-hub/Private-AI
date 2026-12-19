<#
.SYNOPSIS
    Creates infrastructure/.env from env.template and fills every __GENERATE__ with a random secret.
.DESCRIPTION
    Safe to run again: an existing .env is never overwritten.
    Secrets are never printed to the screen.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\init-env.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

function New-Secret {
    # 32 random bytes from the OS cryptographic generator, as 64 hex characters.
    # Hex keeps the value safe inside connection strings and URLs.
    $bytes = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

if (Test-Path -LiteralPath $EnvFile) {
    Write-Host 'infrastructure\.env sudah ada - tidak diubah.' -ForegroundColor Yellow
    Write-Host 'Hapus file itu secara manual hanya jika kamu memang ingin membuat secret baru (database lama tidak akan bisa diakses dengan password baru).'
    return
}

$content   = Get-Content -LiteralPath $EnvTemplate -Raw
$generated = [regex]::Matches($content, '__GENERATE__').Count
$content   = [regex]::Replace($content, '__GENERATE__', { param($match) New-Secret })

# UTF-8 without BOM so docker compose parses the first line correctly.
[System.IO.File]::WriteAllText($EnvFile, $content, (New-Object System.Text.UTF8Encoding $false))

Write-Host "Berhasil membuat infrastructure\.env dengan $generated secret acak." -ForegroundColor Green
Write-Host 'Secret tidak ditampilkan di layar. Buka file .env dengan Notepad jika kamu perlu melihatnya.'
