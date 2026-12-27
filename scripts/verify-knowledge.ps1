<#
.SYNOPSIS
    Checks the Phase 3 acceptance criteria against the running Private AI API.
.DESCRIPTION
    Talks to the real API, PostgreSQL, Qdrant, the embedding model, the chat model and the
    (dummy) HR API - nothing is faked:
      - uploads are guarded (other web sites, unsupported files, the same file twice);
      - a fictional test document is uploaded and processed until it is ready;
      - semantic search finds it;
      - a chat answer from the documents uses its fact and cites it, and the sources are saved;
      - a question the documents cannot answer is acknowledged as not found;
      - attendance questions are answered from the HR API (skip with -SkipAttendance);
      - the knowledge page of the UI opens;
      - everything the script created is deleted again, even when a check fails.

    Needs the API running; the HR API dummy (simulators/HrSimulator/src/HrSimulator) for the attendance checks;
    the UI for one check. Use only on a development machine: the test document is fictional.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-knowledge.ps1 -WebUrl http://localhost:3001 -SkipAttendance
#>
[CmdletBinding()]
param(
    [string]$ApiUrl = 'http://localhost:5080',
    [string]$WebUrl = 'http://localhost:3000',
    # Skip the two attendance checks (when the HR API dummy is not running).
    [switch]$SkipAttendance,
    # How long the test document may take to become ready (the first one loads the embedding model).
    [int]$ProcessingTimeoutSeconds = 300
)
. "$PSScriptRoot\_common.ps1"
Add-Type -AssemblyName System.Net.Http

# A fact no model can guess, so finding it in the answer proves the answer came from the document.
$RunId          = [guid]::NewGuid().ToString()
$TestFileName   = "verifikasi-phase3-$($RunId.Substring(0, 8)).md"
$TestDocument   = @"
# Kebijakan Fasilitas Karyawan (dokumen uji verifikasi, fiktif)

Penggantian biaya kacamata hanya boleh diambil satu kali dalam 24 bulan, dengan kuitansi asli dari optik.

Parkir sepeda tersedia di gedung B lantai dasar, dan dibuka pukul 06.00 sampai 21.00.

Kode uji: $RunId
"@
$KnownQuestion   = 'Berapa bulan sekali penggantian biaya kacamata boleh diambil?'
$ExpectedFact    = '24'
$UnknownQuestion = 'Berapa jumlah kapal selam yang dimiliki perusahaan?'
$NotFoundPattern = 'tidak (ditemukan|ada informasi|ada (di )?(dalam )?dokumen|disebutkan|terdapat|tercantum|dijelaskan|memuat|menemukan|dapat menemukan|tersedia)|not found|not mentioned|do not contain'
$OtherOrigin     = 'http://situs-lain.contoh'

# Attendance in the HR API dummy (fictional): K-001 clocked in late at 08:25 on 2 December 2026.
$AttendanceQuestion = 'Minta data absensi nik K-001 tanggal 2 Desember 2026'
$AttendanceFact     = '08[:.]25'
$NoEmployeeQuestion = 'Tolong cek absensi nik 0098383 tanggal 12 januari 2026'
$NoRecordsPattern   = 'tidak (ada|ditemukan|menemukan|tersedia|tercatat)|not found|no (data|record)'

$MaxDocumentList = 200   # largest page GET /api/knowledge/documents allows
$PollInterval    = 2     # seconds between status checks while the document is processed

$http          = [System.Net.Http.HttpClient]::new()
$http.Timeout  = [TimeSpan]::FromMinutes(10)   # the first answer includes loading the models
$state         = @{}                           # values passed from one check to the next
$conversations = New-Object System.Collections.Generic.List[string]   # created here, deleted at the end
$results       = New-Object System.Collections.Generic.List[object]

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

function Send-Request {
    # Sends one request and returns status, headers and body (UTF-8). 4xx/5xx are returned, not thrown.
    param([System.Net.Http.HttpRequestMessage]$Request, [hashtable]$Headers = @{})
    foreach ($name in $Headers.Keys) { [void]$Request.Headers.TryAddWithoutValidation($name, $Headers[$name]) }
    try {
        $response = $http.SendAsync($Request).GetAwaiter().GetResult()
    }
    catch {
        throw "tidak bisa menghubungi $($Request.RequestUri) ($($_.Exception.GetBaseException().Message))"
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

function Invoke-Http {
    param([string]$Method, [string]$Url, $Body)
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), $Url)
    if ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 5 -Compress
        $request.Content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
    }
    return Send-Request $request
}

function Invoke-Api {
    param([string]$Method, [string]$Path, $Body)
    return Invoke-Http $Method "$ApiUrl$Path" $Body
}

function Send-Document {
    # POST /api/knowledge/documents as a multipart form with the field "file", like the UI does.
    param([string]$FileName, [byte[]]$Bytes, [hashtable]$Headers = @{})
    $file = [System.Net.Http.ByteArrayContent]::new($Bytes)
    $file.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::new('application/octet-stream')
    $form = [System.Net.Http.MultipartFormDataContent]::new()
    $form.Add($file, 'file', $FileName)
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "$ApiUrl/api/knowledge/documents")
    $request.Content = $form
    return Send-Request $request $Headers
}

function Get-Json {
    param($Response, [int]$ExpectedStatus = 200)
    if ($Response.Status -ne $ExpectedStatus) { throw "HTTP $($Response.Status), seharusnya $ExpectedStatus. Isi: $($Response.Text)" }
    # Windows PowerShell 5.1 emits a JSON array as ONE object; returning the variable unrolls it.
    $parsed = $Response.Text | ConvertFrom-Json
    return $parsed
}

function Get-Property {
    # The value of a JSON property, or $null when it is missing (Set-StrictMode forbids reading it directly).
    param($Object, [string]$Name)
    if ($null -eq $Object -or $null -eq $Object.PSObject.Properties[$Name]) { return $null }
    return $Object.$Name
}

function Get-Items {
    # A JSON array as a PowerShell array; @() for null (because @($null) has one element).
    param($Value)
    if ($null -eq $Value) { return , @() }
    return , @($Value)
}

function Get-ProblemCode {
    param($Response)
    try { return [string](Get-Property ($Response.Text | ConvertFrom-Json) 'code') } catch { return '' }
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
    # POST /api/chat with one answer source, read the whole stream, and remember the conversation for clean-up.
    param([string]$Message, [hashtable]$Flags)
    $body     = @{ message = $Message } + $Flags
    $response = Invoke-Api POST '/api/chat' $body
    if ($response.Status -ne 200) { throw "HTTP $($response.Status): $($response.Text)" }

    $events = @(ConvertFrom-Sse $response.Text)
    if ($events.Count -gt 0 -and $events[0].Name -eq 'conversation') { $conversations.Add([string]$events[0].Data.conversationId) }
    $failure = $events | Where-Object { $_.Name -eq 'error' } | Select-Object -First 1
    if ($failure) { throw "model gagal menjawab: $($failure.Data.code) - $($failure.Data.message)" }
    if ($events.Count -lt 3 -or $events[0].Name -ne 'conversation' -or $events[-1].Name -ne 'done') {
        throw "urutan event tidak lengkap: $(($events | ForEach-Object { $_.Name }) -join ', ')"
    }

    $sourcesEvent = $events | Where-Object { $_.Name -eq 'sources' } | Select-Object -First 1
    return [pscustomobject]@{
        ConversationId = [string]$events[0].Data.conversationId
        Reply          = [string]$events[-1].Data.content
        Sources        = if ($sourcesEvent) { Get-Items $sourcesEvent.Data.sources } else { $null }
        ToolCalls      = @($events | Where-Object { $_.Name -eq 'toolCall' } | ForEach-Object { $_.Data })
        Speed          = Get-Property (Get-Property $events[-1].Data 'stats') 'tokensPerSecond'
    }
}

function Find-TestDocument {
    $documents = @(Get-Json (Invoke-Api GET "/api/knowledge/documents?limit=$MaxDocumentList"))
    return $documents | Where-Object { [string]$_.id -eq (Get-State 'DocumentId') } | Select-Object -First 1
}

function Format-Snippet {
    param([string]$Text, [int]$MaxLength = 60)
    $oneLine = ($Text -replace '\s+', ' ').Trim()
    if ($oneLine.Length -le $MaxLength) { return "`"$oneLine`"" }
    return "`"$($oneLine.Substring(0, $MaxLength))...`""
}

function Format-ToolCall {
    param($Call)
    $arguments = Get-Property $Call 'arguments'
    $pairs = if ($arguments) { $arguments.PSObject.Properties | Where-Object { "$($_.Value)" -ne '' } | ForEach-Object { "$($_.Name)=$($_.Value)" } } else { @() }
    return "$($Call.name)($(@($pairs) -join ', ')) -> $($Call.recordCount) catatan"
}

Write-Host "`nMemeriksa knowledge base dan absensi Private AI di $ApiUrl ...`n" -ForegroundColor Cyan
$documentBytes = [Text.Encoding]::UTF8.GetBytes($TestDocument)

try {
    Test-Check 'API sehat (Ollama, PostgreSQL, Qdrant terhubung)' {
        $response = Invoke-Api GET '/health'
        if ($response.Status -ne 200 -or $response.Text -ne 'Healthy') { throw "HTTP $($response.Status) '$($response.Text)'. Cek: docker compose ps" }
        'Healthy'
    }

    Test-Check "Upload dari situs lain ditolak (403, perlindungan CSRF)" {
        $response = Send-Document $TestFileName $documentBytes @{ Origin = $OtherOrigin }
        if ($response.Status -ne 403) { throw "HTTP $($response.Status), seharusnya 403. Isi: $($response.Text)" }
        $code = Get-ProblemCode $response
        if ($code -ne 'OriginNotAllowed') { throw "kode '$code', seharusnya OriginNotAllowed" }
        "Origin $OtherOrigin -> 403 $code"
    }

    Test-Check 'Jenis file yang tidak didukung ditolak (400)' {
        $problem = Get-Json (Send-Document 'data-uji.xlsx' ([Text.Encoding]::UTF8.GetBytes('bukan dokumen'))) 400
        if ($null -eq (Get-Property (Get-Property $problem 'errors') 'file')) { throw 'tidak ditolak dengan error di field "file"' }
        "data-uji.xlsx -> 400: $(Format-Snippet (@($problem.errors.file) -join ' '))"
    }

    Test-Check 'User bisa upload dokumen (202, mulai diproses)' {
        $document = Get-Json (Send-Document $TestFileName $documentBytes) 202
        if ($document.status -ne 'processing') { throw "status '$($document.status)', seharusnya processing" }
        $state.DocumentId = [string]$document.id
        "$TestFileName, $($document.sizeBytes) byte, jenis $($document.kind)"
    }

    Test-Check 'Dokumen selesai diproses (teks, potongan, embedding, Qdrant)' {
        $started  = Get-Date
        $deadline = $started.AddSeconds($ProcessingTimeoutSeconds)
        do {
            $document = Find-TestDocument
            if ($null -eq $document) { throw 'dokumen uji hilang dari daftar' }
            if ($document.status -ne 'processing') { break }
            Start-Sleep -Seconds $PollInterval
        } while ((Get-Date) -lt $deadline)
        if ($document.status -eq 'failed') { throw "gagal diproses: $($document.failureReason)" }
        if ($document.status -ne 'ready') { throw "masih '$($document.status)' setelah $ProcessingTimeoutSeconds detik. Cek model embedding (bge-m3) dan log API" }
        $seconds = [math]::Round(((Get-Date) - $started).TotalSeconds)
        "ready, $($document.chunkCount) potongan, sekitar $seconds detik"
    }

    Test-Check 'File yang sama tidak bisa diupload dua kali (409)' {
        [void](Get-State 'DocumentId')
        $response = Send-Document "salinan-$TestFileName" $documentBytes
        if ($response.Status -ne 409) { throw "HTTP $($response.Status), seharusnya 409. Isi: $($response.Text)" }
        $code = Get-ProblemCode $response
        if ($code -ne 'DuplicateDocument') { throw "kode '$code', seharusnya DuplicateDocument" }
        "nama lain, isi sama -> 409 $code"
    }

    Test-Check 'Pencarian semantik menemukan bagian dokumen uji' {
        $id      = Get-State 'DocumentId'
        $found   = Get-Json (Invoke-Api POST '/api/knowledge/search' @{ query = $KnownQuestion; limit = 4 })
        $hits  = Get-Items $found.results
        if ($hits.Count -eq 0) { throw 'tidak ada hasil' }
        if ([string]$hits[0].documentId -ne $id) { throw "hasil teratas dari '$($hits[0].fileName)', bukan dokumen uji" }
        "hasil teratas dokumen uji, skor $([math]::Round($hits[0].score, 3))"
    }

    Test-Check 'AI menjawab dari dokumen, dengan nomor sumber' {
        $id    = Get-State 'DocumentId'
        $reply = Send-ChatMessage $KnownQuestion @{ useKnowledge = $true }
        $state.KnowledgeConversation = $reply.ConversationId
        if ($null -eq $reply.Sources) { throw 'tidak ada event sources' }
        $mine = @($reply.Sources | Where-Object { [string]$_.documentId -eq $id })
        if ($mine.Count -eq 0) { throw "dokumen uji tidak ada di sumber ($($reply.Sources.Count) sumber)" }
        if ($reply.Reply -notmatch $ExpectedFact) { throw "jawaban tidak memuat '$ExpectedFact': $(Format-Snippet $reply.Reply 120)" }
        if ($reply.Reply -notmatch '\[\d+\]') { throw "jawaban tanpa nomor sumber [n]: $(Format-Snippet $reply.Reply 120)" }
        "$($reply.Sources.Count) sumber (dokumen uji nomor $($mine[0].number)), $($reply.Speed) token/detik: $(Format-Snippet $reply.Reply)"
    }

    Test-Check 'Sumber tersimpan bersama jawaban di riwayat' {
        $id           = Get-State 'KnowledgeConversation'
        $conversation = Get-Json (Invoke-Api GET "/api/conversations/$id")
        $answer       = @($conversation.messages) | Where-Object { $_.role -eq 'assistant' } | Select-Object -Last 1
        $saved        = Get-Items (Get-Property $answer 'sources')
        if (-not ($saved | Where-Object { [string]$_.documentId -eq (Get-State 'DocumentId') })) { throw 'dokumen uji tidak ada di sources jawaban tersimpan' }
        "$($saved.Count) sumber tersimpan"
    }

    Test-Check 'AI mengaku kalau informasinya tidak ada di dokumen' {
        $reply = Send-ChatMessage $UnknownQuestion @{ useKnowledge = $true }
        if ($null -eq $reply.Sources) { throw 'tidak ada event sources' }
        if ($reply.Reply -notmatch $NotFoundPattern) { throw "tidak bilang tidak ditemukan: $(Format-Snippet $reply.Reply 120)" }
        "$($reply.Sources.Count) sumber relevan: $(Format-Snippet $reply.Reply)"
    }

    Test-Check 'Dokumen dan absensi sekaligus ditolak (400)' {
        $problem = Get-Json (Invoke-Api POST '/api/chat' @{ message = 'Halo'; useKnowledge = $true; useAttendance = $true }) 400
        if ($null -eq (Get-Property (Get-Property $problem 'errors') 'useAttendance')) { throw 'tidak ditolak dengan error di field "useAttendance"' }
        'errors.useAttendance'
    }

    if ($SkipAttendance) {
        Write-Host '- Absensi dilewati (-SkipAttendance)' -ForegroundColor Yellow
    }
    else {
        Test-Check 'AI menjawab absensi dari HR API, dan panggilannya terlihat' {
            $reply = Send-ChatMessage $AttendanceQuestion @{ useAttendance = $true }
            $state.AttendanceConversation = $reply.ConversationId
            if ($reply.ToolCalls.Count -eq 0) { throw "model tidak memanggil alat: $(Format-Snippet $reply.Reply 120)" }
            $failed = @($reply.ToolCalls | Where-Object { -not $_.succeeded })
            if ($failed.Count -gt 0) { throw 'HR API gagal dipanggil. Jalankan: dotnet run --project simulators/HrSimulator/src/HrSimulator. Kalau sudah jalan, samakan API key-nya: scripts\set-connector-secrets.ps1' }
            $found = @($reply.ToolCalls | Where-Object { $_.recordCount -gt 0 })
            if ($found.Count -eq 0) { throw "tidak ada catatan: $(($reply.ToolCalls | ForEach-Object { Format-ToolCall $_ }) -join '; ')" }
            if ($reply.Reply -notmatch $AttendanceFact) { throw "jawaban tidak memuat jam masuk 08:25: $(Format-Snippet $reply.Reply 120)" }
            "$(Format-ToolCall $reply.ToolCalls[0]): $(Format-Snippet $reply.Reply)"
        }

        Test-Check 'Panggilan HR tersimpan bersama jawaban di riwayat' {
            $id           = Get-State 'AttendanceConversation'
            $conversation = Get-Json (Invoke-Api GET "/api/conversations/$id")
            $answer       = @($conversation.messages) | Where-Object { $_.role -eq 'assistant' } | Select-Object -Last 1
            $saved        = Get-Items (Get-Property $answer 'toolCalls')
            if ($saved.Count -eq 0) { throw 'toolCalls kosong di jawaban tersimpan' }
            "$($saved.Count) panggilan tersimpan (tanpa isi data HR)"
        }

        Test-Check 'AI mengaku kalau data absensinya tidak ada' {
            $reply = Send-ChatMessage $NoEmployeeQuestion @{ useAttendance = $true }
            if ($reply.ToolCalls.Count -eq 0) { throw "model tidak memanggil alat: $(Format-Snippet $reply.Reply 120)" }
            # "Not available" after a failed call would also match the pattern; only an answered lookup proves it.
            if (@($reply.ToolCalls | Where-Object { -not $_.succeeded }).Count -gt 0) { throw 'HR API gagal dipanggil. Jalankan: dotnet run --project simulators/HrSimulator/src/HrSimulator. Kalau sudah jalan, samakan API key-nya: scripts\set-connector-secrets.ps1' }
            $withRecords = @($reply.ToolCalls | Where-Object { $_.recordCount -gt 0 })
            if ($withRecords.Count -gt 0) { throw "HR mengembalikan catatan: $(Format-ToolCall $withRecords[0])" }
            if ($reply.Reply -notmatch $NoRecordsPattern) { throw "tidak bilang datanya tidak ada: $(Format-Snippet $reply.Reply 120)" }
            "$(Format-ToolCall $reply.ToolCalls[0]): $(Format-Snippet $reply.Reply)"
        }
    }

    Test-Check "Halaman Pengetahuan di UI bisa dibuka ($WebUrl/pengetahuan)" {
        $page = Invoke-Http GET "$WebUrl/pengetahuan"
        if ($page.Status -ne 200) { throw "HTTP $($page.Status)" }
        if ($page.Text -notmatch '<title>Pengetahuan') { throw 'halaman terbuka, tapi bukan halaman Pengetahuan Private AI' }
        'HTTP 200, judul "Pengetahuan"'
    }
}
finally {
    # Runs even after Ctrl+C or a failed check, so no test data stays behind.
    if ($conversations.Count -gt 0) {
        Test-Check "Percakapan uji dihapus ($($conversations.Count))" {
            foreach ($id in $conversations) {
                $deleted = Invoke-Api DELETE "/api/conversations/$id"
                if ($deleted.Status -ne 204) { throw "DELETE $id`: HTTP $($deleted.Status), seharusnya 204" }
            }
            "$($conversations.Count) x DELETE 204"
        }
    }

    if ($state.ContainsKey('DocumentId')) {
        Test-Check 'Dokumen uji dihapus, dan tidak bisa ditemukan lagi' {
            $id      = $state.DocumentId
            $deleted = Invoke-Api DELETE "/api/knowledge/documents/$id"
            if ($deleted.Status -ne 204) { throw "DELETE: HTTP $($deleted.Status), seharusnya 204" }
            if ($null -ne (Find-TestDocument)) { throw 'masih ada di daftar dokumen' }
            $found = Get-Json (Invoke-Api POST '/api/knowledge/search' @{ query = $KnownQuestion; limit = 4 })
            $left    = Get-Items $found.results
            if ($left | Where-Object { [string]$_.documentId -eq $id }) { throw 'potongannya masih ditemukan di Qdrant' }
            'DELETE 204; hilang dari daftar dan dari pencarian'
        }
    }

    $http.Dispose()
}

Write-Host ''
$results | Format-Table -AutoSize -Wrap
$failed = @($results | Where-Object { $_.Hasil -eq 'GAGAL' }).Count
if ($failed -gt 0) {
    Write-Host "$failed pemeriksaan GAGAL. Lihat kolom Detail dan bagian Troubleshooting di steps\step24-verify-phase3\README.md" -ForegroundColor Red
    exit 1
}
Write-Host "Semua $($results.Count) pemeriksaan LULUS." -ForegroundColor Green
