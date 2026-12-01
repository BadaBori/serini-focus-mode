using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace FocusMode;

internal sealed record BrowserInstallation(string Name, string Executable, string InstallFolder, string ExtensionPage, bool Firefox = false)
{
    private const string AppPaths = @"Software\Microsoft\Windows\CurrentVersion\App Paths";

    internal static readonly BrowserInstallation[] Supported =
    [
        new("Chrome", "chrome.exe", @"Google\Chrome\Application", "chrome://extensions/"),
        new("Microsoft Edge", "msedge.exe", @"Microsoft\Edge\Application", "edge://extensions/"),
        new("Brave", "brave.exe", @"BraveSoftware\Brave-Browser\Application", "brave://extensions/"),
        new("Firefox", "firefox.exe", "Mozilla Firefox", "about:debugging#/runtime/this-firefox", Firefox: true),
    ];

    public ProcessStartInfo? ExtensionPageLaunch()
    {
        if (FindExecutable() is not string browser)
        {
            return null;
        }
        var launch = new ProcessStartInfo(browser) { UseShellExecute = false };
        if (Firefox)
        {
            launch.ArgumentList.Add("-new-tab");
            launch.ArgumentList.Add(ExtensionPage);
        }
        else
        {
            launch.ArgumentList.Add("--new-window");
            launch.ArgumentList.Add("about:blank");
        }
        return launch;
    }

    public async Task<bool> OpenExtensionPageAsync(ProcessStartInfo launch, nint owner)
    {
        if (Firefox)
        {
            using Process? process = Process.Start(launch);
            return process is not null;
        }
        return await BrowserAddressBar.OpenAsync(launch, ExtensionPage, owner);
    }

    private string? FindExecutable()
    {
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
                using RegistryKey? entry = root.OpenSubKey($@"{AppPaths}\{Executable}");
                if (entry?.GetValue("") is string value && ExistingExecutable(value.Trim().Trim('"')) is { } path)
                {
                    return path;
                }
            }
        }

        foreach (var folder in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86 })
        {
            string root = Environment.GetFolderPath(folder);
            if (ExistingExecutable(Path.Combine(root, InstallFolder, Executable)) is { } path)
            {
                return path;
            }
        }
        return null;
    }

    private string? ExistingExecutable(string path) => Path.IsPathFullyQualified(path) &&
        string.Equals(Path.GetFileName(path), Executable, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
}
