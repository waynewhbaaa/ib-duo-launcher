using System;
using System.Windows.Forms;

internal sealed class DemoFeed : IPlayerFeed
{
    public EventJournal Journal { get; } = new EventJournal();
    public int Revision { get; private set; }
    public bool Live { get; private set; }
    public bool Registered { get; private set; }
    public bool Received => Registered;
    public bool History => !Live;
    public bool CatchingUp => false;
    public string Nickname => Registered ? "Pilot-01" : "";
    public string Region => Registered ? "9" : "";
    public string PeerVersion => Registered ? "1.13.30" : "";
    public string Phase => EndState.Length > 0 ? EndState : warning ? "等待新的心跳" : "两位玩家已组队";
    public string EndState { get; private set; } = "";
    public int IdleMinutes => 3;
    public DateTime LastPing => LastActivity;
    public DateTime LastActivity { get; private set; }
    public DateTime SessionDate => LastActivity.Date;
    bool warning;
    public bool Late(DateTime now) => warning;
    public string Read(int servicePid)
    {
        Live = servicePid > 0;
        return Registered ? "朋友 P1 已就绪" : "模拟访问已准备";
    }
    public void Event(LogSource source, string description)
        => Journal.Add(DateTime.Now, source, description);
    internal void Populate(Keys scene)
    {
        Revision++;
        warning = scene == Keys.F7;
        bool over = scene == Keys.F8;
        Live = warning || scene == Keys.F6;
        Registered = Live || over;
        EndState = over ? "本轮已结束" : "";
        LastActivity = DateTime.Now.AddSeconds(warning ? -180 : -8);
        Journal.Clear();
        if (!Registered) return;

        int remaining = over ? 14 : 11;
        void Add(LogSource source, string message)
            => Journal.Add(LastActivity.AddSeconds(-17 * --remaining), source, message);
        Add(LogSource.Host, "卡服已就绪");
        Add(LogSource.LM, "LM 已进入待机画面");
        Add(LogSource.P1, "朋友已加入");
        Add(LogSource.P1, "首次心跳正常");
        Add(LogSource.P2, "P2 已进入待机画面");
        Add(LogSource.P1, "读卡完成");
        Add(LogSource.P2, "读卡完成");
        Add(LogSource.Match, "两位玩家已组队，对面两个 CPU 席位就绪");
        Add(LogSource.Match, "第 1 局开始");
        Add(LogSource.Match, "第 1 局胜利，已收到两份结算");
        Add(LogSource.Match, "第 2 局开始");
        if (warning) Journal.Add(DateTime.Now, LogSource.P1, "超过 3 分钟未收到新的心跳", true);
        if (over)
        {
            Add(LogSource.Match, "第 2 局胜利，已收到两份结算");
            Add(LogSource.P2, "P2 选择 FORCE END");
            Add(LogSource.P1, "P1 已结束本轮");
        }
    }
}
