using System;
using System.Drawing;
using System.Threading;

// The UI and the orchestrator depend on these capabilities only. A build binds a
// single backend at compile time. No runtime code discovery or arbitrary commands.
internal interface ILauncherBackend : IDisposable
{
    bool NetworkReady();
    bool CabinetBusy(string cabinet);
    Settings LoadSettings();
    // Null keeps the current on-disk render setting. Window sizes never go through this editor.
    void SaveSettings(string resolution, bool? controller);
    void Check();
#if PEER
    bool Installed { get; }
    bool Shared { get; }
    bool ChooseSource(System.Windows.Forms.IWin32Window parent);
    bool SourceSelected { get; }
    string Plan(bool share);
    void Prepare(bool share, Action<string> report, CancellationToken token);
    void Verify(Action<string> report, CancellationToken token);
    ICabinet Launch(Action<string> report, CancellationToken token);
#else
    IPlayerFeed Feed { get; }
    void Execute(HostAction action);
    int State(CabinetRole role, out int processId);
    ICabinet Attach(CabinetRole role);
    bool Allowed(int server);
    bool Revoked(int server);
#endif
}

internal interface ICabinet : IDisposable
{
    bool Exited { get; }
    bool Seen { get; }
    bool Closing { get; }
    bool Exact { get; }
    bool Reaped { get; }
    string State { get; }
    void Poll(bool autoClose);
    WindowFrame Measure();
    bool TryPlace(WindowFrame observed, Rectangle target);
    void RequestClose();
    void EndAfterConfirmation();
}

// All rectangles are physical pixels on the monitor containing the client.
internal sealed class WindowFrame
{
    internal readonly IntPtr Handle;
    internal readonly Rectangle Outer, Work;
    internal readonly Size Client;
    internal WindowFrame(IntPtr handle, Rectangle outer, Rectangle work, Size client)
        { Handle=handle; Outer=outer; Work=work; Client=client; }
    internal bool Same(WindowFrame other) => other != null && Handle == other.Handle &&
        Outer == other.Outer && Client == other.Client && Work == other.Work;

    internal Rectangle Plan(WindowPreset preset, Size original, out Size pixels)
    {
        int borderX = Outer.Width - Client.Width, borderY = Outer.Height - Client.Height;
        int width = Work.Width - borderX, height = Work.Height - borderY;
        Settings.Assert(Client.Width > 0 && Client.Height > 0 && borderX >= 0 && borderY >= 0 &&
            width >= 320 && height >= 180, "当前工作区不足，已保留原窗口。");
        // Keep 16:9, including when the taskbar and caption make a requested size too large.
        int units = Math.Min(width / 16, height / 9);
        if (preset.Width > 0) units = Math.Min(units, preset.Width / 16);
        pixels = new Size(units * 16, units * 9);
        if (preset == WindowPreset.Original)
        {
            if (original.IsEmpty) { pixels = Client; return Outer; }
            if (original.Width <= width && original.Height <= height) pixels = original;
        }
        int w = pixels.Width + borderX, h = pixels.Height + borderY;
        int x = Math.Max(Work.Left, Math.Min(Outer.Left, Work.Right - w));
        int y = Math.Max(Work.Top, Math.Min(Outer.Top, Work.Bottom - h));
        return new Rectangle(x,y,w,h);
    }
}

// One request per user action. A later observation verifies the result. Never
// keep forcing a size if the game changes it back, or the player drags the frame.
internal sealed class WindowSizer
{
    readonly ICabinet owner;
    readonly Action<string,bool> notice;
    WindowPreset queued;
    IntPtr baselineHandle;
    Size baseline, expected;
    long deadline, stableAfter;
    bool limited;
    internal WindowFrame Frame { get; private set; }
    internal bool Pending => !expected.IsEmpty;
    internal bool Ready => Frame != null && !Pending;
    internal static string Label(Size s) => s.Width + " × " + s.Height;

    internal WindowSizer(ICabinet cabinet, Action<string,bool> feedback)
        { owner=cabinet; notice=feedback; }

    internal void AfterLaunch(WindowPreference preference, long now)
    {
        if (!preference.Automatic) return;
        queued = preference.Preset;
        deadline = now + 45000;
    }

    internal void CancelAutomatic() => queued = null;

    internal void Observe(bool ready, long now)
    {
        var previous = Frame;
        Frame = ready && owner.Seen && owner.Exact && !owner.Closing && !owner.Reaped && !owner.Exited
            ? owner.Measure() : null;
        if (Pending)
        {
            if (Frame != null && Frame.Handle == baselineHandle && expected == Frame.Client)
            {
                expected = Size.Empty;
                Confirm();
            }
            else if (now >= deadline || (Frame != null && Frame.Handle != baselineHandle))
            {
                expected = Size.Empty;
                notice("未确认目标尺寸，已停止调整。请回到标题画面后重试。",true);
            }
            return;
        }
        if (queued == null) return;
        // Wait for the same position, size and work area across several samples.
        if (Frame == null || !Frame.Same(previous)) stableAfter = now + 1300;
        if (now >= deadline)
        {
            queued = null;
            notice("窗口未就绪，已跳过自动调整。可在设置页手动应用。",true);
        }
        else if (Ready && now >= stableAfter)
        {
            var preset = queued;
            queued = null;
            try { Apply(preset,now); }
            catch (System.IO.InvalidDataException e) { notice(e.Message,true); }
        }
    }

    internal void Apply(WindowPreset preset, long now)
    {
        queued = null;
        Settings.Assert(Ready && Frame.Same(owner.Measure()), "窗口状态有变化，请等画面稳定后重试。");
        if (Frame.Handle != baselineHandle) { baselineHandle = Frame.Handle; baseline = Size.Empty; }
        var target = Frame.Plan(preset, baseline, out Size pixels);
        limited = preset.Width > pixels.Width ||
                  (preset == WindowPreset.Original && !baseline.IsEmpty && pixels != baseline);
        if (pixels == Frame.Client && target == Frame.Outer) { Confirm(); return; }
        Settings.Assert(owner.TryPlace(Frame,target), "窗口未接受尺寸调整，请检查窗口状态。");
        if (baseline.IsEmpty) baseline = Frame.Client;
        expected = pixels;
        deadline = now + 4000;
        notice("已请求 " + Label(pixels) + "，正在核对窗口大小。",false);
    }

    void Confirm() => notice("窗口 " + Label(Frame.Client) +
        (limited ? "，已按可用桌面等比缩小。" : "，渲染设置保持不变。"),false);
}

#if !PEER
internal enum HostAction { StartService, AllowPeer, StartMonitor, StartClient, Finish }
internal enum CabinetRole { Service, Monitor, Client }

internal interface IPlayerFeed
{
    EventJournal Journal { get; }
    int Revision { get; }
    bool History { get; }
    bool Live { get; }
    bool CatchingUp { get; }
    bool Registered { get; }
    bool Received { get; }
    bool Late(DateTime now);
    int IdleMinutes { get; }
    DateTime LastActivity { get; }
    DateTime LastPing { get; }
    DateTime SessionDate { get; }
    string Nickname { get; }
    string PeerVersion { get; }
    string Region { get; }
    string Phase { get; }
    string EndState { get; }
    string Read(int servicePid);
    void Event(LogSource source, string description);
}
#endif
