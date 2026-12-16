<#
.SYNOPSIS
    Exports corporate TLS-inspection root CA certificates (e.g. Cloudflare WARP Gateway)
    from the Windows certificate store to infrastructure/certs, so containers can trust them.
.DESCRIPTION
    Only PUBLIC certificates are exported, never private keys.
    Needed only on networks that inspect HTTPS. Symptom inside a container:
    "x509: certificate signed by unknown authority".
    Find the right name first with:
      openssl s_client -connect registry.ollama.ai:443 -servername registry.ollama.ai | openssl x509 -noout -issuer
.PARAMETER SubjectPattern
    Regex matched against the certificate subject. Default matches Cloudflare Gateway / WARP.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\export-corporate-ca.ps1 -SubjectPattern 'Zscaler'
#>
[CmdletBinding()]
param(
    [string]$SubjectPattern = 'Gateway CA - Cloudflare'
)
. "$PSScriptRoot\_common.ps1"

$certDir = Join-Path $InfraDir 'certs'
New-Item -ItemType Directory -Path $certDir -Force | Out-Null

$certificates = @(Get-ChildItem Cert:\LocalMachine\Root, Cert:\CurrentUser\Root |
    Where-Object { $_.Subject -match $SubjectPattern } |
    Sort-Object Thumbprint -Unique)

if ($certificates.Count -eq 0) {
    throw "Tidak ada root certificate yang cocok dengan '$SubjectPattern'. Cek nama issuer dengan perintah openssl di bagian .DESCRIPTION script ini."
}

foreach ($certificate in $certificates) {
    # PEM = base64 of the DER bytes between BEGIN/END lines, with LF line endings for Linux.
    $base64 = [Convert]::ToBase64String($certificate.RawData, 'InsertLineBreaks') -replace "`r`n", "`n"
    $pem    = "-----BEGIN CERTIFICATE-----`n$base64`n-----END CERTIFICATE-----`n"
    $file   = Join-Path $certDir ('corporate-ca-{0}.pem' -f $certificate.Thumbprint.Substring(0, 8).ToLower())
    [System.IO.File]::WriteAllText($file, $pem, (New-Object System.Text.UTF8Encoding $false))
    Write-Host "Diekspor: $($certificate.Subject)" -ForegroundColor Green
    Write-Host "     ke : $file (berlaku sampai $($certificate.NotAfter.ToString('yyyy-MM-dd')))"
}

Write-Host "`nRestart Ollama supaya sertifikat terbaca:" -ForegroundColor Cyan
Write-Host '  docker compose -f infrastructure\docker-compose.yml up -d --force-recreate ollama'
