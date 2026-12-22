using System.Management;
using HyperVmware.Models.Settings;
using HyperVmware.SettingsRules;
using static HyperVmware.Services.Settings.WmiObjects;

namespace HyperVmware.Services.Settings;

/// <summary>
/// This part of the class moves drives to another controller or location. The virtual machine must be off.
/// </summary>
public sealed partial class WmiVmSettingsService
{
    /// <summary>
    /// The values of a disk media object that the dialog does not show. A moved disk keeps them.
    /// Older hosts do not have all of them.
    /// </summary>
    private static readonly string[] KeptMediaValues = { "CachingMode", "WriteHardeningMethod", "StorageQoSPolicyID" };

    private sealed partial class ApplyRun
    {
        /// <summary>The new boot entries of the moved drives, keyed by the entry that went away.</summary>
        private readonly Dictionary<string, IReadOnlyList<string>> _replacedBootEntries = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Moves the drives with a new location. Hyper-V cannot change the location of a drive, so the method detaches
        /// all these drives and attaches them again. All the detach steps go first, so that two drives can change places.
        /// A failure puts the drives back. The disk files never change.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <exception cref="HyperVServiceException">A step failed. The message tells if a drive is not attached.</exception>
        private void MoveDrives(ManagementObject service)
        {
            if (_plan.MovedDrives.Count == 0)
            {
                return;
            }

            // After the first detach, the run must not stop before all the drives are attached again.
            _token.ThrowIfCancellationRequested();
            CancellationToken token = _token;
            _token = CancellationToken.None;
            var moves = _plan.MovedDrives.Select(m => new DriveMove(m.Old, m.New)).ToList();
            try
            {
                foreach (DriveMove move in moves)
                {
                    Detach(service, move);
                }

                foreach (DriveMove move in moves)
                {
                    Attach(service, move);
                }
            }
            catch (Exception ex) when (ex is HyperVServiceException or ManagementException or System.Runtime.InteropServices.COMException)
            {
                throw new HyperVServiceException($"Cannot move the drive: {ex.Message} {PutBack(service, moves)}", ex);
            }
            finally
            {
                _token = token;
            }
        }

        /// <summary>
        /// Removes a drive from its old location and remembers the values and the boot entries that go away with it.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="move">The move.</param>
        private void Detach(ManagementObject service, DriveMove move)
        {
            string[] before = ReadBootEntries();
            if (move.Old.MediaId is { } mediaId)
            {
                using (ManagementObject media = Get(_scope, mediaId))
                {
                    foreach (string name in KeptMediaValues)
                    {
                        move.MediaValues[name] = Read(media, name);
                    }
                }

                Remove(service, new[] { mediaId }, "Detach the disk media");
                move.MediaDetached = true;
            }

            Remove(service, new[] { move.Old.Id }, "Detach the drive");
            move.DriveDetached = true;
            move.LostBootEntries = before.Except(ReadBootEntries(), StringComparer.OrdinalIgnoreCase).ToArray();
        }

        /// <summary>
        /// Adds a detached drive at its new location and finds its new boot entries.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="move">The move.</param>
        private void Attach(ManagementObject service, DriveMove move)
        {
            string[] before = ReadBootEntries();
            AttachDrive(service, move.New, move.MediaValues);
            move.Attached = true;
            SetReplacedEntries(move, before);
        }

        /// <summary>
        /// Puts the drives that are not attached back at their old locations after a failure.
        /// </summary>
        /// <param name="service">The management service.</param>
        /// <param name="moves">All the moves.</param>
        /// <returns>The text for the error message: where the drives are now.</returns>
        private string PutBack(ManagementObject service, IReadOnlyList<DriveMove> moves)
        {
            var lost = new List<string>();
            foreach (DriveMove move in moves.Where(m => !m.Attached && (m.MediaDetached || m.DriveDetached)))
            {
                try
                {
                    // The drive can be at the new location without its media.
                    if (_newPaths.Remove(move.New.Id, out string? empty))
                    {
                        Remove(service, new[] { empty }, "Remove the empty drive");
                    }

                    if (move.DriveDetached)
                    {
                        AttachDrive(service, move.Old, move.MediaValues);
                    }
                    else
                    {
                        InsertMedia(service, move.Old, move.Old.Id, move.MediaValues);
                    }
                }
                catch (Exception ex) when (ex is HyperVServiceException or ManagementException or System.Runtime.InteropServices.COMException)
                {
                    lost.Add(move.Old.MediaPath.Length > 0 ? move.Old.MediaPath : DriveName(move.Old.Kind));
                }
            }

            return lost.Count == 0
                ? "The drives that did not move are at their old locations."
                : $"These drives are not attached now: {string.Join(", ", lost)}. The files are not deleted. Add the drives again.";
        }

        /// <summary>
        /// Remembers the boot entries that replace the lost boot entries of a drive.
        /// </summary>
        /// <param name="move">The move.</param>
        /// <param name="before">The boot entries before the drive was attached.</param>
        private void SetReplacedEntries(DriveMove move, string[] before)
        {
            string[] added = ReadBootEntries().Except(before, StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (string entry in move.LostBootEntries)
            {
                _replacedBootEntries[entry] = added;
            }
        }

        /// <summary>
        /// Reads the boot entries that the virtual machine has now.
        /// </summary>
        /// <returns>The WMI paths in boot order. Empty for generation 1, which has no entry for each drive.</returns>
        private string[] ReadBootEntries()
        {
            if (_edited.Generation == 1)
            {
                return Array.Empty<string>();
            }

            using ManagementObject vssd = GetSystemSettings(_scope, _vmId);
            return Read(vssd, "BootSourceOrder") as string[] ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// The state of one drive while it moves.
    /// </summary>
    /// <param name="old">The drive at its old location.</param>
    /// <param name="now">The drive at its new location.</param>
    private sealed class DriveMove(DriveSettings old, DriveSettings now)
    {
        /// <summary>The drive at its old location.</summary>
        public DriveSettings Old { get; } = old;

        /// <summary>The drive at its new location.</summary>
        public DriveSettings New { get; } = now;

        /// <summary>The media values that the dialog does not show, keyed by property name.</summary>
        public Dictionary<string, object?> MediaValues { get; } = new(StringComparer.Ordinal);

        /// <summary>True when the media is not in the drive.</summary>
        public bool MediaDetached { get; set; }

        /// <summary>True when the drive is not at its old location.</summary>
        public bool DriveDetached { get; set; }

        /// <summary>True when the drive is at its new location, with its media.</summary>
        public bool Attached { get; set; }

        /// <summary>The boot entries that went away with the drive.</summary>
        public string[] LostBootEntries { get; set; } = Array.Empty<string>();
    }
}
