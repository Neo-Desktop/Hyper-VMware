<#
.SYNOPSIS
    Hyper-VMware Guest Additions for Windows.

.DESCRIPTION
    Windows has the Hyper-V integration services in the operating system. Windows Update
    keeps them current. This script:
      1. Makes sure that the computer is a Hyper-V virtual machine.
      2. Shows the integration services version and the host name.
      3. Tells you which update is necessary for older Windows versions.
      4. Enables each integration service that is disabled in the guest.
    The script works with Windows PowerShell 2.0 and later.

    5. On Windows 10, Windows Server 2016 and later: installs the Hyper-VMware agent. The agent maps
       the shared folders as network drives and adds "Hyper-VMware Host" to the Send To menu.

.PARAMETER CheckOnly
    Shows the status only. The script does not change the guest.

.PARAMETER Force
    Continues when the script cannot find Hyper-V.

.PARAMETER Elevated
    Internal. The script sets this switch when it starts itself again as administrator.
#>
param(
    [switch]$CheckOnly,
    [switch]$Force,
    [switch]$Elevated
)

$ErrorActionPreference = 'Stop'

# The folder of this script. $PSScriptRoot does not exist in Windows PowerShell 2.0.
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path

# The integration services of the guest. The host can disable each service in the virtual machine settings.
$IntegrationServices = @(
    @('vmicheartbeat',      'Heartbeat'),
    @('vmickvpexchange',    'Data Exchange'),
    @('vmicshutdown',       'Guest Shutdown'),
    @('vmictimesync',       'Time Synchronization'),
    @('vmicvss',            'Volume Shadow Copy Requestor'),
    @('vmicguestinterface', 'Guest Service Interface'),
    @('vmicrdv',            'Remote Desktop Virtualization'),
    @('vmicvmsession',      'PowerShell Direct')
)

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
    Stops the script with an exit code. In an elevated window, it waits for a key first so that the user can read the result.
#>
function Exit-Script {
    param([int]$Code)
    if ($Elevated) {
        Write-Host ''
        Read-Host 'Push Enter to close this window' | Out-Null
    }
    exit $Code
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
    Gives true when the computer is a Hyper-V virtual machine.
#>
function Test-HyperVGuest {
    $system = Get-WmiObject -Class Win32_ComputerSystem
    return ($system.Manufacturer -eq 'Microsoft Corporation') -and ($system.Model -eq 'Virtual Machine')
}

<#
.SYNOPSIS
    Reads one value from the registry. Gives null when the key or the value does not exist.
#>
function Get-RegistryValue {
    param([string]$Path, [string]$Name)
    $item = Get-ItemProperty -Path $Path -Name $Name -ErrorAction SilentlyContinue
    if ($null -eq $item) { return $null }
    return $item.$Name
}

<#
.SYNOPSIS
    Runs the Microsoft integration services setup for older Windows from the legacy folder of the CD.
    Gives the exit code for the script.
#>
function Invoke-LegacySetup {
    $arch = 'x86'
    if ($env:PROCESSOR_ARCHITECTURE -eq 'AMD64' -or $env:PROCESSOR_ARCHITEW6432 -eq 'AMD64') { $arch = 'amd64' }
    $setup = Join-Path $ScriptDir "legacy\support\$arch\setup.exe"

    if (-not (Test-Path $setup)) {
        Write-Status 'FAIL' 'This CD does not contain the integration services for this Windows version.'
        Write-Status 'INFO' 'Attach C:\Windows\System32\vmguest.iso from a Windows Server 2012 R2 host and run setup.exe.'
        return 3
    }

    Write-Status 'OK' "The integration services for this Windows version are on this CD ($arch)."
    if ($CheckOnly) {
        Write-Status 'INFO' "Run setup.cmd without /check to start $setup."
        return 0
    }

    Write-Status 'INFO' 'Starting the Microsoft integration services setup. Windows restarts when it completes.'
    $process = Start-Process -FilePath $setup -Wait -PassThru
    if ($process.ExitCode -eq 0 -or $process.ExitCode -eq 3010) {
        Write-Status 'OK' 'The integration services setup completed.'
        return 0
    }
    Write-Status 'FAIL' ("The integration services setup stopped with code {0}." -f $process.ExitCode)
    return 1
}

<#
.SYNOPSIS
    Shows the update that a Windows version needs for current integration services. Gives false when Windows is too old.
#>
function Test-WindowsVersion {
    param([Version]$Version)

    if ($Version.Major -lt 6 -or ($Version.Major -eq 6 -and $Version.Minor -eq 0)) {
        Write-Status 'WARN' 'Hyper-V hosts after Windows Server 2012 R2 do not support this Windows version.'
        return $false
    }

    if ($Version.Major -eq 6) {
        # Windows 7, 8, 8.1, Server 2008 R2, 2012 and 2012 R2 get the integration services from Windows Update.
        $hotfix = Get-WmiObject -Class Win32_QuickFixEngineering -Filter "HotFixID='KB3063109'"
        if ($null -ne $hotfix) {
            Write-Status 'OK' 'Update KB3063109 (Hyper-V integration components) is installed.'
        } else {
            Write-Status 'WARN' 'Update KB3063109 (Hyper-V integration components) is not installed.'
            Write-Status 'INFO' 'Install it with Windows Update, or get it from the Microsoft Update Catalog:'
            Write-Status 'INFO' 'https://www.catalog.update.microsoft.com/Search.aspx?q=KB3063109'
        }
        return $true
    }

    Write-Status 'OK' 'The integration services are part of this Windows version. Windows Update keeps them current.'
    return $true
}

<#
.SYNOPSIS
    Shows the state of each integration service. When Apply is set, it enables each service that is disabled.
    Gives the number of services that are not enabled at the end.
#>
function Invoke-IntegrationServiceCheck {
    param([bool]$Apply)

    $problems = 0
    foreach ($entry in $IntegrationServices) {
        $name = $entry[0]
        $label = $entry[1]
        $service = Get-WmiObject -Class Win32_Service -Filter "Name='$name'"
        if ($null -eq $service) {
            Write-Status 'INFO' "$label ($name) is not part of this Windows version."
            continue
        }

        if ($service.StartMode -eq 'Disabled') {
            if (-not $Apply) {
                Write-Status 'WARN' "$label is disabled in the guest."
                $problems++
                continue
            }
            # The integration services are trigger-start services. "Manual" is their default.
            Set-Service -Name $name -StartupType Manual
            Write-Status 'OK' "$label is enabled."
        }

        $service = Get-WmiObject -Class Win32_Service -Filter "Name='$name'"
        if ($service.State -eq 'Running') {
            Write-Status 'OK' "$label is running."
        } else {
            Write-Status 'INFO' "$label is stopped. It starts when the host enables it."
        }
    }
    return $problems
}

<#
.SYNOPSIS
    Installs the Hyper-VMware agent in Program Files and registers the scheduled task that starts it at each sign-in.
    Shows the agent state in check mode. Gives true when the agent is installed.
#>
function Invoke-AgentInstall {
    param([Version]$Version, [bool]$Apply)

    if ($Version.Major -lt 10) {
        Write-Status 'INFO' 'The Hyper-VMware agent needs Windows 10 or Windows Server 2016. Shared folders are not available.'
        return $false
    }

    $taskName = 'Hyper-VMware Agent'
    $target = Join-Path $env:ProgramFiles 'Hyper-VMware\Agent'
    if (-not $Apply) {
        if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
            Write-Status 'OK' 'The Hyper-VMware agent is installed (shared folders, Send To > Hyper-VMware Host).'
            return $true
        }
        Write-Status 'WARN' 'The Hyper-VMware agent is not installed.'
        return $false
    }

    if (-not (Test-Path $target)) { New-Item -ItemType Directory -Path $target | Out-Null }
    Copy-Item -Path (Join-Path $ScriptDir 'agent\*') -Destination $target -Force

    $users = (New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-545').Translate([Security.Principal.NTAccount]).Value
    $action = New-ScheduledTaskAction -Execute (Join-Path $env:SystemRoot 'System32\wscript.exe') `
        -Argument ('"{0}" -Run' -f (Join-Path $target 'HyperVmwareAgent.vbs'))
    $trigger = New-ScheduledTaskTrigger -AtLogOn
    $principal = New-ScheduledTaskPrincipal -GroupId $users -RunLevel Limited
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal `
        -Settings $settings -Description 'Maps the Hyper-VMware shared folders and adds Send To > Hyper-VMware Host.' -Force | Out-Null
    Start-ScheduledTask -TaskName $taskName
    Write-Status 'OK' "The Hyper-VMware agent is installed in $target."
    Write-Status 'INFO' 'Shared folders appear as network drives from Z: down. Sign out and in again if they do not appear.'
    return $true
}

if (-not $CheckOnly -and -not (Test-Administrator)) {
    Write-Host 'Administrator rights are necessary. Starting the script again as administrator...'
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$($MyInvocation.MyCommand.Path)`"", '-Elevated')
    if ($Force) { $arguments += '-Force' }
    try {
        $process = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru
        exit $process.ExitCode
    } catch {
        Write-Host 'The script did not get administrator rights. Run it again with -CheckOnly to see the status only.'
        exit 1
    }
}

Write-Host 'Hyper-VMware Guest Additions for Windows'
if ($CheckOnly) { Write-Host 'Check mode: the script does not change this system.' }
Write-Host ''

if (Test-HyperVGuest) {
    Write-Status 'OK' 'This computer runs on Hyper-V.'
} elseif ($Force) {
    Write-Status 'WARN' 'Hyper-V was not found. The script continues because of -Force.'
} else {
    Write-Status 'FAIL' 'Hyper-V was not found. This CD is for Hyper-V guests only. Use -Force to continue.'
    Exit-Script 2
}

$os = Get-WmiObject -Class Win32_OperatingSystem
Write-Status 'INFO' ("Windows: {0} (version {1})" -f $os.Caption, $os.Version)

$guestKey = 'HKLM:\SOFTWARE\Microsoft\Virtual Machine\Guest\Parameters'
$hostName = Get-RegistryValue $guestKey 'PhysicalHostNameFullyQualified'
if ($hostName) { Write-Status 'INFO' "Host: $hostName" }

$icVersion = Get-RegistryValue 'HKLM:\SOFTWARE\Microsoft\Virtual Machine\Auto' 'IntegrationServicesVersion'
if ($icVersion) { Write-Status 'INFO' "Integration services version: $icVersion" }

if (-not (Test-WindowsVersion ([Version]$os.Version))) {
    Exit-Script (Invoke-LegacySetup)
}

$problems = Invoke-IntegrationServiceCheck (-not $CheckOnly)
Invoke-AgentInstall ([Version]$os.Version) (-not $CheckOnly) | Out-Null

Write-Host ''
if ($problems -eq 0) {
    Write-Host 'The Hyper-VMware Guest Additions are active.'
    Write-Host 'Stopped services start when you enable them in the virtual machine settings on the host.'
    Exit-Script 0
}
Write-Host 'Some integration services are disabled. Run setup.cmd without /check to enable them.'
Exit-Script 1
