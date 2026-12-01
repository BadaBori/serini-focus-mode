using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace FocusMode;

internal static class BrowserConnection
{
    internal const string HostName = "com.serinifocus.websites";
    private const string ChromiumOrigin = "chrome-extension://gelnlcgoadlahhjgjbddjhlgfnlhmbfe/";
    private const string FirefoxId = "websites@serinifocus.local";
    private const int MaximumMessageBytes = 1024 * 1024;
    private static readonly string[] ExtensionFiles = ["background.js", "popup.js", "popup.html", "blocked.html", "theme.css"];
    private static readonly string[] ChromiumRegistryPaths =
    [
        @"Software\Google\Chrome\NativeMessagingHosts",
        @"Software\Microsoft\Edge\NativeMessagingHosts",
        @"Software\BraveSoftware\Brave-Browser\NativeMessagingHosts",
    ];

    public static string ExtensionFolder(bool firefox) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FocusMode", "Browser",
        firefox ? "Firefox" : "Chromium");

    internal static string PipeName
    {
        get
        {
            using WindowsIdentity user = WindowsIdentity.GetCurrent();
            using Process process = Process.GetCurrentProcess();
            return $"SeriniFocus.Websites.v1.{process.SessionId}.{user.User!.Value}";
        }
    }

    public static string Prepare(bool firefox)
    {
        string folder = ExtensionFolder(firefox);
        Directory.CreateDirectory(folder);
        foreach (string file in ExtensionFiles)
        {
            CopyResource($"common.{file}", Path.Combine(folder, file));
        }
        CopyResource($"{(firefox ? "firefox" : "chromium")}.manifest.json", Path.Combine(folder, "manifest.json"));

        var manifest = new
        {
            name = HostName,
            description = "Serini Focus website schedule",
            path = Environment.ProcessPath ?? throw new InvalidOperationException("앱의 실행 경로를 찾지 못했어요."),
            type = "stdio",
            allowed_origins = firefox ? null : new[] { ChromiumOrigin },
            allowed_extensions = firefox ? new[] { FirefoxId } : null,
        };
        string manifestFile = Path.Combine(Path.GetDirectoryName(folder)!,
            firefox ? "firefox-host.json" : "chromium-host.json");
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
        });
        WriteIfChanged(manifestFile, manifestBytes);

        string[] registryPaths = firefox ? [@"Software\Mozilla\NativeMessagingHosts"] : ChromiumRegistryPaths;
        foreach (string path in registryPaths)
        {
            using RegistryKey entry = Registry.CurrentUser.CreateSubKey($"{path}\\{HostName}")
                ?? throw new InvalidOperationException("브라우저 연결을 등록할 수 없어요.");
            entry.SetValue("", manifestFile);
        }
        return folder;
    }

    internal static bool IsNativeLaunch(string[] args)
    {
        return (args is [var origin, ..] && (origin == ChromiumOrigin || origin == ChromiumOrigin.TrimEnd('/'))) ||
            (args is [var manifest, FirefoxId] && Path.IsPathFullyQualified(manifest) &&
                string.Equals(Path.GetFileName(manifest), "firefox-host.json", StringComparison.OrdinalIgnoreCase));
    }

    public static int RunNativeHost()
    {
        using Stream input = Console.OpenStandardInput();
        using Stream output = Console.OpenStandardOutput();
        if (input == Stream.Null || output == Stream.Null)
        {
            return 1;
        }
        return RelayAsync(input, output).GetAwaiter().GetResult();
    }

    internal static async Task<int> RelayAsync(Stream input, Stream output)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        using var stop = new CancellationTokenSource();
        // The browser sends no commands. A byte or EOF closes the read-only connection.
        Task disconnected = input.ReadAsync(new byte[1], stop.Token).AsTask();
        try
        {
            Task connection = pipe.ConnectAsync(2000, stop.Token);
            if (await Task.WhenAny(connection, disconnected) == disconnected)
            {
                return 0;
            }
            await connection;
            using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            byte[] length = new byte[4];
            while (true)
            {
                Task<string?> read = reader.ReadLineAsync(stop.Token).AsTask();
                if (await Task.WhenAny(read, disconnected) == disconnected || await read is not string snapshot)
                {
                    return 0;
                }
                byte[] payload = Encoding.UTF8.GetBytes(snapshot);
                if (payload.Length > MaximumMessageBytes)
                {
                    return 1;
                }
                BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
                await output.WriteAsync(length, stop.Token);
                await output.WriteAsync(payload, stop.Token);
                await output.FlushAsync(stop.Token);
            }
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return 1;
        }
        finally
        {
            stop.Cancel();
        }
    }

    private static void CopyResource(string name, string destination)
    {
        using Stream resource = typeof(BrowserConnection).Assembly.GetManifestResourceStream($"FocusMode.BrowserExtension.{name}")
            ?? throw new IOException("브라우저 확장 파일을 찾지 못했어요.");
        using var contents = new MemoryStream();
        resource.CopyTo(contents);
        WriteIfChanged(destination, contents.ToArray());
    }

    private static void WriteIfChanged(string file, byte[] content)
    {
        if (File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(content))
        {
            return;
        }
        string temporary = file + ".tmp";
        File.WriteAllBytes(temporary, content);
        File.Move(temporary, file, overwrite: true);
    }
}
