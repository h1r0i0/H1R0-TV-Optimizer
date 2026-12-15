# Read-only baseline; Windows PowerShell 5.1+.
param(
    [string]$Adb = "adb.exe",
    [string]$Serial = "",
    [string]$Output = (Join-Path (Get-Location) "MiBox-baseline.txt")
)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command $Adb -ErrorAction SilentlyContinue)) {
    throw "ADB not found. Pass -Adb with the path to official platform-tools adb.exe."
}
$devices = @(& $Adb devices)
if ($LASTEXITCODE -ne 0) { throw "adb devices failed." }
$ready = @($devices | ForEach-Object {
    if ($_ -match '^(\S+)\s+device\s*$') { $Matches[1] }
})
if (-not $Serial) {
    if ($ready.Count -ne 1) { throw "Exactly one authorized device required, or pass -Serial." }
    $Serial = $ready[0]
}
if ($ready -notcontains $Serial) { throw "Selected device is not authorized." }
if ($Serial -notmatch '^[A-Za-z0-9._:\[\]-]+$') { throw "Invalid device selector." }
$lines = New-Object 'System.Collections.Generic.List[string]'
function Read-Device([string]$Title, [string[]]$Arguments) {
    $lines.Add("=== $Title ===")
    $result = @(& $Adb -s $Serial shell @Arguments)
    if ($LASTEXITCODE -ne 0) { $lines.Add("[unavailable]") }
    else { foreach ($line in $result) { $lines.Add([string]$line) } }
    $lines.Add("")
}
foreach ($prop in @('ro.product.manufacturer','ro.product.model','ro.product.device','ro.build.version.release','ro.build.version.sdk','ro.build.version.security_patch','ro.build.fingerprint','ro.boot.hardware.revision','ro.product.cpu.abilist')) {
    Read-Device $prop @('getprop',$prop)
}
$userResult = @(& $Adb -s $Serial shell am get-current-user)
$user = ($userResult -join '').Trim()
if ($LASTEXITCODE -ne 0 -or $user -notmatch '^\d{1,6}$') {
    throw "Unable to verify current Android user. No report saved."
}
$lines.Add("=== active user ===")
$lines.Add($user)
Read-Device 'memory' @('cat','/proc/meminfo')
Read-Device 'storage' @('df','-k','/data')
Read-Device 'installed packages' @('pm','list','packages','--user',$user)
Read-Device 'enabled packages' @('pm','list','packages','-e','--user',$user)
Read-Device 'disabled packages' @('pm','list','packages','-d','--user',$user)
Read-Device 'current HOME resolution' @('cmd','package','resolve-activity','--brief','--user',$user,'-a','android.intent.action.MAIN','-c','android.intent.category.HOME')
$after = @(& $Adb -s $Serial shell am get-current-user)
if ($LASTEXITCODE -ne 0 -or ($after -join '').Trim() -ne $user) {
    throw "Android user changed during collection. No report saved."
}
$lines | Set-Content -LiteralPath $Output -Encoding UTF8
Write-Host "Local report saved: $Output. Review before sharing; do not upload publicly."
