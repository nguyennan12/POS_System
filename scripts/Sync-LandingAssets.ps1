$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& node (Join-Path $PSScriptRoot 'sync-landing-assets.mjs')
if ($LASTEXITCODE -ne 0) { throw 'Landing asset synchronization failed.' }
