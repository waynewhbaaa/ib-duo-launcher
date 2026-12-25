using System;
using System.Drawing;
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
                if (n == 1) Expect(controls["apply"].Enabled == (clientState == 0 && profile != null),
                                    "Unexpected settings state");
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
        ClickOn(Peer ? "res3" : "res0");
        ClickOn("pad2");
        ClickOn("apply");
        Expect(profile.Resolution == (Peer ? "4k" : "720p") && !profile.Pad && profile.InputName == "键盘",
               "Preview settings");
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
        var selected = Peer ? "4k" : "720p";
        var from = Peer ? "2k" : "1080p";
        var changed = Settings.Edited(bytes, Peer, selected, null);
        Check(System.Text.Encoding.ASCII.GetString(changed) == original.Replace("Resolution=" + from, "Resolution=" + selected));
        Check(Settings.Edited(changed, Peer, from, null).SequenceEqual(bytes));
        Reject(() => Settings.Validate(Text(original + "[controller]\r\n"), Peer));
        Reject(() => Settings.Validate(Text(original + "Server=example\r\n"), Peer));
        Reject(() => Settings.Validate(Text(original.Replace("Windowed=True","Windowed=False")), Peer));
        Reject(() => Settings.Edited(bytes, Peer, "8k", null));
        Reject(() => Settings.Edited(Text(original.Replace("28134","28130")), Peer, selected, null));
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
}
