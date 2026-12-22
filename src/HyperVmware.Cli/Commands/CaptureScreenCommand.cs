using HyperVmware.Cli.Core;
using HyperVmware.Models;

namespace HyperVmware.Cli.Commands;

/// <summary>
/// The <c>captureScreen</c> command: writes a picture of the guest display to a PNG file on this computer.
/// It does not need a guest account, because Hyper-V gives the picture.
/// </summary>
public sealed class CaptureScreenCommand : VmCommandBase
{
    /// <summary>The picture size when the host does not give the display size.</summary>
    private static readonly (int Width, int Height) DefaultSize = (1024, 768);

    /// <inheritdoc />
    public override string Name => "captureScreen";

    /// <inheritdoc />
    public override string Syntax => "VM FILE";

    /// <inheritdoc />
    public override string Summary => "Writes a picture of the guest display to a PNG file on this computer.";

    /// <inheritdoc />
    protected override int MinParameters => 2;

    /// <inheritdoc />
    protected override async Task ExecuteOnVmAsync(CliContext context, VirtualMachine vm, IReadOnlyList<string> parameters)
    {
        RequireState(vm, VmState.Running, VmState.Paused);

        (int width, int height) = await context.Services.GuestInfo.GetDisplaySizeAsync(vm.Id, context.CancellationToken) ?? DefaultSize;
        VmThumbnail picture = await context.Services.Inventory.GetThumbnailAsync(vm.Id, width, height, context.CancellationToken)
            ?? throw new CliException($"The host gives no picture of the display of \"{vm.Name}\".");

        using FileStream file = File.Create(parameters[0]);
        PngEncoder.Write(picture, file);
    }
}
