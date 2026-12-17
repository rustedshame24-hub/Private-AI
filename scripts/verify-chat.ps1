<#
.SYNOPSIS
    Checks the Phase 2 acceptance criteria against the running chat API and UI.
.DESCRIPTION
    Talks to the real API, PostgreSQL and local model - nothing is faked:
    health, models, input validation, CORS, a new message with a streamed reply,
    the reply read back from the database, a follow-up the model can only answer
    from the saved history, the history list, the chat UI, and deleting the test
    conversation again. Needs the API (and, for one check, the UI) running.

    To prove history survives an API restart, run it twice:
      1. verify-chat.ps1 -Keep                      (prints the conversation id)
      2. restart the API
      3. verify-chat.ps1 -ResumeConversation <id>   (continues it, then deletes it)
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1 -Model llama3.2:3b-instruct-q4_K_M
#>
[CmdletBinding()]
param(
    [string]$ApiUrl = 'http://localhost:5080',
    [string]$WebUrl = 'http://localhost:3000',
    # Model to chat with; empty means the API's default model.
    [string]$Model,
    # Keep the test conversation (to check it again after restarting the API).
    [switch]$Keep,
    # Id printed by an earlier run with -Keep: continue that conversation instead of starting one.
    [string]$ResumeConversation
)
. "$PSScriptRoot\_common.ps1"
Add-Type -AssemblyName System.Net.Http

# A fact the model cannot guess, so recalling it proves the saved history reached the model.
$FactMessage    = 'Nama kucing saya Belang. Balas singkat saja.'
$RecallQuestion = 'Siapa nama kucing saya? Jawab dengan satu kata.'
$ExpectedWord   = 'Belang'
$OtherOrigin    = 'http://situs-lain.contoh'
$MaxListLimit   = 200   # largest page GET /api/conversations allows

$http         = [System.Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromMinutes(10)   # the first reply includes loading the model
$state        = @{}                           # values passed from one check to the next
$results      = New-Object System.Collections.Generic.List[object]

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

function Get-State {
    param([string]$Key)
    if (-not $state.ContainsKey($Key)) { throw 'dilewati, karena pemeriksaan sebelumnya gagal' }
    return $state[$Key]
}

function Invoke-Http {
    # Sends one request and returns status, headers and body (UTF-8). 4xx/5xx are returned, not thrown.
    param([string]$Method, [string]$Url, $Body, [hashtable]$Headers = @{})
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), $Url)
    foreach ($name in $Headers.Keys) { [void]$request.Headers.TryAddWithoutValidation($name, $Headers[$name]) }
    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 5 -Compress
        $request.Content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
    }
    try {
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
    }
    catch {
        throw "tidak bisa menghubungi $Url ($($_.Exception.GetBaseException().Message))"
    }
    $headersOut = @{}
    foreach ($header in @($response.Headers) + @($response.Content.Headers)) { $headersOut[$header.Key] = @($header.Value) -join ', ' }
    $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    return [pscustomobject]@{
        Status  = [int]$response.StatusCode
        Headers = $headersOut
        Text    = [Text.Encoding]::UTF8.GetString($bytes)
    }
}

function Invoke-Api {
    param([string]$Method, [string]$Path, $Body, [hashtable]$Headers = @{})
    return Invoke-Http $Method "$ApiUrl$Path" $Body $Headers
}

function Get-Json {
    param($Response, [int]$ExpectedStatus = 200)
    if ($Response.Status -ne $ExpectedStatus) { throw "HTTP $($Response.Status), seharusnya $ExpectedStatus. Isi: $($Response.Text)" }
    # Windows PowerShell 5.1 emits a JSON array as ONE object; returning the variable unrolls it.
    $parsed = $Response.Text | ConvertFrom-Json
    return $parsed
}

function Test-HasProperty {
    param($Object, [string]$Name)
    return $null -ne $Object -and $null -ne $Object.PSObject.Properties[$Name]
}

function Get-ConversationCount {
    $list = @(Get-Json (Invoke-Api GET "/api/conversations?limit=$MaxListLimit"))
    if ($list.Count -ge $MaxListLimit) { throw "ada $MaxListLimit+ percakapan, jumlahnya tidak bisa dibandingkan" }
    return $list.Count
}

function ConvertFrom-Sse {
    # Splits a Server-Sent Events body into events: { Name; Data (parsed JSON) }.
    param([string]$Text)
    foreach ($block in (($Text -replace "`r`n", "`n") -split "`n`n")) {
        $name = 'message'
        $data = New-Object System.Collections.Generic.List[string]
        foreach ($line in $block -split "`n") {
            if ($line -match '^event: ?(.*)$') { $name = $Matches[1] }
            elseif ($line -match '^data: ?(.*)$') { $data.Add($Matches[1]) }
        }
        if ($data.Count -gt 0) {
            [pscustomobject]@{ Name = $name; Data = (($data -join "`n") | ConvertFrom-Json) }
        }
    }
}

function Send-ChatMessage {
    # POST /api/chat, read the whole stream, and check its shape: conversation, delta..., done.
    param([string]$Message, [string]$ConversationId)
    $body = @{ message = $Message; model = (Get-State 'Model') }
    if ($ConversationId) { $body.conversationId = $ConversationId }

    $response = Invoke-Api POST '/api/chat' $body
    if ($response.Status -ne 200) { throw "HTTP $($response.Status): $($response.Text)" }
    if ($response.Headers['Content-Type'] -notlike 'text/event-stream*') { throw "Content-Type '$($response.Headers['Content-Type'])', seharusnya text/event-stream" }

    $events  = @(ConvertFrom-Sse $response.Text)
    $failure = $events | Where-Object { $_.Name -eq 'error' } | Select-Object -First 1
    if ($failure) { throw "model gagal menjawab: $($failure.Data.code) - $($failure.Data.message)" }
    if ($events.Count -lt 3) { throw "hanya $($events.Count) event diterima" }
    if ($events[0].Name -ne 'conversation') { throw "event pertama '$($events[0].Name)', seharusnya 'conversation'" }
    if ($events[-1].Name -ne 'done') { throw "event terakhir '$($events[-1].Name)', seharusnya 'done'" }

    $deltas   = @($events | Where-Object { $_.Name -eq 'delta' })
    $streamed = -join ($deltas | ForEach-Object { $_.Data.text })
    $done     = $events[-1].Data
    if ($deltas.Count -lt 1) { throw 'tidak ada potongan jawaban (delta)' }
    if ($streamed -ne $done.content) { throw 'gabungan potongan berbeda dari jawaban akhir' }

    return [pscustomobject]@{
        ConversationId = [string]$events[0].Data.conversationId
        Title          = $events[0].Data.title
        Pieces         = $deltas.Count
        Reply          = $done.content
        Model          = $done.model
        Speed          = $done.stats.tokensPerSecond
    }
}

function Format-Snippet {
    param([string]$Text, [int]$MaxLength = 50)
    $oneLine = ($Text -replace '\s+', ' ').Trim()
    if ($oneLine.Length -le $MaxLength) { return "`"$oneLine`"" }
    return "`"$($oneLine.Substring(0, $MaxLength))...`""
}

Write-Host "`nMemeriksa aplikasi chat Private AI di $ApiUrl ...`n" -ForegroundColor Cyan

Test-Check 'API sehat (Ollama dan PostgreSQL terhubung)' {
    $response = Invoke-Api GET '/health'
    if ($response.Status -ne 200 -or $response.Text -ne 'Healthy') { throw "HTTP $($response.Status) '$($response.Text)'. Cek: docker compose ps" }
    'Healthy'
}

Test-Check 'Daftar model tersedia, model uji diizinkan' {
    $models  = Get-Json (Invoke-Api GET '/api/models')
    $allowed = @($models.allowedModels)
    $chosen  = if ($Model) { $Model } else { $models.defaultModel }
    if ($allowed -notcontains $chosen) { throw "model '$chosen' tidak ada di daftar: $($allowed -join ', ')" }
    $state.Model = $chosen
    "$($allowed.Count) model, default $($models.defaultModel); dipakai: $chosen"
}

Test-Check 'Input tidak valid ditolak (400) dan tidak disimpan' {
    $before  = Get-ConversationCount
    $empty   = Get-Json (Invoke-Api POST '/api/chat' @{ message = '   ' }) 400
    $unknown = Get-Json (Invoke-Api POST '/api/chat' @{ message = 'Halo'; model = 'model-yang-tidak-ada' }) 400
    if (-not (Test-HasProperty $empty.errors 'message')) { throw 'pesan kosong tidak ditolak dengan error di field "message"' }
    if (-not (Test-HasProperty $unknown.errors 'model')) { throw 'model tak dikenal tidak ditolak dengan error di field "model"' }
    $after = Get-ConversationCount
    if ($after -ne $before) { throw "jumlah percakapan berubah dari $before menjadi $after" }
    "pesan kosong -> errors.message; model tak dikenal -> errors.model; jumlah percakapan tetap $after"
}

Test-Check "Browser hanya mengizinkan UI chat ($WebUrl) memanggil API (CORS)" {
    $preflight = @{ 'Access-Control-Request-Method' = 'POST'; 'Access-Control-Request-Headers' = 'content-type' }
    $fromUi    = Invoke-Api OPTIONS '/api/chat' -Headers ($preflight + @{ Origin = $WebUrl })
    $fromOther = Invoke-Api OPTIONS '/api/chat' -Headers ($preflight + @{ Origin = $OtherOrigin })
    if ($fromUi.Headers['Access-Control-Allow-Origin'] -ne $WebUrl) { throw "UI chat tidak diizinkan (Access-Control-Allow-Origin: '$($fromUi.Headers['Access-Control-Allow-Origin'])')" }
    if ($fromOther.Headers.ContainsKey('Access-Control-Allow-Origin')) { throw "$OtherOrigin ikut diizinkan!" }
    "UI chat diizinkan; $OtherOrigin ditolak"
}

if ($ResumeConversation) {
    Test-Check 'Percakapan lama masih tersimpan (setelah API di-restart)' {
        $conversation = Get-Json (Invoke-Api GET "/api/conversations/$ResumeConversation")
        $messages     = @($conversation.messages)
        if (-not ($messages | Where-Object { $_.content -eq $FactMessage })) { throw 'pesan awal tidak ditemukan; pakai id dari run dengan -Keep' }
        $state.ConversationId = $ResumeConversation
        $state.MessageCount   = $messages.Count
        "$($messages.Count) pesan, dibuat $($conversation.createdAt)"
    }
}
else {
    Test-Check 'Kirim pesan baru: model lokal menjawab, jawaban mengalir' {
        $reply = Send-ChatMessage $FactMessage
        $state.ConversationId = $reply.ConversationId
        $state.FirstReply     = $reply.Reply
        "$($reply.Pieces) potongan, $($reply.Speed) token/detik, $($reply.Model): $(Format-Snippet $reply.Reply)"
    }

    Test-Check 'Pertanyaan dan jawaban tersimpan di PostgreSQL' {
        $id           = Get-State 'ConversationId'
        $conversation = Get-Json (Invoke-Api GET "/api/conversations/$id")
        $messages     = @($conversation.messages)
        if ($messages.Count -ne 2) { throw "$($messages.Count) pesan tersimpan, seharusnya 2" }
        if ($messages[0].role -ne 'user' -or $messages[0].content -ne $FactMessage) { throw 'pesan pertama bukan pertanyaan yang dikirim' }
        if ($messages[1].role -ne 'assistant' -or $messages[1].content -ne (Get-State 'FirstReply')) { throw 'jawaban tersimpan berbeda dari yang dialirkan' }
        $state.MessageCount = 2
        "judul `"$($conversation.title)`", 2 pesan (user + assistant)"
    }
}

Test-Check 'Percakapan bisa dilanjutkan: model ingat isi pesan sebelumnya' {
    $id    = Get-State 'ConversationId'
    $count = Get-State 'MessageCount'
    $reply = Send-ChatMessage $RecallQuestion $id
    if ($reply.ConversationId -ne $id) { throw "jawaban masuk ke percakapan lain ($($reply.ConversationId))" }
    if ($reply.Reply -notmatch $ExpectedWord) { throw "model tidak menyebut '$ExpectedWord': $(Format-Snippet $reply.Reply 80)" }
    $saved = @((Get-Json (Invoke-Api GET "/api/conversations/$id")).messages).Count
    if ($saved -ne $count + 2) { throw "$saved pesan tersimpan, seharusnya $($count + 2)" }
    "jawaban $(Format-Snippet $reply.Reply); $saved pesan tersimpan"
}

Test-Check 'Percakapan muncul di daftar riwayat' {
    $id   = Get-State 'ConversationId'
    $list = @(Get-Json (Invoke-Api GET "/api/conversations?limit=$MaxListLimit"))
    if (-not ($list | Where-Object { [string]$_.id -eq $id })) { throw 'tidak ada di GET /api/conversations' }
    "$($list.Count) percakapan di riwayat"
}

Test-Check "UI chat bisa dibuka di $WebUrl" {
    $page = Invoke-Http GET $WebUrl
    if ($page.Status -ne 200) { throw "HTTP $($page.Status)" }
    if ($page.Text -notmatch '<title>Private AI</title>') { throw 'halaman terbuka, tapi bukan UI Private AI' }
    'HTTP 200, judul "Private AI"'
}

if ($Keep) {
    if ($state.ContainsKey('ConversationId')) {
        Write-Host "`nPercakapan uji TIDAK dihapus. Restart API, lalu jalankan:" -ForegroundColor Yellow
        Write-Host "  powershell -ExecutionPolicy Bypass -File scripts\verify-chat.ps1 -ResumeConversation $($state.ConversationId)" -ForegroundColor Yellow
    }
}
else {
    Test-Check 'Percakapan uji bisa dihapus' {
        $id      = Get-State 'ConversationId'
        $deleted = Invoke-Api DELETE "/api/conversations/$id"
        if ($deleted.Status -ne 204) { throw "DELETE: HTTP $($deleted.Status), seharusnya 204" }
        $after = Invoke-Api GET "/api/conversations/$id"
        if ($after.Status -ne 404) { throw "setelah dihapus: HTTP $($after.Status), seharusnya 404" }
        'DELETE 204, lalu GET 404'
    }
}

$http.Dispose()
Write-Host ''
$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Hasil -eq 'GAGAL' }).Count
if ($failed -gt 0) {
    Write-Host "$failed pemeriksaan GAGAL. Lihat kolom Detail dan bagian Troubleshooting di steps\step15-verify-phase2\README.md" -ForegroundColor Red
    exit 1
}
Write-Host "Semua $($results.Count) pemeriksaan LULUS." -ForegroundColor Green
