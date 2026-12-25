using System;
using System.Threading;

// The UI and the orchestrator depend on these capabilities only. A build binds a
// single backend at compile time. No runtime code discovery or arbitrary commands.
internal interface ILauncherBackend : IDisposable
{
    bool NetworkReady();
    bool CabinetBusy(string cabinet);
    Settings LoadSettings();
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
    void RequestClose();
    void EndAfterConfirmation();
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
