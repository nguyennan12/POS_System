param(
    [string]$ApiBaseUrl = 'https://pos-system-ngxx.onrender.com/',
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.1',
    [string]$CompilerPath
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $CompilerPath) {
    $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compilerCommand) { $CompilerPath = $compilerCommand.Source }
    else {
        $candidates = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe"
        )
        $CompilerPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
}
if (-not $CompilerPath -or -not (Test-Path -LiteralPath $CompilerPath)) {
    throw 'Install Inno Setup or provide -CompilerPath pointing to ISCC.exe.'
}
# Always publish first so a new installer cannot silently package an old executable.
& (Join-Path $PSScriptRoot 'Publish-Desktop.ps1') -ApiBaseUrl $ApiBaseUrl -Version $Version
& $CompilerPath "/DAppVersion=$Version" (Join-Path $repoRoot 'packaging/POS.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$outputDirectory = Join-Path $repoRoot 'artifacts/installer'
$installer = Get-Item -LiteralPath (Join-Path $outputDirectory 'POS-Setup.exe')
$checksum = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText((Join-Path $outputDirectory 'SHA256SUMS.txt'), "$checksum  POS-Setup.exe`n", [System.Text.UTF8Encoding]::new($false))
$metadata = [ordered]@{ version=$Version; filename=$installer.Name; bytes=$installer.Length; sha256=$checksum; apiBaseUrl=$ApiBaseUrl }
$metadata | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputDirectory 'release-manifest.json') -Encoding utf8
Write-Host "OraPos $Version installer ready: $($installer.FullName)"
