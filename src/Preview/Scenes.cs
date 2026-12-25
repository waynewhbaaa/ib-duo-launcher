using System;
using System.Text;
using System.Windows.Forms;
using static Ink;

internal static class DemoSettings
{
    // Synthetic parser fixtures. These endpoints are text only and never contacted.
    internal static byte[] Create(bool peer)
    {
        string input = "[config]\r\nmode=Client\r\nRegion=9\r\nWindowed=True\r\nBorderlessWindow=False\r\n"
            + "InterfaceName=Radmin VPN\r\nDisableSocketHook=False\r\nServer="
            + (peer ? "26.1.2.3" : "127.0.0.1") + ":28134\r\n"
            + "[keyboard]\r\nEnabled=True\r\nCoin=5\r\n"
            + (peer ? "Card=4\r\nA=J\r\nStart=Return\r\nTest=F3\r\nKill=F4\r\n"
                    : "Card=6\r\nA=Z\r\nStart=F4\r\nTest=F9\r\nKill=F12\r\n")
            + "[controller]\r\nEnabled=True\r\nMode=directinput\r\n"
            + "[display]\r\nFramerateLimit=True\r\nResolution=" + (peer ? "2k" : "1080p") + "\r\n";
        return Encoding.ASCII.GetBytes(input);
    }
}

internal sealed partial class Desktop
{
    void EnableScenes()
    {
        KeyPreview = true;
        KeyDown += (_, e) => {
            if (e.Modifiers == Keys.None && e.KeyCode >= Keys.F5 && e.KeyCode <= Keys.F9)
            {
                Scene(e.KeyCode);
                e.Handled = e.SuppressKeyPress = true;
            }
        };
    }

    void Scene(Keys key)
    {
        if (busy) return;
        var demo = (DemoBackend)backend;
        client?.Dispose();
        monitor?.Dispose();
        client = monitor = null;
        clientState = lmState = serviceState = 0;
        peerAccess = false;
        demo.Reset(key);
        SelectWindow(WindowPreference.Default);
        autoClose = true;
        vpn = demo.NetworkReady();
        ReloadSettings();
#if PEER
        client = demo.Client;
        saveSpace = demo.Shared;
#else
        trackedServer = previousLM = previousP2 = previousService = 0;
        previousAccess = previousExact = confirmedRemoval = false;
        journalAnchor = Following;
        logFilter = LogView.All;
        hideName = false;
        // The example timeline already includes setup. Do not add it a second time.
        if (key == Keys.F6 || key == Keys.F7)
        {
            trackedServer = 1;
            previousService = previousLM = previousP2 = 2;
            previousAccess = previousExact = true;
        }
#endif
        TickSession();
        SetPage(!Peer && (key == Keys.F7 || key == Keys.F8) ? 3 : 0);
        ShowStatus(key switch
        {
            Keys.F5 => "初次使用。所有按钮均为模拟操作。",
            Keys.F6 => "模拟对战中。按 F8 预览结束状态。",
            Keys.F7 => "等待 P1 心跳。",
            Keys.F8 => "双方已结束本轮。",
            _ => "F5 初始 · F6 对战 · F7 提醒 · F8 结束 · F9 待机"
        }, key == Keys.F7 ? Amber : Accent);
    }
}
