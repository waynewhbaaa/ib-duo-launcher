#if !PREVIEW
#error Do not include Preview sources in a connected build.
#endif
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// All state belongs to this window. This backend has no external resources.
internal sealed class DemoCabinet : ICabinet
{
    public bool Exited { get; private set; }
    public bool Seen => !Exited;
    public bool Closing => Exited;
    public bool Exact { get; }
    public bool Reaped { get; private set; }
    public string State { get; }
    internal bool Minimized, IgnoreResize;
    internal int Placements { get; private set; }
    internal WindowFrame Frame = new WindowFrame(new IntPtr(1), new Rectangle(80,80,1944,1138),
        new Rectangle(0,0,3840,2088), new Size(1920,1080));
    public WindowFrame Measure() => !Exact || Exited || Minimized ? null : Frame;
    public bool TryPlace(WindowFrame observed, Rectangle target)
    {
        if (!observed.Same(Measure()) || !Frame.Work.Contains(target)) return false;
        Placements++;
        if (!IgnoreResize)
            Frame = new WindowFrame(Frame.Handle,target,Frame.Work,
                new Size(target.Width-(Frame.Outer.Width-Frame.Client.Width),
                         target.Height-(Frame.Outer.Height-Frame.Client.Height)));
        return true;
    }
    internal DemoCabinet(bool monitor, bool warning = false)
    {
        State = monitor ? "模拟演示中" : warning ? "模拟等待心跳" : "模拟对战进行中";
        Exact = !monitor;
    }
    public void Poll(bool autoClose) { }
    public void RequestClose() => Exited = true;
    public void EndAfterConfirmation() { Reaped = true; Exited = true; }
    public void Dispose() { Exited = true; }
}

internal sealed class DemoBackend : ILauncherBackend
{
    internal bool Connected { get; private set; }
    internal DemoCabinet Client { get; private set; }
    Settings options;
    public bool NetworkReady() => Connected;
    public bool CabinetBusy(string cabinet) => false;
    public Settings LoadSettings() => options;
    internal int InputSaves { get; private set; }
    public void SaveSettings(string resolution, bool? controller)
    {
        Settings.Assert(resolution==null && controller.HasValue, "窗口大小不应写入游戏设置。");
        InputSaves++;
        settingsData = Settings.Edited(settingsData, Peer, resolution, controller);
        options = Settings.Validate(settingsData, Peer);
    }
    public void Check() => Settings.Validate(settingsData, Peer);
    public void Dispose() { Client?.Dispose(); }
    byte[] settingsData;

    internal void Reset(Keys scene)
    {
        bool fresh = scene == Keys.F5, live = scene == Keys.F6 || scene == Keys.F7;
        Connected = !fresh;
        Client = live ? new DemoCabinet(false, scene == Keys.F7) : null;
        settingsData = DemoSettings.Create(Peer);
        InputSaves = 0;
        options = Settings.Validate(settingsData, Peer);
#if PEER
        Installed = !fresh;
        Shared = true;
        SourceSelected = false;
#else
        service = allowed = live;
        monitor = live ? new DemoCabinet(true) : null;
        feed.Populate(scene);
#endif
    }
#if PEER
    const bool Peer = true;
    public bool Installed { get; private set; }
    public bool Shared { get; private set; }
    public bool SourceSelected { get; private set; }
    public bool ChooseSource(IWin32Window parent)
    {
        if (Installed) return false;
        SourceSelected = true;
        return true;
    }
    public string Plan(bool share) => "仅预览创建流程。";
    public void Prepare(bool share, Action<string> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Settings.Assert(SourceSelected && !Installed, "请先选择示例客户端。");
        Shared = share;
        Connected = Installed = true;
    }
    public void Verify(Action<string> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Settings.Assert(Installed, "请先生成示例副本。");
        Check();
    }
    public ICabinet Launch(Action<string> report, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Settings.Assert(Installed && Client?.Exited != false, "当前状态无法预览启动。");
        return Client = new DemoCabinet(false);
    }
#else
    const bool Peer = false;
    readonly DemoFeed feed = new DemoFeed();
    bool service, allowed;
    DemoCabinet monitor;
    public IPlayerFeed Feed => feed;
    public bool Allowed(int id) => id == 1 && service && allowed;
    public bool Revoked(int id) => id == 1 && !allowed;
    public int State(CabinetRole role, out int processId)
    {
        bool on = role == CabinetRole.Service ? service : Attach(role) != null;
        processId = on ? 1 + (int)role : 0;
        return on ? 2 : 0;
    }
    public ICabinet Attach(CabinetRole role)
    {
        var current = role == CabinetRole.Client ? Client : role == CabinetRole.Monitor ? monitor : null;
        return current?.Exited == false ? current : null;
    }
    public void Execute(HostAction action)
    {
        switch(action)
        {
            case HostAction.StartService:
                Settings.Assert(!service, "模拟卡服已启动。");
                Connected = service = true;
                break;
            case HostAction.AllowPeer:
                Settings.Assert(service && !allowed, "请先启动模拟服务。");
                allowed = true;
                break;
            case HostAction.StartMonitor:
                Settings.Assert(allowed && service && monitor?.Exited != false, "模拟启动顺序有误。");
                monitor = new DemoCabinet(true);
                break;
            case HostAction.StartClient:
                Settings.Assert(monitor?.Exited == false && Client?.Exited != false, "请先开启模拟 LM。");
                Client = new DemoCabinet(false);
                break;
            case HostAction.Finish:
                Client?.RequestClose();
                monitor?.RequestClose();
                allowed = service = false;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }
#endif
}
