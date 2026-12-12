using System.Runtime.InteropServices;

namespace Overjoyed.Modules.Windows;

/// <summary>Sends fake keyboard and mouse events to Windows (the same way real devices do).</summary>
internal static class NativeInput
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;

    private const uint KeyExtended = 0x0001;
    private const uint KeyUp = 0x0002;
    private const uint KeyScanCode = 0x0008;

    public const uint MouseMove = 0x0001;
    public const uint MouseLeftDown = 0x0002, MouseLeftUp = 0x0004;
    public const uint MouseRightDown = 0x0008, MouseRightUp = 0x0010;
    public const uint MouseMiddleDown = 0x0020, MouseMiddleUp = 0x0040;

    /// <summary>
    /// Press or release a key. Sent as a scan code, because many games ignore virtual-key-only events.
    /// </summary>
    public static void Key(ushort virtualKey, bool down)
    {
        uint flags = KeyScanCode | (down ? 0 : KeyUp);
        if (IsExtended(virtualKey)) flags |= KeyExtended;

        var scanCode = (ushort)MapVirtualKey(virtualKey, 0 /* MAPVK_VK_TO_VSC */);
        Send(new INPUT
        {
            type = InputKeyboard,
            u = new InputUnion { ki = new KEYBDINPUT { wScan = scanCode, dwFlags = flags, dwExtraInfo = InjectedInput.Tag } },
        });
    }

    public static void MouseButton(uint flag) =>
        Send(new INPUT { type = InputMouse, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flag, dwExtraInfo = InjectedInput.Tag } } });

    /// <summary>Move the cursor by (dx, dy) pixels relative to where it is.</summary>
    public static void MoveBy(int dx, int dy) =>
        Send(new INPUT { type = InputMouse, u = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MouseMove, dwExtraInfo = InjectedInput.Tag } } });

    private static void Send(INPUT input) =>
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());

    // Arrow keys, Home/End, PageUp/PageDown, Insert/Delete need the "extended" flag.
    private static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x2E;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }
}

/// <summary>
/// Every key and mouse event Overjoyed sends carries this tag, so Overjoyed's own windows can tell those apart from
/// the user's real input (e.g. the output tester ignores its own keys, but never the user's Stop or Esc).
/// </summary>
public static class InjectedInput
{
    /// <summary>"OJOY" in ASCII. Put in the dwExtraInfo of every INPUT we send.</summary>
    public const nint Tag = 0x4F4A4F59;

    /// <summary>
    /// True if the input message being handled right now on this thread was sent by Overjoyed.
    /// Only meaningful inside a key or mouse event handler (it reads GetMessageExtraInfo).
    /// </summary>
    public static bool IsCurrentMessageOurs() => GetMessageExtraInfo() == Tag;

    [DllImport("user32.dll")]
    private static extern nint GetMessageExtraInfo();
}

/// <summary>Friendly key names ("W", "Space", "Up") to Windows virtual-key codes.</summary>
public static class KeyNames
{
    private static readonly Dictionary<string, ushort> Map = Build();

    public static IReadOnlyList<string> All { get; } = Map.Keys.ToList();

    public static bool TryGet(string name, out ushort virtualKey) => Map.TryGetValue(name, out virtualKey);

    private static Dictionary<string, ushort> Build()
    {
        var map = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["Space"] = 0x20, ["Enter"] = 0x0D, ["Escape"] = 0x1B, ["Tab"] = 0x09, ["Backspace"] = 0x08,
            ["Shift"] = 0x10, ["Ctrl"] = 0x11, ["Alt"] = 0x12,
            ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28,
        };
        for (char c = 'A'; c <= 'Z'; c++) map[c.ToString()] = c;
        for (char c = '0'; c <= '9'; c++) map[c.ToString()] = c;
        for (int f = 1; f <= 12; f++) map[$"F{f}"] = (ushort)(0x6F + f);
        return map;
    }
}
