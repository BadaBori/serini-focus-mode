using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;

namespace FocusMode;

internal sealed class OptionsWindow : Window
{
    private readonly Settings original;
    private readonly Func<Settings, bool> save;
    private readonly List<string> programs;
    private readonly List<string> websites;
    private readonly Dictionary<string, LockSchedule> programSchedules;
    private readonly Dictionary<string, LockSchedule> websiteSchedules;
    private readonly ScheduleFields scheduleFields;
    private readonly TextBox[] waits = new TextBox[5];
    private readonly CheckBox startAtLogin;
    private readonly ListBox targetList;
    private readonly ListBox websiteList;
    private readonly TextBox websiteInput;
    private readonly CheckBox useBrowserExtension;
    private readonly TextBlock removalHint = Ui.Text("저장된 항목을 빼려면 저장할 때 5단계 확인이 필요해요.", 12.5, Ui.Muted);
    private readonly TextBlock detectionInfo = Ui.Text("", 12, Ui.Muted);
    private DialogueSettings dialogues;

    public OptionsWindow(Settings settings, Func<Settings, bool> save, DetectionMode detection,
        Action<string, string, Window?, SerinNoticeKind?> preview)
    {
        original = settings;
        this.save = save;
        dialogues = settings.Dialogues;
        programs = [.. settings.Programs];
        websites = [.. settings.Websites];
        programSchedules = new Dictionary<string, LockSchedule>(settings.ProgramSchedules, StringComparer.OrdinalIgnoreCase);
        websiteSchedules = new Dictionary<string, LockSchedule>(settings.WebsiteSchedules, StringComparer.OrdinalIgnoreCase);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                Close();
                args.Handled = true;
            }
        };
        Grid chrome = Ui.Chrome(this, "옵션", 642, 790, showMinimize: false);
        var panel = new DockPanel();
        chrome.Children.Add(panel);

        var footer = new DockPanel { Background = Ui.Blush, LastChildFill = false };
        var saveButton = Ui.Button("저장", () => SaveNow(false), primary: true, size: 19);
        saveButton.IsDefault = true;
        saveButton.MinWidth = 115;
        saveButton.Margin = new Thickness(10, 8, 19, 8);
        DockPanel.SetDock(saveButton, Dock.Right);
        footer.Children.Add(saveButton);
        var cancel = Ui.Button("취소", Close);
        cancel.Margin = new Thickness(0, 8, 0, 8);
        DockPanel.SetDock(cancel, Dock.Right);
        footer.Children.Add(cancel);
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);

        var body = new StackPanel { Margin = new Thickness(21, 15, 21, 15) };
        panel.Children.Add(new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        body.Children.Add(Heading("공통 잠금 일정"));
        scheduleFields = new ScheduleFields(settings.DefaultSchedule);
        body.Children.Add(scheduleFields);

        var manualRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var manual = Ui.Button("저장하고 지금 잠그기", () => SaveNow(true), size: 13);
        DockPanel.SetDock(manual, Dock.Right);
        manualRow.Children.Add(manual);
        var overnight = Ui.Text("종료가 시작보다 이르면 다음 날까지 잠겨요.", 12.5, Ui.Muted);
        overnight.TextWrapping = TextWrapping.Wrap;
        overnight.VerticalAlignment = VerticalAlignment.Center;
        overnight.Margin = new Thickness(0, 0, 7, 0);
        manualRow.Children.Add(overnight);
        body.Children.Add(manualRow);
        body.Children.Add(Divider());

        body.Children.Add(Heading("차단할 게임과 앱"));
        targetList = CreateTargetList("차단할 게임과 앱 목록");
        body.Children.Add(targetList);
        var targets = new DockPanel();
        var remove = Ui.Button("선택 삭제", () => RemoveTargets(targetList, programs, programSchedules), size: 13);
        remove.Margin = new Thickness(7, 0, 0, 0);
        var add = Ui.Button("+ 실행 파일 추가", AddPrograms, size: 13);
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(add, Dock.Right);
        targets.Children.Add(remove);
        targets.Children.Add(add);
        var programDetail = CreateDetailButton(targetList, programSchedules);
        DockPanel.SetDock(programDetail, Dock.Right);
        targets.Children.Add(programDetail);
        var targetHint = Ui.Text("게임이나 앱의 .exe 파일을 선택하세요.", 12.5, Ui.Muted);
        targetHint.TextWrapping = TextWrapping.Wrap;
        targetHint.VerticalAlignment = VerticalAlignment.Center;
        targets.Children.Add(targetHint);
        body.Children.Add(targets);

        body.Children.Add(Divider());
        body.Children.Add(Heading("차단할 웹사이트"));
        var browserModeHint = Ui.Text("", 12.5, Ui.Muted);
        browserModeHint.Margin = new Thickness(0, 5, 0, 0);
        browserModeHint.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(browserModeHint);
        var addWebsiteRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var addWebsite = Ui.Button("+ 사이트 추가", AddWebsite, size: 13);
        addWebsite.Margin = new Thickness(7, 0, 0, 0);
        DockPanel.SetDock(addWebsite, Dock.Right);
        addWebsiteRow.Children.Add(addWebsite);
        websiteInput = Ui.Input("", "차단할 웹사이트 주소");
        websiteInput.ToolTip = "예: youtube.com";
        websiteInput.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                AddWebsite();
            }
        };
        addWebsiteRow.Children.Add(websiteInput);
        body.Children.Add(addWebsiteRow);
        websiteList = CreateTargetList("차단할 웹사이트 목록");
        body.Children.Add(websiteList);
        var websiteActions = new DockPanel { LastChildFill = false };
        var connect = Ui.Button("브라우저 연결", () => new BrowserSetupWindow { Owner = this }.ShowDialog(), size: 13);
        connect.ToolTip = "확장 프로그램 차단을 사용할 때 연결하세요.";
        DockPanel.SetDock(connect, Dock.Left);
        websiteActions.Children.Add(connect);
        var removeWebsite = Ui.Button("선택 삭제", () => RemoveTargets(websiteList, websites, websiteSchedules), size: 13);
        removeWebsite.Margin = new Thickness(7, 0, 0, 0);
        DockPanel.SetDock(removeWebsite, Dock.Right);
        websiteActions.Children.Add(removeWebsite);
        var websiteDetail = CreateDetailButton(websiteList, websiteSchedules);
        DockPanel.SetDock(websiteDetail, Dock.Right);
        websiteActions.Children.Add(websiteDetail);
        body.Children.Add(websiteActions);
        useBrowserExtension = new CheckBox
        {
            Content = "확장 프로그램으로 차단",
            IsChecked = settings.UseBrowserExtension,
            Margin = new Thickness(0, 8, 0, 0),
        };
        void UpdateBrowserMode()
        {
            connect.IsEnabled = useBrowserExtension.IsChecked == true;
            browserModeHint.Text = connect.IsEnabled
                ? "연결한 브라우저의 확장 프로그램에서 등록한 사이트를 차단해요."
                : "잠금 중 보고 있는 탭의 주소가 차단 목록과 일치하면 그 탭을 닫아요.";
        }
        useBrowserExtension.Checked += (_, _) => UpdateBrowserMode();
        useBrowserExtension.Unchecked += (_, _) => UpdateBrowserMode();
        UpdateBrowserMode();
        body.Children.Add(useBrowserExtension);
        removalHint.Margin = new Thickness(0, 6, 0, 0);
        removalHint.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(removalHint);
        UpdateTargets();
        body.Children.Add(Divider());

        body.Children.Add(Heading("해제 대기 시간"));
        var waitHint = Ui.Text("대기 시간을 바꿔 저장하려면 현재 저장된 시간으로 5단계 확인을 거쳐야 해요.", 12.5, Ui.Muted);
        waitHint.Margin = new Thickness(0, 5, 0, 0);
        waitHint.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(waitHint);
        var waitTimes = new UniformGrid { Rows = 1, Margin = new Thickness(0, 9, 0, 12) };
        for (int i = 0; i < waits.Length; i++)
        {
            waits[i] = Ui.Input(settings.WaitSeconds[i].ToString(CultureInfo.InvariantCulture), $"{i + 1}단계 대기 시간(초)");
            waitTimes.Children.Add(ScheduleFields.Labeled($"{i + 1}단계 (초)", waits[i], ScheduleFields.CellMargin(i, waits.Length)));
        }
        body.Children.Add(waitTimes);
        startAtLogin = new CheckBox
        {
            Content = "Windows 로그인 시 자동 시작",
            IsChecked = settings.StartAtLogin,
            Foreground = Ui.Ink,
            FontSize = 14,
            Padding = new Thickness(6, 0, 0, 0),
        };
        body.Children.Add(startAtLogin);
        body.Children.Add(Divider());
        var alertRow = new DockPanel();
        var editAlerts = Ui.Button("세린 대사 편집", () =>
        {
            var editor = new DialogueWindow(dialogues, preview) { Owner = this };
            if (editor.ShowDialog() == true && editor.Result is not null)
            {
                dialogues = editor.Result;
            }
        }, size: 13);
        DockPanel.SetDock(editAlerts, Dock.Right);
        alertRow.Children.Add(editAlerts);
        detectionInfo.TextWrapping = TextWrapping.Wrap;
        detectionInfo.Margin = new Thickness(0, 0, 8, 0);
        detectionInfo.VerticalAlignment = VerticalAlignment.Center;
        alertRow.Children.Add(detectionInfo);
        body.Children.Add(alertRow);
        SetDetectionMode(detection);
    }

    public void SetDetectionMode(DetectionMode detection) => detectionInfo.Text = detection switch
    {
        DetectionMode.ProcessStarted => "감지 방식 · 프로세스 시작 이벤트",
        DetectionMode.WindowShown => "감지 방식 · 앱 창 열림 이벤트",
        _ => "감지 방식 · 실행 알림을 받을 수 없어요",
    };

    private void AddPrograms()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "실행 파일 (*.exe)|*.exe",
            CheckFileExists = true,
            Multiselect = true,
            Title = "차단할 게임 또는 앱 선택",
            DereferenceLinks = true,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        bool invalid = false;
        foreach (string filename in dialog.FileNames)
        {
            if (!ProgramTarget.IsValid(filename))
            {
                invalid = true;
                continue;
            }

            string path = Path.GetFullPath(filename);
            if (!programs.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                programs.Add(path);
            }
        }
        UpdateTargets();
        if (invalid)
        {
            ShowError("집중 모드 자체와 Windows에 필수인 일부 프로그램은 차단 목록에 추가할 수 없어요.");
        }
    }

    private void AddWebsite()
    {
        if (WebsiteTarget.Normalize(websiteInput.Text) is not string host)
        {
            ShowError("웹사이트 주소를 입력하세요. 예: youtube.com", websiteInput);
            return;
        }
        if (!websites.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            websites.Add(host);
        }
        websiteInput.Clear();
        UpdateTargets();
        websiteList.SelectedItem = websiteList.Items.OfType<ListBoxItem>().First(item => Equals(item.Tag, host));
    }

    private void RemoveTargets(ListBox list, List<string> targets, Dictionary<string, LockSchedule> schedules)
    {
        foreach (string target in list.SelectedItems.OfType<ListBoxItem>().Select(item => item.Tag).OfType<string>())
        {
            targets.Remove(target);
            schedules.Remove(target);
        }
        UpdateTargets();
    }

    private Button CreateDetailButton(ListBox list, Dictionary<string, LockSchedule> schedules)
    {
        var button = Ui.Button("상세 설정", () =>
        {
            if (list.SelectedItem is not ListBoxItem { Tag: string target })
            {
                return;
            }
            LockSchedule common = scheduleFields.Read() ?? original.DefaultSchedule;
            LockSchedule? custom = schedules.TryGetValue(target, out LockSchedule existing) ? existing : null;
            var editor = new ItemScheduleWindow(target, common, custom) { Owner = this };
            if (editor.ShowDialog() != true)
            {
                return;
            }
            if (editor.Result is { } selected)
            {
                schedules[target] = selected;
            }
            else
            {
                schedules.Remove(target);
            }
            UpdateTargets();
            list.SelectedItem = list.Items.OfType<ListBoxItem>().First(item => Equals(item.Tag, target));
        }, size: 13);
        button.Margin = new Thickness(7, 0, 0, 0);
        button.IsEnabled = false;
        list.SelectionChanged += (_, _) => button.IsEnabled = list.SelectedItems.Count == 1;
        return button;
    }

    private void UpdateTargets()
    {
        removalHint.Visibility = original.HasRemovedTargets(programs, websites) ? Visibility.Visible : Visibility.Collapsed;
        FillTargets(targetList, programs, programSchedules, "등록한 게임과 앱이 없어요.", path => $"{Path.GetFileName(path)}   ·   {path}");
        FillTargets(websiteList, websites, websiteSchedules, "등록한 웹사이트가 없어요.", host => host);
    }

    private static void FillTargets(ListBox list, List<string> targets, Dictionary<string, LockSchedule> schedules, string empty,
        Func<string, string> describe)
    {
        list.Items.Clear();
        if (targets.Count == 0)
        {
            list.Items.Add(new ListBoxItem { Content = empty, Foreground = Ui.Muted, IsEnabled = false });
            return;
        }
        foreach (string item in targets)
        {
            string description = describe(item);
            bool custom = schedules.TryGetValue(item, out LockSchedule individual);
            var text = Ui.Text(custom ? $"[개별 일정]  {description}" : description, 13);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            string tooltip = custom ? $"{description}\n{individual.Describe()}" : description;
            list.Items.Add(new ListBoxItem { Content = text, Tag = item, ToolTip = tooltip });
        }
    }

    private void SaveNow(bool lockNow)
    {
        if (scheduleFields.Read(this) is not { } selected)
        {
            return;
        }
        var durations = new int[waits.Length];
        for (int i = 0; i < waits.Length; i++)
        {
            if (!int.TryParse(waits[i].Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out durations[i]))
            {
                ShowError($"{i + 1}단계 대기 시간에 0 이상의 정수를 초 단위로 입력하세요.", waits[i]);
                return;
            }
        }

        var updated = new Settings
        {
            Days = selected.Days,
            StartMinute = selected.StartMinute,
            EndMinute = selected.EndMinute,
            Programs = [.. programs],
            Websites = [.. websites],
            UseBrowserExtension = useBrowserExtension.IsChecked == true,
            ProgramSchedules = programSchedules,
            WebsiteSchedules = websiteSchedules,
            WaitSeconds = durations,
            StartAtLogin = startAtLogin.IsChecked == true,
            Dialogues = dialogues,
            ManualLock = lockNow || original.ManualLock,
            ScheduleExceptionUntil = lockNow || selected != original.DefaultSchedule ? null : original.ScheduleExceptionUntil,
            PausedSchedules = lockNow ? [] : [.. original.PausedSchedules],
        };
        updated.Normalize();

        try
        {
            if (save(updated))
            {
                Close();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowError($"설정을 저장할 수 없어요.\n{error.Message}");
        }
    }

    private void ShowError(string message, TextBox? input = null)
    {
        MessageBox.Show(this, message, Ui.AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        input?.Focus();
        input?.SelectAll();
    }

    private static ListBox CreateTargetList(string label)
    {
        var list = new ListBox
        {
            Height = 91,
            Margin = new Thickness(0, 8, 0, 7),
            Foreground = Ui.Ink,
            Background = Ui.Cream,
            BorderBrush = Ui.Plum,
            SelectionMode = SelectionMode.Extended,
            FontSize = 13,
        };
        AutomationProperties.SetName(list, label);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        return list;
    }

    private static FrameworkElement Heading(string title)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Border { Width = 6, Height = 21, Background = Ui.Pink, Margin = new Thickness(0, 2, 8, 0) });
        row.Children.Add(Ui.Text(title, 21, bold: true));
        return row;
    }

    private static Border Divider() => new()
    {
        Height = 1,
        Background = Ui.Plum,
        Opacity = 0.36,
        Margin = new Thickness(0, 12, 0, 10),
    };
}
