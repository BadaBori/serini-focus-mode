using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.CSharp.RuntimeBinder;

namespace FocusMode;

internal enum DetectionMode { Unavailable, WindowShown, ProcessStarted }

internal sealed class ProcessEvents : IDisposable
{
    private const uint Foreground = 0x0003;
    private const uint ObjectCreate = 0x8000;
    private const uint ObjectShow = 0x8002;
    private const uint SkipOwnProcess = 0x0002;
    private const uint RootWindow = 2;
    private const int WmiTimeout = unchecked((int)0x80043001);
    private readonly Dispatcher dispatcher;
    private readonly int sessionId;
    private readonly Action<int, string?> started;
    private readonly Action<DetectionMode> modeChanged;
    private readonly WinEventCallback onWindow;
    private IntPtr windowHook;
    private IntPtr foregroundHook;
    private volatile bool stopped;
    private DetectionMode mode;

    public ProcessEvents(Dispatcher dispatcher, int sessionId, Action<int, string?> started, Action<DetectionMode> modeChanged)
    {
        this.dispatcher = dispatcher;
        this.sessionId = sessionId;
        this.started = started;
        this.modeChanged = modeChanged;
        onWindow = OnWindow;
    }

    public void Start()
    {
        windowHook = SetWinEventHook(ObjectCreate, ObjectShow, IntPtr.Zero, onWindow, 0, 0, SkipOwnProcess);
        foregroundHook = SetWinEventHook(Foreground, Foreground, IntPtr.Zero, onWindow, 0, 0, SkipOwnProcess);
        mode = WindowMode();
        modeChanged(mode);
        new Thread(WatchProcessStarts) { IsBackground = true, Name = "FocusMode Windows process events" }.Start();
    }

    private void WatchProcessStarts()
    {
        object? locator = null;
        object? services = null;
        object? source = null;
        try
        {
            Type locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!;
            locator = Activator.CreateInstance(locatorType)!;
            services = ((dynamic)locator).ConnectServer(".", @"root\cimv2");
            source = ((dynamic)services).ExecNotificationQuery(
                $"SELECT * FROM Win32_ProcessStartTrace WHERE SessionID = {sessionId}");
            PublishMode(DetectionMode.ProcessStarted);
            while (!stopped)
            {
                object? item = null;
                try
                {
                    // Wait for a notification. The timeout only checks for application shutdown.
                    item = ((dynamic)source).NextEvent(5000);
                    int pid = Convert.ToInt32(((dynamic)item).ProcessID);
                    string name = (string)((dynamic)item).ProcessName;
                    Dispatch(() => started(pid, name));
                }
                catch (COMException error) when (error.ErrorCode == WmiTimeout)
                {
                }
                finally
                {
                    Release(item);
                }
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or RuntimeBinderException or
            System.Reflection.TargetInvocationException or TypeLoadException)
        {
            Dispatch(() => ChangeMode(WindowMode()));
        }
        finally
        {
            Release(source);
            Release(services);
            Release(locator);
        }
    }

    private DetectionMode WindowMode() => windowHook == IntPtr.Zero && foregroundHook == IntPtr.Zero
        ? DetectionMode.Unavailable : DetectionMode.WindowShown;

    private void OnWindow(IntPtr hook, uint eventType, IntPtr window, int idObject, int idChild, uint thread, uint timestamp)
    {
        if (!stopped && eventType is ObjectCreate or ObjectShow or Foreground && idObject == 0 && idChild == 0
            && window != IntPtr.Zero && GetAncestor(window, RootWindow) == window)
        {
            GetWindowThreadProcessId(window, out uint pid);
            if (pid != 0)
            {
                started((int)pid, null);
            }
        }
    }

    private void PublishMode(DetectionMode value) => Dispatch(() => ChangeMode(value));

    private void ChangeMode(DetectionMode value)
    {
        if (mode != value)
        {
            mode = value;
            modeChanged(value);
        }
    }

    private void Dispatch(Action action)
    {
        if (!stopped && !dispatcher.HasShutdownStarted)
        {
            dispatcher.BeginInvoke(() =>
            {
                if (!stopped)
                {
                    action();
                }
            });
        }
    }

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.ReleaseComObject(value);
        }
    }

    public void Dispose()
    {
        stopped = true;
        if (windowHook != IntPtr.Zero)
        {
            UnhookWinEvent(windowHook);
            windowHook = IntPtr.Zero;
        }
        if (foregroundHook != IntPtr.Zero)
        {
            UnhookWinEvent(foregroundHook);
            foregroundHook = IntPtr.Zero;
        }
    }

    private delegate void WinEventCallback(IntPtr hook, uint eventType, IntPtr window, int idObject, int idChild, uint thread, uint timestamp);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint minimum, uint maximum, IntPtr module, WinEventCallback handler, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
}
