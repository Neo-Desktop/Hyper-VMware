using System.Management;
using System.Runtime.Versioning;
using HyperVmware.Models;

namespace HyperVmware.Services.Wmi;

/// <summary>
/// Reads desktop pictures from Hyper-V. The virtual machine list and the snapshot manager use the same method.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WmiThumbnails
{
    /// <summary>
    /// Calls Msvm_VirtualSystemManagementService.GetVirtualSystemThumbnailImage for one
    /// Msvm_VirtualSystemSettingData: the realized settings of a virtual machine or the settings of a checkpoint.
    /// This method blocks. Call it on a background thread.
    /// </summary>
    /// <param name="scope">The connected scope.</param>
    /// <param name="settingsWql">A WQL query that finds the Msvm_VirtualSystemSettingData.</param>
    /// <param name="width">The width of the picture in pixels.</param>
    /// <param name="height">The height of the picture in pixels.</param>
    /// <returns>The picture, or null when the host gives no picture.</returns>
    public static VmThumbnail? Read(ManagementScope scope, string settingsWql, int width, int height)
    {
        try
        {
            using ManagementObject? service = WmiSession.First(scope, "SELECT * FROM Msvm_VirtualSystemManagementService");
            using ManagementObject? settings = WmiSession.First(scope, settingsWql);
            if (service is null || settings is null)
            {
                return null;
            }

            using ManagementBaseObject input = service.GetMethodParameters("GetVirtualSystemThumbnailImage");
            input["TargetSystem"] = settings.Path.Path;
            input["WidthPixels"] = (ushort)width;
            input["HeightPixels"] = (ushort)height;

            using ManagementBaseObject output = service.InvokeMethod("GetVirtualSystemThumbnailImage", input, null);
            uint code = Convert.ToUInt32(output["ReturnValue"]);
            if (code != 0 || output["ImageData"] is not byte[] data || data.Length < width * height * 2)
            {
                return null;
            }

            return new VmThumbnail(width, height, data);
        }
        catch (Exception ex) when (ex is ManagementException or System.Runtime.InteropServices.COMException)
        {
            // The host gives no picture in some states (for example, off). This is not an error for the user.
            return null;
        }
    }
}
