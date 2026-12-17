<#
.SYNOPSIS
    Hyper-VMware guest agent for Windows.

.DESCRIPTION
    The agent talks to Hyper-VMware on the host over a Hyper-V socket. This channel does not need
    a network. The agent needs Windows 10, Windows Server 2016 or later, because older versions do
    not have Hyper-V sockets.

    -Run        Maps the shared folders of this virtual machine as network drives (from Z: down) and
                keeps them current. The scheduled task "Hyper-VMware Agent" starts this at each sign-in.
                It also adds "Hyper-VMware Host" to the Send To menu of File Explorer.
    -Send       Copies the files and folders in Paths to the host. The host puts them in
                Downloads\Hyper-VMware\<VM name>. The Send To menu uses this.
    -Status     Shows the connection to the host and the shared folders.
    -Uninstall  Removes the drives, the Send To item and, as administrator, the scheduled task.

.PARAMETER Paths
    The files and folders for -Send.
#>
param(
    [switch]$Run,
    [switch]$Send,
    [switch]$Status,
    [switch]$Uninstall,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Paths
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$AgentVersion = '1.0'
$ProtocolVersion = 1
$TaskName = 'Hyper-VMware Agent'
$PollSeconds = 30
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$LogPath = Join-Path $env:LOCALAPPDATA 'Hyper-VMware\agent.log'
$SendToLink = Join-Path ([Environment]::GetFolderPath('SendTo')) 'Hyper-VMware Host.lnk'

# The Hyper-V socket and the line protocol. PowerShell cannot make a socket address of the
# AF_HYPERV family, so this part is C#. The environment variable HVM_AGENT_TCP=HOST:PORT
# connects over TCP instead. The tests use it.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HyperVmware.Agent
{
    /// <summary>The address of a Hyper-V socket (SOCKADDR_HV).</summary>
    public sealed class HvEndPoint : EndPoint
    {
        public const AddressFamily HyperV = (AddressFamily)34;
        private readonly Guid _vmId;
        private readonly Guid _serviceId;

        public HvEndPoint(Guid vmId, Guid serviceId) { _vmId = vmId; _serviceId = serviceId; }

        public override AddressFamily AddressFamily { get { return HyperV; } }

        public override SocketAddress Serialize()
        {
            var address = new SocketAddress(HyperV, 36);
            byte[] vm = _vmId.ToByteArray();
            byte[] service = _serviceId.ToByteArray();
            for (int i = 0; i < 16; i++) { address[4 + i] = vm[i]; address[20 + i] = service[i]; }
            return address;
        }

        public override EndPoint Create(SocketAddress address)
        {
            byte[] vm = new byte[16];
            byte[] service = new byte[16];
            for (int i = 0; i < 16; i++) { vm[i] = address[4 + i]; service[i] = address[20 + i]; }
            return new HvEndPoint(new Guid(vm), new Guid(service));
        }
    }

    /// <summary>One connection to the agent service of the host: JSON lines and raw file data.</summary>
    public sealed class Channel : IDisposable
    {
        /// <summary>HV_GUID_PARENT: the host of this virtual machine.</summary>
        public static readonly Guid Parent = new Guid("a42e7cda-d03f-480c-9cc2-a4de20abb878");

        /// <summary>The service GUID of the Hyper-VMware agent.</summary>
        public static readonly Guid Service = new Guid("48564d57-facb-11e6-bd58-64006a7986d3");

        private readonly Socket _socket;
        private readonly byte[] _buffer = new byte[65536];
        private int _start;
        private int _end;

        private Channel(Socket socket) { _socket = socket; }

        /// <summary>Connects to the host. tcpAddress is HOST:PORT for tests, or null for a Hyper-V socket.</summary>
        public static Channel Open(string tcpAddress, int timeoutMs)
        {
            Socket socket;
            if (!string.IsNullOrEmpty(tcpAddress))
            {
                int colon = tcpAddress.LastIndexOf(':');
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                socket.Connect(tcpAddress.Substring(0, colon), int.Parse(tcpAddress.Substring(colon + 1)));
            }
            else
            {
                socket = new Socket(HvEndPoint.HyperV, SocketType.Stream, (ProtocolType)1);
                socket.Connect(new HvEndPoint(Parent, Service));
            }
            socket.ReceiveTimeout = timeoutMs;
            return new Channel(socket);
        }

        /// <summary>Sends one JSON line and reads the response line.</summary>
        public string Request(string json)
        {
            byte[] line = Encoding.UTF8.GetBytes(json + "\n");
            _socket.Send(line);
            return ReadLine();
        }

        /// <summary>Reads one line. Throws when the host closes the connection.</summary>
        public string ReadLine()
        {
            while (true)
            {
                int index = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
                if (index >= 0)
                {
                    string text = Encoding.UTF8.GetString(_buffer, _start, index - _start);
                    _start = index + 1;
                    return text;
                }
                if (_start > 0)
                {
                    Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
                    _end -= _start;
                    _start = 0;
                }
                if (_end == _buffer.Length) { throw new IOException("The host sent a line that is too long."); }
                int read = _socket.Receive(_buffer, _end, _buffer.Length - _end, SocketFlags.None);
                if (read == 0) { throw new IOException("The host closed the connection."); }
                _end += read;
            }
        }

        /// <summary>Sends the bytes of a file.</summary>
        public void SendFile(string path)
        {
            byte[] block = new byte[131072];
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, block.Length, FileOptions.SequentialScan))
            {
                int read;
                while ((read = file.Read(block, 0, block.Length)) > 0)
                {
                    int sent = 0;
                    while (sent < read) { sent += _socket.Send(block, sent, read - sent, SocketFlags.None); }
                }
            }
        }

        public void Dispose() { _socket.Close(); }
    }
}
'@

<#
.SYNOPSIS
    Writes one line to the agent log. The log starts again when it is larger than 1 MB.
#>
function Write-AgentLog {
    param([string]$Text)
    $folder = Split-Path -Parent $LogPath
    if (-not (Test-Path $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
    if ((Test-Path $LogPath) -and (Get-Item $LogPath).Length -gt 1MB) { Remove-Item $LogPath }
    Add-Content -Path $LogPath -Value ('{0:u} {1}' -f (Get-Date), $Text)
}

<#
.SYNOPSIS
    Sends one request object and gives the response object. A failed response is an error.
#>
function Invoke-AgentRequest {
    param($Channel, [hashtable]$Request)
    $response = $Channel.Request(($Request | ConvertTo-Json -Compress -Depth 4)) | ConvertFrom-Json
    if (-not $response.ok) { throw "The host refused the request: $($response.error)" }
    return $response
}

<#
.SYNOPSIS
    Opens a connection to the host and sends "hello". Gives the channel and the host response.
#>
function Open-AgentChannel {
    param([int]$TimeoutMs = 10000)
    try {
        $channel = [HyperVmware.Agent.Channel]::Open($env:HVM_AGENT_TCP, $TimeoutMs)
    } catch {
        throw "Cannot connect to Hyper-VMware on the host. Make sure that Hyper-VMware runs on the host. ($($_.Exception.GetBaseException().Message))"
    }
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $hello = Invoke-AgentRequest $channel @{
        op = 'hello'; version = $ProtocolVersion; os = 'windows'; osName = $os.Caption
        user = $env:USERNAME; dropFolder = [Environment]::GetFolderPath('Desktop'); agentVersion = $AgentVersion
    }
    return @{ Channel = $channel; Hello = $hello }
}

<#
.SYNOPSIS
    Gives the network drives that the agent mapped: a list of objects with Letter, Path and ShareName.
#>
function Get-AgentDrive {
    $network = New-Object -ComObject WScript.Network
    $list = $network.EnumNetworkDrives()
    for ($i = 0; $i -lt $list.Count(); $i += 2) {
        $path = $list.Item($i + 1)
        if ($path -match '^\\\\[^\\]+\\(HVM-[0-9a-fA-F]{8}-[^\\]+)$') {
            New-Object PSObject -Property @{ Letter = $list.Item($i); Path = $path; ShareName = $Matches[1] }
        }
    }
}

<#
.SYNOPSIS
    Gives the last free drive letter, from Z: down to D:, or null.
#>
function Get-FreeDriveLetter {
    $used = @(Get-PSDrive -PSProvider FileSystem | ForEach-Object { $_.Name.ToUpperInvariant() })
    $network = New-Object -ComObject WScript.Network
    $list = $network.EnumNetworkDrives()
    for ($i = 0; $i -lt $list.Count(); $i += 2) { $used += $list.Item($i).TrimEnd(':').ToUpperInvariant() }
    foreach ($code in 90..68) {
        $letter = [string][char]$code
        if ($used -notcontains $letter) { return "${letter}:" }
    }
    return $null
}

<#
.SYNOPSIS
    Makes the network drives match the shared folders that the host gives.
#>
function Sync-AgentDrive {
    param($Grant)
    $network = New-Object -ComObject WScript.Network
    $wanted = @{}
    if ($null -ne $Grant -and $null -ne $Grant.folders) {
        foreach ($folder in $Grant.folders) { $wanted[$folder.shareName] = $folder }
    }

    $mapped = @{}
    foreach ($drive in @(Get-AgentDrive)) {
        if ($wanted.ContainsKey($drive.ShareName) -and -not $mapped.ContainsKey($drive.ShareName)) {
            $mapped[$drive.ShareName] = $drive.Letter
        } else {
            $network.RemoveNetworkDrive($drive.Letter, $true, $true)
            Write-AgentLog "Removed $($drive.Letter) ($($drive.Path))"
        }
    }

    foreach ($shareName in $wanted.Keys) {
        if ($mapped.ContainsKey($shareName)) { continue }
        $folder = $wanted[$shareName]
        $letter = Get-FreeDriveLetter
        if ($null -eq $letter) { Write-AgentLog 'No free drive letter for a shared folder.'; return }
        $done = $false
        foreach ($hostAddress in $Grant.hosts) {
            $unc = "\\$hostAddress\$shareName"
            try {
                $network.MapNetworkDrive($letter, $unc, $false, "$($Grant.domain)\$($Grant.account)", $Grant.password)
                $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\MountPoints2\' + $unc.Replace('\', '#')
                if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }
                Set-ItemProperty -Path $key -Name '_LabelFromReg' -Value $folder.name
                Write-AgentLog "Mapped $letter to $unc"
                $done = $true
                break
            } catch {
                continue
            }
        }
        if (-not $done) {
            Write-AgentLog "Cannot map $shareName from any host address ($($Grant.hosts -join ', ')). The guest needs a network path to the host."
        }
    }
}

<#
.SYNOPSIS
    Adds "Hyper-VMware Host" to the Send To menu of the current user.
#>
function Install-SendToLink {
    if (Test-Path $SendToLink) { return }
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($SendToLink)
    $link.TargetPath = Join-Path $env:SystemRoot 'System32\wscript.exe'
    $link.Arguments = '"' + (Join-Path $ScriptDir 'HyperVmwareAgent.vbs') + '" -Send'
    $link.IconLocation = (Join-Path $env:SystemRoot 'System32\imageres.dll') + ',148'
    $link.Description = 'Copy the selected items to the Hyper-VMware host'
    $link.Save()
}

<#
.SYNOPSIS
    Keeps the shared folder drives current until the user signs out. Only one agent runs in each session.
#>
function Invoke-AgentLoop {
    $created = $false
    $mutex = New-Object System.Threading.Mutex($true, 'Local\HyperVmwareAgent', [ref]$created)
    if (-not $created) { $mutex.Dispose(); return }
    try {
        Install-SendToLink
        $connected = $null
        while ($true) {
            try {
                $session = Open-AgentChannel
                try {
                    if ($connected -ne $true) { Write-AgentLog "Connected to the host as virtual machine `"$($session.Hello.vmName)`"."; $connected = $true }
                    $shares = Invoke-AgentRequest $session.Channel @{ op = 'shares' }
                    Sync-AgentDrive $shares.shares
                } finally {
                    $session.Channel.Dispose()
                }
            } catch {
                if ($connected -ne $false) { Write-AgentLog "Host not available: $($_.Exception.Message)"; $connected = $false }
            }
            Start-Sleep -Seconds $PollSeconds
        }
    } finally {
        $mutex.ReleaseMutex()
        $mutex.Dispose()
    }
}

<#
.SYNOPSIS
    Gives each file in the paths with its relative path for the host. Folders keep their structure.
#>
function Get-SendItem {
    param([string[]]$Items)
    foreach ($item in $Items) {
        $full = (Resolve-Path -LiteralPath $item).ProviderPath.TrimEnd('\')
        $base = Split-Path -Leaf $full
        if (Test-Path -LiteralPath $full -PathType Container) {
            foreach ($file in Get-ChildItem -LiteralPath $full -Recurse -File -Attributes !ReparsePoint) {
                New-Object PSObject -Property @{
                    Path = $file.FullName; Size = $file.Length
                    Relative = $base + '/' + $file.FullName.Substring($full.Length + 1).Replace('\', '/')
                }
            }
        } else {
            $file = Get-Item -LiteralPath $full
            New-Object PSObject -Property @{ Path = $file.FullName; Size = $file.Length; Relative = $base }
        }
    }
}

<#
.SYNOPSIS
    Sends files and folders to the host and shows the result in a message box.
#>
function Invoke-AgentSend {
    param([string[]]$Items)
    Add-Type -AssemblyName System.Windows.Forms
    try {
        if (-not $Items) { throw 'Select one or more files or folders.' }
        $files = @(Get-SendItem $Items)
        $session = Open-AgentChannel -TimeoutMs 0
        try {
            if (-not $session.Hello.guestToHost) { throw 'Copy to the host is off for this virtual machine in Hyper-VMware.' }
            $saved = $null
            foreach ($file in $files) {
                Invoke-AgentRequest $session.Channel @{ op = 'put'; path = $file.Relative; size = $file.Size } | Out-Null
                $session.Channel.SendFile($file.Path)
                $done = $session.Channel.ReadLine() | ConvertFrom-Json
                if (-not $done.ok) { throw "The host refused $($file.Path): $($done.error)" }
                $saved = $done.savedPath
            }
        } finally {
            $session.Channel.Dispose()
        }
        $text = "Sent $($files.Count) files to the host."
        if ($saved) { $text += "`n`nHost folder: $(Split-Path -Parent $saved)" }
        if ($env:HVM_AGENT_TCP) { Write-Host $text; return 0 }
        [System.Windows.Forms.MessageBox]::Show($text, 'Hyper-VMware', 'OK', 'Information') | Out-Null
        return 0
    } catch {
        if ($env:HVM_AGENT_TCP) { Write-Host "ERROR: $($_.Exception.Message)"; return 1 }
        [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'Hyper-VMware', 'OK', 'Error') | Out-Null
        return 1
    }
}

<#
.SYNOPSIS
    Shows the connection to the host and the shared folders.
#>
function Show-AgentStatus {
    $session = Open-AgentChannel
    try {
        $shares = (Invoke-AgentRequest $session.Channel @{ op = 'shares' }).shares
    } finally {
        $session.Channel.Dispose()
    }
    Write-Host "Host connection: OK (virtual machine `"$($session.Hello.vmName)`")"
    Write-Host ("Copy to the host: {0}" -f $(if ($session.Hello.guestToHost) { 'on' } else { 'off' }))
    $drives = @{}
    foreach ($drive in @(Get-AgentDrive)) { $drives[$drive.ShareName] = $drive.Letter }
    if ($null -eq $shares -or @($shares.folders).Count -eq 0) { Write-Host 'Shared folders: none'; return }
    foreach ($folder in $shares.folders) {
        $letter = if ($drives.ContainsKey($folder.shareName)) { $drives[$folder.shareName] } else { 'not mapped' }
        Write-Host ("Shared folder: {0} ({1})" -f $folder.name, $letter)
    }
}

<#
.SYNOPSIS
    Removes the drives, the Send To item and the scheduled task.
#>
function Invoke-AgentUninstall {
    Sync-AgentDrive $null
    if (Test-Path $SendToLink) { Remove-Item $SendToLink }
    if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    }
    Write-Host 'The Hyper-VMware agent is removed.'
}

if ($Run) { Invoke-AgentLoop; exit 0 }
if ($Send) { exit (Invoke-AgentSend $Paths) }
if ($Uninstall) { Invoke-AgentUninstall; exit 0 }
Show-AgentStatus
