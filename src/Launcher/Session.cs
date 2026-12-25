// A session owns one already identified child. No global keyboard, mouse or process hooks.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Session : ICabinet
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetStyle(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect client);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect outer);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint="GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rectangle Bounds => Rectangle.FromLTRB(Left,Top,Right,Bottom);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { internal int Size; internal Rect Monitor, Work; internal uint Flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo
    {
        internal int Size;
        internal uint Flags;
        internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal Rect CaretBounds;
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);
    delegate bool WindowProc(IntPtr hwnd, IntPtr data);

    readonly Process process;
    readonly string image, tag;
    readonly long birth;
    readonly IDisposable lease;
    readonly Regex title;
    readonly Stopwatch live = Stopwatch.StartNew();
    readonly int armMs, graceMs;
    IntPtr window;
    long firstSeen = -1, absent = -1;
    bool armed, disposed, stopping, nudged;
    internal readonly int Id;
    public string State { get; private set; } = "等待游戏窗口";
    public bool Reaped { get; private set; }
    public bool Exact { get; private set; }
    public bool Seen => armed;
    public bool Closing => stopping || absent >= 0;
    public bool Exited => disposed || process.HasExited;

    internal Session(Process child, string expectedImage, string cabinet, IDisposable readLease = null,
                     int stable = 2500, int grace = 12000)
    {
        process = child;
        image = Path.GetFullPath(expectedImage);
        Settings.Plain(image);
        tag = cabinet;
        lease = readLease;
        Id = child.Id;
        // Keep the original native process handle open until exit. Never reopen by name to terminate.
        Settings.Assert(child.Handle != IntPtr.Zero && !child.HasExited, "进程已经退出。");
        birth = child.StartTime.ToUniversalTime().Ticks;
        title = new Regex(@"^Client\[" + Regex.Escape(cabinet) + @"\s*\]", RegexOptions.IgnoreCase);
        armMs = stable;
        graceMs = grace;
        Settings.Assert(SameProcess(), "进程身份不一致，未接管。");
    }

    bool SameProcess()
    {
        if (Exited) return false;
        process.Refresh();
        return !process.HasExited && process.Id == Id && process.StartTime.ToUniversalTime().Ticks == birth &&
               String.Equals(process.MainModule.FileName, image, StringComparison.OrdinalIgnoreCase);
    }

    bool Owned(IntPtr handle)
    {
        uint owner;
        return handle != IntPtr.Zero && GetWindowThreadProcessId(handle, out owner) != 0 && owner == (uint)Id;
    }

    bool Matches(IntPtr handle)
    {
        if (!Owned(handle)) return false;
        var b = new StringBuilder(240);
        return GetWindowText(handle, b, b.Capacity) > 0 && title.IsMatch(b.ToString());
    }

    // Only an already identified, stable, normal P1/P2 window. Never change
    // the LM, display mode, window style, focus, render settings or z-order.
    WindowFrame ReadFrame()
    {
        const int styleIndex = -16, caption = 0x00c00000;
        if (tag != "PCB_00" && tag != "PCB_01") return null;
        if (!armed || !Exact || Exited || Closing || Reaped || firstSeen < 0 ||
            live.ElapsedMilliseconds - firstSeen < Math.Max(5000, armMs) ||
            !Matches(window) || !IsWindowVisible(window) || !IsWindowEnabled(window) ||
            IsIconic(window) || IsZoomed(window) || (GetStyle(window,styleIndex) & caption) != caption)
            return null;
        // Do not contend with the user's drag, resize loop or system menu.
        const uint movingOrMenu = 0x02 | 0x04 | 0x08 | 0x10;
        uint thread = GetWindowThreadProcessId(window,out uint pid);
        var gui = new GuiInfo { Size=Marshal.SizeOf(typeof(GuiInfo)) };
        if (thread==0 || pid!=(uint)Id || !GetGUIThreadInfo(thread,ref gui) || (gui.Flags & movingOrMenu)!=0)
            return null;
        IntPtr monitor = MonitorFromWindow(window,0);
        var info = new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor,ref info) ||
            !GetWindowRect(window,out Rect outer) || !GetClientRect(window,out Rect client) ||
            client.Right <= 0 || client.Bottom <= 0) return null;
        return new WindowFrame(window,outer.Bounds,info.Work.Bounds,client.Bounds.Size);
    }

    static IntPtr UsePhysicalPixels()
    {
        try { return SetThreadDpiAwarenessContext(new IntPtr(-4)); } // per-monitor aware v2
        catch (EntryPointNotFoundException) { return IntPtr.Zero; }
    }

    public WindowFrame Measure()
    {
        IntPtr previous = UsePhysicalPixels();
        if (previous == IntPtr.Zero) return null;
        try { return ReadFrame(); }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    public bool TryPlace(WindowFrame observed, Rectangle target)
    {
        if (observed == null || target.Width <= 0 || target.Height <= 0 || !observed.Work.Contains(target)) return false;
        IntPtr previous = UsePhysicalPixels();
        if (previous == IntPtr.Zero) return false;
        try
        {
            const uint noZOrder = 0x0004, noActivate = 0x0010, noOwnerZOrder = 0x0200, asyncPosition = 0x4000;
            if (!SameProcess() || !observed.Same(ReadFrame()) || !Matches(observed.Handle)) return false;
            return SetWindowPos(observed.Handle, IntPtr.Zero, target.X, target.Y, target.Width, target.Height,
                noZOrder | noActivate | noOwnerZOrder | asyncPosition);
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
        catch (InvalidOperationException) { return false; }
        finally { SetThreadDpiAwarenessContext(previous); }
    }

    // Enumerate only top-level windows. No content or titles belonging to any other process are read.
    bool Windows(out IntPtr main, out bool any)
    {
        IntPtr found = IntPtr.Zero;
        bool visible = false;
        bool success = EnumWindows((hwnd, ignored) =>
        {
            if (!Owned(hwnd)) return true;
            if (IsWindowVisible(hwnd) || IsIconic(hwnd))
            {
                visible = true;
                if (Matches(hwnd)) found = hwnd;
            }
            return true;
        }, IntPtr.Zero);
        main = found;
        any = visible;
        return success;
    }

    public void RequestClose()
    {
        if (Exited) return;
        Settings.Assert(SameProcess(), "此进程已变化，不会关闭其他窗口。");
        IntPtr found;
        bool visible;
        Settings.Assert(Windows(out found, out visible), "暂时无法核对窗口。");
        if (found == IntPtr.Zero && Matches(window)) found = window;
        Settings.Assert(Matches(found), "没有可正常关闭的机台窗口。请等待启动或选择结束本次残留。");
        Settings.Assert(PostMessage(found, 0x0010, IntPtr.Zero, IntPtr.Zero), "关闭请求未送达，请检查游戏窗口。");
        stopping = true;
        if (!armed) { armed = true; window = found; }
        State = "已请求正常退出";
    }

    public void EndAfterConfirmation()
    {
        if (Exited) return;
        Settings.Assert(SameProcess(), "进程已变化，取消结束。");
        process.Kill();
        Reaped = true;
        State = "正在结束本次进程";
    }

    bool HookOk()
    {
        if (tag == "LM_MAIN") return false;
        try
        {
            var dir = Path.GetDirectoryName(image);
            var file = Path.Combine(dir, "xinput-hook.log");
            if (!File.Exists(file) || File.GetLastWriteTimeUtc(file).Ticks < birth) return false;
            Settings.Plain(file);
            string data;
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (f.Length > 1024 * 1024) return false;
                using (var r = new StreamReader(f)) data = r.ReadToEnd();
            }
            if (!data.Contains("ExactMath: on - 1222/1222") || data.Contains("ExactMath: off")) return false;
            var dll = Path.Combine(dir, "XINPUT9_1_0.dll");
            process.Refresh();
            return process.Modules.Cast<ProcessModule>().Any(m => String.Equals(m.FileName, dll, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception) { return false; }
    }

    public void Poll(bool clean)
    {
        if (Exited || Reaped) return;
        IntPtr found;
        bool any;
        if (!Windows(out found, out any))
        {
            absent = -1;
            State = "无法确认窗口，暂停清理";
            return;
        }
        long ms = live.ElapsedMilliseconds;
        if (found != IntPtr.Zero)
        {
            if (found != window || firstSeen < 0) firstSeen = ms;
            window = found;
            armed = armed || ms - firstSeen >= armMs;
            absent = -1;
            nudged = false;
            if (armed && !Exact) Exact = HookOk();
            State = stopping ? "正在等待游戏退出" : !armed ? "正在确认窗口" :
                IsIconic(found) ? "已最小化" : tag == "LM_MAIN" ? "窗口正常" :
                Exact ? "ExactMath 1222/1222" : "等待 ExactMath";
            return;
        }
        firstSeen = -1;
        if (!armed || any || !clean)
        {
            absent = -1;
            State = !armed ? "等待机台窗口" : any ? "等待其他对话框关闭" : "窗口消失，已暂停清理";
            return;
        }
        // A stable window was previously observed. Minimized windows, dialogs, role changes and
        // transient recreations do not count as exit. Give the game time to write its own state.
        if (absent < 0) absent = ms;
        bool hidden = Owned(window);
        long limit = graceMs * (hidden ? 2L : 1L);
        long remaining = limit - (ms - absent);
        State = "退出等待 " + Math.Max(0, (remaining + 999) / 1000) + " 秒";
        if (hidden && remaining <= graceMs && !nudged && Matches(window))
        {
            nudged = true;
            PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
        if (remaining > 0 || !SameProcess()) return;
        // Repeat the desktop query immediately before any action. Never act on a replacement PID.
        if (Windows(out found, out any) && !any && found == IntPtr.Zero && SameProcess())
            EndAfterConfirmation();
    }

    internal static bool CabinetPortBusy(string cabinet)
    {
        int local = cabinet == "PCB_00" ? 48001 : 48002;
        return IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(x =>
            (x.Port == local || x.Port == 49000) && (x.Address.Equals(System.Net.IPAddress.Any) ||
              x.Address.Equals(System.Net.IPAddress.IPv6Any) || x.Address.GetAddressBytes()[0] == 26));
    }

    public void Dispose()
    {
        if (disposed) return;
        Settings.Assert(process.HasExited, "进程仍在运行，继续保留资源保护。");
        disposed = true;
        process.Dispose();
        if (lease != null) lease.Dispose();
    }
}
