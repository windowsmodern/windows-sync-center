<#
.SYNOPSIS
    Builds Win32.SyncCenter and the demo application.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -FileVersion 1.0.0.0
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [string] $FileVersion = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild `
            -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($found) { return $found }
    }

    $command = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    throw 'MSBuild was not found.'
}

$msbuild = Find-MSBuild
Write-Host "MSBuild: $msbuild"

$msbuildArgs = @(
    (Join-Path $root 'Win32.SyncCenter.sln'),
    '/t:Rebuild',
    "/p:Configuration=$Configuration",
    '/p:Platform=Any CPU',
    '/v:minimal'
)
if ($FileVersion) {
    $msbuildArgs += "/p:FileVersion=$FileVersion"
}
& $msbuild @msbuildArgs

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

Write-Host "Built: $(Join-Path $root "src\Win32.SyncCenter\bin\$Configuration\Win32.SyncCenter.dll")"
Write-Host "Built: $(Join-Path $root "src\Win32.SyncCenter.Demo\bin\$Configuration\Win32.SyncCenter.Demo.exe")"
