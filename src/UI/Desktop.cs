using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static Ink;

internal sealed partial class Desktop : Form
{
#if PEER
    static readonly bool Peer = true;
#else
    static readonly bool Peer = false;
#endif
    internal readonly Board board;
    readonly Dictionary<string, ActionButton> controls = new Dictionary<string, ActionButton>();
    readonly string[] pageNames = {"联机", "设置", "使用说明"};
    readonly Timer pulse = new Timer { Interval = 650 };
    internal int page;
#if PEER
    bool saveSpace = true;
#else
    IPlayerFeed peerPulse => backend.Feed;
    string peerLine = "本轮已授权，关闭卡服时撤销";
#endif
    bool autoClose = true;
    int padOption;
    internal string message = "准备就绪。启动前可先运行离线检查。";
    Color signal = Quiet;
    Settings profile;
#if PEER
    bool sourceChosen => backend.SourceSelected;
#else
    static readonly bool sourceChosen = false;
#endif
    bool installed = false, vpn, busy, peerAccess = false;
    int serviceState = 0, lmState = 0, clientState;
    ICabinet client, monitor = null;
    readonly ILauncherBackend backend;

    internal Desktop(ILauncherBackend runtime, float scaleOverride = 0f)
    {
        backend = runtime ?? throw new ArgumentNullException(nameof(runtime));
        Text = "IB Duo   /   " + (Peer ? "玩家 P1" : "主机 P2");
#if PREVIEW
        Text += "    ·    离线预览      F5 初始    F6 对战    F7 提醒    F8 结束    F9 待机";
#else
        Text += "   ·   远程全随机";
#endif
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        BackColor = Back;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var area = Screen.PrimaryScreen.WorkingArea;
        float desired;
        using (var g = CreateGraphics()) desired = g.DpiX / 96f;
        float zoom = scaleOverride > 0 ? scaleOverride : Math.Max(.72f, Math.Min(desired,
                           Math.Min((area.Width - 30) / 948f, (area.Height - 70) / 648f)));
        board = new Board(zoom) { Dock = DockStyle.Fill, Painter = PaintBoard };
        ClientSize = new Size(board.Px(948),board.Px(648));
        Controls.Add(board);
        AddButtons();
        SetPage(0);
        Shown += (sender, args) => Initialize();
        FormClosing += OnClosingForm;
        pulse.Tick += (sender, args) => TickSession();
#if PREVIEW
        EnableScenes();
#endif
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) pulse.Dispose();
        base.Dispose(disposing);
    }

    void Button(string id, string label, int x, int y, int w, int h, Tone tone, Action action)
    {
        controls.Add(id, new ActionButton(board, id, label, board.R(x,y,w,h), tone, action));
    }

    void AddButtons()
    {
        for (int n=0; n<3; n++)
        {
            int q=n;
            Button("nav"+n, pageNames[n], 330+n*94,13,88,44,Tone.Tab,()=>SetPage(q));
        }
#if PEER
        Button("a0", "选择程序", 433,179,124,40,Tone.Primary, PickSource);
        Button("a1", "节省空间", 433,276,124,40,Tone.Chosen, ToggleCopy);
        Button("a2", "生成副本", 433,373,124,40,Tone.Soft, PrepareOrVerify);
        Button("a3", "启动 P1", 433,470,124,40,Tone.Soft, PlayOrClose);
#else
        AddJournalButtons();
        string[] caption = {"开启卡服","临时放行","启动 LM","启动 P2"};
        for (int n=0;n<4;n++)
        {
            int q=n;
            Button("a"+q,caption[q],433,179+97*q,124,40,Tone.Soft,()=>HostStep(q));
        }
#endif
        Button("check","离线检查", 655,578,116,42,Tone.Soft,Offline);
        Button("stop",Peer ? "关闭 P1" : "结束本轮",781,578,116,42,Tone.Stop,Finish);
        for (int i=0; i<WindowPreset.All.Length; i++)
        {
            var choice=WindowPreset.All[i];
            Button("size"+i,choice.Label,51+(i%4)*128,221+(i/4)*44,119,36,Tone.Soft,()=>
            {
                sizing?.CancelAutomatic();
                selectedWindow=choice;
                if (choice==WindowPreset.Original) automaticWindow=false;
                RefreshView();
            });
        }
        Button("automatic","自动应用已关",760,419,134,38,Tone.Soft,()=>
            { sizing?.CancelAutomatic(); automaticWindow=!automaticWindow; RefreshView(); });
        string[] pad={"保留当前设置","键盘 + 手柄","仅键盘"};
        for (int i=0; i<pad.Length; i++)
        {
            int q=i;
            Button("pad"+i,pad[i],51+i*172,363,162,38,Tone.Soft,()=>{padOption=q;RefreshView();});
        }
        Button("guard","自动清理",424,450,133,40,Tone.Chosen,ToggleCleanup);
        Button("apply","保存设置",756,578,141,42,Tone.Primary,SaveOptions);
        Button("home","返回联机",756,578,141,42,Tone.Primary,()=>SetPage(0));
        Button("cancel","取消操作",781,578,116,42,Tone.Stop,CancelWork);
    }

    void ToggleCleanup()
    {
        autoClose = !autoClose;
        ShowStatus(autoClose ? "本轮自动清理已开启。" : "本轮自动清理已暂停，可手动结束残留。", autoClose ? Accent : Amber);
    }

    internal void SetPage(int newPage)
    {
        page = newPage;
        RefreshView();
    }

    void UpdateControl(string key, string label, Tone tone, bool visible, bool enabled)
    {
        var btn=controls[key];
        if (label != null) btn.UpdateButton(label,tone);
        if (btn.Visible != visible || !Visible) btn.Visible = visible;
        btn.Enabled = enabled;
    }

    internal void RefreshView()
    {
        for(int i=0;i<3;i++)
            UpdateControl("nav"+i,pageNames[i],page==i ? Tone.TabOn : Tone.Tab,true,true);
        bool free = !busy;
        bool home = page==0, edit=page==1;
        bool selecting = free && ProfileReady && sizing?.Pending!=true;
#if PEER
        bool chosen = sourceChosen;
        UpdateControl("a0",installed ? "已安装" : "选择程序",chosen ? Tone.Soft : Tone.Primary,home,free && !installed);
        UpdateControl("a1",saveSpace ? "节省空间" : "完整复制",Tone.Chosen,home,free && !installed);
        UpdateControl("a2",installed ? "完整校验" : "生成副本",installed ? Tone.Soft : Tone.Primary,home,free && clientState==0 && (installed || chosen));
        UpdateControl("a3",clientState>0 ? "关闭 P1" : "启动 P1",clientState>0 ? Tone.Stop : Tone.Primary,home,free && installed);
#else
        RefreshJournalButtons();
        UpdateControl("a0",serviceState==0 ? "开启卡服" : serviceState==2 ? "已就绪" : "检查中",
                      Tone.Primary, home, free && serviceState==0 && lmState==0 && clientState==0);
        UpdateControl("a1",peerAccess ? "已放行" : "临时放行",Tone.Primary,home,free && serviceState==2 && !peerAccess);
        UpdateControl("a2",lmState==0 ? "启动 LM" : "关闭 LM",lmState==0 ? Tone.Primary : Tone.Stop,home,
            free && (lmState==0 ? peerAccess && serviceState==2 : clientState==0));
        UpdateControl("a3",clientState==0 ? "启动 P2" : "关闭 P2",clientState==0 ? Tone.Primary : Tone.Stop,home,
            free && (clientState!=0 || (peerAccess && serviceState==2 && lmState==2)));
#endif
        UpdateControl("check",null,Tone.Soft,home,free && (!Peer || installed || sourceChosen));
        UpdateControl("stop",null,Tone.Stop,home && !CanCancel,free && (clientState>0 || serviceState>0 || lmState>0 || peerAccess));
        UpdateControl("cancel",null,Tone.Stop,CanCancel,true);
        for(int n=0;n<WindowPreset.All.Length;n++)
            UpdateControl("size"+n,WindowPreset.All[n].Label,
                selectedWindow==WindowPreset.All[n] ? Tone.Chosen : Tone.Soft,edit,selecting);
        UpdateControl("automatic",automaticWindow ? "自动应用已开" : "自动应用已关",
            automaticWindow ? Tone.Chosen : Tone.Soft,edit,selecting && selectedWindow!=WindowPreset.Original);
        for(int n=0;n<3;n++)
            UpdateControl("pad"+n,controls["pad"+n].Text,padOption==n ? Tone.Chosen : Tone.Soft,edit,CanEditInput);
        UpdateControl("apply",client==null ? "保存设置" : sizing?.Pending==true ? "正在核对" : "应用到窗口",
            Tone.Primary,edit && !CanCancel,CanApplySize);
        UpdateControl("guard",autoClose ? "自动清理已开" : "已暂停清理",autoClose ? Tone.Chosen : Tone.Stop,edit,true);
        UpdateControl("home",null,Tone.Primary,page==2 && !CanCancel,true);
        board.Invalidate();
    }

    void ShowStatus(string text, Color color)
    {
        message = text;
        signal = color;
        RefreshView();
    }

    void Header(Graphics g)
    {
        board.Mark(g,29,23);
        board.TextAt(g,"IB DUO",77,17,100,35,23,White,true,0,true);
        board.TextAt(g,PreviewMode ? "PREVIEW" : "1.13.30",171,21,90,29,14,Quiet,false,0,true);
        board.Line(g,28,68,920,68,Edge);
        board.Dot(g,751,30,8,vpn ? Green : Quiet);
        board.TextAt(g,PreviewMode ? "DEMO" : "Radmin",767,20,64,27,14,vpn ? Muted : Quiet,true,0,true);
        board.Box(g,835,18,84,32,Mix(Card,Accent,9),Mix(Card,Accent,25),7);
        board.TextAt(g,Peer ? "玩家 P1" : "主机 P2",835,18,84,32,14,Accent,true,1);
        string title = page==0 ? (Peer ? "玩家联机" : "主机控制台") : page==1 ? "窗口与输入" : "联机步骤";
        string help = page==0 ? (Peer ? "首次使用时从旧 P1 创建副本，以后直接启动。" : "依次启动，每一步完成后再继续。") :
            page==1 ? (Peer ? "只调整本机 P1 窗口，保留游戏渲染设置。" : "只调整 P2 窗口，保留渲染设置和 LM 窗口。") :
            "先开主机，双方都到标题画面后再刷卡。";
#if !PEER
        if (page==3) { title="事件日志"; help=JournalTitle(); }
#endif
        board.TextAt(g,title,29,86,340,40,25,White,true);
        board.TextAt(g,help,289,91,628,33,14,Muted,false,2);
    }

    void Step(Graphics g,int n,string title,string detail,int state)
    {
        int top=154+97*n;
        board.Box(g,28,top,551,90,Card,Edge);
        board.Box(g,49,top+24,40,40,state==0 ? Soft : Mix(Card,Accent,12),Color.Transparent,10);
        board.TextAt(g,state==2 ? "✓" : "0"+(n+1),49,top+24,40,40,state==2 ? 19 : 15,
                     state==0 ? Muted : Accent,true,1,true);
        board.TextAt(g,title,108,top+12,310,31,17,White,true);
        board.TextAt(g,detail,108,top+45,314,30,13,state==2 ? Green : Muted);
    }

    void Pair(Graphics g, string label,string value,int y,Color tint)
    {
        board.TextAt(g,label,624,y,107,28,14,Muted);
        board.TextAt(g,value,727,y,167,28,14,tint,true,2);
    }

    void HomePanel(Graphics g)
    {
#if PEER
        Step(g,0,"原有客户端",installed ? "已保留原有手柄、卡片和 Radmin" : sourceChosen ?
             "已选择原 P1，可先离线检查" : "选择原本能联机的芽衣版 P1",installed || sourceChosen ? 2 : 1);
        Step(g,1,"安装方式",saveSpace ? (installed ? "同盘 NTFS，共用未改动的资源" : "同盘 NTFS，点击右侧可改为完整复制") :
             installed ? "独立资源副本" : "独立复制，需至少 30 GiB 空间",installed ? 2 : 0);
        Step(g,2,"全随机副本",installed ? "可重新核对全部 18,344 个文件" : "生成新目录，旧 P1 保持原样",installed ? 2 : 0);
        Step(g,3,"启动游戏",client?.State ?? "等主机确认 LM 就绪后再启动",clientState);
#else
        Step(g,0,"卡服与匹配",serviceState==0 ? "TCP 28134   ·   UDP 3478 / 3479" :
            serviceState==1 ? "正在检查资源、端口和匹配策略" : "卡服已就绪，资源已加只读保护",serviceState);
        Step(g,1,"朋友访问",peerAccess ? peerLine : "仅限已配置的 Radmin 好友",peerAccess ? 2 : 0);
        Step(g,2,"Live Monitor",monitor?.State ?? "LM_MAIN   ·   720p 窗口",lmState);
        Step(g,3,"本机 P2",client?.State ?? "等朋友的 P1 到标题画面后再启动",clientState);
#endif
        board.Box(g,598,154,322,381,Card,Edge);
        board.TextAt(g,"双人同队",624,172,166,30,18,White,true);
        board.TextAt(g,"REMOTE   /   VS",764,173,130,27,12,Quiet,true,2,true);
        for(int i=0;i<4;i++)
        {
            int x = 624 + i*60 + (i>=2 ? 39 : 0);
            Color c = i<2 ? Accent : Amber;
            board.Box(g,x,222,51,47,Mix(Card,c,10),Mix(Card,c,25),8);
            board.TextAt(g,i<2 ? "P"+(i+1) : "CPU",x,222,51,47,15,c,true,1,true);
        }
        board.TextAt(g,"VS",736,226,46,38,14,Muted,true,1,true);
        board.Line(g,624,290,894,290,Edge);
        Pair(g,"敌方机体","跨 COST 全随机",307,White);
        Pair(g,"击坠扣减","100% COST",343,White);
        Pair(g,"ExactMath",client?.Exact==true ? "1222 / 1222" : client!=null ? "等待日志" : "启动时验证",
             379,client?.Exact==true ? Green : Muted);
        Pair(g,sizing?.Frame==null ? "窗口偏好" : "当前窗口",
            sizing?.Frame==null ? savedWindow.Preset.Label : WindowSizer.Label(sizing.Frame.Client),415,White);
        Pair(g,"操作方式",profile?.InputName ?? "沿用原设置",451,White);
        board.TextAt(g,autoClose ? "退出后自动检查后台残留" : "已暂停窗口退出清理",624,493,270,25,13,
            autoClose ? Quiet : Amber);
    }

    void OptionsPanel(Graphics g)
    {
        board.Box(g,28,154,551,381,Card,Edge);
        board.TextAt(g,"游戏窗口大小",51,163,235,30,17,White,true);
        board.TextAt(g,"渲染设置  " + (profile?.Resolution.ToUpperInvariant() ?? "—") + "  ·  只读",
            286,164,270,30,13,Muted,false,2);
        string current = !ProfileReady ? "请先在联机页准备好客户端。" :
            client==null ? "按画面像素选择，超出桌面时按 16:9 等比缩小。" :
            sizing?.Frame==null ? "请等待窗口稳定，保持正常窗口模式后再应用。" :
            "当前 " + WindowSizer.Label(sizing.Frame.Client) + "   ·   请在标题画面调整，超出桌面会等比缩小。";
        board.TextAt(g,current,51,190,506,25,13,Muted);
        board.Line(g,51,316,555,316,Edge);
        board.TextAt(g,"输入设备",51,323,205,31,17,White,true);
        board.TextAt(g,clientState>0 || lmState>0 ? "请先退出机台再改输入设置" : "保留键位和手柄映射",
            257,324,298,28,13,Muted,false,2);
        board.Line(g,51,418,555,418,Edge);
        board.TextAt(g,"关闭游戏窗口后",51,424,343,31,17,White,true);
        board.TextAt(g,"给游戏留出保存时间，再检查本轮进程。",51,457,363,26,13,Muted);
        board.TextAt(g,"最小化不会触发清理。此开关仅本次有效。",51,482,363,26,13,Muted);
        board.Box(g,598,154,322,381,Card,Edge);
        board.TextAt(g,Peer ? "P1 键位" : "P2 键位",624,163,130,30,17,White,true);
        board.TextAt(g,PreviewMode ? "模拟数据" : "读取本机配置",750,164,144,29,13,Muted,false,2);
        string[] labels={"投币","刷卡","确认 / 射击","开始","机台设置","退出"};
        string[] keys={"Coin","Card","A","Start","Test","Kill"};
        for (int n=0;n<keys.Length;n++) Pair(g,labels[n],profile?.Key(keys[n]) ?? "—",202+n*33,White);
        board.Line(g,624,401,894,401,Edge);
        board.TextAt(g,"下次启动",624,421,131,32,17,White,true);
        board.TextAt(g,automaticWindow ? "启动器会在窗口稳定后调整一次。" :
            selectedWindow==WindowPreset.Original ? "按游戏自己的窗口大小启动。" : "记住尺寸，等你手动应用。",624,466,270,25,13,Muted);
        board.TextAt(g,"调整后可以继续手动移动窗口。",624,491,270,25,13,Muted);
    }

    void HelpPanel(Graphics g)
    {
        board.Box(g,28,154,892,381,Card,Edge);
        string[] heads = { "01    准备", "02    启动", "03    组队", "04    核验", "05    退出" };
        string[] details = {
            Peer ? "从原 P1 创建副本。复用 Hook 1.3.18、卡片和手柄，不要替换原来目录的 DLL。" :
                   "先做离线检查。Radmin 在线后，开启卡服，再为本次联机临时放行指定好友。",
            Peer ? "等待主机确认 LM 正常。只开一份 P1，核对标题 PCB_00，再通知主机开 P2。" :
                   "LM 演示正常后，请朋友只开一个 P1。对方到标题画面后，再开本机 P2。",
            "两边刷卡后选 1 CREDIT PLAY。进入「対戦モード」，使用「チーム出撃」和「店内チーム」。",
            "在「クラスマッチ」核对两名真人同队。双方 ExactMath 都应为 1222/1222，再开始对战。",
            Peer ? "等待结算保存后点游戏的 ×。等启动器确认已退出，再切回旧版。请勿手工改共享资源。" :
                   "等待双方结算保存。P1 先退，你再结束本轮。主机按 P2、LM、卡服的顺序关闭。"
        };
#if !PEER
        details[4]="胜利后长按 START，选 FORCE END 再按 START 确认。停服时先让 P1 退出，再点「结束本轮」。";
#endif
        for (int n=0;n<5;n++)
        {
            int y=169+n*70;
            board.TextAt(g,heads[n],53,y,155,56,16,Accent,true);
            board.TextAt(g,details[n],186,y,713,56,14,White);
            if (n<4) board.Line(g,53,y+62,893,y+62,Edge);
        }
    }

    void PaintBoard(Graphics g)
    {
        Header(g);
#if !PEER
        if (page==3) { PaintJournal(g); return; }
#endif
        if (page==0) HomePanel(g); else if (page==1) OptionsPanel(g); else HelpPanel(g);
        board.Box(g,28,554,892,78,Card,Edge);
        board.Dot(g,53,586,11,busy ? Accent : signal);
        board.TextAt(g,busy ? "正在处理" : signal==Danger ? "需要检查" : signal==Amber ? "请留意" : "状态",
                     79,562,245,27,13,busy ? Accent : Muted,true);
#if !PEER
        if(page==0) PaintRecentEvent(g);
#endif
        board.TextAt(g,(PreviewMode ? "预览  ·  " : "")+message,79,588,page==0 || CanCancel ? 559 : 656,29,14,White);
    }
}
