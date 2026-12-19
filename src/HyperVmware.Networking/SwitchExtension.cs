namespace HyperVmware.Networking;

/// <summary>
/// The type of a Hyper-V switch extension. The values are the values of the WMI property
/// Msvm_EthernetSwitchExtension.ExtensionType.
/// </summary>
public enum SwitchExtensionKind
{
    /// <summary>The host does not give the type.</summary>
    Unknown = 0,

    /// <summary>The extension monitors the traffic. It cannot change or drop packets.</summary>
    Capture = 1,

    /// <summary>The extension can inspect, change and drop packets.</summary>
    Filter = 2,

    /// <summary>The extension decides where the packets go. A switch can have only one forwarding extension on.</summary>
    Forwarding = 3,

    /// <summary>A monitoring extension.</summary>
    Monitoring = 4,

    /// <summary>A part of the switch. It is not a third-party extension.</summary>
    Native = 5,
}

/// <summary>
/// One extension that is bound to a virtual switch.
/// </summary>
/// <param name="Id">The unique name of the extension (the WMI Name property). It is the same on all switches.</param>
/// <param name="Name">The display name, for example "Microsoft Windows Filtering Platform".</param>
/// <param name="Vendor">The vendor.</param>
/// <param name="Version">The version, for example "10.0".</param>
/// <param name="Kind">The extension type.</param>
/// <param name="Enabled">True when the extension is on for this switch.</param>
public sealed record SwitchExtension(
    string Id,
    string Name,
    string Vendor,
    string Version,
    SwitchExtensionKind Kind,
    bool Enabled);

/// <summary>
/// The rules of the switch extensions: the checks and the change detection.
/// </summary>
public static class SwitchExtensionRules
{
    /// <summary>
    /// Finds the problems in the extensions of a switch.
    /// </summary>
    /// <param name="label">The switch label for the error text.</param>
    /// <param name="extensions">The extensions, in their order.</param>
    /// <returns>The problems. An empty list when the extensions are correct.</returns>
    public static IReadOnlyList<string> Validate(string label, IReadOnlyList<SwitchExtension> extensions)
    {
        int forwarding = 0;
        foreach (SwitchExtension extension in extensions)
        {
            if (extension.Enabled && extension.Kind == SwitchExtensionKind.Forwarding)
            {
                forwarding++;
            }
        }

        return forwarding > 1
            ? [$"{label}: only one forwarding extension can be on. Turn off the other forwarding extensions."]
            : [];
    }

    /// <summary>
    /// Gives true when two extension lists have the same extensions, the same states and the same order.
    /// </summary>
    /// <param name="a">The first list.</param>
    /// <param name="b">The second list.</param>
    /// <returns>True when the lists are the same.</returns>
    public static bool Same(IReadOnlyList<SwitchExtension> a, IReadOnlyList<SwitchExtension> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].Id, b[i].Id, StringComparison.OrdinalIgnoreCase) || a[i].Enabled != b[i].Enabled)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives true when two extension lists have the same order. The states are not compared.
    /// </summary>
    /// <param name="a">The first list.</param>
    /// <param name="b">The second list.</param>
    /// <returns>True when the order is the same.</returns>
    public static bool SameOrder(IReadOnlyList<SwitchExtension> a, IReadOnlyList<SwitchExtension> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].Id, b[i].Id, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the extensions whose state is different in the updated list.
    /// </summary>
    /// <param name="original">The extensions as the host has them.</param>
    /// <param name="updated">The extensions as the user wants them.</param>
    /// <returns>The extensions of <paramref name="updated"/> that have a new state.</returns>
    public static IReadOnlyList<SwitchExtension> StateChanges(
        IReadOnlyList<SwitchExtension> original, IReadOnlyList<SwitchExtension> updated)
    {
        var changed = new List<SwitchExtension>();
        foreach (SwitchExtension extension in updated)
        {
            foreach (SwitchExtension old in original)
            {
                if (string.Equals(old.Id, extension.Id, StringComparison.OrdinalIgnoreCase))
                {
                    if (old.Enabled != extension.Enabled)
                    {
                        changed.Add(extension);
                    }

                    break;
                }
            }
        }

        return changed;
    }
}
