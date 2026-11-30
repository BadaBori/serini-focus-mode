using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace FocusMode;

internal sealed class ProgramBlocker
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int AccessDenied = 5;
    private static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(2);
    private readonly Dictionary<(int Pid, long Started), DispatcherTimer> pending = [];
    private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> targets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<string> blocked;
    private readonly Action<string> accessDenied;
    private bool locked;
    private DateTime lockStartedUtc;

    public ProgramBlocker(Action<string> blocked, Action<string> accessDenied)
    {
        this.blocked = blocked;
        this.accessDenied = accessDenied;
        using Process current = Process.GetCurrentProcess();
        SessionId = current.SessionId;
    }

    public int SessionId { get; }

    public void Configure(IEnumerable<string> paths, bool active)
    {
        if (!active)
        {
            SetLocked(false);
        }
        SetTargets(paths);
        SetLocked(active);
    }

    private void SetTargets(IEnumerable<string> paths)
    {
        var newPaths = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        newPaths.ExceptWith(targets);
        targets.Clear();
        targets.UnionWith(paths);
        names.Clear();
        names.UnionWith(targets.Select(path => Path.GetFileNameWithoutExtension(path)));
        if (locked && newPaths.Count != 0)
        {
            ScanRunning(newPaths);
        }
    }

    public void SetLocked(bool value)
    {
        if (locked == value)
        {
            return;
        }

        locked = value;
        if (value)
        {
            lockStartedUtc = DateTime.UtcNow;
            ScanRunning(targets);
            return;
        }

        foreach (var timer in pending.Values)
        {
            timer.Stop();
        }
        pending.Clear();
    }

    public void OnStarted(int pid, string? executable)
    {
        if (!locked || targets.Count == 0 || pid == Environment.ProcessId
            || (executable is not null && !names.Contains(Path.GetFileNameWithoutExtension(executable))))
        {
            return;
        }

        try
        {
            using Process process = Process.GetProcessById(pid);
            CloseIfTarget(process, targets, lockStartedUtc);
        }
        catch (ArgumentException)
        {
            // The process exited before its notification was delivered.
        }
    }

    private void ScanRunning(HashSet<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                CloseIfTarget(process, paths);
            }
        }
    }

    private void CloseIfTarget(Process process, HashSet<string> paths, DateTime? startedSince = null)
    {
        try
        {
            if (process.Id == Environment.ProcessId || !names.Contains(process.ProcessName)
                || process.SessionId != SessionId || GetImagePath(process.Id) is not string path
                || !paths.Contains(path))
            {
                return;
            }

            DateTime started = process.StartTime.ToUniversalTime();
            if (startedSince is { } since && started < since)
            {
                return;
            }

            var identity = (process.Id, started.Ticks);
            if (pending.ContainsKey(identity))
            {
                return;
            }

            RequestClose(process, identity, path);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // Windows may have already removed this process from the session.
        }
    }

    private void RequestClose(Process process, (int Pid, long Started) identity, string path)
    {
        try
        {
            if (!process.CloseMainWindow())
            {
                process.Kill();
                blocked(Path.GetFileNameWithoutExtension(path));
                return;
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == AccessDenied)
        {
            accessDenied(Path.GetFileNameWithoutExtension(path));
            return;
        }

        var timer = new DispatcherTimer { Interval = CloseGrace };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            pending.Remove(identity);
            FinishClose(identity, path);
        };
        pending.Add(identity, timer);
        timer.Start();
    }

    private void FinishClose((int Pid, long Started) identity, string path)
    {
        if (!locked || !targets.Contains(path))
        {
            return;
        }

        string name = Path.GetFileNameWithoutExtension(path);
        try
        {
            using Process process = Process.GetProcessById(identity.Pid);
            if (process.StartTime.ToUniversalTime().Ticks == identity.Started)
            {
                process.Kill();
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == AccessDenied)
        {
            accessDenied(name);
            return;
        }
        catch (Win32Exception)
        {
            return;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // The window closed and its process has already exited.
        }
        blocked(name);
    }

    private static string? GetImagePath(int pid)
    {
        using SafeProcessHandle process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process.IsInvalid)
        {
            return null;
        }
        const int maxImagePath = 32768;
        var path = new StringBuilder(maxImagePath);
        int length = path.Capacity;
        return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
}
