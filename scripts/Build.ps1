#requires -Version 7.4
<#
.SYNOPSIS
Build RelayDesk, its two Windows helpers and the portable runtime. Run all offline checks.
.EXAMPLE
pwsh -NoProfile -File .\scripts\Build.ps1 -Package
#>
[CmdletBinding()]
param([switch]$Package)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit PowerShell 7.4 or newer on Windows.'
}
$root = Split-Path -LiteralPath $PSScriptRoot
$project = Join-Path $root 'source\RelayDesk.csproj'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
    throw 'The Windows .NET Framework 4.x C# compiler is required for the helpers.'
}
foreach ($tool in 'dotnet.exe', 'git.exe', 'python.exe') {
    if (-not (Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue)) {
        throw "Missing $tool. Install the .NET 11 SDK, Git for Windows and Python 3."
    }
}

$run = Join-Path $root ('artifacts\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$runtime = Join-Path $run 'runtime'
$checks = Join-Path $run 'checks'
$output = Join-Path $run 'compiled'
$feed = Join-Path $run 'local-feed'
New-Item -ItemType Directory -Path $runtime, $checks, $output, $feed | Out-Null
Write-Host "Build folder: $run"

function Build-WindowsHelper([string]$Source, [string]$Target, [string[]]$Extra = @()) {
    $file = Join-Path $runtime $Target
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @Extra "/out:$file" (Join-Path $root $Source)
    if ($LASTEXITCODE -ne 0) { throw "C# compilation failed for $Source." }
}

function Test-WindowsHelper([string]$Target, [string]$Report) {
    $label = [IO.Path]::GetFileNameWithoutExtension($Target)
    $work = New-Item -ItemType Directory -Path (Join-Path $checks $label)
    $log = Join-Path $work.FullName $Report
    $process = Start-Process -FilePath (Join-Path $runtime $Target) -WorkingDirectory $work.FullName -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
    try {
        if (-not $process.WaitForExit(600000)) {
            $process.Kill($true)
            throw "$label timed out after ten minutes."
        }
        if ($process.ExitCode -ne 0) {
            foreach ($name in $Report, 'test-error.txt') {
                $path = Join-Path $work.FullName $name
                if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Tail 15 | Out-Host }
            }
            throw "$label failed with exit code $($process.ExitCode)."
        }
    } finally {
        $process.Dispose()
    }
    $lines = @(Get-Content -LiteralPath $log)
    $count = @($lines -match '^PASS\s').Count
    if ($count -eq 0 -or ($label -ne 'RelayExport' -and $lines[-1] -ne 'Complete')) {
        throw "Incomplete check report at $log."
    }
    Write-Host "$label passed $count checks."
}

# No third-party .NET packages are required. Restore only from the SDK and an empty local feed.
& dotnet.exe build $project --configuration Release --output $output --source $feed --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { throw 'RelayDesk build failed.' }
foreach ($name in 'RelayDesk.exe','RelayDesk.dll','RelayDesk.deps.json','RelayDesk.runtimeconfig.json') {
    Copy-Item -LiteralPath (Join-Path $output $name) -Destination $runtime
}

# Package only known runtime assets. Never recursively copy a developer's working directory.
$assets = @(
    'Bridges\README.md', 'Bridges\Blender\relaydesk_blender.py', 'Bridges\Resolve\RelayDesk.py',
    'Bridges\Office\OBS.lua', 'Bridges\Office\Photoshop.jsx', 'Bridges\Office\README.md',
    'Bridges\Unity\RelayDeskSnapshot.cs', 'Bridges\Unreal\relaydesk_unreal.py',
    'Bridges\VSCode\extension.js', 'Bridges\VSCode\package.json',
    'StudioKit\Example.csv', 'StudioKit\Example.scene.json', 'StudioKit\README.md', 'StudioKit\relaydesk_studio.py',
    'SDK\PluginSDK.md', 'SDK\TeamGuide.md', 'SDK\release-note.json',
    'ReleaseKit\New-RelayRelease.ps1', 'ReleaseKit\README.md'
)
foreach ($name in 'LICENSE', 'NOTICE') {
    if (Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf) { $assets += $name }
}
foreach ($asset in $assets) {
    $target = Join-Path $runtime $asset
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $asset) -Destination $target
}
Copy-Item -LiteralPath (Join-Path $root 'docs\UserGuide.md') -Destination (Join-Path $runtime 'README.md')
Build-WindowsHelper 'setup-source\RelayDeskSetup.cs' 'RelayDeskSetup.exe'
Build-WindowsHelper 'Bridges\Office\RelayExport.cs' 'Bridges\Office\RelayExport.exe' @('/reference:System.Web.Extensions.dll','/reference:Microsoft.CSharp.dll')

Test-WindowsHelper 'RelayDeskSetup.exe' 'setup-results.txt'
Test-WindowsHelper 'Bridges\Office\RelayExport.exe' 'export-tests.txt'
Test-WindowsHelper 'RelayDesk.exe' 'test-results.txt'
& python.exe -B (Join-Path $root 'StudioKit\test_studio.py')
if ($LASTEXITCODE -ne 0) { throw 'StudioKit checks failed.' }
Write-Host "Verified runtime: $runtime"

if ($Package) {
    [xml]$metadata = Get-Content -LiteralPath $project -Raw
    $version = $metadata.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    if ($version -notmatch '^\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?$') { throw 'Unexpected project version.' }
    $zip = Join-Path $run "RelayDesk-$version-Windows-x64.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($runtime, $zip)
    Write-Host "Unsigned package: $zip"
    Write-Host "SHA-256: $((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash)"
}
