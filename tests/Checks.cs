using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Desktop
{
    bool testing;
    protected override bool ShowWithoutActivation => testing;

    internal static int CheckPreview()
    {
        try
        {
            CheckLogic();
            Control.CheckForIllegalCrossThreadCalls = true;
            foreach (float scale in new[] { .75f, 1f, 1.25f, 1.5f, 2f })
            {
                using var demo = new DemoBackend();
                using var form = new Desktop(demo, scale);
                form.testing = true;
                form.ShowInTaskbar = false;
                form.Opacity = 0;
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-24000, -24000);
                // Deliver the real Shown event before sending actions. Async continuations
                // must use the WinForms message loop, just as they do in the actual app.
                Exception failure = null;
                bool ran = false;
                form.Shown += (_, _) => form.BeginInvoke((Action)(() =>
                {
                    ran = true;
                    try { form.CheckLayout(); }
                    catch (Exception ex) { failure = ex; }
                    finally { form.busy = false; form.Close(); }
                }));
                Application.Run(form);
                if (failure != null) throw failure;
                if (!ran) throw new InvalidOperationException("Missing test window");
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    void Expect(bool pass, string note)
    {
        if (!pass) throw new InvalidOperationException(
            (Peer ? "P1" : "Host") + "  scale " + board.Zoom + "  page " + page + "  " + note);
    }

    void ClickOn(string id)
    {
        var btn = controls[id];
        Expect(btn.Visible && btn.Enabled, "Expected enabled button " + id +
            $" (visible={btn.Visible}, enabled={btn.Enabled}, service={serviceState}, access={peerAccess}, lm={lmState}, client={clientState}, busy={busy}, message={message})");
        btn.PerformClick();
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (busy && timeout.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(1);
        }
        Expect(!busy && signal != Ink.Danger, "Button failed " + id + " " + message);
    }

    void CheckLayout()
    {
        foreach (var state in new[] { Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9 })
        {
            Scene(state);
            for (int n = 0; n < (Peer ? 3 : 4); n++)
            {
                ClickOn("nav" + n);
                Expect(page == n, "Navigation failed");
                var buttons = controls.Values.Where(b => b.Visible).ToArray();
                Expect(buttons.Length >= 4 && controls["nav0"].Visible, "Missing buttons");
                foreach (var b in buttons)
                {
                    Expect(board.ClientRectangle.Contains(b.Bounds), "Outside canvas: " + b.Name);
                    Expect(!buttons.Any(a => a != b && a.Bounds.IntersectsWith(b.Bounds)),
                           "Overlay: " + b.Name);
                }
                if (n == 1)
                {
                    Expect(controls["apply"].Enabled == (profile != null), "Unexpected size state");
                    Expect(controls["pad1"].Enabled == (clientState == 0 && profile != null),
                           "Unexpected input state");
                    Expect(!controls["automatic"].Enabled, "Default size must leave the window alone");
                }
                using var img = new Bitmap(board.Width, board.Height);
                board.DrawToBitmap(img, board.ClientRectangle);
                Expect(img.Width > 600 && img.Height > 440, "Unexpected board dimensions");
            }
        }
        Scene(Keys.F5);
#if PEER
        ClickOn("a0"); ClickOn("a1"); ClickOn("a2"); ClickOn("a3");
        Expect(clientState == 2, "Mock P1 failed");
        ClickOn("stop"); TickSession();
        Expect(client == null && clientState == 0, "P1 close");
#else
        ClickOn("a0");
        Expect(serviceState == 2 && !peerAccess, "Service readiness");
        ClickOn("a1");
        Expect(peerAccess && lmState == 0, "Access receipt");
        ClickOn("a2");
        Expect(lmState == 2 && monitor != null, "Monitor readiness: " + message);
        ClickOn("a3");
        Expect(clientState == 2 && peerAccess, "Mock host failed");
        ClickOn("stop");
        Expect(serviceState == 0 && clientState == 0 && lmState == 0 && !peerAccess, "Did not close");
        Scene(Keys.F7);
        ClickOn("filter3");
        Expect(visibleLog.Count == 1 && visibleLog[0].Warn, "Warning filter");
        ClickOn("filter0"); ClickOn("older"); ClickOn("latest"); ClickOn("privacy");
        Expect(hideName && nearTop, "Journal controls");
        Scene(Keys.F8);
        Expect(visibleLog.Any(item => item.Description.Contains("FORCE END")), "Missing end event");
        Expect(visibleLog[0].Clock == peerPulse.LastActivity.ToString("HH:mm:ss"), "Mismatched example times");
#endif
        Scene(Keys.F9);
        ClickOn("nav1");
        var demo=(DemoBackend)backend;
        string render=profile.Resolution;
        ClickOn("size6");
        ClickOn("apply");
        Expect(savedWindow.Preset.Width==3200 && !savedWindow.Automatic && demo.InputSaves==0,
               "Size-only save reached the game profile");
        ClickOn("automatic");
        ClickOn("pad2");
        ClickOn("apply");
        Expect(profile.Resolution==render && !profile.Pad && profile.InputName=="键盘" &&
               demo.InputSaves==1 && savedWindow.Automatic,"Input settings changed resolution");
        ClickOn("nav0");
#if !PEER
        ClickOn("a0"); ClickOn("a1"); ClickOn("a2");
        Expect(((DemoCabinet)monitor).Placements==0,"Monitor resized");
#endif
        ClickOn("a3");
        TickSession();
        Expect(demo.Client.Placements==0,"Resized during startup");
        sizing.Observe(true,sessionClock.ElapsedMilliseconds+1500);
        TickSession();
        Expect(demo.Client.Placements==1 && sizing.Frame.Client==new Size(3200,1800),"After launch");
        ClickOn("nav1");
        ClickOn("size0"); ClickOn("apply"); TickSession();
        Expect(sizing.Frame.Client==new Size(1920,1080) && !savedWindow.Automatic,
               "Restore original client size");
        ClickOn("size7"); ClickOn("apply"); TickSession();
        Expect(sizing.Frame.Work.Contains(sizing.Frame.Outer) && message.Contains("等比缩小") &&
               profile.Resolution==render && demo.InputSaves==1,"Clamped live size or render changed");
        demo.Client.Minimized=true; TickSession();
        Expect(!controls["apply"].Enabled && !controls["pad1"].Enabled,"Minimized client");
        demo.Client.Minimized=false; TickSession();
        Expect(controls["apply"].Enabled && demo.Client.Placements==3,"Unexpected repeat placement");
        ClickOn("nav0"); ClickOn("stop"); TickSession();
        Scene(Keys.F6);
        ClickOn("nav1"); TickSession();
        Expect(demo.Client.Placements==0 && !savedWindow.Automatic,"Reattach resized live session");
        ClickOn("size5"); ClickOn("apply"); TickSession();
        Expect(sizing.Frame.Client==new Size(2560,1440) && demo.InputSaves==0,"Live manual resize");
        ClickOn("guard");
        Expect(!autoClose, "Preview cleanup toggle");
        ClickOn("nav2"); ClickOn("home");
        Expect(page == 0, "Back button");
    }

    static void CheckLogic()
    {
        void Check(bool ok) { if (!ok) throw new InvalidOperationException("Backend invariant failed"); }
        void Reject(Action test)
        {
            try { test(); } catch (System.IO.InvalidDataException) { return; }
            throw new InvalidOperationException("Unsafe input accepted");
        }
        var bytes = DemoSettings.Create(Peer);
        string original = System.Text.Encoding.ASCII.GetString(bytes);
        byte[] Text(string value) => System.Text.Encoding.ASCII.GetBytes(value);
        var from = Peer ? "2k" : "1080p";
        foreach (string render in Settings.Choices(Peer))
        {
            string config=original.Replace("Resolution="+from,"Resolution="+render);
            var raw=Text(config);
            Check(Settings.Edited(raw,Peer,null,null).SequenceEqual(raw));
            var pads=Settings.Edited(raw,Peer,null,false);
            Check(pads.SequenceEqual(Text(config.Replace("[controller]\r\nEnabled=True","[controller]\r\nEnabled=False"))));
            Check(Settings.Edited(pads,Peer,null,true).SequenceEqual(raw));
        }
        Reject(() => Settings.Validate(Text(original + "[controller]\r\n"), Peer));
        Reject(() => Settings.Validate(Text(original + "Server=example\r\n"), Peer));
        Reject(() => Settings.Validate(Text(original.Replace("Windowed=True","Windowed=False")), Peer));
        Reject(() => Settings.Edited(bytes, Peer, "8k", null));
        Reject(() => Settings.Edited(Text(original.Replace("28134","28130")), Peer, null, false));
        CheckWindowSizes();
        CheckPreferences();
        using var demo = new DemoBackend();
        demo.Reset(Keys.F9);
#if PEER
        var cancel = new System.Threading.CancellationToken(true);
        bool cancelled = false;
        try { demo.Launch(_=>{}, cancel); } catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && demo.Client == null);
        demo.Launch(_=>{}, System.Threading.CancellationToken.None);
        Reject(() => demo.Launch(_=>{}, System.Threading.CancellationToken.None));
#else
        Reject(() => Settings.Edited(bytes, false, "4k", true));
        Reject(() => demo.Execute(HostAction.AllowPeer));
        Reject(() => demo.Execute(HostAction.StartMonitor));
        Reject(() => demo.Execute(HostAction.StartClient));
        demo.Reset(Keys.F8);
        string summary = demo.Feed.Journal.CopyText(LogView.All, true);
        Check(summary.Contains("FORCE END") && !summary.Contains(demo.Feed.Nickname));
        for (int i=0; i<350; i++) demo.Feed.Event(LogSource.Host, "Test entry " + i);
        Check(demo.Feed.Journal.Rows.Count == EventJournal.Capacity);
        Check(demo.Feed.Journal.CopyText(LogView.All, true).Split('\n').Length == 61);
#endif
    }

    static void CheckPreferences()
    {
        // These files live only in a new temporary test folder. Never use the
        // launcher's live preference location or the user's game profile.
        string folder=Path.Combine(Path.GetTempPath(),"ibduo-test-"+Guid.NewGuid().ToString("N"));
        string first=Path.Combine(folder,"P1.window"), second=Path.Combine(folder,"P2.window");
        var manual=new WindowPreference(WindowPreset.All[6],false);
        var automatic=new WindowPreference(WindowPreset.Fit,true);
        try
        {
            manual.Write(folder,true);
            if(WindowPreference.Read(folder,false)!=WindowPreference.Default)
                throw new InvalidOperationException("Window size leaked to host");
            automatic.Write(folder,false);
            if (WindowPreference.Read(folder,true).Encode()!=manual.Encode() ||
                WindowPreference.Read(folder,false).Encode()!=automatic.Encode())
                throw new InvalidOperationException("Preference reload");
            WindowPreference.Default.Write(folder,false);
            if(WindowPreference.Read(folder,false).Automatic || Directory.GetFiles(folder).Length!=2)
                throw new InvalidOperationException("Preference reset");
            File.WriteAllText(first,"3200 auto"+new string(' ',35));
            if(WindowPreference.Read(folder,true)!=WindowPreference.Default)
                throw new InvalidOperationException("Oversized preference");
        }
        finally
        {
            if(Directory.Exists(folder)) { File.Delete(first); File.Delete(second); Directory.Delete(folder); }
        }
    }

    static void CheckWindowSizes()
    {
        void Check(bool ok,string detail) { if (!ok) throw new InvalidOperationException("Size: "+detail); }
        foreach (var item in WindowPreset.All)
        {
            var saved=new WindowPreference(item,true);
            var decoded=WindowPreference.Parse(saved.Encode());
            Check(decoded.Preset==item && decoded.Automatic==(item!=WindowPreset.Original),"preference round trip");
            foreach (var work in new[] { new Rectangle(0,0,3840,2088), new Rectangle(-1920,-380,1920,1040),
                                        new Rectangle(2600,40,1199,777),new Rectangle(0,0,5120,2800) })
            {
                var frame=new WindowFrame(new IntPtr(7),new Rectangle(work.Right-1010,work.Bottom-720,984,598),
                                          work,new Size(960,540));
                var rect=frame.Plan(item,Size.Empty,out Size px);
                Check(work.Contains(rect) && rect.Width==px.Width+24 && rect.Height==px.Height+58,"outer frame");
                Check(px.Width*9==px.Height*16,"aspect ratio");
                if (item.Width>0) Check(px.Width==Math.Min(item.Width/16,
                    Math.Min((work.Width-24)/16,(work.Height-58)/9))*16,"size cap");
                if (item==WindowPreset.Original) Check(rect==frame.Outer,"original untouched");
            }
        }
        foreach (var bad in new[] {"","1080p","fit auto\n","original auto","3200 invalid","999999 auto"})
            Check(WindowPreference.Parse(bad)==WindowPreference.Default,"corrupt preference");
        var fit=new WindowPreference(WindowPreset.Fit,true);
        bool warning=false;
        using var demo=new DemoCabinet(false);
        var sizer=new WindowSizer(demo,(_,warn)=>warning=warn);
        sizer.AfterLaunch(fit,0);
        sizer.Observe(false,5);
        demo.Minimized=true;
        sizer.Observe(true,10);
        Check(demo.Placements==0 && !sizer.Ready,"unsafe window");
        demo.Minimized=false;
        sizer.Observe(true,100);
        demo.Frame=new WindowFrame(demo.Frame.Handle,new Rectangle(100,92,1944,1138),demo.Frame.Work,demo.Frame.Client);
        sizer.Observe(true,1300); sizer.Observe(true,1500);
        Check(demo.Placements==0,"moved during startup");
        sizer.Observe(true,2700); sizer.Observe(true,2800);
        Check(demo.Frame.Client==new Size(3600,2025) && demo.Placements==1 && !warning,"4K work area");
        demo.Frame=new WindowFrame(new IntPtr(8),new Rectangle(50,50,1304,778),demo.Frame.Work,new Size(1280,720));
        bool refused=false;
        try { sizer.Apply(WindowPreset.Original,2900); }
        catch (System.IO.InvalidDataException) { refused=true; }
        Check(refused && demo.Placements==1,"stale window");
        sizer.Observe(true,3000);
        sizer.Apply(WindowPreset.Original,3100);
        Check(demo.Placements==1,"replacement window inherited previous baseline");
        demo.IgnoreResize=true;
        sizer.Apply(WindowPreset.Fit,3200);
        Check(!sizer.Ready && sizer.Pending,"no optimistic success");
        sizer.Observe(true,7300); sizer.Observe(true,7500);
        Check(warning && demo.Placements==2 && !sizer.Pending,"timeout never retries");
        warning=false;
        sizer.AfterLaunch(fit,8000);
        sizer.Observe(false,54000); sizer.Observe(true,55000);
        Check(warning && demo.Placements==2,"late appearance");
        sizer.AfterLaunch(fit,56000); sizer.CancelAutomatic(); sizer.Observe(true,58000);
        Check(demo.Placements==2,"cancelled automatic adjustment");
        using var lm=new DemoCabinet(true);
        var noLm=new WindowSizer(lm,(_,warn)=>warning=warn);
        noLm.AfterLaunch(fit,0); noLm.Observe(true,50);
        Check(!noLm.Ready && lm.Placements==0,"LM exclusion");
    }
}
