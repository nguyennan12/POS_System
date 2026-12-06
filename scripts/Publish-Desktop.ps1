param(
    [Parameter(Mandatory = $true)]
    [string]$ApiBaseUrl,
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$apiUri = [Uri]$ApiBaseUrl
if (-not $apiUri.IsAbsoluteUri -or $apiUri.Scheme -ne 'https' -or
    $apiUri.UserInfo -or $apiUri.Query -or $apiUri.Fragment -or $apiUri.AbsolutePath -ne '/') {
    throw 'ApiBaseUrl must be an HTTPS origin, for example https://pos-api.onrender.com/.'
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$publishDirectory = Join-Path $repoRoot 'artifacts/desktop/win-x64'
$project = Join-Path $repoRoot 'src/POS.WinUI/POS.WinUI.csproj'

& dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:PublishTrimmed=false "-p:Version=$Version" -o $publishDirectory
if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed.' }

# Configure the distribution folder without changing the developer's settings.
$settingsPath = Join-Path $publishDirectory 'appsettings.json'
$settings = Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json
$settings.ApiSettings.BaseUrl = $apiUri.AbsoluteUri
$settings.ApiSettings.SignalRHubUrl = [Uri]::new($apiUri, 'hubs/payment').AbsoluteUri
$settings.PrinterSettings.WifiPassword = ''
$settings | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $settingsPath -Encoding utf8

# Remove a stale development settings file left by an older publish.
$developmentSettings = Join-Path $publishDirectory 'appsettings.Development.json'
if (Test-Path -LiteralPath $developmentSettings) {
    Remove-Item -LiteralPath $developmentSettings
}
Write-Host "Desktop $Version published to $publishDirectory"
Write-Host "Installer: ISCC.exe /DAppVersion=$Version $repoRoot\packaging\POS.iss"
