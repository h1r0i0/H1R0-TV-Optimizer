param(
    [Parameter(Mandatory)][string]$InputApk,
    [Parameter(Mandatory)][string]$OutputApk,
    [Parameter(Mandatory)][string]$JavaHome,
    [Parameter(Mandatory)][string]$BuildTools
)

$ErrorActionPreference = 'Stop'
$directory = Join-Path (Split-Path $PSScriptRoot -Parent) '.sdk/tv-owner-key'
$key = Join-Path $directory 'h1r0-tv-owner.p12'
$credential = Join-Path $directory 'password.dpapi'
if ((Test-Path -LiteralPath $key) -ne (Test-Path -LiteralPath $credential)) {
    throw 'Restore the original TV signing key and protected password before signing an update.'
}
$keytool = Join-Path $JavaHome 'bin/keytool.exe'
$signer = Join-Path $BuildTools 'apksigner.bat'
$env:JAVA_HOME = $JavaHome
try {
    if (!(Test-Path -LiteralPath $key)) {
        New-Item -ItemType Directory -Force $directory | Out-Null
        $bytes = New-Object byte[] 32
        $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
        try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
        $env:H1R0_TV_OWNER_KEY = [Convert]::ToBase64String($bytes)
        $argsForKey = @('-genkeypair','-alias','h1r0-tv-owner','-keyalg','RSA','-keysize','3072',
            '-validity','3650','-dname','CN=H1R0 TV Owner','-storetype','PKCS12','-keystore',$key,
            '-storepass:env','H1R0_TV_OWNER_KEY','-noprompt')
        & $keytool @argsForKey
        if ($LASTEXITCODE) { throw 'Unable to create the TV signing key.' }
        ConvertTo-SecureString $env:H1R0_TV_OWNER_KEY -AsPlainText -Force |
            ConvertFrom-SecureString | Set-Content -LiteralPath $credential
    } else {
        $protected = (Get-Content -Raw -LiteralPath $credential).Trim() | ConvertTo-SecureString
        $env:H1R0_TV_OWNER_KEY = [Net.NetworkCredential]::new('', $protected).Password
    }

    $argsForSign = @('sign','--ks',$key,'--ks-key-alias','h1r0-tv-owner',
        '--ks-pass','env:H1R0_TV_OWNER_KEY','--min-sdk-version','28','--out',$OutputApk,$InputApk)
    & $signer @argsForSign
    if ($LASTEXITCODE) { throw 'Signing failed.' }
    & $signer verify --min-sdk-version 28 --print-certs $OutputApk
    if ($LASTEXITCODE) { throw 'Signature verification failed.' }
} finally {
    Remove-Item Env:H1R0_TV_OWNER_KEY -ErrorAction SilentlyContinue
}
