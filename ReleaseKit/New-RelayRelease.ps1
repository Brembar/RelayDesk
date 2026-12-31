#requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='Preflight')]
param(
    [Parameter(Mandatory)][string]$BuildFolder,
    [Parameter(Mandatory)][string]$Publisher,
    [Parameter(Mandatory)][string]$ExpectedVersion,
    [Parameter(Mandatory,ParameterSetName='Sign')][switch]$Sign,
    [Parameter(Mandatory,ParameterSetName='Sign')][string]$OutputFolder,
    [Parameter(Mandatory,ParameterSetName='Sign')][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$ReleaseCertificate,
    [Parameter(ParameterSetName='Sign')][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$AuthenticodeCertificate,
    [Parameter(ParameterSetName='Sign')][string]$InstallerPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Run on Windows with PowerShell 7.4 or newer.' }
if ($PSCmdlet.ParameterSetName -eq 'Sign' -and -not $Sign) { throw 'Signing requires -Sign.' }
if ($Publisher -cne $Publisher.Trim() -or $Publisher.Length -gt 96 -or $Publisher -match '[\p{Cc}\p{Cf}]' -or !$Publisher) {
    throw 'Use a publisher of 1 to 96 characters without leading or trailing spaces or control characters.'
}
if ($ExpectedVersion -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z' -or [version]::Parse($ExpectedVersion).ToString() -cne $ExpectedVersion) {
    throw 'ExpectedVersion must be a canonical three-part version, for example 4.0.1.'
}
function Resolve-ReleaseFolder([string]$Folder) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Folder)
    if ($full -notmatch '^[A-Za-z]:\\' -or [IO.DriveInfo]::new([IO.Path]::GetPathRoot($full)).DriveType -ne 'Fixed') {
        throw 'Use a local fixed drive.'
    }
    $info = [IO.DirectoryInfo]::new($full)
    if (!$info.Exists -or !$info.Parent) { throw "Choose an existing folder below the drive root. $Folder" }
    for ($test = $info; $null -ne $test; $test = $test.Parent) {
        if ($test.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Links and junctions are excluded.' }
    }
    return $info.FullName
}
function Read-ReleaseInput([string]$Path) {
    $file = [IO.FileInfo]::new($Path)
    if (!$file.Exists -or $file.Length -le 0 -or $file.Length -gt 32MB -or
        ($file.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Offline))) {
        throw "Expected an ordinary local file between 1 byte and 32 MiB. $Path"
    }
    return $file
}
function Get-ReleaseIdentity([string]$Thumbprint) {
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction Stop
    $now = Get-Date
    if (!$cert.HasPrivateKey -or $now -lt $cert.NotBefore -or $now -ge $cert.NotAfter -or $cert.Thumbprint -ne $Thumbprint) {
        throw 'Select an unexpired current-user certificate with a private key.'
    }
    return $cert
}
function Set-ReleaseAuthenticode([string]$Path, $Identity) {
    $result = Set-AuthenticodeSignature -LiteralPath $Path -Certificate $Identity -HashAlgorithm SHA256 -IncludeChain NotRoot
    $check = Get-AuthenticodeSignature -LiteralPath $Path
    if ($result.Status -ne 'Valid' -or $check.Status -ne 'Valid' -or $check.SignerCertificate.Thumbprint -ne $Identity.Thumbprint) {
        throw "Authenticode verification failed for $Path"
    }
}
$build = Resolve-ReleaseFolder $BuildFolder
$entries = @('RelayDesk.exe','RelayDesk.dll','RelayDesk.runtimeconfig.json','RelayDesk.deps.json')
$inputs = foreach ($name in $entries) { Read-ReleaseInput ([IO.Path]::Combine($build,$name)) }
function Assert-ReleaseVersion([string]$Folder) {
    $assembly = [Reflection.AssemblyName]::GetAssemblyName([IO.Path]::Combine($Folder,'RelayDesk.dll'))
    if ($assembly.Name -cne 'RelayDesk' -or $assembly.Version.ToString(3) -cne $ExpectedVersion) {
        throw "Expected RelayDesk $ExpectedVersion, found $assembly"
    }
}
Assert-ReleaseVersion $build
foreach ($path in $inputs) {
    Write-Host "$($path.Name)  $((Get-FileHash -LiteralPath $path.FullName -Algorithm SHA256).Hash)"
}
if ($InstallerPath -and !$AuthenticodeCertificate) { throw 'InstallerPath requires AuthenticodeCertificate.' }
if ($Sign) {
    $destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFolder)
    $parent = Resolve-ReleaseFolder ([IO.Path]::GetDirectoryName($destination))
    if ([IO.Path]::Exists($destination)) { throw 'Use a new output folder.' }
    $identity = Get-ReleaseIdentity $ReleaseCertificate
    if ($AuthenticodeCertificate) {
        if ($ReleaseCertificate -eq $AuthenticodeCertificate) { throw 'Use separate release and Windows code signing certificates.' }
        $codeIdentity = Get-ReleaseIdentity $AuthenticodeCertificate
        $usages = @($codeIdentity.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.37' } | ForEach-Object { $_.EnhancedKeyUsages | ForEach-Object { $_.Value } })
        if ($usages -notcontains '1.3.6.1.5.5.7.3.3') { throw 'Select a Windows code signing certificate.' }
    }
}

else {
    $parent = [IO.Path]::GetTempPath()
}
$staging = Join-Path $parent ("RelayStage-" + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $staging -ErrorAction Stop
$moved = $false
$key = $null
$publicKey = $null
try {
    $desktop = Join-Path $staging 'Desktop'
    $feed = Join-Path $staging 'Feed'
    $null = [IO.Directory]::CreateDirectory($desktop)
    $null = [IO.Directory]::CreateDirectory($feed)
    foreach ($file in $inputs) {
        [IO.File]::Copy($file.FullName,(Join-Path $desktop $file.Name),$false)
    }
    if ($Sign) {
        $publicKey = [Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPublicKey($identity)
        if (!$publicKey -or $publicKey.ExportParameters($false).Curve.Oid.Value -ne '1.2.840.10045.3.1.7') {
            throw 'The release certificate must have an ECDSA NIST P-256 key.'
        }
        $key = [Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPrivateKey($identity)
        if (!$key) { throw 'The release signing key is unavailable.' }
        if ($AuthenticodeCertificate) {
            if ($InstallerPath) {
                $installer = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallerPath)
                $null = Resolve-ReleaseFolder ([IO.Path]::GetDirectoryName($installer))
                $source = Read-ReleaseInput $installer
                if ($source.Name -ine 'RelayDeskSetup.exe') { throw 'Expected RelayDeskSetup.exe.' }
                $setup = Join-Path $desktop 'RelayDeskSetup.exe'
                [IO.File]::Copy($source.FullName,$setup,$false)
                Set-ReleaseAuthenticode $setup $codeIdentity
            }
            foreach ($name in @('RelayDesk.exe','RelayDesk.dll')) {
                Set-ReleaseAuthenticode (Join-Path $desktop $name) $codeIdentity
            }
        }
    }
    Assert-ReleaseVersion $desktop
    $zipPath = Join-Path $feed 'RelayDesk.zip'
    $zip = [IO.Compression.ZipFile]::Open($zipPath,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $entries) {
            $file = Read-ReleaseInput (Join-Path $desktop $name)
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$name)
        }
    } finally { $zip.Dispose() }
    if ([IO.FileInfo]::new($zipPath).Length -gt 64MB) { throw 'ZIP exceeds the updater limit of 64 MiB.' }
    $read = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        if ($read.Entries.Count -ne 4) { throw 'Expected exactly four ZIP entries.' }
        foreach ($name in $entries) {
            $stream = $read.GetEntry($name).Open()
            try { $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($digest -ne (Get-FileHash -LiteralPath (Join-Path $desktop $name) -Algorithm SHA256).Hash) {
                throw "ZIP verification failed for $name"
            }
        }
    } finally { $read.Dispose() }
    $sha = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    $manifest = [ordered]@{app='RelayDesk';version=$ExpectedVersion;publisher=$Publisher;sha256=$sha}
    $bytes = [Text.Encoding]::UTF8.GetBytes(($manifest | ConvertTo-Json -Compress))
    if ($bytes.Length -gt 8192) { throw 'The release manifest exceeds 8192 bytes.' }
    $json = Join-Path $feed 'release.json'
    [IO.File]::WriteAllBytes($json,$bytes)
    if (!$Sign) {
        Write-Host "Preflight passed for $ExpectedVersion. Package round trip SHA-256 $sha"
        Write-Host 'No signing attempted. Temporary output will be discarded.'
        return
    }
    $algorithm = [Security.Cryptography.HashAlgorithmName]::SHA256
    $format = [Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation
    $signature = $key.SignData($bytes,$algorithm,$format)
    $signaturePath = Join-Path $feed 'release.sig'
    [IO.File]::WriteAllBytes($signaturePath,$signature)
    if ($signature.Length -ne 64 -or !$publicKey.VerifyData([IO.File]::ReadAllBytes($json),[IO.File]::ReadAllBytes($signaturePath),$algorithm,$format)) {
        throw 'Manifest signature verification failed.'
    }
    [IO.File]::WriteAllText((Join-Path $staging 'publisher-public.pem'),$publicKey.ExportSubjectPublicKeyInfoPem(),[Text.UTF8Encoding]::new($false))
    $fingerprint = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($publicKey.ExportSubjectPublicKeyInfo()))
    [IO.Directory]::Move($staging,$destination)
    $moved = $true
    Write-Host "Prepared release $ExpectedVersion in $destination"
    Write-Host "Publisher public key SHA-256  $fingerprint"
    Write-Host "RelayDesk.zip SHA-256  $sha"
    if (!$AuthenticodeCertificate) { Write-Warning 'Windows binaries did not receive Authenticode signatures in this run.' }
} finally {
    if ($null -ne $key) { $key.Dispose() }
    if ($null -ne $publicKey) { $publicKey.Dispose() }
    if (!$moved -and [IO.Directory]::Exists($staging)) {
        $temp = [IO.DirectoryInfo]::new($staging)
        if ($temp.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($parent)) -and
            $temp.Name -match '^RelayStage-[0-9a-f]{32}$' -and !($temp.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            Remove-Item -LiteralPath $temp.FullName -Recurse -Force
        }
    }
}
