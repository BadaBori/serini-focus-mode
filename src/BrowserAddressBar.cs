using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace FocusMode;

internal static class BrowserAddressBar
{
    private const ushort Control = 0x11;
    private const ushort Enter = 0x0d;
    private const uint KeyUp = 0x0002;
    private const uint Unicode = 0x0004;
    private static readonly ushort[] Modifiers = [0x10, Control, 0x12, 0x5b, 0x5c];

    internal static bool CloseCurrentTab(nint window) => GetForegroundWindow() == window && !ModifierIsDown() &&
        SendKeys([Key(Control), Key('W'), Key('W', KeyUp), Key(Control, KeyUp)]);

    // Chromium filters this internal URL on its command line. Use the new window's own address bar.
    public static async Task<bool> OpenAsync(ProcessStartInfo launch, string address, nint owner)
    {
        HashSet<nint> existing = BrowserWindows(launch.FileName);
        using Process? process = Process.Start(launch);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(5))
        {
            nint foreground = GetForegroundWindow();
            var windows = BrowserWindows(launch.FileName);
            windows.ExceptWith(existing);
            if (!windows.Contains(foreground) && (foreground == owner || foreground == 0) && windows.Count == 1)
            {
                foreach (nint window in windows)
                {
                    SetForegroundWindow(window);
                }
                foreground = GetForegroundWindow();
            }

            if (windows.Contains(foreground))
            {
                return await EnterAddress(foreground, address);
            }
            if (foreground != owner && foreground != 0)
            {
                // Do not take focus after the user switched to another application.
                return false;
            }
            await Task.Delay(90);
        }
        return false;
    }

    private static async Task<bool> EnterAddress(nint window, string address)
    {
        GetWindowThreadProcessId(window, out uint pid);
        if (GetForegroundWindow() != window || ModifierIsDown() ||
            !SendKeys([Key(Control), Key('L'), Key('L', KeyUp), Key(Control, KeyUp)]))
        {
            return false;
        }

        for (int attempt = 0; attempt < 8; attempt++)
        {
            await Task.Delay(90);
            if (GetForegroundWindow() != window || ModifierIsDown())
            {
                return false;
            }
            if (FocusedAddressBar(pid) is not null)
            {
                return await TypeAddress(window, pid, address);
            }
        }
        return false;
    }

    private static AutomationElement? FocusedAddressBar(uint pid)
    {
        try
        {
            AutomationElement? field = AutomationElement.FocusedElement;
            return field is not null && field.Current.ProcessId == pid && field.Current.ControlType == ControlType.Edit &&
                field.Current.ClassName is "OmniboxViewViews" or "BraveOmniboxViewViews" ? field : null;
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException)
        {
            return null;
        }
    }

    private static async Task<bool> TypeAddress(nint window, uint pid, string address)
    {
        var keys = new Input[address.Length * 2];
        for (int i = 0; i < address.Length; i++)
        {
            keys[i * 2] = Key(0, Unicode, address[i]);
            keys[i * 2 + 1] = Key(0, Unicode | KeyUp, address[i]);
        }
        if (GetForegroundWindow() != window || !SendKeys(keys))
        {
            return false;
        }

        await Task.Delay(160);
        if (GetForegroundWindow() != window || ModifierIsDown() || FocusedAddressBar(pid) is not { } field)
        {
            return false;
        }
        try
        {
            if (field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && pattern is ValuePattern value &&
                !string.Equals(value.Current.Value, address, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException)
        {
            return false;
        }
        return GetForegroundWindow() == window && SendKeys([Key(Enter), Key(Enter, KeyUp)]);
    }

    private static HashSet<nint> BrowserWindows(string executable)
    {
        var windows = new HashSet<nint>();
        EnumWindows((handle, _) =>
        {
            var name = new StringBuilder(48);
            if (!IsWindowVisible(handle) || GetClassName(handle, name, name.Capacity) == 0 ||
                name.ToString() != "Chrome_WidgetWin_1")
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out uint pid);
            try
            {
                using Process process = Process.GetProcessById((int)pid);
                if (string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                {
                    windows.Add(handle);
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // The window closed or belongs to a process this app cannot inspect.
            }
            return true;
        }, 0);
        return windows;
    }

    private static bool ModifierIsDown()
    {
        foreach (ushort key in Modifiers)
        {
            if (GetAsyncKeyState(key) < 0)
            {
                return true;
            }
        }
        return false;
    }

    private static Input Key(ushort code, uint flags = 0, ushort character = 0) => new()
    {
        Type = 1,
        Data = new InputData { Keyboard = new KeyboardInput { Key = code, ScanCode = character, Flags = flags } },
    };

    private static bool SendKeys(Input[] keys) => SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) == keys.Length;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    private delegate bool WindowCallback(nint window, nint data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] keys, int size);
}
