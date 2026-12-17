<#
.SYNOPSIS
    Prepares a Windows guest for Hyper-VMware Unity mode.

.DESCRIPTION
    Unity mode shows the programs of the guest as separate windows on the host desktop. It uses
    RemoteApp over an enhanced Virtual Machine Connection session. This script:
      1. Makes sure that the Windows edition has a Remote Desktop server. Home editions do not have one.
      2. Makes sure that the Remote Desktop Services service is not disabled.
      3. Lets RemoteApp start programs that are not in the RemoteApp allow list.
    The script works with Windows PowerShell 2.0 and later. Run it as administrator.

.PARAMETER Undo
    Removes the RemoteApp permission. The script does not change the service.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File enable-unity.ps1
#>
param(
    [switch]$Undo
)

$ErrorActionPreference = 'Stop'

# The RemoteApp allow list of the Remote Desktop server. fDisabledAllowList = 1 lets each program start.
$AllowListKey = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Terminal Server\TSAppAllowList'

# The Group Policy setting "Allow remote start of unlisted programs".
$PolicyKey = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services'

<#
.SYNOPSIS
    Writes one status line, with a tag and a color for the type of result.
#>
function Write-Status {
    param([string]$Kind, [string]$Text)
    $colors = @{ 'OK' = 'Green'; 'WARN' = 'Yellow'; 'FAIL' = 'Red'; 'INFO' = 'Gray' }
    Write-Host ('  [{0,-4}] {1}' -f $Kind, $Text) -ForegroundColor $colors[$Kind]
}

<#
.SYNOPSIS
    Gives true when the script runs as administrator.
#>
function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

<#
.SYNOPSIS
    Sets a DWORD value. The script makes the key when it does not exist.
#>
function Write-RegistryDword {
    param([string]$Key, [string]$Name, [int]$Value)
    if (-not (Test-Path $Key)) {
        New-Item -Path $Key -Force | Out-Null
    }
    Set-ItemProperty -Path $Key -Name $Name -Value $Value -Type DWord
}

<#
.SYNOPSIS
    Removes a value. The script ignores a value or a key that does not exist.
#>
function Clear-RegistryValue {
    param([string]$Key, [string]$Name)
    if (Test-Path $Key) {
        Remove-ItemProperty -Path $Key -Name $Name -ErrorAction SilentlyContinue
    }
}

Write-Host 'Hyper-VMware Unity mode setup'

if (-not (Test-Administrator)) {
    Write-Status 'FAIL' 'Run this script as administrator.'
    exit 1
}

if ($Undo) {
    Clear-RegistryValue -Key $AllowListKey -Name 'fDisabledAllowList'
    Clear-RegistryValue -Key $PolicyKey -Name 'fAllowUnlistedRemotePrograms'
    Write-Status 'OK' 'RemoteApp starts only the programs of the allow list again.'
    exit 0
}

$os = Get-WmiObject -Class Win32_OperatingSystem
if ($os.Caption -match 'Home') {
    Write-Status 'FAIL' ("{0} has no Remote Desktop server. Unity mode needs Windows Pro, Enterprise, Education or Server." -f $os.Caption)
    exit 2
}
Write-Status 'OK' $os.Caption

$service = Get-WmiObject -Class Win32_Service -Filter "Name='TermService'"
if ($null -eq $service) {
    Write-Status 'FAIL' 'The Remote Desktop Services service (TermService) does not exist.'
    exit 2
}
if ($service.StartMode -eq 'Disabled') {
    Set-Service -Name 'TermService' -StartupType Manual
    Write-Status 'OK' 'Remote Desktop Services: changed from Disabled to Manual.'
}
else {
    Write-Status 'OK' ("Remote Desktop Services: {0}." -f $service.StartMode)
}

Write-RegistryDword -Key $AllowListKey -Name 'fDisabledAllowList' -Value 1
Write-RegistryDword -Key $PolicyKey -Name 'fAllowUnlistedRemotePrograms' -Value 1
Write-Status 'OK' 'RemoteApp can start programs that are not in the allow list.'

Write-Host ''
Write-Status 'INFO' 'Sign out of the guest desktop before you start Unity mode. The guest has one session for each user.'
Write-Status 'INFO' 'In Hyper-V settings, "Allow enhanced session mode" must be on for the host.'
exit 0
