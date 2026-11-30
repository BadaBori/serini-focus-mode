using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace FocusMode;

internal static class Program
{
    public static void Main(string[] args)
    {
        if (args is not [var pidText, var startText, var token]
            || !int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out int pid)
            || !long.TryParse(startText, NumberStyles.None, CultureInfo.InvariantCulture, out long started)
            || !Guid.TryParseExact(token, "N", out _))
        {
            return;
        }

        try
        {
            string focusMode = Path.Combine(AppContext.BaseDirectory, ExitWatchdogProtocol.MainExecutable);
            using EventWaitHandle intentionalExit = EventWaitHandle.OpenExisting(ExitWatchdogProtocol.SignalPrefix + token);
            using Process application = Process.GetProcessById(pid);
            using Process current = Process.GetCurrentProcess();
            if (application.SessionId != current.SessionId || application.StartTime.ToUniversalTime().Ticks != started
                || !string.Equals(application.MainModule?.FileName, focusMode, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            application.WaitForExit();
            if (!intentionalExit.WaitOne(0))
            {
                var launch = new ProcessStartInfo(focusMode) { UseShellExecute = false, CreateNoWindow = true };
                launch.ArgumentList.Add(ExitWatchdogProtocol.RecoveryArgument);
                using Process? recovered = Process.Start(launch);
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            WaitHandleCannotBeOpenedException or Win32Exception or UnauthorizedAccessException)
        {
            // The app ended too early to attach, or the session no longer permits launching it.
        }
    }
}
