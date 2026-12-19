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

# The settings that all programs use. Compression makes each file approximately half the size.
$common = @('-c', 'Release', '-r', $Rid, '--self-contained',
    '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=embedded',
    '-o', $Output) + $properties

# WPF does not support trimming. hvrun.exe goes next to the application.
# The DHCP service of the Virtual Network Editor has no UI, so it can be trimmed.
$projects = @(
    @{ Path = 'src/HyperVmware'; Extra = @('-p:IncludeNativeLibrariesForSelfExtract=true') },
    @{ Path = 'src/HyperVmware.Cli'; Extra = @('-p:IncludeNativeLibrariesForSelfExtract=true') },
    @{ Path = 'src/HyperVmware.DhcpService'; Extra = @('-p:PublishTrimmed=true') }
)

foreach ($project in $projects) {
    dotnet publish $project.Path @common @($project.Extra)
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
