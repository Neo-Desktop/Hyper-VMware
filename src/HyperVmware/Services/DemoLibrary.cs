using HyperVmware.Library;
using HyperVmware.ViewModels;
using HyperVmware.ViewModels.Library;

namespace HyperVmware.Services;

/// <summary>
/// Puts sample folders and tags in the library, for the sample virtual machines of <see cref="DemoHyperVService"/>.
/// </summary>
public static class DemoLibrary
{
    /// <summary>
    /// Makes the sample folders "Infrastructure", "Lab" and "Lab / Legacy", moves the sample virtual machines
    /// into them and gives them tags. "Lab" is a team with a start delay of 5 seconds.
    /// The method does nothing when the library has folders already.
    /// </summary>
    /// <param name="library">The library view model, after the connection to the demo host.</param>
    /// <param name="vms">The sample virtual machines.</param>
    public static void Seed(LibraryViewModel library, IEnumerable<VmItemViewModel> vms)
    {
        if (library.Library.Folders.Count > 0)
        {
            return;
        }

        string infrastructure = library.Library.CreateFolder("Infrastructure", null).Id;
        string lab = library.Library.CreateFolder("Lab", null).Id;
        string legacy = library.Library.CreateFolder("Legacy", lab).Id;
        library.Library.SetTeam(lab, new LibraryTeam { StartDelaySeconds = 5 });

        var plan = new (string NameStart, string FolderId, string[] Tags)[]
        {
            ("Domain", infrastructure, new[] { "prod", "windows" }),
            ("pfSense", infrastructure, new[] { "network", "prod" }),
            ("Ubuntu", lab, new[] { "dev", "linux" }),
            ("Windows 11", lab, new[] { "test", "windows" }),
            ("Legacy", legacy, new[] { "legacy", "windows" }),
        };

        foreach (VmItemViewModel vm in vms)
        {
            foreach ((string nameStart, string folderId, string[] tags) in plan)
            {
                if (vm.Name.StartsWith(nameStart, StringComparison.OrdinalIgnoreCase))
                {
                    library.Library.MoveVm(vm.Id, folderId);
                    library.Library.SetTags(vm.Id, tags);
                }
            }
        }
    }
}
