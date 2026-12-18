namespace HyperVmware.Models.Replication;

/// <summary>
/// The Hyper-V Replica rules that do not need a host: which operation the role and the state of a virtual machine permit,
/// the checks of the settings, and the compare of server names. The services and the dialogs use the same rules,
/// so that a dialog disables a button for the same reason that the service refuses the operation.
/// Each check gives a problem text for the user, or null when there is no problem.
/// </summary>
public static class ReplicationRules
{
    /// <summary>The default HTTP port for Kerberos authentication.</summary>
    public const int KerberosPort = 80;

    /// <summary>The default HTTPS port for certificate authentication.</summary>
    public const int CertificatePort = 443;

    /// <summary>The primary server name of an authorization entry that permits all authenticated servers.</summary>
    public const string AnyServer = "*";

    /// <summary>The most additional hourly recovery points that Hyper-V keeps.</summary>
    public const int MaxRecoveryPoints = 24;

    /// <summary>The most hours between two application-consistent recovery points.</summary>
    public const int MaxAppConsistentHours = 12;

    /// <summary>The latest start time of a scheduled initial replication, from now.</summary>
    public static readonly TimeSpan MaxStartDelay = TimeSpan.FromDays(7);

    /// <summary>The replication intervals that Hyper-V permits, in seconds.</summary>
    public static IReadOnlyList<int> Intervals { get; } = new[] { 30, 300, 900 };

    /// <summary>
    /// Tells why an operation is not permitted on a virtual machine now.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="info">The replication data and the power state of the virtual machine.</param>
    /// <returns>The problem text, or null when the operation is permitted.</returns>
    public static string? ActionProblem(ReplicationAction action, VmReplicationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        VmReplicationMode mode = info.Mode;
        VmReplicationState state = info.State;
        bool failedOver = state is VmReplicationState.FailedOverWaitingCompletion or VmReplicationState.FailedOver;

        return action switch
        {
            ReplicationAction.Enable => mode == VmReplicationMode.None
                ? null
                : "Replication is already enabled on this virtual machine.",
            ReplicationAction.StartInitialReplication =>
                RequireMode(mode, VmReplicationMode.Primary, "on the primary virtual machine")
                ?? (state == VmReplicationState.ReadyForInitialReplication ? null : "The initial replication has already started."),
            ReplicationAction.Pause =>
                RequireMode(mode, VmReplicationMode.Primary, "on the primary virtual machine")
                ?? (state == VmReplicationState.Replicating ? null : "Only a virtual machine that replicates can be paused."),
            ReplicationAction.Resume =>
                RequireMode(mode, VmReplicationMode.Primary, "on the primary virtual machine")
                ?? (state is VmReplicationState.Suspended or VmReplicationState.ResynchronizationSuspended ? null : "Replication is not paused."),
            ReplicationAction.Remove => mode switch
            {
                VmReplicationMode.None => "Replication is not enabled on this virtual machine.",
                VmReplicationMode.TestReplica => "This is a test virtual machine. Stop the test failover on the Replica virtual machine.",
                _ => info.TestVmId is not null ? "Stop the test failover first." : null,
            },
            ReplicationAction.TestFailover =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine")
                ?? (info.TestVmId is not null ? $"The test virtual machine {info.TestVmName} exists. Stop the test failover first."
                    : failedOver ? "The virtual machine has failed over. A test failover is not possible."
                    : state is VmReplicationState.ReadyForInitialReplication or VmReplicationState.InitialReplicationInProgress
                        ? "The initial replication is not complete. There is no recovery point."
                    : null),
            ReplicationAction.StopTestFailover =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine")
                ?? (info.TestVmId is null ? "No test failover runs." : null),
            ReplicationAction.PreparePlannedFailover =>
                RequireMode(mode, VmReplicationMode.Primary, "on the primary virtual machine")
                ?? RequireOff(info, "Shut down the virtual machine before a planned failover.")
                ?? (state is VmReplicationState.Replicating or VmReplicationState.PreparedForFailover
                    ? null
                    : $"The replication state is \"{VmReplicationText.State(state)}\". A planned failover needs a virtual machine that replicates."),
            ReplicationAction.Failover =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine")
                ?? RequireOff(info, "The Replica virtual machine must be off.")
                ?? (info.TestVmId is not null ? "Stop the test failover first."
                    : failedOver ? "The virtual machine has already failed over."
                    : state is VmReplicationState.ReadyForInitialReplication or VmReplicationState.InitialReplicationInProgress
                        ? "The initial replication is not complete. There is no recovery point."
                    : null),
            ReplicationAction.CompleteFailover =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine")
                ?? (state == VmReplicationState.FailedOverWaitingCompletion ? null : "No failover waits for completion."),
            ReplicationAction.CancelFailover =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine")
                ?? (state != VmReplicationState.FailedOverWaitingCompletion ? "No failover waits for completion."
                    : RequireOff(info, "Shut down the Replica virtual machine before you cancel the failover.")),
            ReplicationAction.Reverse =>
                RequireMode(mode, VmReplicationMode.Replica, "on the Replica virtual machine that failed over")
                ?? (failedOver ? null : "Reverse replication is possible only after a failover."),
            _ => "The operation is not known.",
        };
    }

    /// <summary>
    /// Checks the replication settings of the Enable Replication and Reverse Replication dialogs.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The problem text, or null when the settings are correct.</returns>
    public static string? SettingsProblem(VmReplicationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.ReplicaServer))
        {
            return "Type the name of the Replica server.";
        }

        if (!IsValidServerName(settings.ReplicaServer))
        {
            return $"\"{settings.ReplicaServer.Trim()}\" is not a correct server name.";
        }

        if (settings.Port is < 1 or > 65535)
        {
            return "The port must be from 1 to 65535.";
        }

        if (settings.Authentication == ReplicationAuthentication.Certificate && !IsValidThumbprint(settings.CertificateThumbprint))
        {
            return "Certificate authentication needs the thumbprint of a certificate (40 hexadecimal characters).";
        }

        if (!Intervals.Contains(settings.IntervalSeconds))
        {
            return "The replication frequency must be 30 seconds, 5 minutes or 15 minutes.";
        }

        if (settings.RecoveryPoints is < 0 or > MaxRecoveryPoints)
        {
            return $"The number of additional recovery points must be from 0 to {MaxRecoveryPoints}.";
        }

        if (settings.AppConsistentIntervalHours is < 0 or > MaxAppConsistentHours)
        {
            return $"The interval of the application-consistent recovery points must be from 1 to {MaxAppConsistentHours} hours.";
        }

        if (settings.AppConsistentIntervalHours > 0 && settings.RecoveryPoints == 0)
        {
            return "Application-consistent recovery points need additional hourly recovery points.";
        }

        return null;
    }

    /// <summary>
    /// Checks how and when the initial replication starts.
    /// </summary>
    /// <param name="initial">The initial replication.</param>
    /// <param name="now">The time now, in local time.</param>
    /// <returns>The problem text, or null when the values are correct.</returns>
    public static string? InitialProblem(InitialReplication initial, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(initial);
        if (initial.Method == InitialReplicationMethod.Export && !IsFullPath(initial.ExportPath))
        {
            return "Type the full path of the export folder on the host, for example D:\\Replica\\Export.";
        }

        if (initial.StartTime is { } start)
        {
            if (start <= now)
            {
                return "The start time must be in the future.";
            }

            if (start - now > MaxStartDelay)
            {
                return "The start time must be in the next 7 days.";
            }
        }

        return null;
    }

    /// <summary>
    /// Checks the Replica server settings of a host.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The problem text, or null when the settings are correct.</returns>
    public static string? ServerProblem(ReplicaServerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.Enabled)
        {
            return null;
        }

        if (!settings.AllowKerberos && !settings.AllowCertificate)
        {
            return "Select one or two authentication types.";
        }

        if (settings.AllowKerberos && settings.KerberosPort is < 1 or > 65535)
        {
            return "The Kerberos (HTTP) port must be from 1 to 65535.";
        }

        if (settings.AllowCertificate && settings.CertificatePort is < 1 or > 65535)
        {
            return "The certificate (HTTPS) port must be from 1 to 65535.";
        }

        if (settings.AllowKerberos && settings.AllowCertificate && settings.KerberosPort == settings.CertificatePort)
        {
            return "The HTTP port and the HTTPS port must be different.";
        }

        if (settings.AllowCertificate && !IsValidThumbprint(settings.CertificateThumbprint))
        {
            return "Certificate authentication needs the thumbprint of the server certificate (40 hexadecimal characters).";
        }

        if (settings.Authorization.Count == 0)
        {
            return "Add the primary servers that can send replication to this server, or permit all authenticated servers.";
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ReplicaAuthorizationEntry entry in settings.Authorization)
        {
            string name = entry.PrimaryServer.Trim();
            if (name.Length == 0)
            {
                return "Type the name of each primary server.";
            }

            if (name != AnyServer && !IsValidServerName(name.Replace("*", "a", StringComparison.Ordinal)))
            {
                return $"\"{name}\" is not a correct server name.";
            }

            if (!IsFullPath(entry.StorageLocation))
            {
                return $"Type the full path of the folder for the replica files of {name}, for example D:\\Hyper-V\\Replica.";
            }

            if (!names.Add(name))
            {
                return $"The primary server {name} is in the list two times.";
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the settings for a new replication to a server: the Hyper-V defaults (Kerberos on port 80, 5 minutes,
    /// only the latest recovery point, compression on).
    /// </summary>
    /// <param name="replicaServer">The Replica server name.</param>
    /// <returns>The settings.</returns>
    public static VmReplicationSettings DefaultSettings(string replicaServer) => new() { ReplicaServer = replicaServer.Trim() };

    /// <summary>
    /// Gives the settings that send the changes of a failed-over virtual machine back to its original primary server.
    /// The other values stay the same as the values of the original replication.
    /// </summary>
    /// <param name="info">The replication data of the virtual machine that failed over.</param>
    /// <returns>The settings for reverse replication.</returns>
    public static VmReplicationSettings ReverseSettings(VmReplicationInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return (info.Settings ?? DefaultSettings(info.PrimaryServer)) with { ReplicaServer = info.PrimaryServer.Trim() };
    }

    /// <summary>
    /// Gives the default port of an authentication type.
    /// </summary>
    /// <param name="authentication">The authentication type.</param>
    /// <returns>80 for Kerberos, 443 for a certificate.</returns>
    public static int DefaultPort(ReplicationAuthentication authentication) =>
        authentication == ReplicationAuthentication.Certificate ? CertificatePort : KerberosPort;

    /// <summary>
    /// Tells if two server names are the same server. The compare ignores case. A short name is the same as a full
    /// name that starts with it ("hv-dr01" and "hv-dr01.contoso.com"), because replication settings often keep the full name
    /// and the user often connects with the short name.
    /// </summary>
    /// <param name="a">The first name.</param>
    /// <param name="b">The second name.</param>
    /// <returns>True when the names are the same server.</returns>
    public static bool SameServer(string? a, string? b)
    {
        string x = a?.Trim().TrimEnd('.') ?? string.Empty;
        string y = b?.Trim().TrimEnd('.') ?? string.Empty;
        if (x.Length == 0 || y.Length == 0)
        {
            return false;
        }

        if (x.Equals(y, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Compare a short name with the first label of a full name. Two full names must be the same.
        bool xShort = !x.Contains('.');
        bool yShort = !y.Contains('.');
        if (xShort == yShort)
        {
            return false;
        }

        string shortName = xShort ? x : y;
        string fullName = xShort ? y : x;
        return fullName.StartsWith(shortName + ".", StringComparison.OrdinalIgnoreCase) && !IsIpAddress(fullName);
    }

    /// <summary>
    /// Removes the spaces and the invisible characters from a certificate thumbprint and changes it to upper case.
    /// The certificate dialog of Windows gives thumbprints with spaces and a hidden mark at the start.
    /// </summary>
    /// <param name="thumbprint">The thumbprint text.</param>
    /// <returns>The thumbprint with only hexadecimal characters, in upper case.</returns>
    public static string NormalizeThumbprint(string? thumbprint) =>
        new string((thumbprint ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>
    /// Tells if a text is a SHA-1 certificate thumbprint: 40 hexadecimal characters after <see cref="NormalizeThumbprint"/>.
    /// </summary>
    /// <param name="thumbprint">The thumbprint text.</param>
    /// <returns>True for a correct thumbprint.</returns>
    public static bool IsValidThumbprint(string? thumbprint)
    {
        string value = NormalizeThumbprint(thumbprint);
        return value.Length == 40 && value.All(char.IsAsciiHexDigit);
    }

    /// <summary>
    /// Tells if a text is a correct host name (RFC 1123 labels) or an IPv4 address.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>True for a correct name.</returns>
    public static bool IsValidServerName(string? name)
    {
        string value = name?.Trim().TrimEnd('.') ?? string.Empty;
        if (value.Length is 0 or > 253)
        {
            return false;
        }

        if (IsIpAddress(value))
        {
            return true;
        }

        foreach (string label in value.Split('.'))
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-'
                || !label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tells if a path is a full path on a Windows host: a drive path (D:\...) or a network path (\\server\share).
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a full path.</returns>
    public static bool IsFullPath(string? path)
    {
        string p = path?.Trim() ?? string.Empty;
        bool drive = p.Length >= 3 && char.IsAsciiLetter(p[0]) && p[1] == ':' && p[2] is '\\' or '/';
        bool unc = p.Length > 2 && p.StartsWith(@"\\", StringComparison.Ordinal);
        return drive || unc;
    }

    /// <summary>
    /// Gives a problem text when the role of the virtual machine is not the necessary role.
    /// </summary>
    /// <param name="actual">The role of the virtual machine.</param>
    /// <param name="required">The necessary role.</param>
    /// <param name="where">Where the operation is possible, for the text, for example "on the Replica virtual machine".</param>
    /// <returns>The problem text, or null.</returns>
    private static string? RequireMode(VmReplicationMode actual, VmReplicationMode required, string where) =>
        actual == required ? null
        : actual == VmReplicationMode.None ? "Replication is not enabled on this virtual machine."
        : $"This operation is possible only {where}. This virtual machine is the {VmReplicationText.Mode(actual).ToLowerInvariant()}.";

    /// <summary>
    /// Gives a problem text when the virtual machine is not off.
    /// </summary>
    /// <param name="info">The replication data with the power state.</param>
    /// <param name="text">The problem text.</param>
    /// <returns>The problem text, or null when the virtual machine is off.</returns>
    private static string? RequireOff(VmReplicationInfo info, string text) => info.PowerState == VmState.Off ? null : text;

    /// <summary>
    /// Tells if a text is an IPv4 address.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>True for four numbers from 0 to 255 with dots between them.</returns>
    private static bool IsIpAddress(string value)
    {
        string[] parts = value.Split('.');
        return parts.Length == 4 && parts.All(p => p.Length is > 0 and <= 3 && p.All(char.IsAsciiDigit) && int.Parse(p) <= 255);
    }
}
