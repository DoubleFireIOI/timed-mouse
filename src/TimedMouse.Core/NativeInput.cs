using System.Runtime.InteropServices;

namespace TimedMouse.Core;

/// <summary>
/// Sends one scheduled primary-button gesture at a physical screen coordinate:
/// either a single click or two clicks recognized as a double click.
/// The caller is responsible for making its own overlay click-through first.
/// </summary>
public static class NativeInput
{
    private const uint InputMouse = 0;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInputStruct
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint numberOfInputs, NativeInputStruct[] inputs, int sizeOfInput);

    /// <summary>
    /// Moves the pointer to the target, waits one frame for hover handlers,
    /// then presses and releases the primary button once or twice. The second
    /// click stays inside the system double-click interval and at the same
    /// pixel, so the target window recognizes ClickCount == 2.
    /// </summary>
    public static bool ClickAt(int screenX, int screenY, ClickPattern pattern = ClickPattern.Single)
    {
        if (!SetCursorPos(screenX, screenY))
        {
            return false;
        }

        Thread.Sleep(35);

        var clickCount = pattern == ClickPattern.Double ? 2 : 1;
        var gapMilliseconds = GetDoubleClickGapMilliseconds();

        for (var clickIndex = 0; clickIndex < clickCount; clickIndex++)
        {
            if (!TrySendButtonEvent(MouseEventLeftDown))
            {
                return false;
            }

            Thread.Sleep(24);

            // Always try the release, even if the press reported success just
            // before a security boundary rejected it. Retry once to avoid leaving
            // the primary button logically held down.
            if (!TrySendButtonEvent(MouseEventLeftUp) && !TrySendButtonEvent(MouseEventLeftUp))
            {
                return false;
            }

            if (clickIndex + 1 < clickCount)
            {
                Thread.Sleep(gapMilliseconds);
            }
        }

        Thread.Sleep(18);
        return true;
    }

    private static int GetDoubleClickGapMilliseconds()
    {
        // GetDoubleClickTime is the maximum interval the shell uses to merge
        // two presses into a double click. Stay comfortably below it while
        // keeping the second press from looking like an accidental bounce.
        var systemDoubleClickTime = GetDoubleClickTime();
        return Math.Clamp((int)(systemDoubleClickTime / 3), 24, 80);
    }

    private static bool TrySendButtonEvent(uint flag)
    {
        var inputs = new[]
        {
            new NativeInputStruct
            {
                Type = InputMouse,
                Data = new InputUnion
                {
                    Mouse = new MouseInput
                    {
                        Flags = flag,
                    },
                },
            },
        };

        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeInputStruct>());
        return sent == inputs.Length;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
}
