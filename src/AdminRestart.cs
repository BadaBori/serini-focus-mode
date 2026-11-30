using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace FocusMode;

internal static class AdminRestart
{
    public const string Argument = "--admin-handoff";
    private const string EventPrefix = @"Local\FocusMode.AdminReady.";

    public static bool IsElevated()
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static Task<bool> RequestAsync() => Task.Run(() =>
    {
        string token = Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, EventPrefix + token);
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        using Process current = Process.GetCurrentProcess();
        var launch = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        launch.ArgumentList.Add(Argument);
        launch.ArgumentList.Add(token);
        launch.ArgumentList.Add(user.User!.Value);
        launch.ArgumentList.Add(current.Id.ToString(CultureInfo.InvariantCulture));
        launch.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture));
        using Process? elevated = Process.Start(launch);
        return elevated is not null && ready.WaitOne(TimeSpan.FromSeconds(8));
    });

    public static bool WaitForPreviousInstance(string[] args)
    {
        if (args.Length != 5 || !Guid.TryParseExact(args[1], "N", out _) ||
            !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out int pid) ||
            !long.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out long started) ||
            !IsElevated())
        {
            return false;
        }

        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        if (user.User?.Value != args[2])
        {
            return false;
        }

        try
        {
            using Process current = Process.GetCurrentProcess();
            using Process previous = Process.GetProcessById(pid);
            if (previous.SessionId != current.SessionId || previous.StartTime.ToUniversalTime().Ticks != started ||
                !string.Equals(previous.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            using EventWaitHandle ready = EventWaitHandle.OpenExisting(EventPrefix + args[1]);
            ready.Set();
            return previous.WaitForExit(15000);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or
            UnauthorizedAccessException or Win32Exception or WaitHandleCannotBeOpenedException)
        {
            return false;
        }
    }
}
