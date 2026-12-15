param(
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Keystore
)
$ErrorActionPreference = 'Stop'
if (-not $env:ANDROID_HOME -or -not $env:JAVA_HOME -or -not $env:H1R0_LAUNCHER_KEY_PASSWORD) {
    throw 'Set ANDROID_HOME, JAVA_HOME and H1R0_LAUNCHER_KEY_PASSWORD.'
}
$root = Split-Path -Parent $PSScriptRoot
$jdk = Join-Path $env:JAVA_HOME 'bin'
$tools = Join-Path $env:ANDROID_HOME 'build-tools/36.0.0'
$androidJar = Join-Path $env:ANDROID_HOME 'platforms/android-36/android.jar'
$stage = Join-Path ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Output))) ('apk-stage-' + [guid]::NewGuid().ToString('N'))
$classes = Join-Path $stage 'classes'
$dex = Join-Path $stage 'dex'
$resources = Join-Path $stage 'resources.zip'
$raw = Join-Path $stage 'raw.apk'
$aligned = Join-Path $stage 'aligned.apk'
New-Item -ItemType Directory -Force $classes,$dex | Out-Null

function Invoke-Checked([string]$Program, [string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE) { throw "$Program failed with code $LASTEXITCODE" }
}
function Android-Tool([string]$Name, [string]$WindowsSuffix) {
    if ($IsWindows) { return Join-Path $tools "$Name$WindowsSuffix" }
    return Join-Path $tools $Name
}

function Path-Argument([string]$Path) {
    if ($IsWindows) { return [IO.Path]::GetRelativePath($root, [IO.Path]::GetFullPath($Path)) }
    return $Path
}

Push-Location -LiteralPath $root
try {
    if (-not (Test-Path -LiteralPath $Keystore)) {
        Invoke-Checked (Join-Path $jdk 'keytool') @(
            '-genkeypair','-keystore',(Path-Argument $Keystore),'-storepass:env','H1R0_LAUNCHER_KEY_PASSWORD',
            '-alias','h1r0-launcher','-keyalg','RSA','-keysize','2048','-validity','7300','-dname','CN=H1R0 Launcher'
        )
    }
    Invoke-Checked (Android-Tool 'aapt2' '.exe') @('compile','--dir',(Path-Argument (Join-Path $root 'launcher/res')),'-o',(Path-Argument $resources))
    Invoke-Checked (Android-Tool 'aapt2' '.exe') @('link','-I',(Path-Argument $androidJar),'--manifest',
        (Path-Argument (Join-Path $root 'launcher/AndroidManifest.xml')),'-o',(Path-Argument $raw),(Path-Argument $resources))
    # Run the pure Java memory-budget tests before packaging the Android APK.
    $wallpaperTests = Join-Path $stage 'wallpaper-tests'
    New-Item -ItemType Directory -Force $wallpaperTests | Out-Null
    Invoke-Checked (Join-Path $jdk 'javac') @('-encoding','UTF-8','--release','8','-d',(Path-Argument $wallpaperTests),
        (Path-Argument (Join-Path $root 'launcher/src/org/h1r0/tv/launcher/WallpaperLimits.java')),
        (Path-Argument (Join-Path $root 'launcher/tests/WallpaperLimitsTest.java')))
    Invoke-Checked (Join-Path $jdk 'java') @('-cp',(Path-Argument $wallpaperTests),'org.h1r0.tv.launcher.WallpaperLimitsTest')
    Invoke-Checked (Join-Path $jdk 'javac') @('-encoding','UTF-8','--release','8','-d',(Path-Argument $wallpaperTests),
        (Path-Argument (Join-Path $root 'launcher/src/org/h1r0/tv/launcher/DownloadPolicy.java')),
        (Path-Argument (Join-Path $root 'launcher/tests/DownloadPolicyTest.java')))
    Invoke-Checked (Join-Path $jdk 'java') @('-cp',(Path-Argument $wallpaperTests),'org.h1r0.tv.launcher.DownloadPolicyTest')
    Invoke-Checked (Join-Path $jdk 'javac') @('-encoding','UTF-8','--release','8','-d',(Path-Argument $wallpaperTests),
        (Path-Argument (Join-Path $root 'launcher/src/org/h1r0/tv/launcher/AppOrder.java')),
        (Path-Argument (Join-Path $root 'launcher/tests/AppOrderTest.java')))
    Invoke-Checked (Join-Path $jdk 'java') @('-cp',(Path-Argument $wallpaperTests),'org.h1r0.tv.launcher.AppOrderTest')
    Invoke-Checked (Join-Path $jdk 'javac') @('-encoding','UTF-8','--release','8','-d',(Path-Argument $wallpaperTests),
        (Path-Argument (Join-Path $root 'launcher/src/org/h1r0/tv/launcher/FolderPolicy.java')),
        (Path-Argument (Join-Path $root 'launcher/tests/FolderPolicyTest.java')))
    Invoke-Checked (Join-Path $jdk 'java') @('-cp',(Path-Argument $wallpaperTests),'org.h1r0.tv.launcher.FolderPolicyTest')
    $source = @(Get-ChildItem (Join-Path $root 'launcher/src') -Recurse -Filter '*.java' | ForEach-Object { Path-Argument $_.FullName })
    Invoke-Checked (Join-Path $jdk 'javac') (@('-encoding','UTF-8','--release','8',
        '-classpath',(Path-Argument $androidJar),'-d',(Path-Argument $classes)) + $source)
    $classFiles = @(Get-ChildItem $classes -Recurse -Filter '*.class' | ForEach-Object { Path-Argument $_.FullName })
    Invoke-Checked (Android-Tool 'd8' '.bat') (@('--release','--min-api','26','--lib',(Path-Argument $androidJar),'--output',(Path-Argument $dex)) + $classFiles)
    Invoke-Checked (Join-Path $jdk 'jar') @('uf',(Path-Argument $raw),'-C',(Path-Argument $dex),'classes.dex')
    Invoke-Checked (Android-Tool 'zipalign' '.exe') @('-f','4',(Path-Argument $raw),(Path-Argument $aligned))
    Invoke-Checked (Android-Tool 'apksigner' '.bat') @('sign','--ks',(Path-Argument $Keystore),'--ks-key-alias','h1r0-launcher',
        '--ks-pass','env:H1R0_LAUNCHER_KEY_PASSWORD','--v4-signing-enabled','false','--out',(Path-Argument $Output),(Path-Argument $aligned))
    Invoke-Checked (Android-Tool 'apksigner' '.bat') @('verify','--verbose',(Path-Argument $Output))
    if ((Get-Item -LiteralPath $Output).Length -gt 5MB) { throw 'Launcher APK exceeded 5 MiB.' }
} finally { Pop-Location }
