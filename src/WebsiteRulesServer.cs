using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FocusMode;

internal sealed class WebsiteRulesServer : IDisposable
{
    private readonly object sync = new();
    private readonly CancellationTokenSource stop = new();
    private readonly string pipeName = BrowserConnection.PipeName;
    private readonly PipeSecurity security;
    private readonly Task accept;
    private string[] active = [];
    private string snapshot = "{\"domains\":[]}";
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public WebsiteRulesServer()
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(user.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        accept = AcceptAsync(stop.Token);
    }

    public void Publish(string[] domains)
    {
        lock (sync)
        {
            if (active.SequenceEqual(domains))
            {
                return;
            }
            active = domains;
            snapshot = JsonSerializer.Serialize(new { domains });
            var previous = changed;
            changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            previous.SetResult();
        }
    }

    private async Task AcceptAsync(CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                NamedPipeServerStream? pipe = null;
                try
                {
                    pipe = NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
                    await pipe.WaitForConnectionAsync(cancellation).ConfigureAwait(false);
                    _ = ServeAsync(pipe, cancellation);
                    pipe = null;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), cancellation).ConfigureAwait(false);
                }
                finally
                {
                    pipe?.Dispose();
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken cancellation)
    {
        using (pipe)
        using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            Task disconnected = pipe.ReadAsync(new byte[1], lifetime.Token).AsTask();
            try
            {
                while (!cancellation.IsCancellationRequested)
                {
                    (string Snapshot, Task Changed) current;
                    lock (sync)
                    {
                        current = (snapshot, changed.Task);
                    }
                    await writer.WriteLineAsync(current.Snapshot.AsMemory(), lifetime.Token).ConfigureAwait(false);
                    if (await Task.WhenAny(current.Changed.WaitAsync(lifetime.Token), disconnected).ConfigureAwait(false) == disconnected)
                    {
                        await disconnected.ConfigureAwait(false);
                        return;
                    }
                }
            }
            catch (Exception error) when (error is IOException or OperationCanceledException)
            {
            }
            finally
            {
                lifetime.Cancel();
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        accept.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
