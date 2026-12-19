<#
.SYNOPSIS
    Checks that the Phase 1 infrastructure works end to end.
.DESCRIPTION
    Checks: containers healthy, models downloaded, each chat model answers (with speed),
    the GPU is used, embeddings work, the app can log in to PostgreSQL, Qdrant enforces
    its API key, and the containers can reach each other by name.
    Needs NO internet - run it with Wi-Fi off to prove everything is local.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-infra.ps1
#>
[CmdletBinding()]
param()
. "$PSScriptRoot\_common.ps1"

$config         = Get-DotEnv
$ollamaUrl      = "http://127.0.0.1:$($config['OLLAMA_PORT'])"
$qdrantUrl      = "http://127.0.0.1:$($config['QDRANT_HTTP_PORT'])"
$chatModels     = @($config['OLLAMA_FAST_MODEL'], $config['OLLAMA_CHAT_MODEL']) | Where-Object { $_ }
$embeddingModel = $config['OLLAMA_EMBEDDING_MODEL']
$results        = New-Object System.Collections.Generic.List[object]

function Test-Check {
    param([string]$Name, [scriptblock]$Check)
    Write-Host "- $Name ..." -NoNewline
    try {
        $detail = & $Check
        Write-Host ' LULUS' -ForegroundColor Green
        $results.Add([pscustomobject]@{ Hasil = 'LULUS'; Pemeriksaan = $Name; Detail = "$detail" })
    }
    catch {
        Write-Host ' GAGAL' -ForegroundColor Red
        $results.Add([pscustomobject]@{ Hasil = 'GAGAL'; Pemeriksaan = $Name; Detail = $_.Exception.Message })
    }
}

function Get-HttpStatus {
    param([string]$Uri, [hashtable]$Headers = @{})
    try {
        return [int](Invoke-WebRequest -Uri $Uri -Headers $Headers -UseBasicParsing -TimeoutSec 10).StatusCode
    }
    catch {
        # 4xx/5xx responses arrive as exceptions; return their status code instead.
        $response = $_.Exception.PSObject.Properties['Response']
        if ($response -and $response.Value) { return [int]$response.Value.StatusCode }
        throw
    }
}

function Invoke-Ollama {
    param([string]$Path, [hashtable]$Body)
    $json = $Body | ConvertTo-Json -Depth 5
    return Invoke-RestMethod -Uri "$ollamaUrl$Path" -Method Post -Body $json -ContentType 'application/json' -TimeoutSec 600
}

function ConvertTo-FullModelName {
    param([string]$Model)
    # Ollama adds ":latest" to a model name that has no tag.
    if ($Model -match ':') { return $Model }
    return "${Model}:latest"
}

Write-Host "`nMemeriksa infrastruktur Private AI...`n" -ForegroundColor Cyan

Test-Check 'Semua container berjalan dan sehat (healthy)' {
    $lines    = Invoke-Compose ps --format json
    $services = @($lines | Where-Object { "$_".Trim() } | ForEach-Object { $_ | ConvertFrom-Json } | ForEach-Object { $_ })
    foreach ($name in 'ollama', 'postgres', 'qdrant') {
        $service = $services | Where-Object { $_.Service -eq $name }
        if (-not $service) { throw "container '$name' tidak berjalan" }
        if ($service.Health -ne 'healthy') { throw "container '$name' berstatus '$($service.Health)'" }
    }
    'ollama, postgres, qdrant: healthy'
}

Test-Check 'Semua model AI sudah terunduh' {
    $installed = @((Invoke-RestMethod -Uri "$ollamaUrl/api/tags" -TimeoutSec 10).models | ForEach-Object { $_.name })
    $missing   = @(@($chatModels) + $embeddingModel | Where-Object { $installed -notcontains (ConvertTo-FullModelName $_) })
    if ($missing.Count -gt 0) { throw "belum terunduh: $($missing -join ', ') - jalankan scripts\pull-models.ps1" }
    "$($installed.Count) model terpasang"
}

foreach ($model in $chatModels) {
    Test-Check "Model $model bisa menjawab" {
        $response = Invoke-Ollama '/api/generate' @{
            model   = $model
            prompt  = 'In one short sentence: what is a large language model?'
            stream  = $false
            options = @{ temperature = 0 }
        }
        if (-not $response.response) { throw 'jawaban kosong' }
        $tokensPerSecond = [math]::Round($response.eval_count / ($response.eval_duration / 1e9), 1)
        $loadSeconds     = [math]::Round($response.load_duration / 1e9, 1)
        "$tokensPerSecond token/detik, waktu load model $loadSeconds detik"
    }

    Test-Check "Model $model memakai GPU" {
        $line = Invoke-Compose exec -T ollama ollama ps | Where-Object { $_ -like "$model*" } | Select-Object -First 1
        if (-not $line) { throw "model tidak muncul di 'ollama ps'" }
        if ($line -notmatch '(\d+%/\d+%\s+CPU/GPU|\d+%\s+GPU|\d+%\s+CPU)') { throw "format tidak dikenali: $line" }
        $processor = $Matches[1]
        if ($processor -notmatch 'GPU') { throw "model berjalan 100% di CPU ($processor)" }
        $processor
    }
}

Test-Check "Model embedding $embeddingModel menghasilkan vector" {
    $response   = Invoke-Ollama '/api/embed' @{ model = $embeddingModel; input = 'Private AI keeps data on this computer.' }
    $dimensions = @($response.embeddings[0]).Count
    if ($dimensions -lt 1) { throw 'vector kosong' }
    "$dimensions dimensi"
}

Test-Check 'Aplikasi bisa login ke PostgreSQL (user khusus aplikasi, pakai password)' {
    # Runs inside the container; credentials come from the container's own env vars,
    # so no secret is passed on the command line. -h 127.0.0.1 forces password auth.
    $who = Invoke-Compose exec -T postgres sh -c 'PGPASSWORD=$APP_DB_PASSWORD psql -h 127.0.0.1 -U $APP_DB_USER -d $APP_DB_NAME -tAc ''select current_user'''
    $who = "$who".Trim()
    if ($who -ne $config['APP_DB_USER']) { throw "login sebagai '$who', seharusnya '$($config['APP_DB_USER'])'" }
    "login sebagai $who ke database $($config['APP_DB_NAME'])"
}

Test-Check 'Qdrant siap (ready)' {
    $status = Get-HttpStatus "$qdrantUrl/readyz"
    if ($status -ne 200) { throw "HTTP $status" }
    'HTTP 200'
}

Test-Check 'Qdrant menolak akses TANPA API key' {
    $status = Get-HttpStatus "$qdrantUrl/collections"
    if ($status -ne 401) { throw "seharusnya HTTP 401, didapat $status - API key tidak aktif!" }
    'tanpa key: HTTP 401 (ditolak, sesuai harapan)'
}

Test-Check 'Qdrant menerima akses DENGAN API key' {
    $status = Get-HttpStatus "$qdrantUrl/collections" @{ 'api-key' = $config['QDRANT_API_KEY'] }
    if ($status -ne 200) { throw "HTTP $status" }
    'dengan key: HTTP 200'
}

Test-Check 'Container bisa saling terhubung lewat nama service' {
    Invoke-Compose exec -T postgres bash -c '</dev/tcp/ollama/11434 && </dev/tcp/qdrant/6333' | Out-Null
    Invoke-Compose exec -T qdrant bash -c '</dev/tcp/postgres/5432 && </dev/tcp/ollama/11434' | Out-Null
    'postgres -> ollama, qdrant | qdrant -> postgres, ollama'
}

Write-Host ''
$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Hasil -eq 'GAGAL' }).Count
if ($failed -gt 0) {
    Write-Host "$failed pemeriksaan GAGAL. Lihat kolom Detail dan bagian Troubleshooting di steps\step08-verify-offline\README.md" -ForegroundColor Red
    exit 1
}
Write-Host "Semua $($results.Count) pemeriksaan LULUS." -ForegroundColor Green
