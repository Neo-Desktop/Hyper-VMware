using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace HyperVmware.Consoles;

/// <summary>
/// The non-scriptable interface of the Remote Desktop ActiveX control (mstscax.dll).
/// The slot order is the same as the type library, from IMsTscNonScriptable to IMsRdpClientNonScriptable5.
/// Version 5 is on Windows 7 and later.
/// Only the members that this application calls have correct parameter types. The other members are placeholders
/// that keep the slot order. Do not call them.
/// </summary>
[ComImport]
[Guid("4F6996D5-D7B1-412C-B0FF-063718566907")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[SupportedOSPlatform("windows")]
internal interface IMsRdpClientNonScriptable5
{
    // IMsTscNonScriptable

    /// <summary>Sets the password for the connection, as clear text.</summary>
    /// <param name="password">The password.</param>
    void SetClearTextPassword([MarshalAs(UnmanagedType.BStr)] string password);

    /// <summary>Placeholder. Do not call.</summary>
    void Slot02();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot03();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot04();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot05();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot06();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot07();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot08();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot09();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot10();

    // IMsRdpClientNonScriptable

    /// <summary>Placeholder. Do not call.</summary>
    void Slot11();

    /// <summary>
    /// Sends keys to the remote session.
    /// </summary>
    /// <param name="numKeys">The number of keys.</param>
    /// <param name="keyUp">For each key: VARIANT_BOOL true (-1) for key up, false (0) for key down.</param>
    /// <param name="keyData">For each key: the scan code.</param>
    void SendKeys(
        int numKeys,
        [In, MarshalAs(UnmanagedType.LPArray)] short[] keyUp,
        [In, MarshalAs(UnmanagedType.LPArray)] int[] keyData);

    // IMsRdpClientNonScriptable2

    /// <summary>Placeholder. Do not call.</summary>
    void Slot13();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot14();

    // IMsRdpClientNonScriptable3

    /// <summary>Placeholder. Do not call.</summary>
    void Slot15();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot16();

    /// <summary>Sets whether the control asks the user for credentials.</summary>
    /// <param name="value">True to ask.</param>
    void SetPromptForCredentials([MarshalAs(UnmanagedType.VariantBool)] bool value);

    /// <summary>Placeholder. Do not call.</summary>
    void Slot18();

    /// <summary>Sets whether the control negotiates the security layer.</summary>
    /// <param name="value">False for the Hyper-V console.</param>
    void SetNegotiateSecurityLayer([MarshalAs(UnmanagedType.VariantBool)] bool value);

    /// <summary>Placeholder. Do not call.</summary>
    void Slot20();

    /// <summary>Sets whether CredSSP (Network Level Authentication) is on.</summary>
    /// <param name="value">True for the Hyper-V console.</param>
    void SetEnableCredSspSupport([MarshalAs(UnmanagedType.VariantBool)] bool value);

    /// <summary>Placeholder. Do not call.</summary>
    void Slot22();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot23();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot24();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot25();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot26();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot27();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot28();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot29();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot30();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot31();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot32();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot33();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot34();

    // IMsRdpClientNonScriptable4

    /// <summary>Placeholder. Do not call.</summary>
    void Slot35();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot36();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot37();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot38();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot39();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot40();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot41();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot42();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot43();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot44();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot45();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot46();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot47();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot48();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot49();

    /// <summary>Placeholder. Do not call.</summary>
    void Slot50();

    // IMsRdpClientNonScriptable5

    /// <summary>Sets whether the control uses more than one client monitor. Set it before the connection starts.</summary>
    /// <param name="value">True to use the monitors of the "SelectedMonitors" property, or each monitor when that property is not set.</param>
    void SetUseMultimon([MarshalAs(UnmanagedType.VariantBool)] bool value);

    /// <summary>Gets whether the control uses more than one client monitor.</summary>
    /// <returns>True when the control uses more than one monitor.</returns>
    [return: MarshalAs(UnmanagedType.VariantBool)]
    bool GetUseMultimon();

    /// <summary>Gets the number of monitors in the remote session.</summary>
    /// <returns>The number of monitors.</returns>
    uint GetRemoteMonitorCount();

    /// <summary>Gets the bounding box of the monitors in the remote session.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    void GetRemoteMonitorsBoundingBox(out int left, out int top, out int right, out int bottom);
}

/// <summary>
/// The extended settings interface of the Remote Desktop ActiveX control. It sets named properties.
/// </summary>
[ComImport]
[Guid("302D8188-0052-4807-806A-362B628F9AC5")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[SupportedOSPlatform("windows")]
internal interface IMsRdpExtendedSettings
{
    /// <summary>
    /// Sets a named property.
    /// </summary>
    /// <param name="name">The property name, for example "DisableCredentialsDelegation".</param>
    /// <param name="value">The value.</param>
    void SetProperty([MarshalAs(UnmanagedType.BStr)] string name, [In] ref object value);
}

/// <summary>
/// The events of the Remote Desktop ActiveX control that the application uses. The control ignores the events that are not here.
/// </summary>
[ComImport]
[Guid("336D5562-EFA8-482E-8CB3-C5C0FC7A7DB6")]
[InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
[SupportedOSPlatform("windows")]
internal interface IMsTscAxEvents
{
    /// <summary>The user or the application asked for full screen, and the container must show it.</summary>
    [DispId(8)]
    void OnRequestGoFullScreen();

    /// <summary>The user or the application asked to leave full screen, and the container must do it.</summary>
    [DispId(9)]
    void OnRequestLeaveFullScreen();

    /// <summary>The resolution of the remote display changed.</summary>
    /// <param name="width">The new width in pixels.</param>
    /// <param name="height">The new height in pixels.</param>
    [DispId(12)]
    void OnRemoteDesktopSizeChange(int width, int height);
}

/// <summary>
/// A Windows Forms host for the Remote Desktop ActiveX control, version 9 (MsRdpClient9NotSafeForScripting).
/// Version 9 is on Windows 8.1, Windows Server 2012 R2 and later.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class RdpAxHost : System.Windows.Forms.AxHost
{
    private const string MsRdpClient9NotSafeForScriptingClsid = "8b918b82-7985-4c24-89df-c33ad2bbfbcd";

    private ConnectionPointCookie? _events;

    /// <summary>
    /// Makes the host. The ActiveX control is made when the host gets a window handle.
    /// </summary>
    public RdpAxHost()
        : base(MsRdpClient9NotSafeForScriptingClsid)
    {
    }

    /// <summary>The ActiveX control object, or null before the host has a window handle.</summary>
    public object? Ocx => GetOcx();

    /// <summary>
    /// Occurs when the control asks its container to enter (true) or leave (false) full screen.
    /// It occurs only when the property ContainerHandledFullScreen is on.
    /// </summary>
    public event Action<bool>? FullScreenRequested;

    /// <summary>Occurs when the resolution of the remote display changes, and once for each new connection.</summary>
    public event Action<System.Drawing.Size>? RemoteSizeChanged;

    /// <inheritdoc />
    protected override void CreateSink() => _events = new ConnectionPointCookie(GetOcx(), new EventSink(this), typeof(IMsTscAxEvents));

    /// <inheritdoc />
    protected override void DetachSink()
    {
        _events?.Disconnect();
        _events = null;
    }

    /// <summary>
    /// Gets the events of the control and raises the events of the host. The host raises them after the call of the control
    /// returns, because a handler can change the window of the control.
    /// </summary>
    /// <param name="owner">The host.</param>
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class EventSink(RdpAxHost owner) : IMsTscAxEvents
    {
        /// <inheritdoc />
        public void OnRequestGoFullScreen() => Post(() => owner.FullScreenRequested?.Invoke(true));

        /// <inheritdoc />
        public void OnRequestLeaveFullScreen() => Post(() => owner.FullScreenRequested?.Invoke(false));

        /// <inheritdoc />
        public void OnRemoteDesktopSizeChange(int width, int height)
            => Post(() => owner.RemoteSizeChanged?.Invoke(new System.Drawing.Size(width, height)));

        /// <summary>
        /// Runs an action later on the thread of the host.
        /// </summary>
        /// <param name="action">The action.</param>
        private void Post(Action action)
        {
            if (owner.IsHandleCreated)
            {
                owner.BeginInvoke(action);
            }
        }
    }
}
