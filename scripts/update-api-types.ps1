<#
.SYNOPSIS
  Makes the web app's types from the API: frontend/private-ai-web/openapi.json and src/lib/api-schema.ts.
.DESCRIPTION
  Run it after a change to a contract in backend/src/PrivateAI.API, and look at what changed in openapi.json: removing or
  renaming something there breaks whoever uses the API. Two tests fail while the files are behind: OpenApiDocumentTests and
  api-schema.test.ts. Needs no database, no Docker and no model.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tests = Join-Path $root 'backend/tests/PrivateAI.IntegrationTests'

dotnet build $tests --nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }

$env:PRIVATEAI_WRITE_OPENAPI = '1'
try {
    & (Join-Path $tests 'bin/Debug/net10.0/PrivateAI.IntegrationTests.exe') -noLogo -class PrivateAI.IntegrationTests.Api.OpenApiDocumentTests
    if ($LASTEXITCODE -ne 0) { throw 'The OpenAPI document could not be written, or says too little. See the failed test above.' }
}
finally {
    Remove-Item Env:PRIVATEAI_WRITE_OPENAPI
}

Push-Location (Join-Path $root 'frontend/private-ai-web')
try {
    npm run --silent api-types
    if ($LASTEXITCODE -ne 0) { throw 'The types could not be made.' }
}
finally {
    Pop-Location
}

git -C $root status --short -- frontend/private-ai-web/openapi.json frontend/private-ai-web/src/lib/api-schema.ts
