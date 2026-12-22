using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HyperVmware.EasyInstall.GuestOs;
using HyperVmware.EasyInstall.Provisioning;
using HyperVmware.Services.Settings;
using HyperVmware.Services.Wmi;

namespace HyperVmware.Services.Provisioning;

/// <summary>
/// Makes new virtual machines on a Hyper-V host through WMI (root\virtualization\v2).
/// </summary>
/// <remarks>
/// <para>The class gives the hypervisor operations of <see cref="VmProvisionerBase"/>. It uses these classes:</para>
/// <list type="bullet">
/// <item>Msvm_VirtualSystemManagementService: DefineSystem, AddResourceSettings, ModifyResourceSettings,
/// ModifySystemSettings and DestroySystem.</item>
/// <item>Msvm_ImageManagementService: CreateVirtualHardDisk.</item>
/// <item>Msvm_ComputerSystem: RequestStateChange.</item>
/// <item>Msvm_Keyboard: TypeText and TypeKey, for the installer boot command.</item>
/// </list>
/// <para>
/// Files on a remote host (the answer disc, the installer disc to read) go through the administrative share,
/// for example \\host\D$. The user must be an administrator of the host.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WmiVmProvisioner : VmProvisionerBase
{
    private const string RealizedSystemType = "Microsoft:Hyper-V:System:Realized";
    private const string ScsiControllerType = "Microsoft:Hyper-V:Synthetic SCSI Controller";
    private const string IdeControllerType = "Microsoft:Hyper-V:Emulated IDE Controller";
    private const string DiskDriveType = "Microsoft:Hyper-V:Synthetic Disk Drive";
    private const string DvdDriveType = "Microsoft:Hyper-V:Synthetic DVD Drive";
    private const string HardDiskType = "Microsoft:Hyper-V:Virtual Hard Disk";
    private const string DvdDiskType = "Microsoft:Hyper-V:Virtual CD/DVD Disk";
    private const string EthernetPortType = "Microsoft:Hyper-V:Synthetic Ethernet Port";
    private const string EmulatedEthernetPortType = "Microsoft:Hyper-V:Emulated Ethernet Port";
    private const string EthernetConnectionType = "Microsoft:Hyper-V:Ethernet Connection";

    /// <summary>The Secure Boot template "Microsoft Windows".</summary>
    private const string WindowsTemplateId = "1734c6e8-3154-4dda-ba5f-a874cc483422";

    /// <summary>The Secure Boot template "Microsoft UEFI Certificate Authority".</summary>
    private const string UefiCaTemplateId = "272e7447-90a4-4563-a4b9-8e4ab00526ce";

    /// <summary>The SCSI target and LUN in a UEFI device path, for example "Scsi(0,1)".</summary>
    private static readonly Regex ScsiLocation = new(@"Scsi\(\s*\d+\s*,\s*(\d+)\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The maximum of dynamic memory that Hyper-V gives to a new virtual machine (1 TB), in megabytes.</summary>
    private const ulong DefaultMaximumMemoryMB = 1048576;

    private readonly HostConnection _connection;
    private readonly string _hostDisplayName;
    private readonly Lazy<ManagementScope> _scope;

    /// <summary>
    /// Makes a provisioner for one host. The provisioner connects at the first operation.
    /// </summary>
    /// <param name="connection">The host and the credentials.</param>
    public WmiVmProvisioner(HostConnection connection)
    {
        _connection = connection;
        _hostDisplayName = connection.IsLocal ? Environment.MachineName : connection.Host;
        _scope = new Lazy<ManagementScope>(() => WmiHost.Connect(_connection, _hostDisplayName), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The connected scope.</summary>
    private ManagementScope Scope => _scope.Value;

    /// <inheritdoc />
    public override Task<ProvisioningDefaults> GetDefaultsAsync(CancellationToken cancellationToken = default)
    {
        return Run(() =>
        {
            string location = @"C:\ProgramData\Microsoft\Windows\Hyper-V";
            using (ManagementObject? service = WmiSession.First(Scope, "SELECT * FROM Msvm_VirtualSystemManagementServiceSettingData"))
            {
                if (service?["DefaultExternalDataRoot"] is string root && root.Length > 0)
                {
                    location = root;
                }
            }

            var switches = new List<string>();
            foreach (ManagementObject item in WmiHost.Query(Scope, "SELECT ElementName FROM Msvm_VirtualEthernetSwitch"))
            {
                using (item)
                {
                    if (item["ElementName"] is string name)
                    {
                        switches.Add(name);
                    }
                }
            }

            switches.Sort(StringComparer.CurrentCultureIgnoreCase);
            string? preferred = switches.FirstOrDefault(s => s.Equals("Default Switch", StringComparison.OrdinalIgnoreCase))
                ?? switches.FirstOrDefault();
            return new ProvisioningDefaults(
                location, switches, preferred, WmiHostPlatform.Read(Scope), WmiHostGuardian.ReadHost(Scope).ClientAvailable);
        }, "read the host defaults", cancellationToken);
    }

    /// <inheritdoc />
    protected override Stream OpenHostFile(string hostPath) =>
        new FileStream(ToLocalPath(hostPath), FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.RandomAccess);

    /// <inheritdoc />
    protected override async Task WriteHostFileAsync(string hostPath, byte[] data, CancellationToken cancellationToken)
    {
        string path = ToLocalPath(hostPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, data, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task EnsureHostFolderAsync(string hostPath, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(ToLocalPath(hostPath));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task DeleteHostFileAsync(string hostPath, CancellationToken cancellationToken)
    {
        File.Delete(ToLocalPath(hostPath));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task<string> DefineSystemAsync(NewVmPlan plan, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using var settingsClass = new ManagementClass(Scope, new ManagementPath("Msvm_VirtualSystemSettingData"), null);
            using ManagementObject settings = settingsClass.CreateInstance();
            settings["ElementName"] = plan.Name;
            settings["VirtualSystemSubType"] = plan.Generation == 2 ? "Microsoft:Hyper-V:SubType:2" : "Microsoft:Hyper-V:SubType:1";
            settings["ConfigurationDataRoot"] = plan.VmFolder;
            settings["SnapshotDataRoot"] = plan.VmFolder;
            settings["SwapFileDataRoot"] = plan.VmFolder;
            settings["Notes"] = new[] { plan.Notes };
            if (plan.Generation == 2)
            {
                settings["SecureBootEnabled"] = plan.SecureBoot != SecureBootTemplate.Off;
                if (plan.SecureBoot != SecureBootTemplate.Off)
                {
                    settings["SecureBootTemplateId"] = plan.SecureBoot == SecureBootTemplate.MicrosoftWindows ? WindowsTemplateId : UefiCaTemplateId;
                }
            }

            using ManagementObject service = WmiHost.GetManagementService(Scope);
            using ManagementBaseObject output = Call(service, "DefineSystem", p => p["SystemSettings"] = settings.GetText(TextFormat.WmiDtd20), cancellationToken);
            string systemPath = output["ResultingSystem"] as string
                ?? throw new ProvisioningException("Hyper-V did not give the path of the new virtual machine.");
            using var system = new ManagementObject(Scope, new ManagementPath(systemPath), null);
            system.Get();
            return (string)system["Name"];
        }, "define the virtual machine", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task SetComputeAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject settings = SystemSettings(vmId);
            using ManagementObject memory = Related(settings, "Msvm_MemorySettingData");
            using ManagementObject processor = Related(settings, "Msvm_ProcessorSettingData");

            ulong startup = (ulong)plan.MemoryMB;
            memory["VirtualQuantity"] = startup;
            memory["DynamicMemoryEnabled"] = plan.DynamicMemory;
            memory["Reservation"] = plan.DynamicMemory ? Math.Min(512UL, startup) : startup;
            memory["Limit"] = plan.DynamicMemory ? Math.Max(DefaultMaximumMemoryMB, startup) : startup;
            processor["VirtualQuantity"] = (ulong)plan.Processors;
            processor["LimitCPUID"] = plan.CompatibilityForOlderOperatingSystems;

            using ManagementObject service = WmiHost.GetManagementService(Scope);
            Call(service, "ModifyResourceSettings", p => p["ResourceSettings"] = new[]
            {
                memory.GetText(TextFormat.WmiDtd20),
                processor.GetText(TextFormat.WmiDtd20),
            }, cancellationToken).Dispose();
        }, "set the memory and the processors", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task AddTpmAsync(string vmId, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject settings = SystemSettings(vmId);
            WmiVmSecurity.AddLocalKeyProtector(Scope, settings, cancellationToken);
            WmiVmSecurity.Modify(Scope, settings, s => s["TpmEnabled"] = true, cancellationToken);
        }, "add the virtual TPM", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task CreateDiskAsync(string path, long sizeBytes, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using var diskClass = new ManagementClass(Scope, new ManagementPath("Msvm_VirtualHardDiskSettingData"), null);
            using ManagementObject disk = diskClass.CreateInstance();
            disk["Type"] = (ushort)3;   // Dynamically expanding.
            disk["Format"] = (ushort)3; // VHDX.
            disk["Path"] = path;
            disk["MaxInternalSize"] = (ulong)sizeBytes;
            disk["BlockSize"] = 0u;
            disk["LogicalSectorSize"] = 0u;
            disk["PhysicalSectorSize"] = 0u;

            using ManagementObject? images = WmiSession.First(Scope, "SELECT * FROM Msvm_ImageManagementService")
                ?? throw new ProvisioningException("The host has no Msvm_ImageManagementService.");
            Call(images, "CreateVirtualHardDisk", p => p["VirtualDiskSettingData"] = disk.GetText(TextFormat.WmiDtd20), cancellationToken).Dispose();
        }, "create the virtual hard disk", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task AttachStorageAsync(string vmId, NewVmPlan plan, string? answerIsoPath, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject settings = SystemSettings(vmId);
            string configuration = settings.Path.Path;

            // Generation 2 has no controller after DefineSystem. Generation 1 has two IDE controllers.
            // The disks are attached first, so that the boot disk is also first in the default boot order.
            IReadOnlyList<string> disks = plan.DiskPaths;
            string dvdController;
            string[] dvdAddresses;
            if (plan.Generation == 2)
            {
                using ManagementObject scsi = WmiHost.GetDefaultSettings(Scope, ScsiControllerType);
                string controller = Add(configuration, scsi, cancellationToken);
                for (int i = 0; i < disks.Count; i++)
                {
                    AttachDisk(configuration, controller, i.ToString(CultureInfo.InvariantCulture), disks[i], cancellationToken);
                }

                dvdController = controller;
                dvdAddresses = new[] { disks.Count.ToString(CultureInfo.InvariantCulture), (disks.Count + 1).ToString(CultureInfo.InvariantCulture) };
            }
            else
            {
                // A generation 1 virtual machine starts only from IDE. The boot disk is IDE 0:0.
                string ide0 = IdeController(settings, "0");
                for (int i = 0; i < Math.Min(2, disks.Count); i++)
                {
                    AttachDisk(configuration, ide0, i.ToString(CultureInfo.InvariantCulture), disks[i], cancellationToken);
                }

                if (disks.Count > 2)
                {
                    using ManagementObject scsi = WmiHost.GetDefaultSettings(Scope, ScsiControllerType);
                    string controller = Add(configuration, scsi, cancellationToken);
                    for (int i = 2; i < disks.Count; i++)
                    {
                        AttachDisk(configuration, controller, (i - 2).ToString(CultureInfo.InvariantCulture), disks[i], cancellationToken);
                    }
                }

                dvdController = IdeController(settings, "1");
                dvdAddresses = new[] { "0", "1" };
            }

            string dvdDrive = AddDrive(configuration, DvdDriveType, dvdController, dvdAddresses[0], cancellationToken);
            if (plan.InstallerIsoPath is { } iso)
            {
                AddMedia(configuration, DvdDiskType, dvdDrive, iso, cancellationToken);
            }

            if (answerIsoPath is not null)
            {
                string answerDrive = AddDrive(configuration, DvdDriveType, dvdController, dvdAddresses[1], cancellationToken);
                AddMedia(configuration, DvdDiskType, answerDrive, answerIsoPath, cancellationToken);
            }
        }, "attach the disks and the DVD drives", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task ConnectNetworkAsync(string vmId, PlannedNetworkAdapter adapter, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject? virtualSwitch = adapter.SwitchName is { } switchName
                ? WmiSession.First(Scope, $"SELECT * FROM Msvm_VirtualEthernetSwitch WHERE ElementName = {Literal(switchName)}")
                    ?? throw new ProvisioningException($"The host has no virtual switch with the name \"{switchName}\".")
                : null;
            using ManagementObject settings = SystemSettings(vmId);
            string configuration = settings.Path.Path;

            using ManagementObject port = WmiHost.GetDefaultSettings(Scope, adapter.Legacy ? EmulatedEthernetPortType : EthernetPortType);
            port["ElementName"] = adapter.Name;
            if (!adapter.Legacy)
            {
                // Only the synthetic adapter has a VMBus channel identifier.
                port["VirtualSystemIdentifiers"] = new[] { "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}" };
            }

            port["StaticMacAddress"] = adapter.StaticMacAddress is not null;
            if (adapter.StaticMacAddress is { } mac)
            {
                port["Address"] = mac;
            }

            string portPath = Add(configuration, port, cancellationToken);
            if (virtualSwitch is null)
            {
                return;
            }

            using ManagementObject connection = WmiHost.GetDefaultSettings(Scope, EthernetConnectionType);
            connection["Parent"] = portPath;
            connection["HostResource"] = new[] { virtualSwitch.Path.Path };
            Add(configuration, connection, cancellationToken);
        }, "connect the network adapter", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task SetBootOrderAsync(string vmId, NewVmPlan plan, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject settings = SystemSettings(vmId);
            if (plan.Generation == 1)
            {
                // BIOS order: hard disk (2), CD (1), network (3), floppy (0).
                settings["BootOrder"] = new ushort[] { 2, 1, 3, 0 };
            }
            else
            {
                if (settings["BootSourceOrder"] is not string[] order || order.Length < 2)
                {
                    return;
                }

                int dvdLocation = plan.DiskPaths.Count;
                settings["BootSourceOrder"] = order
                    .Select((path, index) => (Path: path, Rank: BootRank(path, dvdLocation), Index: index))
                    .OrderBy(e => e.Rank)
                    .ThenBy(e => e.Index)
                    .Select(e => e.Path)
                    .ToArray();
            }

            using ManagementObject service = WmiHost.GetManagementService(Scope);
            Call(service, "ModifySystemSettings", p => p["SystemSettings"] = settings.GetText(TextFormat.WmiDtd20), cancellationToken).Dispose();
        }, "set the boot order", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task StartAsync(string vmId, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject system = ComputerSystem(vmId);
            Call(system, "RequestStateChange", p => p["RequestedState"] = (ushort)2, cancellationToken).Dispose();
        }, "start the virtual machine", cancellationToken);
    }

    /// <inheritdoc />
    protected override Task TypeTextAsync(string vmId, string text, CancellationToken cancellationToken) =>
        Run(() => KeyboardCall(vmId, "TypeText", p => p["asciiText"] = text), "type the boot command", cancellationToken);

    /// <inheritdoc />
    protected override Task PressKeyAsync(string vmId, ushort virtualKey, CancellationToken cancellationToken) =>
        Run(() => KeyboardCall(vmId, "TypeKey", p => p["keyCode"] = (uint)virtualKey), "type the boot command", cancellationToken);

    /// <inheritdoc />
    protected override Task DeleteSystemAsync(string vmId, CancellationToken cancellationToken)
    {
        return Run(() =>
        {
            using ManagementObject system = ComputerSystem(vmId);
            using ManagementObject service = WmiHost.GetManagementService(Scope);
            Call(service, "DestroySystem", p => p["AffectedSystem"] = system.Path.Path, cancellationToken).Dispose();
        }, "delete the virtual machine", cancellationToken);
    }

    /// <summary>
    /// Gives the rank of a boot entry: the boot disk (SCSI location 0) first, then the installer DVD,
    /// then the network, then the other entries.
    /// </summary>
    /// <param name="bootSourcePath">The WMI path of the Msvm_BootSourceSettingData.</param>
    /// <param name="dvdLocation">The SCSI location of the installer DVD: the number of disks.</param>
    /// <returns>The rank. A lower rank boots first.</returns>
    private int BootRank(string bootSourcePath, int dvdLocation)
    {
        using var source = new ManagementObject(Scope, new ManagementPath(bootSourcePath), null);
        source.Get();
        string device = source["FirmwareDevicePath"] as string ?? string.Empty;
        Match match = ScsiLocation.Match(device);
        if (match.Success)
        {
            int location = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return location == 0 ? 0 : location == dvdLocation ? 1 : 3;
        }

        // BootSourceType 2 is a network boot.
        return Convert.ToUInt32(source["BootSourceType"] ?? 0u) == 2 ? 2 : 4;
    }

    /// <summary>
    /// Calls a method of the keyboard of a running virtual machine. The keyboard is ready some time
    /// after the start, so the method tries again for up to 10 seconds.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <param name="method">"TypeText" or "TypeKey".</param>
    /// <param name="fill">Sets the method parameters.</param>
    private void KeyboardCall(string vmId, string method, Action<ManagementBaseObject> fill)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            using ManagementObject? keyboard = WmiSession.First(Scope, $"SELECT * FROM Msvm_Keyboard WHERE SystemName = {Literal(vmId)}");
            if (keyboard is not null)
            {
                using ManagementBaseObject input = keyboard.GetMethodParameters(method);
                fill(input);
                using ManagementBaseObject output = keyboard.InvokeMethod(method, input, null);
                uint code = Convert.ToUInt32(output["ReturnValue"]);
                if (code == 0)
                {
                    return;
                }

                if (DateTime.UtcNow > end)
                {
                    throw new ProvisioningException($"The keyboard of the virtual machine refused the keys (code {code}).");
                }
            }
            else if (DateTime.UtcNow > end)
            {
                throw new ProvisioningException("The virtual machine has no keyboard.");
            }

            Thread.Sleep(500);
        }
    }

    /// <summary>
    /// Adds a hard disk drive to a controller and inserts a virtual hard disk file.
    /// </summary>
    /// <param name="configuration">The WMI path of the virtual machine settings.</param>
    /// <param name="controller">The WMI path of the controller.</param>
    /// <param name="address">The location on the controller.</param>
    /// <param name="path">The disk file on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private void AttachDisk(string configuration, string controller, string address, string path, CancellationToken cancellationToken)
    {
        string drive = AddDrive(configuration, DiskDriveType, controller, address, cancellationToken);
        AddMedia(configuration, HardDiskType, drive, path, cancellationToken);
    }

    /// <summary>
    /// Adds a drive to a controller.
    /// </summary>
    /// <param name="configuration">The WMI path of the virtual machine settings.</param>
    /// <param name="driveType">The drive resource subtype.</param>
    /// <param name="controller">The WMI path of the controller.</param>
    /// <param name="address">The location on the controller.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The WMI path of the new drive.</returns>
    private string AddDrive(string configuration, string driveType, string controller, string address, CancellationToken cancellationToken)
    {
        using ManagementObject drive = WmiHost.GetDefaultSettings(Scope, driveType);
        drive["Parent"] = controller;
        drive["AddressOnParent"] = address;
        return Add(configuration, drive, cancellationToken);
    }

    /// <summary>
    /// Inserts a disk file (VHDX or ISO) into a drive.
    /// </summary>
    /// <param name="configuration">The WMI path of the virtual machine settings.</param>
    /// <param name="mediaType">The media resource subtype.</param>
    /// <param name="drive">The WMI path of the drive.</param>
    /// <param name="path">The file path on the host.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    private void AddMedia(string configuration, string mediaType, string drive, string path, CancellationToken cancellationToken)
    {
        using ManagementObject media = WmiHost.GetDefaultSettings(Scope, mediaType);
        media["Parent"] = drive;
        media["HostResource"] = new[] { path };
        Add(configuration, media, cancellationToken);
    }

    /// <summary>
    /// Adds one resource to a virtual machine with AddResourceSettings.
    /// </summary>
    /// <param name="configuration">The WMI path of the virtual machine settings.</param>
    /// <param name="resource">The resource settings.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The WMI path of the new resource.</returns>
    private string Add(string configuration, ManagementObject resource, CancellationToken cancellationToken)
    {
        using ManagementObject service = WmiHost.GetManagementService(Scope);
        using ManagementBaseObject output = Call(service, "AddResourceSettings", p =>
        {
            p["AffectedConfiguration"] = configuration;
            p["ResourceSettings"] = new[] { resource.GetText(TextFormat.WmiDtd20) };
        }, cancellationToken);

        return output["ResultingResourceSettings"] is string[] { Length: > 0 } paths
            ? paths[0]
            : throw new ProvisioningException($"Hyper-V did not give the path of the new {resource["ResourceSubType"]}.");
    }

    /// <summary>
    /// Finds an IDE controller of a generation 1 virtual machine.
    /// </summary>
    /// <param name="settings">The virtual machine settings.</param>
    /// <param name="address">"0" or "1".</param>
    /// <returns>The WMI path of the controller.</returns>
    private static string IdeController(ManagementObject settings, string address)
    {
        foreach (ManagementObject resource in settings.GetRelated("Msvm_ResourceAllocationSettingData"))
        {
            using (resource)
            {
                if (resource["ResourceSubType"] as string == IdeControllerType && resource["Address"] as string == address)
                {
                    return resource.Path.Path;
                }
            }
        }

        throw new ProvisioningException($"The virtual machine has no IDE controller {address}.");
    }

    /// <summary>
    /// Gets the first related object of a class.
    /// </summary>
    /// <param name="source">The source object.</param>
    /// <param name="className">The related class.</param>
    /// <returns>The related object.</returns>
    private static ManagementObject Related(ManagementObject source, string className)
    {
        foreach (ManagementObject item in source.GetRelated(className))
        {
            return item;
        }

        throw new ProvisioningException($"The virtual machine has no {className}.");
    }

    /// <summary>
    /// Gets the Msvm_ComputerSystem of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The computer system.</returns>
    private ManagementObject ComputerSystem(string vmId) =>
        WmiSession.First(Scope, $"SELECT * FROM Msvm_ComputerSystem WHERE Name = {Literal(vmId)}")
        ?? throw new ProvisioningException($"The virtual machine {vmId} is not on the host.");

    /// <summary>
    /// Gets the realized Msvm_VirtualSystemSettingData of a virtual machine.
    /// </summary>
    /// <param name="vmId">The virtual machine GUID.</param>
    /// <returns>The settings.</returns>
    private ManagementObject SystemSettings(string vmId) =>
        WmiSession.First(Scope,
            $"SELECT * FROM Msvm_VirtualSystemSettingData WHERE VirtualSystemType = '{RealizedSystemType}' AND VirtualSystemIdentifier = {Literal(vmId)}")
        ?? throw new ProvisioningException($"The settings of the virtual machine {vmId} are not on the host.");

    /// <summary>
    /// Calls a WMI method and waits for its job.
    /// </summary>
    /// <param name="target">The object with the method.</param>
    /// <param name="method">The method name.</param>
    /// <param name="fill">Sets the input parameters.</param>
    /// <param name="cancellationToken">Token to stop the operation before the call.</param>
    /// <returns>The output parameters. The caller must release them.</returns>
    private ManagementBaseObject Call(ManagementObject target, string method, Action<ManagementBaseObject> fill, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return WmiHost.InvokeAndWait(Scope, target, method, fill, method);
    }

    /// <summary>
    /// Makes a WQL string literal with its quotes.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The literal, for example 'Default Switch'.</returns>
    private static string Literal(string value) => "'" + WmiSession.EscapeWql(value) + "'";

    /// <summary>
    /// Changes a host path to a path that this computer can open: the same path for the local host,
    /// or the administrative share for a remote host.
    /// </summary>
    /// <param name="hostPath">The path on the host.</param>
    /// <returns>The path to open.</returns>
    private string ToLocalPath(string hostPath) =>
        _connection.IsLocal ? hostPath : HostPath.ToAdminShare(_connection.Host, hostPath);

    /// <summary>
    /// Runs WMI work on a background thread and changes WMI errors to <see cref="ProvisioningException"/>.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="work">The work.</param>
    /// <param name="what">The operation, for the error text, for example "create the virtual hard disk".</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>The result.</returns>
    private static Task<T> Run<T>(Func<T> work, string what, CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            try
            {
                return work();
            }
            catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException or HyperVServiceException)
            {
                throw new ProvisioningException($"Cannot {what}: {ex.Message}", ex);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Runs WMI work without a result on a background thread. See <see cref="Run{T}"/>.
    /// </summary>
    /// <param name="work">The work.</param>
    /// <param name="what">The operation, for the error text.</param>
    /// <param name="cancellationToken">Token to stop the operation.</param>
    /// <returns>A task that completes when the work is done.</returns>
    private static Task Run(Action work, string what, CancellationToken cancellationToken) =>
        Run(() =>
        {
            work();
            return true;
        }, what, cancellationToken);
}
