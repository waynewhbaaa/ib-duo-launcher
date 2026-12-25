// A narrowly scoped, byte-preserving editor for the new profile. All other keys stay untouched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal sealed partial class Settings
{
    static readonly Encoding Bytes = Encoding.GetEncoding(28591);
    static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase;
    static readonly Regex Pair = new Regex(@"^([ \t]*([a-zA-Z0-9_-]+)[ \t]*=[ \t]*)(.*?)([ \t\r]*)$");
    readonly Dictionary<string, int> index = new Dictionary<string, int>(Ci);
    readonly string[] lines;

    internal static void Assert(bool value, string error)
    {
        if (!value) throw new InvalidDataException(error);
    }

    internal static void Plain(string path)
    {
        var f = Path.GetFullPath(path);
        while (!String.IsNullOrEmpty(f))
        {
            Assert((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0, "检测到目录或文件链接，操作已取消。");
            f = Path.GetDirectoryName(f);
        }
    }

    internal static string Hash(string file)
    {
        Plain(file);
        using (var h = SHA256.Create())
        using (var f = File.OpenRead(file))
            return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
    }

    internal Settings(byte[] data)
    {
        Assert(data.Length > 0 && data.Length < 1024 * 1024 && !data.Contains((byte)0), "配置文件格式不正确。");
        lines = Bytes.GetString(data).Split('\n');
        string group = "";
        var sections = new HashSet<string>(Ci);
        for (int i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            if (i == 0 && trimmed.StartsWith("\u00ef\u00bb\u00bf", StringComparison.Ordinal))
                trimmed = trimmed.Substring(3).Trim();
            if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
            {
                group = trimmed.Substring(1, trimmed.Length - 2).Trim();
                Assert(sections.Add(group), "发现重复的配置分区，请先核对源配置。");
                continue;
            }
            var match = Pair.Match(lines[i]);
            if (!match.Success) continue;
            string key = group + "." + match.Groups[2].Value;
            if (Ci.Equals(match.Groups[2].Value, "Server"))
                Assert(Ci.Equals(key, "config.Server"), "发现额外卡服地址，已停止。");
            if (index.ContainsKey(key))
            {
                Assert(!new[]{"config", "display", "controller", "keyboard"}.Contains(group, Ci), "发现重复配置项，请先核对源配置。");
                continue;
            }
            index[key] = i;
        }
    }

    internal string Get(string name, string fallback = "")
    {
        int i;
        return index.TryGetValue(name, out i) ? Pair.Match(lines[i]).Groups[3].Value.Trim() : fallback;
    }

    internal string Resolution => Get("display.Resolution");
    internal bool Pad => Ci.Equals(Get("controller.Enabled"), "true");
    internal string Key(string key)
    {
        string val = Get("keyboard." + key);
        return Regex.IsMatch(val, @"^[a-zA-Z0-9 ,_\-()]{1,22}$") ? val : "—";
    }
    internal string InputName
    {
        get
        {
            if (!Pad) return "键盘";
            return Ci.Equals(Get("controller.Mode"), "directinput") ? "DirectInput" :
                   Ci.Equals(Get("controller.Mode"), "xinput-native") ? "XInput" : "手柄";
        }
    }
    internal string ServerHost => Get("config.Server").Split(':')[0];

    internal static string[] Choices(bool peer)
    {
        return peer ? new[]{"720p", "1080p", "2k", "4k"} : new[]{"720p", "1080p"};
    }

    internal static Settings Validate(byte[] data, bool peer)
    {
        var s = new Settings(data);
        foreach (var pair in new Dictionary<string,string> {
            {"config.mode","Client"}, {"config.Region","9"}, {"config.Windowed","True"},
            {"config.BorderlessWindow","False"}, {"config.InterfaceName","Radmin VPN"},
            {"config.DisableSocketHook","False"}, {"display.FramerateLimit","True"} })
            Assert(Ci.Equals(s.Get(pair.Key), pair.Value), "请核对配置项 " + pair.Key + "。");
        Assert(s.Get("config.IpAddress").Length == 0, "远程版不使用本机双开的临时地址。");
        Assert(Choices(peer).Contains(s.Resolution, Ci), "不支持当前窗口分辨率。");
        if (!peer) Assert(s.Get("config.Server") == "127.0.0.1:28134", "P2 卡服地址不正确。");
        else Assert(Regex.IsMatch(s.Get("config.Server"), @"^26(?:\.[0-9]{1,3}){3}:2813[04]$") &&
                    s.ServerHost.Split('.').All(n => Int32.Parse(n) < 256), "请选择能连接原主机的远程 P1。");
        return s;
    }

    void Set(string name, string value)
    {
        int i;
        Assert(index.TryGetValue(name, out i), "没有可修改的设置项 " + name);
        var m = Pair.Match(lines[i]);
        lines[i] = m.Groups[1].Value + value + m.Groups[4].Value;
    }

    internal static byte[] Edited(byte[] data, bool peer, string resolution, bool? pad)
    {
        var s = Validate(data, peer);
        Assert(s.Get("config.Server").EndsWith(":28134", StringComparison.Ordinal), "只允许设置新联机版。");
        Assert(Choices(peer).Contains(resolution, Ci), "分辨率无效。");
        if (!Ci.Equals(s.Resolution, resolution)) s.Set("display.Resolution", resolution);
        if (pad.HasValue && s.Pad != pad.Value)
        {
            Assert(Ci.Equals(s.Get("keyboard.Enabled"), "true"), "当前配置需要保留至少一种输入方式。");
            Assert(!Ci.Equals(s.Get("controller-1.Enabled"), "true"), "多手柄配置请保留原设置。");
            s.Set("controller.Enabled", pad.Value ? "True" : "False");
        }
        byte[] result = Bytes.GetBytes(String.Join("\n", s.lines));
        Validate(result, peer);
        return result;
    }

    internal static Settings Load(string home, bool peer)
    {
        string file = Path.Combine(home, "config.ini");
        Plain(file);
        return Validate(File.ReadAllBytes(file), peer);
    }

    internal static void SaveVerified(string home, bool peer, string resolution, bool? pad, Action verifyTarget)
    {
        string file = Path.Combine(home, "config.ini");
        Plain(file);
        if (verifyTarget == null) throw new ArgumentNullException(nameof(verifyTarget));
        verifyTarget();
        string state = Path.Combine(home, "LocalState");
        Plain(state);
        var original = File.ReadAllBytes(file);
        var next = Edited(original, peer, resolution, pad);
        if (next.SequenceEqual(original)) return;
        string id = Guid.NewGuid().ToString("N");
        string temp = Path.Combine(state, id + ".tmp");
        using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            f.Write(next, 0, next.Length);
            f.Flush(true);
        }
        Assert(File.ReadAllBytes(file).SequenceEqual(original), "配置已被其他程序改动，未覆盖。");
        File.Replace(temp, file, Path.Combine(state, "config-" + id + ".bak"));
        Assert(File.ReadAllBytes(file).SequenceEqual(next), "配置保存校验失败，请检查 LocalState 备份。");
    }

    internal static bool RadminUp(string host)
    {
        return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.Name == "Radmin VPN" &&
            n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().UnicastAddresses.Any(
            a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.Address.GetAddressBytes()[0] == 26 &&
            (host == null || a.Address.ToString() == host)));
    }
}
