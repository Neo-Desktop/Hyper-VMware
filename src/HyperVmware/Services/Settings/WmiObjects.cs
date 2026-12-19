using System.Management;
using System.Runtime.Versioning;

namespace HyperVmware.Services.Settings;

/// <summary>
/// Helpers for WMI objects of the Hyper-V namespace: queries, typed property access,
/// method calls and job waits. The settings service uses these helpers for all its WMI work.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WmiObjects
{
    /// <summary>The return value of a method that started an asynchronous job.</summary>
    private const uint JobStarted = 4096;

    /// <summary>The JobState value of a job that completed without error.</summary>
    private const ushort JobCompleted = 7;

    /// <summary>The first JobState value that tells that the job failed (Terminated, Killed, Exception, Service).</summary>
    private const ushort JobFailedMinimum = 8;

    /// <summary>The time between two reads of a running job.</summary>
    private static readonly TimeSpan JobPollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Runs a WQL query and gives all the results.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results. The caller must release them.</returns>
    public static List<ManagementObject> Query(ManagementScope scope, string wql)
    {
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql));
        using ManagementObjectCollection results = searcher.Get();
        return results.Cast<ManagementObject>().ToList();
    }

    /// <summary>
    /// Runs a query on a class that an older host, or a host without a feature, does not have.
    /// The method gives an empty list for an unknown class.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The results. The caller must release them.</returns>
    public static List<ManagementObject> QueryOptional(ManagementScope scope, string wql)
    {
        try
        {
            return Query(scope, wql);
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidClass or ManagementStatus.NotFound
            or ManagementStatus.NotSupported or ManagementStatus.InvalidQuery)
        {
            return new List<ManagementObject>();
        }
    }

    /// <summary>
    /// Runs a WQL query and gives the first result. The other results are released.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <returns>The first result, or null when there are no results.</returns>
    public static ManagementObject? First(ManagementScope scope, string wql)
    {
        List<ManagementObject> all = Query(scope, wql);
        for (int i = 1; i < all.Count; i++)
        {
            all[i].Dispose();
        }

        return all.Count > 0 ? all[0] : null;
    }

    /// <summary>
    /// Runs a WQL query and gives the first result.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="wql">The WQL query text.</param>
    /// <param name="what">A short description of the object, for the error message.</param>
    /// <returns>The first result.</returns>
    /// <exception cref="HyperVServiceException">The query gave no result.</exception>
    public static ManagementObject Single(ManagementScope scope, string wql, string what) =>
        First(scope, wql) ?? throw new HyperVServiceException($"The host did not give {what}.");

    /// <summary>
    /// Reads one object from its WMI path.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="path">The full or relative WMI path.</param>
    /// <returns>The object with all its properties.</returns>
    public static ManagementObject Get(ManagementScope scope, string path)
    {
        var item = new ManagementObject(scope, new ManagementPath(path), null);
        item.Get();
        return item;
    }

    /// <summary>
    /// Gets the default settings object of a resource or feature class. Hyper-V marks these objects
    /// with an InstanceID that ends with "Default". Use the object as a template for a new device.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="className">The WMI class, for example Msvm_ResourceAllocationSettingData.</param>
    /// <param name="subType">The ResourceSubType value, or null for a feature class.</param>
    /// <returns>The default object.</returns>
    /// <exception cref="HyperVServiceException">The host has no default object.</exception>
    public static ManagementObject GetDefault(ManagementScope scope, string className, string? subType)
    {
        string wql = $"SELECT * FROM {className} WHERE InstanceID LIKE '%Default'";
        if (subType is not null)
        {
            wql += $" AND ResourceSubType = '{subType}'";
        }

        return Single(scope, wql, $"the default settings for {subType ?? className}");
    }

    /// <summary>
    /// Gives the relative WMI path of a path text, for example Msvm_X.InstanceID="...".
    /// Use it to compare paths that have different server names.
    /// </summary>
    /// <param name="path">The full or relative WMI path.</param>
    /// <returns>The relative path, or an empty text when the input is empty.</returns>
    public static string RelativePath(string? path) =>
        string.IsNullOrEmpty(path) ? string.Empty : new ManagementPath(path).RelativePath;

    /// <summary>
    /// Gives the relative WMI path of a text. A text that is not a WMI path stays the same.
    /// </summary>
    /// <param name="path">The text.</param>
    /// <returns>The relative path, or the text.</returns>
    public static string SafeRelativePath(string path)
    {
        try
        {
            string relative = RelativePath(path);
            return relative.Length > 0 ? relative : path;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    /// <summary>
    /// Reads a property. Gives null when the property is not in the class, for example on an older host.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or null.</returns>
    public static object? Read(ManagementBaseObject item, string name)
    {
        try
        {
            return item[name];
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotFound)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads a text property.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The text, or an empty text.</returns>
    public static string ReadString(ManagementBaseObject item, string name) => Read(item, name) as string ?? string.Empty;

    /// <summary>
    /// Reads a number property as <see cref="long"/>.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The number, or zero.</returns>
    public static long ReadLong(ManagementBaseObject item, string name) =>
        Read(item, name) is { } value ? Convert.ToInt64(value) : 0;

    /// <summary>
    /// Reads a Boolean property.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or false.</returns>
    public static bool ReadBool(ManagementBaseObject item, string name) => Read(item, name) is true;

    /// <summary>
    /// Reads the first item of a text array property.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The first text, or an empty text.</returns>
    public static string ReadFirst(ManagementBaseObject item, string name) =>
        Read(item, name) is string[] { Length: > 0 } values ? values[0] ?? string.Empty : string.Empty;

    /// <summary>
    /// Sets a property. The method changes the value to the CIM type of the property, so that the caller can give any number type.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The new value. Null clears the property.</param>
    public static void Write(ManagementBaseObject item, string name, object? value)
    {
        PropertyData property = item.Properties[name];
        property.Value = value is null ? null : Coerce(value, property.Type, property.IsArray);
    }

    /// <summary>
    /// Sets a property when the class has it. Older hosts do not have all the properties.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The new value.</param>
    /// <returns>True when the property was set.</returns>
    public static bool TryWrite(ManagementBaseObject item, string name, object? value)
    {
        try
        {
            Write(item, name, value);
            return true;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.NotFound)
        {
            return false;
        }
    }

    /// <summary>
    /// Gives the embedded-instance text of an object. Hyper-V methods take settings in this form.
    /// </summary>
    /// <param name="item">The WMI object.</param>
    /// <returns>The CIM-XML text.</returns>
    public static string Text(ManagementBaseObject item) => item.GetText(TextFormat.WmiDtd20);

    /// <summary>
    /// Calls a method of a WMI object and waits for its job, if the method starts one.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="target">The object that has the method, for example the management service.</param>
    /// <param name="method">The method name.</param>
    /// <param name="fill">Sets the input parameters.</param>
    /// <param name="step">A short description of the step, for the error message.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    /// <returns>The output parameters. The caller must release them.</returns>
    /// <exception cref="HyperVServiceException">The method or its job failed.</exception>
    public static ManagementBaseObject Invoke(
        ManagementScope scope,
        ManagementObject target,
        string method,
        Action<ManagementBaseObject> fill,
        string step,
        CancellationToken cancellationToken)
    {
        using ManagementBaseObject input = target.GetMethodParameters(method);
        fill(input);
        ManagementBaseObject output = target.InvokeMethod(method, input, null);

        uint code = Convert.ToUInt32(output["ReturnValue"]);
        if (code == JobStarted)
        {
            WaitForJob(scope, output["Job"] as string, step, cancellationToken);
        }
        else if (code != 0)
        {
            output.Dispose();
            throw new HyperVServiceException($"{step} failed: {ReturnCodeText(code)} (code {code}).");
        }

        return output;
    }

    /// <summary>
    /// Calls a method and releases the output parameters.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="target">The object that has the method.</param>
    /// <param name="method">The method name.</param>
    /// <param name="fill">Sets the input parameters.</param>
    /// <param name="step">A short description of the step, for the error message.</param>
    /// <param name="cancellationToken">Token to stop the wait.</param>
    public static void Call(
        ManagementScope scope, ManagementObject target, string method, Action<ManagementBaseObject> fill, string step, CancellationToken cancellationToken)
    {
        using ManagementBaseObject output = Invoke(scope, target, method, fill, step, cancellationToken);
    }

    /// <summary>
    /// Waits until a Hyper-V job completes.
    /// </summary>
    /// <param name="scope">The connected WMI scope.</param>
    /// <param name="jobPath">The WMI path of the Msvm_ConcreteJob.</param>
    /// <param name="step">A short description of the step, for the error message.</param>
    /// <param name="cancellationToken">Token to stop the wait. The job continues on the host.</param>
    /// <exception cref="HyperVServiceException">The job failed.</exception>
    private static void WaitForJob(ManagementScope scope, string? jobPath, string step, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(jobPath))
        {
            return;
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using ManagementObject job = Get(scope, jobPath);
            ushort state = Convert.ToUInt16(job["JobState"]);
            if (state == JobCompleted)
            {
                return;
            }

            if (state >= JobFailedMinimum)
            {
                string detail = ReadString(job, "ErrorDescription");
                throw new HyperVServiceException($"{step} failed: {(detail.Length > 0 ? detail : "the host job stopped with an error")}");
            }

            Thread.Sleep(JobPollInterval);
        }
    }

    /// <summary>
    /// Changes a value to the .NET type that agrees with a CIM type.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="type">The CIM type of the property.</param>
    /// <param name="isArray">True when the property is an array.</param>
    /// <returns>The changed value.</returns>
    private static object Coerce(object value, CimType type, bool isArray)
    {
        if (isArray)
        {
            if (value is not System.Collections.IEnumerable items || value is string)
            {
                throw new ArgumentException("An array property needs a list value.", nameof(value));
            }

            var list = items.Cast<object>().Select(v => Coerce(v, type, false)).ToList();
            Array result = Array.CreateInstance(ElementType(type), list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                result.SetValue(list[i], i);
            }

            return result;
        }

        return type switch
        {
            CimType.UInt8 => Convert.ToByte(value),
            CimType.UInt16 => Convert.ToUInt16(value),
            CimType.UInt32 => Convert.ToUInt32(value),
            CimType.UInt64 => Convert.ToUInt64(value),
            CimType.SInt8 => Convert.ToSByte(value),
            CimType.SInt16 => Convert.ToInt16(value),
            CimType.SInt32 => Convert.ToInt32(value),
            CimType.SInt64 => Convert.ToInt64(value),
            CimType.Boolean => Convert.ToBoolean(value),
            CimType.String or CimType.Reference or CimType.DateTime => Convert.ToString(value) ?? string.Empty,
            _ => value,
        };
    }

    /// <summary>
    /// Gives the .NET element type for a CIM type.
    /// </summary>
    /// <param name="type">The CIM type.</param>
    /// <returns>The .NET type.</returns>
    private static Type ElementType(CimType type) => type switch
    {
        CimType.UInt8 => typeof(byte),
        CimType.UInt16 => typeof(ushort),
        CimType.UInt32 => typeof(uint),
        CimType.UInt64 => typeof(ulong),
        CimType.SInt8 => typeof(sbyte),
        CimType.SInt16 => typeof(short),
        CimType.SInt32 => typeof(int),
        CimType.SInt64 => typeof(long),
        CimType.Boolean => typeof(bool),
        _ => typeof(string),
    };

    /// <summary>
    /// Changes a Hyper-V method return code to a text for the user.
    /// </summary>
    /// <param name="code">The return code.</param>
    /// <returns>The text.</returns>
    private static string ReturnCodeText(uint code) => code switch
    {
        32768 => "the operation failed",
        32769 => "access is denied",
        32770 => "the operation is not supported",
        32771 => "the status is not known",
        32772 => "the operation timed out",
        32773 => "a parameter is not correct",
        32774 => "the system is in use",
        32775 => "the virtual machine is not in the correct state for this change (power it off first)",
        32776 => "a data type is not correct",
        32777 => "the system is not available",
        32778 => "there is not sufficient memory",
        32779 => "the file was not found",
        _ => "the host gave an error",
    };
}
