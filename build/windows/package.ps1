<#
.SYNOPSIS
Builds the Windows installer (setup.exe) with Inno Setup 7. Self-contained runtime, not a single file.

.EXAMPLE
pwsh build/windows/package.ps1
pwsh build/windows/package.ps1 -Rid win-arm64 -Version 1.2.3 -OutputDir out

.NOTES
Install Inno Setup 7 with: winget install JRSoftware.InnoSetup.7
The version defaults to the one MinVer derives from the git tags.
#>
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Rid = 'win-x64',
    [string]$Version,
    [string]$OutputDir = 'dist',
    [string]$IsccPath
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$project = Join-Path $root 'src/GitWorktreeMonitor.Desktop'

function Find-Iscc {
    $candidates = @(
        $IsccPath,
        $env:ISCC_PATH,
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return (Resolve-Path $candidate).Path
        }
    }
    throw 'Inno Setup 7 (ISCC.exe) was not found. Install it with "winget install JRSoftware.InnoSetup.7", or pass -IsccPath / set ISCC_PATH.'
}

$iscc = Find-Iscc
# ISCC.exe carries no version resource, so read the banner ("Inno Setup 7 Command-Line Compiler").
$banner = (& $iscc '/?' 2>&1 | Select-Object -First 1) -as [string]
if ($banner -notmatch '^Inno Setup 7\b') {
    throw "Inno Setup 7 is required, but '$iscc' reports: $banner"
}

if (-not $Version) {
    $Version = (& dotnet msbuild $project -restore -t:MinVer -getProperty:MinVerVersion | Select-Object -Last 1).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $Version) {
        throw 'Could not determine the version from MinVer.'
    }
}
$Version = $Version.TrimStart('v')

$out = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path (Get-Location) $OutputDir }
New-Item -ItemType Directory -Force -Path $out | Out-Null

$work = Join-Path ([System.IO.Path]::GetTempPath()) "gwm-installer-$([guid]::NewGuid().ToString('N'))"
try {
    $publish = Join-Path $work 'publish'
    Write-Host "Publishing $Rid (self-contained, multi-file) ..."
    & dotnet publish $project -c Release -r $Rid --self-contained -p:PublishSingleFile=false -o $publish
    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet publish failed.'
    }

    Write-Host "Compiling the installer with $iscc ..."
    & $iscc "/DAppVersion=$Version" "/DRid=$Rid" "/DPublishDir=$publish" "/DOutputDir=$out" (Join-Path $PSScriptRoot 'installer.iss')
    if ($LASTEXITCODE -ne 0) {
        throw 'ISCC failed.'
    }
}
finally {
    if (Test-Path $work) {
        Remove-Item -Recurse -Force $work
    }
}

$setup = Get-ChildItem $out -Filter "*-$Rid-setup.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) {
    throw "No *-$Rid-setup.exe was found in '$out' after compiling."
}
Write-Host "Done: $($setup.FullName)"
