using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NAudio.CoreAudioApi;

namespace HandControl;

/// <summary>
/// Shows the webcam page (web/hand.html) and turns the gesture commands it sends
/// into Windows actions: volume, mute, brightness, media keys and display off.
/// </summary>
public class MainForm : Form
{
    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    readonly MMDevice speaker = new MMDeviceEnumerator()
        .GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
    readonly System.Windows.Forms.Timer brightTimer = new() { Interval = 150 };
    double brightTarget = GetBrightness();
    int brightApplied = -1;

    const byte VK_MEDIA_NEXT = 0xB0, VK_MEDIA_PREV = 0xB1, VK_MEDIA_PLAY_PAUSE = 0xB3;
    const uint KEYEVENTF_KEYUP = 0x2;

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public MainForm()
    {
        Text = "Hand Control";
        Width = 480;
        Height = 400;
        TopMost = true;
        Controls.Add(web);
        brightTimer.Tick += (_, _) => ApplyBrightness();
        brightTimer.Start();
        Load += async (_, _) => await InitAsync();
    }

    async Task InitAsync()
    {
        // Optional extra browser flags for troubleshooting, e.g. HANDCONTROL_ARGS=--force-directshow
        string args = Environment.GetEnvironmentVariable("HANDCONTROL_ARGS") ?? "";
        Log("Browser args: " + args);
        var env = await CoreWebView2Environment.CreateAsync(null, null,
            new CoreWebView2EnvironmentOptions(args));
        await web.EnsureCoreWebView2Async(env);
        var core = web.CoreWebView2;

        // allow the page to use the webcam without asking
        core.PermissionRequested += (_, e) =>
        {
            if (e.PermissionKind == CoreWebView2PermissionKind.Camera)
                e.State = CoreWebView2PermissionState.Allow;
        };

        // serve the local "web" folder as https://app.local so the camera is allowed
        core.SetVirtualHostNameToFolderMapping("app.local",
            Path.Combine(AppContext.BaseDirectory, "web"),
            CoreWebView2HostResourceAccessKind.Allow);

        core.WebMessageReceived += OnMessage;
        core.Navigate("https://app.local/hand.html");
    }

    void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var root = doc.RootElement;
        string cmd = root.GetProperty("cmd").GetString();
        double delta = root.TryGetProperty("delta", out var d) ? d.GetDouble() : 0;
        var vol = speaker.AudioEndpointVolume;

        switch (cmd)
        {
            case "log":
                Log(root.GetProperty("text").GetString());
                break;
            case "vol":
                vol.MasterVolumeLevelScalar = (float)Math.Clamp(vol.MasterVolumeLevelScalar + delta, 0, 1);
                Status($"🔊 Volume {vol.MasterVolumeLevelScalar * 100:0}%");
                break;
            case "mute":
                vol.Mute = !vol.Mute;
                Status(vol.Mute ? "🔇 Muted" : "🔊 Unmuted");
                break;
            case "bright":
                brightTarget = Math.Clamp(brightTarget + delta * 100, 0, 100);
                Status($"☀ Brightness {brightTarget:0}%");
                break;
            case "playpause": Key(VK_MEDIA_PLAY_PAUSE); Status("⏯ Play / Pause"); break;
            case "next":      Key(VK_MEDIA_NEXT);       Status("⏭ Next");         break;
            case "prev":      Key(VK_MEDIA_PREV);       Status("⏮ Previous");     break;
            case "screenoff":
                // HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER, 2 = off
                PostMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2);
                break;
        }
    }

    static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "handcontrol.log");

    static void Log(string text)
    {
        try { File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss} {text}{Environment.NewLine}"); }
        catch { }
    }

    void Status(string text) => web.CoreWebView2?.PostWebMessageAsString(text);

    static void Key(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    // ---------- brightness (WMI: laptop built-in screen only) ----------

    void ApplyBrightness()
    {
        int b = (int)Math.Round(brightTarget);
        if (b == brightApplied) return;
        brightApplied = b;
        Task.Run(() => SetBrightness(b));   // WMI is slow, keep it off the UI thread
    }

    static int GetBrightness()
    {
        try
        {
            using var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in s.Get()) return (byte)o["CurrentBrightness"];
        }
        catch { }
        return 50;
    }

    static void SetBrightness(int value)
    {
        try
        {
            using var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in s.Get())
                o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)value });
        }
        catch { }
    }
}
