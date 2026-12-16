<#
.SYNOPSIS
    Downloads the AI models listed in infrastructure/.env into the Ollama container.
.DESCRIPTION
    Needs internet only once. Models are stored in the "ollama-models" Docker volume,
    so you only run this again when you change models.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\pull-models.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

$config = Get-DotEnv
$models = @('OLLAMA_FAST_MODEL', 'OLLAMA_CHAT_MODEL', 'OLLAMA_EMBEDDING_MODEL') |
    ForEach-Object { $config[$_] } |
    Where-Object { $_ }

# Without a real terminal (e.g. output redirected), "docker compose exec" needs -T.
$execArgs = @('exec')
if ([Console]::IsOutputRedirected -or [Console]::IsInputRedirected) { $execArgs += '-T' }

foreach ($model in $models) {
    Write-Host "`n=== Mengunduh model: $model ===" -ForegroundColor Cyan
    Invoke-Compose @execArgs ollama ollama pull $model
}

Write-Host "`n=== Model yang sudah terpasang ===" -ForegroundColor Cyan
Invoke-Compose @execArgs ollama ollama list
