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
            cp.ExStyle |= 0x00040000;   // WS_EX_APPWINDOW: keep a taskbar button so it can be restored
            return cp;
        }
    }

    // A non-activating window normally only jumps to its new place when the mouse is released.
    // Move it live while the title bar is dragged.
    protected override void WndProc(ref Message m)
    {
        const int WM_MOVING = 0x0216;
        if (m.Msg == WM_MOVING)
        {
            var rc = Marshal.PtrToStructure<RECT>(m.LParam);
            SetWindowPos(Handle, IntPtr.Zero, rc.Left, rc.Top, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE | NOZORDER | NOACTIVATE
        }
        base.WndProc(ref m);
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);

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
        FormClosing += (_, _) =>
        {
            if (panning) Input.Mouse(Input.MIDDLEUP);
            if (leftDown) Input.Mouse(Input.LEFTUP);
        };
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
                Status(m switch
                {
                    "mouse" => "🖱 MOUSE mode", "view" => "🔍 VIEW mode: zoom & pan",
                    "window" => "🪟 WINDOW mode", _ => "🔊 MEDIA mode"
                });
                Log("mode: " + m);
                break;

            // ---------- MOUSE mode ----------
            case "cursor":
                Input.MoveTo(root.GetProperty("x").GetDouble(), root.GetProperty("y").GetDouble());
                break;
            case "mdown":
                Input.Mouse(Input.LEFTDOWN); leftDown = true; lastClick = Cursor.Position;
                Status("🤏 Click");
                break;
            case "mup":
                if (leftDown) { Input.Mouse(Input.LEFTUP); leftDown = false; }
                break;
            case "dblclick":
                // second click at exactly the first click's spot, so Windows sees a double-click
                var vs = SystemInformation.VirtualScreen;
                Input.MoveTo((lastClick.X - vs.Left) / (double)(vs.Width - 1), (lastClick.Y - vs.Top) / (double)(vs.Height - 1));
                Input.Click(Input.LEFTDOWN, Input.LEFTUP);
                Status("🤏🤏 Double-click");
                break;
            case "rclick":
                Input.Click(Input.RIGHTDOWN, Input.RIGHTUP);
                Status("🤏 Right-click");
                break;
            case "arrow":
            {
                bool next = root.GetProperty("dir").GetString() == "next";
                Input.Combo(next ? Input.RIGHT : Input.LEFT);
                Status(next ? "▶ Next image" : "◀ Previous image");
                Log($"swipe {(next ? "next" : "prev")} -> {ForegroundAppName()}");
                break;
            }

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
                if (dir == "down")
                    ShowWindow(GetForegroundWindow(), 6);   // SW_MINIMIZE (Win + ↓ only restores a maximised window)
                else
                    Input.Combo(Input.WIN, dir switch { "left" => Input.LEFT, "right" => Input.RIGHT, _ => Input.UP });
                Status(dir switch { "left" => "◧ Snap left", "right" => "◨ Snap right", "up" => "⬜ Maximise", _ => "▁ Minimise" });
                break;
            }
            case "alttab":     Input.Combo(Input.ALT, Input.TAB);              Status("⇥ Next app");     break;
            case "alttabback": Input.Combo(Input.ALT, Input.SHIFT, Input.TAB); Status("⇤ Previous app"); break;
            case "desktop":    Input.Combo(Input.WIN, (ushort)'D');            Status("🖥 Show desktop"); break;
            case "taskview":   Input.Combo(Input.WIN, Input.TAB);              Status("🗂 Task view");    break;
        }
    }

    bool panning, leftDown;
    Point lastClick;

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    static string ForegroundAppName()
    {
        try
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return "?"; }
    }

    static bool ForegroundIsAutoCad() =>
        ForegroundAppName().StartsWith("acad", StringComparison.OrdinalIgnoreCase);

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
