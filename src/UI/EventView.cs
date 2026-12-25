using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static Ink;

internal sealed partial class Desktop
{
    const int PageSize = 7;
    const long Following = Int64.MaxValue;
    long journalAnchor=Following;
    int journalRevision=-1, trackedServer, previousLM, previousP2, previousService;
    bool previousAccess, previousExact, confirmedRemoval, hideName;
    LogView logFilter;
    readonly string[] filterNames={"全部","朋友 P1","对战","提醒"};
    List<GameEvent> visibleLog = new List<GameEvent>();
    DateTime copyUntil;
    string copyResult="";
    int newerEvents;
    bool nearTop;

    void AddJournalButtons()
    {
        controls["nav0"].Bounds=board.R(275,13,85,44);
        controls["nav1"].Bounds=board.R(475,13,85,44);
        controls["nav2"].Bounds=board.R(568,13,95,44);
        Button("nav3","事件日志",366,13,102,44,Tone.Tab,()=>SetPage(3));
        Button("privacy","隐藏昵称",784,154,112,36,Tone.Soft,()=>{hideName=!hideName;RefreshView();});
        for (int index=0;index<4;index++)
        {
            int selected=index;
            Button("filter"+index,filterNames[index],28+index*107,221,99,34,Tone.Soft,()=>
            {
                logFilter=(LogView)selected;
                GoLatest();
            });
        }
        Button("copyLog","复制摘要",783,221,137,34,Tone.Soft,CopyEvents);
        Button("newer","较新",609,576,83,40,Tone.Soft,()=>ScrollLog(-1));
        Button("older","较早",700,576,83,40,Tone.Soft,()=>ScrollLog(1));
        Button("latest","回到最新",791,576,105,40,Tone.Primary,GoLatest);
        MouseWheel+=(sender,args)=> { if (page==3 && args.Delta!=0) ScrollLog(args.Delta<0 ? 1 : -1); };
        KeyPreview=true;
        KeyDown+=(sender,args)=>
        {
            if (page!=3 || args.Modifiers!=Keys.None) return;
            if (args.KeyCode==Keys.PageDown) ScrollLog(1);
            else if (args.KeyCode==Keys.PageUp) ScrollLog(-1);
            else if (args.KeyCode==Keys.Home) GoLatest();
            else return;
            args.Handled=true; args.SuppressKeyPress=true;
        };
    }

    void GoLatest()
    {
        copyUntil=default;
        journalAnchor=Following;
        RefreshView();
    }

    void ScrollLog(int direction)
    {
        var rows=peerPulse.Journal.Select(logFilter);
        int start=journalAnchor==Following ? 0 : rows.FindIndex(r=>r.Sequence<=journalAnchor);
        if(start<0) { GoLatest();return; }
        int target=start+direction*PageSize;
        if (target<=0) { GoLatest();return; }
        if (target>=rows.Count) return;
        journalAnchor=rows[target].Sequence;
        RefreshView();
    }

    void RefreshJournalButtons()
    {
        bool show=page==3;
        if (journalRevision!=peerPulse.Revision)
        {
            journalRevision=peerPulse.Revision;
            journalAnchor=Following;
            copyUntil=default;
        }
        UpdateControl("nav3","事件日志",show ? Tone.TabOn : Tone.Tab,true,true);
        if (show)
        {
            visibleLog=peerPulse.Journal.Select(logFilter,journalAnchor);
            if (visibleLog.Count==0 && journalAnchor!=Following)
            {
                journalAnchor=Following;
                visibleLog=peerPulse.Journal.Select(logFilter);
            }
            newerEvents=peerPulse.Journal.Select(logFilter).Count-visibleLog.Count;
            nearTop=journalAnchor==Following || newerEvents==0;
        }
        for(int i=0;i<filterNames.Length;i++)
            UpdateControl("filter"+i,filterNames[i],(int)logFilter==i ? Tone.Chosen : Tone.Soft,show,true);
        UpdateControl("privacy",hideName ? "显示昵称" : "隐藏昵称",Tone.Soft,show,true);
        UpdateControl("copyLog",null,Tone.Soft,show,visibleLog.Count>0);
        UpdateControl("newer",null,Tone.Soft,show,!nearTop);
        UpdateControl("older",null,Tone.Soft,show,visibleLog.Count>PageSize);
        UpdateControl("latest",null,Tone.Primary,show,!nearTop);
    }

    void CopyEvents()
    {
        string text=peerPulse.Journal.CopyText(logFilter,peerPulse.History);
        if (text.Length==0) return;
        try
        {
            if (PreviewMode) copyResult="模拟复制完成。未修改剪贴板。";
            else
            {
                Clipboard.SetDataObject(text,true,3,50);
                copyResult="已复制当前筛选的最近事件，未包含昵称或标识号码。";
            }
        }
        catch (Exception) { copyResult="剪贴板暂时不可用，请稍后再试。"; }
        copyUntil=DateTime.Now.AddSeconds(4);
        board.Invalidate();
    }

    void TrackHostEvents(int servicePid)
    {
        if(servicePid!=0 && servicePid!=trackedServer)
        {
            trackedServer=servicePid;
            previousService=previousLM=previousP2=0;
            previousAccess=previousExact=confirmedRemoval=false;
        }
        if (servicePid!=0)
        {
            if (previousService!=2 && serviceState==2) peerPulse.Event(LogSource.Host,"卡服通过端口与匹配检查");
            if (!previousAccess && peerAccess) peerPulse.Event(LogSource.Host,"本轮已临时放行指定朋友");
            if (previousLM!=2 && lmState==2) peerPulse.Event(LogSource.LM,"LM 窗口和心跳检查通过");
            if (previousP2!=2 && clientState==2) peerPulse.Event(LogSource.P2,"P2 窗口和心跳检查通过");
            if (previousP2>0 && clientState==0 && client==null) peerPulse.Event(LogSource.P2,"本机 P2 已退出");
            if (previousLM>0 && lmState==0 && monitor==null) peerPulse.Event(LogSource.LM,"LM 已退出");
            bool exact=client?.Exact==true;
            if (!previousExact && exact) peerPulse.Event(LogSource.P2,"本次 ExactMath 已确认，1222 / 1222");
            previousService=serviceState;
            previousLM=lmState;
            previousP2=clientState;
            previousAccess=peerAccess;
            previousExact=exact;
        }
        if(trackedServer>0 && !confirmedRemoval && !peerAccess && backend.Revoked(trackedServer))
        {
            confirmedRemoval=true;
            peerPulse.Event(LogSource.Host,"已确认撤销本轮临时放行");
        }
    }

    string JournalTitle()
    {
        if (PreviewMode) return "离线预览   ·   示例数据";
        if (peerPulse.CatchingUp) return "正在读取卡服事件…";
        if (peerPulse.Live) return "本轮记录   ·   自动更新";
        if (peerPulse.Journal.Rows.Count==0) return "等待卡服启动";
        return "已结束   ·   "+peerPulse.SessionDate.ToString("MM 月 dd 日")+"   ·   仅回看";
    }

    void PaintRecentEvent(Graphics g)
    {
        var e=peerPulse.Journal.Latest;
        if (e==null) return;
        string prefix=peerPulse.Live ? "最近" : "回看";
        board.TextAt(g,prefix+"  ·  "+e.Clock+"  "+e.Role+"   "+e.Description,164,562,473,27,13,
            e.Warn ? Amber : peerPulse.Live ? Accent : Quiet,false,2);
    }

    void PaintJournal(Graphics g)
    {
        board.Box(g,28,132,892,79,Card,Edge);
        board.Box(g,48,149,45,45,Mix(Card,Blue,11),Mix(Card,Blue,30),9);
        board.TextAt(g,"P1",48,149,45,45,17,Blue,true,1,true);
        string display=hideName || peerPulse.Nickname.Length==0 ? "朋友 P1" : peerPulse.Nickname;
        string version=peerPulse.PeerVersion.Length>0 ? "版本 "+peerPulse.PeerVersion : "版本待确认";
        string region=peerPulse.Region.Length>0 ? "地区 "+peerPulse.Region : "地区待确认";
        board.TextAt(g,display,108,141,276,31,17,White,true);
        board.TextAt(g,peerPulse.Registered ? region+"   ·   "+version : "远程客户端   ·   Radmin VPN",
                     108,173,288,25,13,Muted);
        board.Line(g,402,148,402,194,Edge);
        string status=peerPulse.Registered ? peerPulse.Phase : peerPulse.Live ? "等待朋友注册" : "未收到朋友注册";
        bool finished=peerPulse.EndState.Length>0;
        bool late=!finished && peerPulse.Live && !peerPulse.CatchingUp && peerPulse.Late(DateTime.Now);
        Color state=!peerPulse.Live || finished ? Muted : late ? Amber : peerPulse.Received ? Green : Quiet;
        board.Dot(g,429,153,8,state);
        board.TextAt(g,status,448,141,318,31,15,White,true);
        bool recentRequest=peerPulse.LastActivity>peerPulse.LastPing;
        string beat=peerPulse.Received ? (recentRequest ? "P1 最新请求   " : "P1 末次心跳   ")+
                    peerPulse.LastActivity.ToString("HH:mm:ss") : "尚无游戏心跳";
        if (late) beat+="   ·   已超过 "+(peerPulse.Received ? peerPulse.IdleMinutes : 2)+" 分钟";
        else if (peerPulse.Live && peerPulse.Received && !finished)
            beat+="   ·   "+(int)Math.Max(0,(DateTime.Now-peerPulse.LastActivity).TotalSeconds)+" 秒前";
        board.TextAt(g,beat,448,173,321,25,13,late ? Amber : Muted);

        board.TextAt(g,"新事件在上  ·  最多保留 300 条",468,221,293,34,13,Quiet,false,2);
        board.Box(g,28,266,892,270,Card,Edge);
        int count=Math.Min(PageSize,visibleLog.Count);
        if(count==0)
        {
            board.TextAt(g,logFilter==LogView.Warning ? "暂无提醒" : logFilter==LogView.P1 ?
                "还没有 P1 事件" : logFilter==LogView.Match ? "还没有组队或对战记录" : "等待第一条事件",
                46,363,855,32,18,White,true,1);
            board.TextAt(g,logFilter==LogView.P1 ? "朋友通过卡服注册后，这里会显示心跳和读卡进度。" :
                "日志只显示已识别的游戏事件，不展示原始请求。",46,404,855,30,14,Muted,false,1);
        }
        for(int i=0;i<count;i++)
        {
            GameEvent e=visibleLog[i];
            int y=275+i*36;
            if (i!=0) board.Line(g,50,y,899,y,Edge);
            Color role=e.Warn ? Amber : e.Source==LogSource.P1 ? Blue : e.Source==LogSource.P2 ? Accent :
                e.Source==LogSource.Match ? Ink.C(0xceb4ff) : e.Source==LogSource.LM ? Ink.C(0x77d5fb) : Muted;
            board.TextAt(g,e.Clock,50,y,87,36,14,Muted,false,0,true);
            board.Box(g,140,y+6,55,24,Mix(Card,role,11),Color.Transparent,5);
            board.TextAt(g,e.Role,140,y+5,55,25,13,role,true,1);
            board.TextAt(g,e.Description,212,y,680,36,14,e.Warn ? Amber : White);
        }
        board.Box(g,28,554,892,78,Card,Edge);
        int total=visibleLog.Count+newerEvents;
        string counter=total>0 ? "第 "+(newerEvents+1)+"–"+(newerEvents+count)+" 条，共 "+total+" 条" : "0 条记录";
        board.TextAt(g,counter,51,562,520,28,14,White,true);
        string hint=DateTime.Now<copyUntil ? copyResult : busy ? message : nearTop ?
            "滚轮翻页。复制最近 60 条，自动省略昵称、卡号和地址。" :
            "回看中，点「回到最新」继续跟随新事件。";
        board.TextAt(g,hint,51,589,545,27,13,DateTime.Now<copyUntil ? Green : Muted);
    }
}
