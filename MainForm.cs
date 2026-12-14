using System.Management;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NAudio.CoreAudioApi;

namespace HandControl;

/// <summary>
/// Shows the webcam page (web/hand.html) and turns the gesture commands it sends
/// into Windows actions. Three modes (switched in the page with 🤟):
///   MEDIA  - volume, mute, brightness, media keys, display off
///   VIEW   - zoom, pan (middle-button drag), scroll, zoom extents
///   WINDOW - snap / maximise / minimise, switch app, show desktop, task view
/// </summary>
public class MainForm : Form
{
    // Never take focus: keyboard shortcuts must reach the app the user is working in.
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
            return cp;
        }
    }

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
        Width = 420;
        Height = 340;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;            // bottom-right corner, out of the way
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - Width - 10, wa.Bottom - Height - 10);
        Controls.Add(web);
        FormClosing += (_, _) => { if (panning) Input.Mouse(Input.MIDDLEUP); };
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

            // ---------- mode ----------
            case "mode":
                string m = root.GetProperty("mode").GetString();
                Status(m switch { "view" => "🔍 VIEW mode: zoom & pan", "window" => "🪟 WINDOW mode", _ => "🔊 MEDIA mode" });
                Log("mode: " + m);
                break;

            // ---------- VIEW mode ----------
            case "panStart":
                Input.Mouse(Input.MIDDLEDOWN); panning = true; Status("✊ Panning…");
                break;
            case "panMove":
                if (!panning) break;
                var screen = Screen.PrimaryScreen.Bounds;
                Input.Mouse(Input.MOVE,
                    (int)Math.Round(root.GetProperty("dx").GetDouble() * screen.Width),
                    (int)Math.Round(root.GetProperty("dy").GetDouble() * screen.Height));
                break;
            case "panEnd":
                if (panning) { Input.Mouse(Input.MIDDLEUP); panning = false; }
                break;
            case "zoom":
            {
                int steps = root.GetProperty("steps").GetInt32();
                // AutoCAD zooms with the plain wheel; most other apps zoom with Ctrl + wheel.
                if (ForegroundIsAutoCad()) Input.Wheel(steps * 120);
                else Input.CtrlWheel(steps * 120);
                Status(steps > 0 ? "🔍 Zoom in" : "🔍 Zoom out");
                break;
            }
            case "scroll":
                Input.Wheel(root.GetProperty("steps").GetInt32() * 120);
                Status("↕ Scroll");
                break;
            case "zoomext":
                if (ForegroundIsAutoCad()) { Input.Mouse(Input.MIDDLEDOWN | Input.MIDDLEUP); Input.Mouse(Input.MIDDLEDOWN | Input.MIDDLEUP); }
                else Input.Combo(Input.CTRL, (ushort)'0');                     // reset zoom in browsers / Office
                Status("⤢ Zoom extents / reset");
                break;

            // ---------- WINDOW mode ----------
            case "win":
            {
                string dir = root.GetProperty("dir").GetString();
                ushort arrow = dir switch { "left" => Input.LEFT, "right" => Input.RIGHT, "up" => Input.UP, _ => Input.DOWN };
                Input.Combo(Input.WIN, arrow);
                Status(dir switch { "left" => "◧ Snap left", "right" => "◨ Snap right", "up" => "⬜ Maximise", _ => "▁ Minimise / restore" });
                break;
            }
            case "alttab":     Input.Combo(Input.ALT, Input.TAB);              Status("⇥ Next app");     break;
            case "alttabback": Input.Combo(Input.ALT, Input.SHIFT, Input.TAB); Status("⇤ Previous app"); break;
            case "desktop":    Input.Combo(Input.WIN, (ushort)'D');            Status("🖥 Show desktop"); break;
            case "taskview":   Input.Combo(Input.WIN, Input.TAB);              Status("🗂 Task view");    break;
        }
    }

    bool panning;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    static bool ForegroundIsAutoCad()
    {
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName.StartsWith("acad", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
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
