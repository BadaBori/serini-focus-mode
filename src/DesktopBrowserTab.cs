using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace FocusMode;

internal sealed class DesktopBrowserTab
{
    private static readonly Condition ChromiumAddress = Classes("OmniboxViewViews", "BraveOmniboxViewViews");
    private static readonly Condition ChromiumStrip = Classes("TabStrip", "EdgeTabStrip", "BraveTabStrip",
        "VerticalTabStripRegionView", "EdgeVerticalTabStripRegionView", "BraveVerticalTabStripRegionView");
    private static readonly Condition FirefoxAddress = new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input");
    private static readonly Condition FirefoxStrip = new PropertyCondition(AutomationElement.AutomationIdProperty, "tabbrowser-tabs");
    private static readonly Condition TabItem = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
    private static readonly Condition SelectedTab = new AndCondition(TabItem,
        new PropertyCondition(SelectionItemPattern.IsSelectedProperty, true));
    private static readonly Condition CloseButton = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
        Classes("TabCloseButton", "EdgeTabCloseButton", "tab-close-button close-icon"));

    public nint Window { get; }
    public AutomationElement Root { get; }
    public AutomationElement Address { get; }
    public AutomationElement Strip { get; }
    private DesktopBrowserTab(nint window, AutomationElement root, AutomationElement address, AutomationElement strip)
    {
        Window = window;
        Root = root;
        Address = address;
        Strip = strip;
    }

    public static DesktopBrowserTab? Find(nint window)
    {
        var name = new StringBuilder(48);
        GetClassName(window, name, name.Capacity);
        string windowClass = name.ToString();
        if (windowClass is not ("Chrome_WidgetWin_1" or "MozillaWindowClass"))
        {
            return null;
        }

        GetWindowThreadProcessId(window, out uint pid);
        using Process process = Process.GetProcessById((int)pid);
        bool firefox = windowClass == "MozillaWindowClass";
        string executable = process.ProcessName.ToLowerInvariant();
        if (firefox ? executable != "firefox" : executable is not ("chrome" or "msedge" or "brave"))
        {
            return null;
        }

        AutomationElement root = AutomationElement.FromHandle(window);
        // These identifiers refer to the browser toolbar and tab strip, outside the document tree.
        AutomationElement? address = root.FindFirst(TreeScope.Descendants, firefox ? FirefoxAddress : ChromiumAddress);
        AutomationElement? strip = root.FindFirst(TreeScope.Descendants, firefox ? FirefoxStrip : ChromiumStrip);
        return address is not null && strip is not null &&
            IsBrowserChrome(address, root, pid) && IsBrowserChrome(strip, root, pid)
            ? new DesktopBrowserTab(window, root, address, strip) : null;
    }

    private static bool IsBrowserChrome(AutomationElement element, AutomationElement root, uint pid)
    {
        var walker = TreeWalker.ControlViewWalker;
        for (AutomationElement? current = element; current is not null; current = walker.GetParent(current))
        {
            if (current.Equals(root))
            {
                return true;
            }
            if (current.Current.ProcessId != pid || current.Current.ControlType == ControlType.Document)
            {
                return false;
            }
        }
        return false;
    }

    public AutomationElement? Selected()
    {
        AutomationElementCollection selected = Strip.FindAll(TreeScope.Descendants, SelectedTab);
        return selected.Count == 1 ? selected[0] : null;
    }

    public string? CurrentHost()
    {
        if (Address.Current.IsOffscreen || Address.Current.HasKeyboardFocus ||
            !Address.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
        {
            return null;
        }
        return WebsiteTarget.Normalize(((ValuePattern)pattern).Current.Value);
    }

    public bool TryClose(AutomationElement tab, string host, Func<bool> isStillBlocked)
    {
        var button = tab.FindFirst(TreeScope.Children, CloseButton);
        if (Selected() is not { } selected || !tab.Equals(selected) || CurrentHost() != host ||
            GetForegroundWindow() != Window || !isStillBlocked())
        {
            return false;
        }
        if (button?.Current.IsEnabled == true && !button.Current.IsOffscreen &&
            button.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
        {
            ((InvokePattern)pattern).Invoke();
            return true;
        }
        return BrowserAddressBar.CloseCurrentTab(Window);
    }

    public bool HasTab(int[] id) => Strip.FindAll(TreeScope.Descendants, TabItem).Cast<AutomationElement>()
        .Any(tab => tab.GetRuntimeId().SequenceEqual(id));

    public static bool IsUnavailable(Exception error) => error is ArgumentException or InvalidOperationException or
        ElementNotAvailableException or ElementNotEnabledException or COMException or Win32Exception;

    private static OrCondition Classes(params string[] names) => new(
        names.Select(name => new PropertyCondition(AutomationElement.ClassNameProperty, name)).ToArray());

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
}
