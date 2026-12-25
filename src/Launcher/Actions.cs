using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Ink;

internal sealed partial class Desktop
{
    CancellationTokenSource cancel;
    bool CanCancel => busy && cancel != null;
    int ticks;
    readonly System.Diagnostics.Stopwatch sessionClock = System.Diagnostics.Stopwatch.StartNew();
    ICabinet trackedClient;
    WindowSizer sizing;
    WindowPreference savedWindow = WindowPreference.Default;
    WindowPreset selectedWindow = WindowPreset.Original;
    bool automaticWindow;
    bool ProfileReady => profile != null && (!Peer || installed);
    bool CanEditInput => !busy && ProfileReady && client == null && clientState==0 && monitor==null && lmState==0;
    bool CanApplySize => !busy && ProfileReady && (client==null ? clientState==0 :
        clientState==2 && trackedClient==client && sizing?.Ready==true);
#if !PREVIEW
    static string PreferenceFolder
    {
        get
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Settings.Assert(Path.IsPathRooted(local), "本机窗口偏好目录不可用。");
            return Path.Combine(local, "IB-Duo-Launcher");
        }
    }
#endif
    void SelectWindow(WindowPreference preference)
    {
        savedWindow = preference;
        selectedWindow = preference.Preset;
        automaticWindow = preference.Automatic;
    }

    void TrackWindow()
    {
        if (trackedClient == client) return;
        trackedClient = client;
        sizing = client == null ? null : new WindowSizer(client,
            (detail,warn)=>ShowStatus(detail,warn ? Amber : Green));
    }

    void ClientStarted()
    {
        // Attaching to an existing game never arms automatic sizing.
        TrackWindow();
        sizing?.AfterLaunch(savedWindow,sessionClock.ElapsedMilliseconds);
    }
#if PREVIEW
    internal static readonly bool PreviewMode = true;
#else
    internal static readonly bool PreviewMode = false;
#endif
    bool Yes(string details)
    {
        if (PreviewMode) return true;
        return MessageBox.Show(this, details, "IB Duo", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                               MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
    static string Describe(Exception e)
    {
        if (e is InvalidDataException) return e.Message;
        if (e is OperationCanceledException) return "操作已取消。原版未更改，未启动游戏。";
        if (e is UnauthorizedAccessException) return "目录权限不足，请使用本地可写目录。";
        if (e is FileNotFoundException f)
        {
            var name = Path.GetFileName(f.FileName ?? "");
            return "缺少必要文件 " + name + "，请核对原版与 Hook 1.3.18。";
        }
        if (e is DirectoryNotFoundException) return "缺少游戏目录，请检查安装位置。";
        if (e is IOException) return "读写失败，请检查文件占用、权限或剩余空间。";
        return "操作未完成，请检查本机配置。(" + e.GetType().Name + ")";
    }
    void Error(Exception e)
    {
        var value = Describe(e);
        ShowStatus(value, e is OperationCanceledException ? Amber : Danger);
        if (!PreviewMode && !(e is OperationCanceledException))
            MessageBox.Show(this, value, "IB Duo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void ReloadSettings()
    {
#if PEER
        installed = backend.Installed;
        if (installed) saveSpace = backend.Shared;
        if (!installed && !sourceChosen) { profile = null; padOption = 0; return; }
#endif
        profile = backend.LoadSettings();
        padOption = 0;
    }

    void Initialize()
    {
#if PREVIEW
        Scene(Keys.F9);
        pulse.Start();
        return;
#else
        try
        {
            ReloadSettings();
            vpn = backend.NetworkReady();
#if PEER
            ShowStatus(installed ? "已找到新 P1。请等主机确认 LM 正常。" : "请选择原有 P1。工具只在当前目录下生成新副本。",Accent);
#else
            ShowStatus("未自动开启游戏、卡服或朋友访问。", Accent);
#endif
        }
        catch (Exception e) { Error(e); }
        try { SelectWindow(WindowPreference.Read(PreferenceFolder, Peer)); }
        catch (Exception) { ShowStatus("无法读取窗口偏好，本次保留游戏原始大小。", Amber); }
        TickSession();
        pulse.Start();
#endif
    }

    void CheckClosed(ref ICabinet s, string name, string cabinet)
    {
        if (s == null) return;
        if (!s.Exited) s.Poll(autoClose);
        if (!s.Exited) return;
        bool reaped = s.Reaped;
        s.Dispose();
        s = null;
        if (busy) return;
        bool ports = cabinet != "LM_MAIN" && backend.CabinetBusy(cabinet);
        string note = name + (reaped ? " 残留已结束。" : " 已退出。");
        if (ports) note += "仍有程序在使用机台端口，请先别重开。";
        else if (cabinet != "LM_MAIN") note += "机台端口已释放。";
        ShowStatus(note, ports ? Amber : Green);
    }

    void TickSession()
    {
        try
        {
            if (++ticks % 12 == 0) vpn = backend.NetworkReady();
#if PEER
            CheckClosed(ref client, "P1","PCB_00");
            clientState = client == null ? 0 : client.Seen && client.Exact ? 2 : 1;
#else
            CheckClosed(ref client,"P2","PCB_01");
            CheckClosed(ref monitor,"LM","LM_MAIN");
            int servicePid, ignored;
            serviceState = backend.State(CabinetRole.Service,out servicePid);
            peerAccess = backend.Allowed(servicePid);
            peerLine = peerPulse.Read(servicePid);
            lmState = backend.State(CabinetRole.Monitor,out ignored);
            clientState = backend.State(CabinetRole.Client,out ignored);
            if (monitor==null && lmState!=0) monitor = backend.Attach(CabinetRole.Monitor);
            if (client==null && clientState!=0) client = backend.Attach(CabinetRole.Client);
            if (monitor!=null && lmState==0) lmState=1;
            if (client!=null && clientState==0) clientState=1;
            TrackHostEvents(servicePid);
#endif
            TrackWindow();
            if (!busy) sizing?.Observe(clientState==2,sessionClock.ElapsedMilliseconds);
            RefreshView();
        }
        catch (Exception e)
        {
            if (!busy) ShowStatus("等待核对进程。"+Describe(e),Amber);
        }
    }

    void CancelWork()
    {
        if (cancel != null) { cancel.Cancel(); ShowStatus("正在停止，请稍候。", Amber); }
    }

    async void Work(string status, Func<Action<string>,CancellationToken,string> action, bool canCancel=false,
                    Action success=null)
    {
        if (busy) return;
        busy = true;
        if (canCancel) cancel = new CancellationTokenSource();
        var token = cancel?.Token ?? CancellationToken.None;
        ShowStatus(status,Accent);
        var progress = new Progress<string>(s => { if (busy && !IsDisposed) ShowStatus(s, Accent); });
        try
        {
            string result = await Task.Run(()=>action(((IProgress<string>)progress).Report,token));
            success?.Invoke();
            ShowStatus(result,Green);
        }
        catch (Exception e) { Error(e); }
        finally
        {
            busy = false;
            cancel?.Dispose();
            cancel = null;
            TickSession();
            RefreshView();
        }
    }

    void Offline()
    {
#if PEER
        bool check = installed;
        Work("正在核对机台、Hook 和配置。", (report,token)=>{
            backend.Check();
            return check ? "P1 核心文件通过。PCB_00  ·  全额 COST  ·  全随机" :
                           "原 P1 核心配置通过。完整资源会在生成副本时校验。";
        },false,ReloadSettings);
#else
        Work("正在核对卡服、机台、Hook 和共享资源。", (report,token)=>{
            backend.Check();
            return "离线检查通过。全随机、100% COST 和 ExactMath 已配置。";
        },false,ReloadSettings);
#endif
    }

    void CloseOne(ICabinet session, string name)
    {
        try
        {
            if (session == null || session.Exited) { TickSession(); return; }
            if (!session.Seen || session.Closing)
            {
                if (!Yes(name + " 没有稳定的可关闭窗口，或正在等待退出。\n只强制结束本次进程？未保存的进度可能丢失。")) return;
                session.EndAfterConfirmation();
            }
            else
            {
                if (!Yes("只关闭本次 " + name + "？请先确认游戏结算已经保存。")) return;
                session.RequestClose();
            }
            ShowStatus("正在等待 " + name + " 退出并检查残留。",Amber);
        }
        catch (Exception e) { Error(e); }
    }

    void Finish()
    {
#if PEER
        CloseOne(client,"P1");
#else
        if (!Yes("确认朋友已退出，并结束本轮？\n将依次关闭新 P2、LM、卡服，检查临时规则的撤销。\n未结算的进度可能丢失。")) return;
        Work("正在依次关闭本轮进程，并检查临时访问。", (report,token)=>{
            backend.Execute(HostAction.Finish);
            int id;
            foreach(var role in new[]{CabinetRole.Client,CabinetRole.Monitor,CabinetRole.Service}) Settings.Assert(backend.State(role,out id)==0,"仍有本轮进程，暂时不要重开。");
            return "本轮已结束，卡服、LM 和 P2 已退出。";
        });
#endif
    }

    void SaveOptions()
    {
        if (!CanApplySize) return;
        var next = new WindowPreference(selectedWindow, automaticWindow);
        try
        {
#if !PREVIEW
            if (savedWindow.Encode()!=next.Encode()) next.Write(PreferenceFolder,Peer);
#endif
            SelectWindow(next);
            if (client != null)
            {
                sizing.Apply(next.Preset,sessionClock.ElapsedMilliseconds);
                RefreshView();
                return;
            }
        }
        catch (Exception e) { Error(e); return; }
        string result = next.Preset==WindowPreset.Original ? "已保留游戏原始窗口大小。" :
            next.Automatic ? "已保存。下次主动启动客户端，窗口稳定后应用一次。" :
            "已记住尺寸。到标题画面后，在设置页点「应用到窗口」。";
        if (!CanEditInput || padOption == 0 || (padOption == 1) == profile.Pad)
        {
            if (CanEditInput) padOption=0;
            ShowStatus(result,Green);
            return;
        }
        bool enablePad = padOption == 1;
        Work("已记住窗口大小，正在保存输入设置。", (report,token)=>{
            backend.SaveSettings(null,enablePad);
            return "输入设置已保存。" + result;
        }, false, ReloadSettings);
    }

    void OnClosingForm(object sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing) return;
        if (PreviewMode) { if (busy) { e.Cancel = true; CancelWork(); } return; }
        sizing?.CancelAutomatic();
        TickSession();
        if (!busy && client == null && monitor == null && serviceState==0 && lmState==0 && clientState==0) return;
        e.Cancel = true;
        if (Yes("仍有本轮任务或进程。最小化启动器，继续监控窗口退出？\n若要全部退出，请先在联机页结束本轮。"))
            WindowState = FormWindowState.Minimized;
    }

#if PEER
    void PickSource()
    {
        try
        {
            if (!backend.ChooseSource(this)) return;
            saveSpace = backend.Shared;
            ReloadSettings();
            Offline();
        }
        catch (Exception e) { Error(e); }
    }
    void ToggleCopy()
    {
        saveSpace = !saveSpace;
        ShowStatus(saveSpace ? "只共享未改资源。游戏通过本启动器打开时持有只读保护。" :
                              "完整复制需要 30 GiB 空闲空间，游戏文件单独存放。",Accent);
    }
    void PrepareOrVerify()
    {
        if (installed)
        {
            Work("正在校验全部资源，可能需要几分钟。", (report,token)=>{
                backend.Verify(report,token);
                return "完整校验通过。18,344 个文件与目标版本一致。";
            },true,ReloadSettings);
            return;
        }
        try
        {
            bool share=saveSpace;
            if(!Yes(backend.Plan(share))) return;
            Work("正在创建独立 P1，原版保持不变。", (report,token)=>{
                backend.Prepare(share,report,token);
                return "P1 已准备好。请等待主机确认 LM 正常，再点启动。";
            },true,ReloadSettings);
        }
        catch(Exception e) { Error(e); }
    }

    void PlayOrClose()
    {
        if (client!=null) { CloseOne(client,"P1"); return; }
        if (!Yes("主机的 LM 已正常，确认只启动新 P1？\n游戏启动时可能短暂闪屏。")) return;
        ICabinet next=null;
        Work("正在校验 P1 和资源。只会打开一个客户端。", (report,token)=>{
            next=backend.Launch(report,token);
            return "P1 已启动。到标题画面且 ExactMath 通过后通知主机。";
        },true,()=>{ client=next; ClientStarted(); });
    }
#else
    void HostStep(int n)
    {
        if(n==2 && monitor!=null) { CloseOne(monitor,"LM"); return; }
        if(n==3 && client!=null) { CloseOne(client,"P2"); return; }
        HostAction[] verbs={HostAction.StartService,HostAction.AllowPeer,HostAction.StartMonitor,HostAction.StartClient};
        string[] prompts={
            "仅开启远程卡服？\n使用回环地址和 Radmin，TCP 28134、UDP 3478 和 3479。\n不会申请防火墙规则或开启游戏。",
            "允许原来那一位朋友通过 Radmin 临时访问？\n仅限本轮 TCP 28134、UDP 3478 和 3479。\nWindows 将要求确认，关闭卡服后自动撤销。",
            "仅启动 LM？\n请等演示画面稳定，再让朋友开 P1。屏幕可能短暂闪黑。",
            "朋友的 P1 已在标题画面？\n确认只启动 P2。屏幕可能短暂闪黑。"};
        if(!Yes(prompts[n])) return;
        string[] pending={"检查服务与共享资源，首次读取可能需要一两分钟。","请确认系统提示，正在核对朋友的临时访问。",
                           "正在等待 LM 窗口稳定和新的机台心跳。","正在等待 P2 窗口、心跳与 ExactMath。"};
        string[] ready={"卡服已就绪。需要联机时再点临时放行。","已验证本次临时规则。接下来只启动 LM。",
                         "LM 已就绪。请先让朋友开一份 P1，等到标题画面。","P2 已就绪，ExactMath 已确认。两边到标题后再刷卡。"};
        Work(pending[n], (report,token)=> { backend.Execute(verbs[n]); return ready[n]; },
            false,()=>{ if (n==3) { TickSession(); ClientStarted(); } });
    }
#endif
}
