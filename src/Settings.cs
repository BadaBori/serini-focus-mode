using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FocusMode;

internal sealed class Settings
{
    // Monday uses bit 0, Sunday uses bit 6.
    public int Days { get; set; } = 0b0011111;
    public int StartMinute { get; set; } = 9 * 60;
    public int EndMinute { get; set; } = 23 * 60;
    public int[] WaitSeconds { get; set; } = [10, 20, 30, 40, 50];
    public List<string> Programs { get; set; } = [];
    public List<string> Websites { get; set; } = [];
    public bool UseBrowserExtension { get; set; }
    public Dictionary<string, LockSchedule> ProgramSchedules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, LockSchedule> WebsiteSchedules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool StartAtLogin { get; set; } = true;
    public DialogueSettings Dialogues { get; set; } = new();
    public bool ManualLock { get; set; }
    public DateTime? ScheduleExceptionUntil { get; set; }
    public List<SchedulePause> PausedSchedules { get; set; } = [];

    internal LockSchedule DefaultSchedule => new(Days, StartMinute, EndMinute);
    internal bool HasTargets => Programs.Count > 0 || Websites.Count > 0;

    public bool IsDaySelected(int day) => DefaultSchedule.IsDaySelected(day);

    public bool HasRemovedTargets(IEnumerable<string> draftPrograms, IEnumerable<string> draftWebsites) =>
        Programs.Except(draftPrograms, StringComparer.OrdinalIgnoreCase).Any() ||
        Websites.Except(draftWebsites, StringComparer.OrdinalIgnoreCase).Any();

    public bool IsLocked(DateTime now) => ManualLock || EffectiveSchedules().Any(schedule => IsScheduledLock(schedule, now));

    public bool IsDefaultScheduleLocked(DateTime now) => EffectiveSchedules().Contains(DefaultSchedule)
        && IsScheduledLock(DefaultSchedule, now);

    public bool HasCurrentSchedule(DateTime now) => EffectiveSchedules().Any(schedule => schedule.ActiveSlot(now) is not null);

    public DateTime? CurrentLockEnd(DateTime now) => EffectiveSchedules().Where(schedule => IsScheduledLock(schedule, now))
        .Select(schedule => schedule.ActiveSlot(now)?.End).Max();

    public string[] ActivePrograms(DateTime now) => Programs
        .Where(path => ManualLock || IsScheduledLock(ProgramSchedules.GetValueOrDefault(path, DefaultSchedule), now)).ToArray();

    public string[] ActiveWebsites(DateTime now) => Websites
        .Where(host => ManualLock || IsScheduledLock(WebsiteSchedules.GetValueOrDefault(host, DefaultSchedule), now)).ToArray();

    private bool IsScheduledLock(LockSchedule schedule, DateTime now) => schedule.ActiveSlot(now) is not null
        && !(schedule == DefaultSchedule && ScheduleExceptionUntil > now)
        && !PausedSchedules.Any(pause => pause.Schedule == schedule && pause.Until > now);

    private IEnumerable<LockSchedule> EffectiveSchedules() => Programs.Select(path => ProgramSchedules.GetValueOrDefault(path, DefaultSchedule))
        .Concat(Websites.Select(host => WebsiteSchedules.GetValueOrDefault(host, DefaultSchedule))).DefaultIfEmpty(DefaultSchedule).Distinct();

    public DateTime? NextScheduleCheck(DateTime now)
    {
        if (ManualLock)
        {
            return null;
        }

        return EffectiveSchedules().Select(schedule => schedule.NextChange(now))
            .Concat(PausedSchedules.Where(pause => pause.Until > now).Select(pause => (DateTime?)pause.Until))
            .Append(ScheduleExceptionUntil > now ? ScheduleExceptionUntil : null).Min();
    }

    public void PauseCurrentSchedules(DateTime now)
    {
        PausedSchedules = EffectiveSchedules().Select(schedule => (Schedule: schedule, Slot: schedule.ActiveSlot(now)))
            .Where(item => item.Slot is not null).Select(item => new SchedulePause(item.Schedule, item.Slot!.Value.End)).ToList();
        ScheduleExceptionUntil = null;
    }

    public static string FormatMinute(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    public static bool TryParseMinute(string text, bool isEnd, out int minutes)
    {
        minutes = 0;
        var parts = text.Trim().Split(':');
        if (parts.Length != 2
            || parts[0].Length is < 1 or > 2
            || parts[1].Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hour)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minute)
            || (hour == 24 ? !isEnd || minute != 0 : hour > 23 || minute > 59))
        {
            return false;
        }

        minutes = hour * 60 + minute;
        return true;
    }

    public void Normalize()
    {
        Days &= 0x7f;
        StartMinute = Math.Clamp(StartMinute, 0, 1439);
        EndMinute = Math.Clamp(EndMinute, 0, 1440);
        if (WaitSeconds is not { Length: 5 } || WaitSeconds.Any(value => value < 0))
        {
            WaitSeconds = [10, 20, 30, 40, 50];
        }

        Programs = (Programs ?? []).Where(ProgramTarget.IsValid).Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Websites = (Websites ?? []).Select(WebsiteTarget.Normalize).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        ProgramSchedules = NormalizeSchedules(ProgramSchedules, Programs,
            path => ProgramTarget.IsValid(path) ? Path.GetFullPath(path) : null);
        WebsiteSchedules = NormalizeSchedules(WebsiteSchedules, Websites, WebsiteTarget.Normalize);
        var existing = EffectiveSchedules().ToHashSet();
        DateTime now = DateTime.Now;
        PausedSchedules = (PausedSchedules ?? []).Where(pause => pause.Until > now && existing.Contains(pause.Schedule)).ToList();
        Dialogues ??= new DialogueSettings();
        Dialogues.Normalize();
    }

    private static Dictionary<string, LockSchedule> NormalizeSchedules(Dictionary<string, LockSchedule>? values,
        List<string> targets, Func<string, string?> normalize)
    {
        var result = new Dictionary<string, LockSchedule>(StringComparer.OrdinalIgnoreCase);
        var allowed = targets.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, schedule) in values ?? [])
        {
            if (normalize(key) is { } target && allowed.Contains(target))
            {
                result[target] = schedule.Normalize();
            }
        }
        return result;
    }
}

internal static class WebsiteTarget
{
    public static bool Matches(string host, string target) =>
        host.Equals(target, StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith("." + target, StringComparison.OrdinalIgnoreCase);

    public static string? Normalize(string? input)
    {
        string text = input?.Trim() ?? "";
        if (text.Length == 0)
        {
            return null;
        }
        string address = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
            || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.HostNameType != UriHostNameType.Dns)
        {
            return null;
        }

        string host = uri.IdnHost.ToLowerInvariant().TrimEnd('.');
        if (host.StartsWith("www.", StringComparison.Ordinal))
        {
            host = host[4..];
        }
        if (host.Length > 253 || !host.Contains('.') || host.Split('.').Any(label =>
            label.Length is < 1 or > 63 || label.StartsWith('-') || label.EndsWith('-') ||
            label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
        {
            return null;
        }
        return host;
    }
}

internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusMode");

    private string FilePath => Path.Combine(folder, "settings.json");

    public Settings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new Settings();
        }

        var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        settings.Normalize();
        return settings;
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(folder);
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

internal static class ProgramTarget
{
    private static readonly HashSet<string> WindowsSessionProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "csrss.exe", "dwm.exe", "explorer.exe", "lsass.exe", "services.exe", "smss.exe", "svchost.exe",
        "wininit.exe", "winlogon.exe",
    };

    public static bool IsValid(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)
            || !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            string fullPath = Path.GetFullPath(path);
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            bool sessionProcess = !string.IsNullOrEmpty(windows)
                && fullPath.StartsWith(Path.TrimEndingDirectorySeparator(windows) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)
                && WindowsSessionProcesses.Contains(Path.GetFileName(fullPath));
            return !sessionProcess && !string.Equals(fullPath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
