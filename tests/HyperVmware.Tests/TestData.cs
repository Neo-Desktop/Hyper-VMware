using HyperVmware.Models;
using HyperVmware.Models.Settings;
using HyperVmware.Services.Settings;

namespace HyperVmware.Tests;

/// <summary>
/// Sample virtual machines and settings for the tests.
/// </summary>
internal static class TestData
{
    /// <summary>A generation 2 virtual machine that is off.</summary>
    public static readonly VirtualMachine Gen2Off = Vm("11111111-1111-1111-1111-111111111111", "Gen2 Off", VmState.Off, 2);

    /// <summary>A generation 1 virtual machine that is off.</summary>
    public static readonly VirtualMachine Gen1Off = Vm("22222222-2222-2222-2222-222222222222", "Gen1 Off", VmState.Off, 1);

    /// <summary>A generation 2 virtual machine that runs.</summary>
    public static readonly VirtualMachine Gen2Running = Vm("33333333-3333-3333-3333-333333333333", "Gen2 Running", VmState.Running, 2);

    /// <summary>A generation 2 virtual machine that is off and encrypted (TPM and state encryption on, local key protector).</summary>
    public static readonly VirtualMachine Gen2Encrypted =
        Vm("44444444-4444-4444-4444-444444444444", "Gen2 Encrypted", VmState.Off, 2) with { Protection = VmProtection.Encrypted };

    /// <summary>
    /// Makes a demo settings service with the sample virtual machines.
    /// </summary>
    /// <returns>The service.</returns>
    public static DemoVmSettingsService Service() =>
        new(_ => Task.FromResult<IReadOnlyList<VirtualMachine>>(new[] { Gen2Off, Gen1Off, Gen2Running, Gen2Encrypted }));

    /// <summary>
    /// Reads the settings of a sample virtual machine from a new demo service.
    /// </summary>
    /// <param name="vm">The sample virtual machine.</param>
    /// <returns>The settings.</returns>
    public static VmHardwareSettings Settings(VirtualMachine vm) => Service().GetSettingsAsync(vm.Id).GetAwaiter().GetResult();

    /// <summary>
    /// Makes a sample virtual machine.
    /// </summary>
    /// <param name="id">The GUID.</param>
    /// <param name="name">The name.</param>
    /// <param name="state">The power state.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>The virtual machine.</returns>
    private static VirtualMachine Vm(string id, string name, VmState state, int generation) => new()
    {
        Id = id,
        Name = name,
        State = state,
        Generation = generation,
        ProcessorCount = 2,
        MemoryMB = 4096,
        DynamicMemory = true,
        ConfigurationVersion = "11.0",
    };
}
