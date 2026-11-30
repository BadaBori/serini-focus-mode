using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace FocusMode;

internal static class ExitWatchdog
{
    public static EventWaitHandle? Start()
    {
        string executable = Path.Combine(AppContext.BaseDirectory, ExitWatchdogProtocol.WatchdogExecutable);
        if (!File.Exists(executable))
        {
            return null;
        }

        string token = Guid.NewGuid().ToString("N");
        var intentionalExit = new EventWaitHandle(false, EventResetMode.ManualReset, ExitWatchdogProtocol.SignalPrefix + token);
        try
        {
            using Process current = Process.GetCurrentProcess();
            var launch = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
            launch.ArgumentList.Add(current.Id.ToString(CultureInfo.InvariantCulture));
            launch.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture));
            launch.ArgumentList.Add(token);
            using Process? watcher = Process.Start(launch);
            if (watcher is not null)
            {
                return intentionalExit;
            }
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            // Without its companion executable, the ordinary lock and tray commands still work.
        }

        intentionalExit.Dispose();
        return null;
    }
}
