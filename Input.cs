using System.Runtime.InteropServices;

namespace HandControl;

/// <summary>Sends keyboard shortcuts and mouse wheel / button / move events to Windows (SendInput).</summary>
static class Input
{
    // virtual-key codes
    public const ushort SHIFT = 0x10, CTRL = 0x11, ALT = 0x12, TAB = 0x09, WIN = 0x5B,
                        LEFT = 0x25, UP = 0x26, RIGHT = 0x27, DOWN = 0x28;

    // mouse flags
    public const uint MOVE = 0x0001, LEFTDOWN = 0x0002, LEFTUP = 0x0004, RIGHTDOWN = 0x0008, RIGHTUP = 0x0010,
                      MIDDLEDOWN = 0x0020, MIDDLEUP = 0x0040, WHEEL = 0x0800,
                      VIRTUALDESK = 0x4000, ABSOLUTE = 0x8000;

    const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, INPUT[] inputs, int size);

    static void Send(params INPUT[] inputs) => SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

    static INPUT KeyInput(ushort vk, bool up)
    {
        uint flags = up ? KEYEVENTF_KEYUP : 0;
        if (vk is >= 0x21 and <= 0x2E || vk == WIN) flags |= KEYEVENTF_EXTENDEDKEY;   // arrows, Win key
        return new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } } };
    }

    static INPUT MouseInput(uint flags, int dx = 0, int dy = 0, int data = 0) =>
        new() { type = INPUT_MOUSE, U = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, mouseData = unchecked((uint)data), dwFlags = flags } } };

    /// <summary>Press keys in order, release in reverse, e.g. Combo(WIN, 'D').</summary>
    public static void Combo(params ushort[] keys)
    {
        var list = new List<INPUT>();
        foreach (var k in keys) list.Add(KeyInput(k, false));
        for (int i = keys.Length - 1; i >= 0; i--) list.Add(KeyInput(keys[i], true));
        Send(list.ToArray());
    }

    /// <summary>Mouse button / relative move. Combine button flags to click (down | up).</summary>
    public static void Mouse(uint flags, int dx = 0, int dy = 0)
    {
        if ((flags & MIDDLEDOWN) != 0 && (flags & MIDDLEUP) != 0)
            Send(MouseInput(MIDDLEDOWN), MouseInput(MIDDLEUP));
        else
            Send(MouseInput(flags, dx, dy));
    }

    /// <summary>Move the pointer to (x, y), each 0..1 across the whole desktop (all monitors).</summary>
    public static void MoveTo(double x, double y) =>
        Send(MouseInput(MOVE | ABSOLUTE | VIRTUALDESK,
            (int)Math.Round(Math.Clamp(x, 0, 1) * 65535),
            (int)Math.Round(Math.Clamp(y, 0, 1) * 65535)));

    /// <summary>Press and release a button: Click(LEFTDOWN, LEFTUP) or Click(RIGHTDOWN, RIGHTUP).</summary>
    public static void Click(uint down, uint up) => Send(MouseInput(down), MouseInput(up));

    /// <summary>Scroll wheel; 120 = one notch, positive = up / away from you.</summary>
    public static void Wheel(int amount) => Send(MouseInput(WHEEL, data: amount));

    /// <summary>Ctrl + scroll wheel (zoom in most apps).</summary>
    public static void CtrlWheel(int amount) =>
        Send(KeyInput(CTRL, false), MouseInput(WHEEL, data: amount), KeyInput(CTRL, true));
}
