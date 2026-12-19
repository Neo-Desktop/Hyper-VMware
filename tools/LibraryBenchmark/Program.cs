using System.Collections.ObjectModel;
using System.Diagnostics;
using HyperVmware.Library;
using HyperVmware.Models;

namespace LibraryBenchmark;

/// <summary>
/// Measures the library layout, the search, the collection sync and the team operations with a large synthetic host.
/// </summary>
public static class Program
{
    /// <summary>
    /// Makes the synthetic library and prints the mean time of each operation.
    /// </summary>
    /// <param name="args">Optional: the number of virtual machines (default 5000) and folders (default 500).</param>
    public static void Main(string[] args)
    {
        int vmCount = args.Length > 0 ? int.Parse(args[0]) : 5000;
        int folderCount = args.Length > 1 ? int.Parse(args[1]) : 500;
        var random = new Random(42);
        string[] tagPool = { "prod", "dev", "test", "web", "db", "linux", "windows", "legacy", "network", "backup" };

        var library = new VmLibrary();
        var folders = new List<string>();
        for (int i = 0; i < folderCount; i++)
        {
            string? parent = folders.Count > 0 && random.Next(3) > 0 ? folders[random.Next(folders.Count)] : null;
            folders.Add(library.CreateFolder($"Folder {i}", parent).Id);
        }

        var vms = new List<Vm>(vmCount);
        for (int i = 0; i < vmCount; i++)
        {
            var vm = new Vm(Guid.NewGuid().ToString(), $"vm-{i:D5}", i % 7 == 0 ? "backup nightly" : string.Empty, (LibraryStateKind)(1 << random.Next(4)));
            vms.Add(vm);
            library.MoveVm(vm.Id, folders[random.Next(folders.Count)]);
            library.SetTags(vm.Id, Enumerable.Range(0, random.Next(4)).Select(_ => tagPool[random.Next(tagPool.Length)]));
        }

        Console.WriteLine($"{vmCount} virtual machines, {folderCount} folders");
        foreach (string text in new[] { "", "vm-01", "tag:prod", "is:on -tag:dev", "folder:\"Folder 1\"", "backup" })
        {
            LibraryQuery query = LibraryQuery.Parse(text);
            int matches = LibraryLayout<Vm>.Build(library, vms, query).MatchCount;
            Measure($"layout \"{text}\" ({matches} found)", () => LibraryLayout<Vm>.Build(library, vms, query));
        }

        var target = new ObservableCollection<Vm>(vms);
        Measure("sync, no change", () => CollectionSync.Apply(target, vms));
        var oneMoved = vms.Skip(1).Append(vms[0]).ToList();
        Measure("sync, one item moved (a rename)", () =>
        {
            CollectionSync.Apply(target, oneMoved);
            CollectionSync.Apply(target, vms);
        });
        var reversed = vms.AsEnumerable().Reverse().ToList();
        Measure("sync, full reverse", () =>
        {
            CollectionSync.Apply(target, reversed);
            CollectionSync.Apply(target, vms);
        });

        // A team on the top folder with the most members, with half of its members in the start order.
        string teamFolder = folders.Where(f => library.FindFolder(f)!.ParentId is null)
            .OrderByDescending(f => library.GetGroupMembers(f, vms).Count).First();
        IReadOnlyList<Vm> members = library.GetGroupMembers(teamFolder, vms);
        library.SetTeam(teamFolder, new LibraryTeam { StartOrder = members.Where((_, i) => i % 2 == 0).Reverse().Select(m => m.Id).ToList() });
        Measure($"team members ({members.Count} of {vmCount})", () => library.GetGroupMembers(teamFolder, vms));
        Measure("tag members (tag:prod)", () => library.GetTagMembers("prod", vms));
        Measure($"team power plan ({members.Count} members)", () =>
            TeamPower.Plan(members, m => m.StateKind == LibraryStateKind.On ? VmState.Running : VmState.Off, VmPowerAction.PowerOn, TimeSpan.FromSeconds(10)));
        Measure("find folder by path", () => library.FindFolderByPath("Folder 0 / Folder 499"));

        // The multiple selection: Shift+click over all virtual machines, Ctrl+A in the Home list, and the targets of a command.
        var selection = new VmSelection<Vm>();
        selection.Select(vms[0]);
        Measure($"selection, Shift+click range ({vmCount})", () => selection.SelectRange(vms[^1], vms));
        Measure($"selection, replace all ({vmCount})", () =>
        {
            selection.Clear();
            selection.Replace(vms);
        });
        Measure("selection, command targets", () => selection.Resolve(vms[vmCount / 2], null));

        // The thumbnail bar with many running virtual machines: one refresh plan.
        string[] runningIds = vms.Where(v => v.StateKind == LibraryStateKind.On).Select(v => v.Id).ToArray();
        var schedule = new ThumbnailSchedule(TimeSpan.Zero, budget: 4);
        DateTime clock = DateTime.UtcNow;
        Measure($"thumbnail schedule ({runningIds.Length} running)", () =>
        {
            clock = clock.AddSeconds(1);
            foreach (string id in schedule.Due(runningIds, clock))
            {
                schedule.MarkTaken(id, clock);
            }
        });

        // A group operation with a synthetic host latency: one member after the other compared to some members in parallel.
        const int GroupSize = 16;
        TimeSpan latency = TimeSpan.FromMilliseconds(25);
        Vm[] group = vms.Take(GroupSize).ToArray();
        foreach (int parallelism in new[] { 1, 2, 4, 8 })
        {
            MeasureAsync($"group operation, {GroupSize} x {latency.TotalMilliseconds} ms, parallel {parallelism}", () =>
                GroupOperation.RunAsync<Vm>(
                    group,
                    async (_, ct) =>
                    {
                        await Task.Delay(latency, ct);
                        return GroupStepOutcome.Completed;
                    },
                    parallelism));
        }
    }

    /// <summary>
    /// Runs an asynchronous operation some times and prints the mean time. It has fewer runs than <see cref="Measure"/>,
    /// because each run waits for the synthetic latency.
    /// </summary>
    /// <param name="name">The name to print.</param>
    /// <param name="action">The operation.</param>
    private static void MeasureAsync(string name, Func<Task> action)
    {
        action().GetAwaiter().GetResult();
        const int Runs = 5;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < Runs; i++)
        {
            action().GetAwaiter().GetResult();
        }

        Console.WriteLine($"{name,-45} {watch.Elapsed.TotalMilliseconds / Runs,8:0.000} ms");
    }

    /// <summary>
    /// Runs an operation some times to warm up, then measures the mean time.
    /// </summary>
    /// <param name="name">The name to print.</param>
    /// <param name="action">The operation.</param>
    private static void Measure(string name, Action action)
    {
        for (int i = 0; i < 3; i++)
        {
            action();
        }

        const int Runs = 20;
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < Runs; i++)
        {
            action();
        }

        Console.WriteLine($"{name,-45} {watch.Elapsed.TotalMilliseconds / Runs,8:0.000} ms");
    }

    /// <summary>
    /// A synthetic virtual machine.
    /// </summary>
    private sealed record Vm(string Id, string Name, string Notes, LibraryStateKind StateKind) : ILibrarySearchable;
}
