// All journal entries are generated here. Never pass through raw log lines or request values.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal enum LogSource { Host, LM, P1, P2, Match }
internal enum LogView { All, P1, Match, Warning }

internal sealed class GameEvent
{
    internal readonly long Sequence;
    internal readonly DateTime At;
    internal readonly LogSource Source;
    internal readonly string Description;
    internal readonly bool Warn, Battle;
    internal GameEvent(long seq, DateTime at, LogSource source, string detail, bool warning, bool match)
    {
        Sequence=seq; At=at; Source=source; Description=detail; Warn=warning; Battle=match;
    }
    internal string Role => Source==LogSource.Host ? "主机" : Source==LogSource.Match ? "对战" : Source.ToString();
    internal string Clock => At.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
    internal string SafeLine => Clock+"  ["+Role+"]  "+Description;
    internal bool Include(LogView view) =>
        view==LogView.All || (view==LogView.P1 && Source==LogSource.P1) ||
        (view==LogView.Match && Battle) || (view==LogView.Warning && Warn);
}

internal sealed class EventJournal
{
    internal const int Capacity=300;
    readonly List<GameEvent> rows=new List<GameEvent>(Capacity);
    long sequence;
    internal IReadOnlyList<GameEvent> Rows => rows;
    internal GameEvent Latest => rows.Count>0 ? rows[rows.Count-1] : null;
    internal void Add(DateTime when,LogSource role,string fact,bool warn=false,bool battle=false)
    {
        if (rows.Count>=Capacity) rows.RemoveAt(0);
        rows.Add(new GameEvent(++sequence,when,role,fact,warn,battle || role==LogSource.Match));
    }
    internal List<GameEvent> Select(LogView view,long through=Int64.MaxValue)
    {
        var slice=new List<GameEvent>();
        for (int i=rows.Count-1;i>=0;--i)
            if(rows[i].Sequence<=through && rows[i].Include(view)) slice.Add(rows[i]);
        return slice;
    }
    internal string CopyText(LogView view,bool history)
    {
        var selected=Select(view).Take(60).Reverse().ToList();
        if (selected.Count==0) return "";
        string head="IB Duo 1.13.30  /  "+(history ? "上一轮" : "本轮")+"  /  "+
                     selected.Count+" 条事件（已省略昵称和标识）";
        return head+Environment.NewLine+string.Join(Environment.NewLine,selected.Select(e=>e.SafeLine));
    }
    internal void Clear() { rows.Clear(); }
}
