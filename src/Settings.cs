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
    public bool StartAtLogin { get; set; } = true;
    public DialogueSettings Dialogues { get; set; } = new();
    public bool ManualLock { get; set; }
    public DateTime? ScheduleExceptionUntil { get; set; }

    public bool IsDaySelected(int day) => (Days & (1 << day)) != 0;

    public bool HasRemovedPrograms(IEnumerable<string> draftPrograms) =>
        Programs.Except(draftPrograms, StringComparer.OrdinalIgnoreCase).Any();

    public bool IsLocked(DateTime now) =>
        ManualLock || (ActiveSlot(now) is not null && !(ScheduleExceptionUntil > now));

    public (DateTime Start, DateTime End)? ActiveSlot(DateTime now)
    {
        for (int daysAgo = 0; daysAgo <= 1; daysAgo++)
        {
            if (SlotStartingOn(now.Date.AddDays(-daysAgo)) is { } slot && slot.Start <= now && now < slot.End)
            {
                return slot;
            }
        }
        return null;
    }

    public DateTime? NextScheduleCheck(DateTime now)
    {
        if (ManualLock || Days == 0)
        {
            return null;
        }

        DateTime? next = ActiveSlot(now)?.End;
        for (int daysAhead = 0; daysAhead <= 7; daysAhead++)
        {
            if (SlotStartingOn(now.Date.AddDays(daysAhead)) is { } slot && slot.Start > now)
            {
                if (next is null || slot.Start < next)
                {
                    next = slot.Start;
                }
                break;
            }
        }

        if (ScheduleExceptionUntil is { } until && until > now && (next is null || until < next))
        {
            next = until;
        }
        return next;
    }

    private (DateTime Start, DateTime End)? SlotStartingOn(DateTime date)
    {
        int day = ((int)date.DayOfWeek + 6) % 7;
        if (!IsDaySelected(day))
        {
            return null;
        }

        DateTime end = date.AddMinutes(EndMinute);
        return (date.AddMinutes(StartMinute), EndMinute <= StartMinute ? end.AddDays(1) : end);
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
        Dialogues ??= new DialogueSettings();
        Dialogues.Normalize();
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
