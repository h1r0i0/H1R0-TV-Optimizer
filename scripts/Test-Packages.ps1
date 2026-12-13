param([Parameter(Mandatory)][string]$ReleasePath, [switch]$PortableOnly)
$ErrorActionPreference = 'Stop'
$exe = 'H1R0.TV.Optimizer.exe'
$testRoot = Join-Path $env:RUNNER_TEMP ('Проверка H1R0 ' + [guid]::NewGuid().ToString('N'))
$portable = Join-Path $testRoot 'Архив'
$installed = Join-Path $testRoot 'Установленная версия'
if (-not [IO.Path]::IsPathFullyQualified($testRoot)) { throw 'Set RUNNER_TEMP to an absolute writable path.' }

function Wait-ForWindow([string]$Path) {
    $app = Start-Process -FilePath $Path -PassThru
    try {
        $limit = [DateTime]::UtcNow.AddSeconds(35)
        do {
            if ($app.HasExited) { throw "Application exited early: $($app.ExitCode)" }
            $app.Refresh()
            if ($app.MainWindowHandle -ne [IntPtr]::Zero) { return }
            Start-Sleep -Milliseconds 250
        } while ([DateTime]::UtcNow -lt $limit)
        throw 'Application window did not appear.'
    }
    finally {
        if (-not $app.HasExited) {
            if ($app.CloseMainWindow()) { $null = $app.WaitForExit(3000) }
            if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit() }
        }
        $app.Dispose()
    }
}

$zip = Get-ChildItem -LiteralPath $ReleasePath -Filter '*-portable.zip'
Expand-Archive -LiteralPath $zip.FullName -DestinationPath $portable
Wait-ForWindow (Join-Path $portable $exe)
if ($PortableOnly) { return }

$setup = Get-ChildItem -LiteralPath $ReleasePath -Filter '*-setup.exe'
$install = Start-Process -FilePath $setup.FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-', ("/DIR=`"$installed`"")) -WindowStyle Hidden -Wait -PassThru
if ($install.ExitCode) { throw "Install failed: $($install.ExitCode)" }
try { Wait-ForWindow (Join-Path $installed $exe) }
finally {
    $uninstaller = Get-ChildItem -LiteralPath $installed -Filter 'unins*.exe' | Select-Object -First 1
    if (-not $uninstaller) { throw 'Missing uninstaller' }
    $uninstall = Start-Process -FilePath $uninstaller.FullName -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -WindowStyle Hidden -Wait -PassThru
    if ($uninstall.ExitCode -or (Test-Path -LiteralPath (Join-Path $installed $exe))) { throw 'Uninstall failed' }
}
