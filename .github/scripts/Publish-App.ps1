<#
.SYNOPSIS
Publishes the application, hvrun.exe and the DHCP service for one runtime into one folder.

.DESCRIPTION
Each program is one self-contained file. The .NET runtime is not necessary on the target computer.
package.yml uses this script for the release files. build.yml uses it for the build artifact of a pull request.

.PARAMETER Rid
The .NET runtime identifier, for example win-x64 or win-arm64.

.PARAMETER Output
The folder that gets the published files.

.PARAMETER Version
The MSBuild Version, for example 1.2.0. Empty keeps VersionPrefix from Directory.Build.props.

.PARAMETER VersionSuffix
The MSBuild VersionSuffix, for example nightly.20261217. Empty gives no suffix.
#>
param(
    [Parameter(Mandatory)] [string] $Rid,
    [Parameter(Mandatory)] [string] $Output,
    [string] $Version = '',
    [string] $VersionSuffix = ''
)

$ErrorActionPreference = 'Stop'

$properties = @()
if ($Version) { $properties += "-p:Version=$Version" }
if ($VersionSuffix) { $properties += "-p:VersionSuffix=$VersionSuffix" }

# The settings that all programs use.
$common = @('-c', 'Release', '-r', $Rid, '--self-contained',
    '-p:PublishSingleFile=true', '-p:DebugType=embedded',
    '-o', $Output) + $properties

# The settings for a program that must start quickly:
# - No compression in the single file. A compressed file must decompress each assembly at each start.
#   The release zip file compresses the program, so the download size stays almost the same.
# - ReadyToRun compiles the code of the program before the release, so that less code is compiled at each start.
$fastStart = @('-p:EnableCompressionInSingleFile=false', '-p:PublishReadyToRun=true', '-p:IncludeNativeLibrariesForSelfExtract=true')

# WPF does not support trimming. hvrun.exe goes next to the application.
# The DHCP service of the Virtual Network Editor has no UI and starts one time, so it is trimmed and compressed.
$projects = @(
    @{ Path = 'src/HyperVmware'; Extra = $fastStart },
    @{ Path = 'src/HyperVmware.Cli'; Extra = $fastStart },
    @{ Path = 'src/HyperVmware.DhcpService'; Extra = @('-p:PublishTrimmed=true', '-p:EnableCompressionInSingleFile=true') }
)

foreach ($project in $projects) {
    dotnet publish $project.Path @common @($project.Extra)
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
