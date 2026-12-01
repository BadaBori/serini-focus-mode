using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;

namespace FocusMode;

internal sealed class DesktopWebsiteBlocker : IDisposable
{
    private const uint ForegroundEvent = 0x0003;
    private const uint ReorderEvent = 0x8004;
    private const uint FocusEvent = 0x8005;
    private const uint FirstSelectionEvent = 0x8006;
    private const uint LastSelectionEvent = 0x8009;
    private const uint NameChangedEvent = 0x800c;
    private const uint ValueChangedEvent = 0x800e;
    private readonly Dispatcher worker;
    private readonly Dispatcher ui;
    private readonly Action<string> blocked;
    private readonly WinEventCallback onWindowEvent;
    private readonly AutomationPropertyChangedEventHandler onAddressEvent;
    private readonly AutomationPropertyChangedEventHandler onSelectionChanged;
    private readonly AutomationEventHandler onTabEvent;
    private readonly StructureChangedEventHandler onStructureEvent;
    private readonly AutomationFocusChangedEventHandler onFocusEvent;
    private string[] targets = [];
    private DesktopBrowserTab? view;
    private DispatcherTimer? check;
    private nint foregroundHook;
    private nint browserHook;
    private nint observedWindow;
    private bool listening;
    private bool retriedBinding;
    private int checkQueued;
    private ClosingTab? attempted;
    private ClosingTab? pendingClose;
    private int remainingCloseChecks;

    internal DesktopWebsiteBlocker(Dispatcher ui, Action<string> blocked)
    {
        this.ui = ui;
        this.blocked = blocked;
        onWindowEvent = (_, eventType, window, objectId, childId, _, _) =>
        {
            if (eventType == ForegroundEvent ||
                (window != 0 && GetAncestor(window, 2) == Volatile.Read(ref observedWindow) &&
                    (eventType is ReorderEvent or FocusEvent || eventType is >= FirstSelectionEvent and <= LastSelectionEvent ||
                        eventType == ValueChangedEvent || (eventType == NameChangedEvent && objectId == 0 && childId == 0))))
            {
                QueueCheck();
            }
        };
        onAddressEvent = (_, _) => QueueCheck();
        onSelectionChanged = (_, _) => QueueCheck();
        onTabEvent = (_, _) => QueueCheck();
        onStructureEvent = (_, _) => QueueCheck();
        onFocusEvent = (_, _) =>
        {
            if (GetForegroundWindow() == Volatile.Read(ref observedWindow))
            {
                QueueCheck();
            }
        };

        // UI Automation calls into other applications and may wait on their UI threads.
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Browser tab monitor" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        worker = ready.Task.GetAwaiter().GetResult();
    }

    public void Configure(string[] domains)
    {
        if (Volatile.Read(ref targets).SequenceEqual(domains))
        {
            return;
        }
        Volatile.Write(ref targets, domains);
        worker.BeginInvoke(DispatcherPriority.Normal, (Action)ApplyConfiguration);
    }

    private void ApplyConfiguration()
    {
        attempted = null;
        if (Volatile.Read(ref targets).Length == 0)
        {
            // A browser can stall while UI Automation tears down and reconnects its client.
            // Keep the subscriptions idle between scheduled intervals.
            check?.Stop();
            pendingClose = null;
            return;
        }

        if (!listening)
        {
            foregroundHook = SetWinEventHook(ForegroundEvent, ForegroundEvent, 0, onWindowEvent, 0, 0, 0);
            Automation.AddAutomationFocusChangedEventHandler(onFocusEvent);
            listening = true;
            retriedBinding = false;
        }
        Evaluate();
    }

    private void QueueCheck()
    {
        if (Volatile.Read(ref targets).Length == 0 || Interlocked.Exchange(ref checkQueued, 1) != 0)
        {
            return;
        }

        worker.BeginInvoke(DispatcherPriority.Background, (Action)(() =>
        {
            Volatile.Write(ref checkQueued, 0);
            if (listening)
            {
                ScheduleCheck();
            }
        }));
    }

    private void ScheduleCheck()
    {
        if (check is null)
        {
            check = new DispatcherTimer(DispatcherPriority.Background, worker) { Interval = TimeSpan.FromMilliseconds(160) };
            check.Tick += (_, _) =>
            {
                check.Stop();
                Evaluate();
            };
        }
        check.Start();
    }

    private void Evaluate()
    {
        if (!listening || Volatile.Read(ref targets).Length == 0)
        {
            return;
        }

        try
        {
            VerifyClosed();
            nint foreground = GetForegroundWindow();
            if (foreground != observedWindow)
            {
                DetachView();
                Volatile.Write(ref observedWindow, foreground);
                retriedBinding = false;
                attempted = null;
            }
            if (view is null && foreground != 0)
            {
                view = DesktopBrowserTab.Find(foreground);
                if (view is { } found)
                {
                    browserHook = SetWinEventHook(ReorderEvent, ValueChangedEvent, 0, onWindowEvent,
                        (uint)found.Address.Current.ProcessId, 0, 0);
                    Automation.AddAutomationPropertyChangedEventHandler(found.Address, TreeScope.Element,
                        onAddressEvent, ValuePattern.ValueProperty, AutomationElement.HasKeyboardFocusProperty);
                    Automation.AddAutomationPropertyChangedEventHandler(found.Strip, TreeScope.Descendants,
                        onSelectionChanged, SelectionItemPattern.IsSelectedProperty);
                    Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, found.Strip,
                        TreeScope.Descendants, onTabEvent);
                    Automation.AddStructureChangedEventHandler(found.Root, TreeScope.Children | TreeScope.Element,
                        onStructureEvent);
                }
                else if (!retriedBinding)
                {
                    // The browser can show its window before exposing the toolbar.
                    retriedBinding = true;
                    ScheduleCheck();
                }
            }
            if (view is { } current && pendingClose is null)
            {
                CheckTab(current);
            }
        }
        catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
        {
            DetachView();
        }
    }

    private void CheckTab(DesktopBrowserTab current)
    {
        if (current.Selected() is not { } tab || current.CurrentHost() is not { } host)
        {
            return;
        }

        int[] id = tab.GetRuntimeId();
        if (attempted is { } last && last.Id.SequenceEqual(id) && last.Host == host)
        {
            return;
        }
        attempted = null;
        if (!IsBlocked(host))
        {
            return;
        }

        if (current.TryClose(tab, host, () => IsBlocked(host)))
        {
            attempted = pendingClose = new ClosingTab(current, id, host);
            remainingCloseChecks = 3;
            ScheduleCheck();
        }
    }

    private bool IsBlocked(string host) => Volatile.Read(ref targets).Any(domain => WebsiteTarget.Matches(host, domain));

    private void VerifyClosed()
    {
        if (pendingClose is not { } closing)
        {
            return;
        }
        bool removed = !IsWindow(closing.View.Window);
        if (!removed)
        {
            try
            {
                removed = !closing.View.Strip.Current.IsOffscreen && !closing.View.HasTab(closing.Id);
            }
            catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
            {
                // An open browser dialog can temporarily hide the tab strip.
            }
        }
        if (!removed && --remainingCloseChecks > 0)
        {
            ScheduleCheck();
            return;
        }
        pendingClose = null;
        if (removed)
        {
            ui.BeginInvoke((Action)(() => blocked(closing.Host)));
        }
    }

    private void DetachView()
    {
        if (view is not { } previous)
        {
            return;
        }
        view = null;
        if (browserHook != 0)
        {
            UnhookWinEvent(browserHook);
            browserHook = 0;
        }
        try
        {
            Automation.RemoveAutomationPropertyChangedEventHandler(previous.Address, onAddressEvent);
        }
        catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
        {
            // The window can vanish while unsubscribing.
        }
        try
        {
            Automation.RemoveAutomationPropertyChangedEventHandler(previous.Strip, onSelectionChanged);
        }
        catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
        {
        }
        try
        {
            Automation.RemoveStructureChangedEventHandler(previous.Root, onStructureEvent);
        }
        catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
        {
        }
        try
        {
            Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, previous.Strip, onTabEvent);
        }
        catch (Exception error) when (DesktopBrowserTab.IsUnavailable(error))
        {
        }
    }

    private void StopListening()
    {
        if (!listening)
        {
            return;
        }
        listening = false;
        check?.Stop();
        pendingClose = null;
        DetachView();
        Volatile.Write(ref observedWindow, 0);
        Automation.RemoveAutomationFocusChangedEventHandler(onFocusEvent);
        if (foregroundHook != 0)
        {
            UnhookWinEvent(foregroundHook);
        }
    }

    public void Dispose()
    {
        Volatile.Write(ref targets, []);
        worker.BeginInvoke(DispatcherPriority.Normal, (Action)(() =>
        {
            StopListening();
            worker.InvokeShutdown();
        }));
    }

    private sealed record ClosingTab(DesktopBrowserTab View, int[] Id, string Host);
    private delegate void WinEventCallback(nint hook, uint type, nint window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventCallback callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(nint hook);
}
