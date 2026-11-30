using System;
using Microsoft.Win32;

namespace FocusMode;

internal static class Startup
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FocusMode";

    public static void Apply(bool enabled)
    {
        string command = $"\"{Environment.ProcessPath}\" --startup";
        using (RegistryKey? existing = Registry.CurrentUser.OpenSubKey(Key))
        {
            string? current = existing?.GetValue(Name) as string;
            if (enabled ? string.Equals(current, command, StringComparison.OrdinalIgnoreCase) : current is null)
            {
                return;
            }
        }

        using RegistryKey entry = Registry.CurrentUser.CreateSubKey(Key)
            ?? throw new InvalidOperationException("자동 실행 설정을 열 수 없어요.");
        if (enabled)
        {
            entry.SetValue(Name, command);
        }
        else
        {
            entry.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
