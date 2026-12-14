param(
    [string]$Dotnet = 'dotnet',
    [Parameter(Mandatory)][string]$Inno,
    [Parameter(Mandatory)][string]$SbomTool,
    [string]$LauncherApk,
    [string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Desktop/Desktop.csproj'
$version = '0.5.0-beta'
$artifacts = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $root 'artifacts' }
$stage = Join-Path $artifacts ('stage-' + [guid]::NewGuid().ToString('N'))
$release = Join-Path $artifacts ('H1R0-TV-Optimizer-' + $version)
$payload = Join-Path $stage 'payload'
New-Item -ItemType Directory -Force $payload, $release | Out-Null

& $Dotnet publish $project -c Release -r win-x64 --self-contained -p:RestoreLockedMode=true -o $payload
if ($LASTEXITCODE) { throw 'dotnet publish failed' }
Copy-Item -LiteralPath (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md') -Destination $payload

if ($LauncherApk) {
    Copy-Item -LiteralPath $LauncherApk -Destination (Join-Path $payload 'H1R0-Launcher.apk')
}

& $SbomTool generate -b $payload -bc (Join-Path $root 'src') -pn 'H1R0 TV Optimizer' -pv $version -ps H1R0 -nsb 'https://github.com/h1r0i0/H1R0-TV-Optimizer' -mi SPDX:2.2
if ($LASTEXITCODE) { throw 'SBOM generation failed' }
$sbom = Join-Path $payload '_manifest/spdx_2.2/manifest.spdx.json'
$sbomName = 'H1R0-TV-Optimizer-' + $version + '-win-x64.spdx.json'
Copy-Item -LiteralPath $sbom -Destination (Join-Path $release $sbomName) -Force

$zipName = 'H1R0-TV-Optimizer-' + $version + '-win-x64-portable.zip'
Compress-Archive -Path (Join-Path $payload '*') -DestinationPath (Join-Path $release $zipName) -Force

& $Inno "/DPayload=$payload" "/O$release" (Join-Path $root 'packaging/setup.iss')
if ($LASTEXITCODE) { throw 'Inno Setup compilation failed' }
$setupName = 'H1R0-TV-Optimizer-' + $version + '-win-x64-setup.exe'
$releaseNames = @($zipName, $setupName, $sbomName)
if ($LauncherApk) {
    $launcherName = "H1R0-Launcher-$version.apk"
    Copy-Item -LiteralPath $LauncherApk -Destination (Join-Path $release $launcherName) -Force
    $releaseNames += $launcherName
}
$checksums = foreach ($name in $releaseNames) {
    $file = Get-FileHash -LiteralPath (Join-Path $release $name) -Algorithm SHA256
    "$($file.Hash.ToLowerInvariant())  $name"
}
$checksums | Set-Content -Encoding ascii -LiteralPath (Join-Path $release 'SHA256SUMS.txt')
Write-Host "Release files: $release"
