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
    private readonly ToggleButton[] days = new ToggleButton[7];
    private readonly TextBox[] waits = new TextBox[5];
    private readonly TextBox start;
    private readonly TextBox end;
    private readonly CheckBox startAtLogin;
    private readonly ListBox targetList;
    private readonly TextBlock removalHint = Ui.Text("저장된 앱을 빼려면 저장할 때 5단계 확인이 필요해요.", 12.5, Ui.Muted);
    private readonly TextBlock detectionInfo = Ui.Text("", 12, Ui.Muted);
    private DialogueSettings dialogues;

    public OptionsWindow(Settings settings, Func<Settings, bool> save, DetectionMode detection,
        Action<string, string, Window?, SerinNoticeKind?> preview)
    {
        original = settings;
        this.save = save;
        dialogues = settings.Dialogues;
        programs = [.. settings.Programs];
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

        body.Children.Add(Heading("잠금 일정"));
        var weekdays = new UniformGrid { Rows = 1, Margin = new Thickness(0, 9, 0, 12) };
        for (int i = 0; i < days.Length; i++)
        {
            days[i] = new ToggleButton
            {
                Content = Ui.Days[i],
                IsChecked = settings.IsDaySelected(i),
                Style = (Style)FindResource("DayToggle"),
                Height = 39,
                FontSize = 16,
                Margin = CellMargin(i, days.Length),
            };
            AutomationProperties.SetName(days[i], Ui.Days[i] + "요일 잠금");
            weekdays.Children.Add(days[i]);
        }
        body.Children.Add(weekdays);
        var scheduleTimes = new UniformGrid { Rows = 1, Columns = 2 };
        start = Ui.Input(Settings.FormatMinute(settings.StartMinute), "잠금 시작 시간");
        end = Ui.Input(Settings.FormatMinute(settings.EndMinute), "잠금 종료 시간");
        scheduleTimes.Children.Add(Labeled("시작 시간", start, CellMargin(0, 2)));
        scheduleTimes.Children.Add(Labeled("종료 시간", end, CellMargin(1, 2)));
        body.Children.Add(scheduleTimes);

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
        targetList = new ListBox
        {
            Height = 91,
            Margin = new Thickness(0, 8, 0, 7),
            Foreground = Ui.Ink,
            Background = Ui.Cream,
            BorderBrush = Ui.Plum,
            SelectionMode = SelectionMode.Extended,
            FontSize = 13,
        };
        AutomationProperties.SetName(targetList, "차단할 게임과 앱 목록");
        ScrollViewer.SetHorizontalScrollBarVisibility(targetList, ScrollBarVisibility.Disabled);
        body.Children.Add(targetList);
        var targets = new DockPanel();
        var remove = Ui.Button("선택 삭제", RemovePrograms, size: 13);
        remove.Margin = new Thickness(7, 0, 0, 0);
        var add = Ui.Button("+ 실행 파일 추가", AddPrograms, size: 13);
        DockPanel.SetDock(remove, Dock.Right);
        DockPanel.SetDock(add, Dock.Right);
        targets.Children.Add(remove);
        targets.Children.Add(add);
        var targetHint = Ui.Text("게임이나 앱의 .exe 파일을 선택하세요.", 12.5, Ui.Muted);
        targetHint.TextWrapping = TextWrapping.Wrap;
        targetHint.VerticalAlignment = VerticalAlignment.Center;
        targets.Children.Add(targetHint);
        body.Children.Add(targets);
        removalHint.Margin = new Thickness(0, 6, 0, 0);
        removalHint.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(removalHint);
        UpdateTargets();
        body.Children.Add(Divider());

        body.Children.Add(Heading("해제 대기 시간"));
        var waitTimes = new UniformGrid { Rows = 1, Margin = new Thickness(0, 9, 0, 12) };
        for (int i = 0; i < waits.Length; i++)
        {
            waits[i] = Ui.Input(settings.WaitSeconds[i].ToString(CultureInfo.InvariantCulture), $"{i + 1}단계 대기 시간(초)");
            waitTimes.Children.Add(Labeled($"{i + 1}단계 (초)", waits[i], CellMargin(i, waits.Length)));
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

    private void RemovePrograms()
    {
        foreach (var item in targetList.SelectedItems.OfType<ListBoxItem>())
        {
            if (item.Tag is string path)
            {
                programs.Remove(path);
            }
        }
        UpdateTargets();
    }

    private void UpdateTargets()
    {
        removalHint.Visibility = original.HasRemovedPrograms(programs) ? Visibility.Visible : Visibility.Collapsed;
        targetList.Items.Clear();
        if (programs.Count == 0)
        {
            targetList.Items.Add(new ListBoxItem { Content = "등록한 게임과 앱이 없어요.", Foreground = Ui.Muted, IsEnabled = false });
            return;
        }

        foreach (string path in programs)
        {
            var text = Ui.Text($"{Path.GetFileName(path)}   ·   {path}", 13);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            targetList.Items.Add(new ListBoxItem { Content = text, Tag = path, ToolTip = path });
        }
    }

    private void SaveNow(bool lockNow)
    {
        if (!Settings.TryParseMinute(start.Text, false, out int startMinute))
        {
            ShowError("시작 시간을 HH:mm 형식으로 입력하세요. 예: 09:00", start);
            return;
        }
        if (!Settings.TryParseMinute(end.Text, true, out int endMinute))
        {
            ShowError("종료 시간을 HH:mm 형식으로 입력하세요. 자정은 24:00으로 입력할 수 있어요.", end);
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

        int selectedDays = 0;
        for (int i = 0; i < days.Length; i++)
        {
            if (days[i].IsChecked == true)
            {
                selectedDays |= 1 << i;
            }
        }

        bool scheduleChanged = selectedDays != original.Days
            || startMinute != original.StartMinute || endMinute != original.EndMinute;
        var updated = new Settings
        {
            Days = selectedDays,
            StartMinute = startMinute,
            EndMinute = endMinute,
            Programs = [.. programs],
            WaitSeconds = durations,
            StartAtLogin = startAtLogin.IsChecked == true,
            Dialogues = dialogues,
            ManualLock = lockNow || original.ManualLock,
            ScheduleExceptionUntil = lockNow || scheduleChanged ? null : original.ScheduleExceptionUntil,
        };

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

    private static FrameworkElement Labeled(string caption, TextBox input, Thickness margin)
    {
        var label = Ui.Text(caption, 12.5, Ui.Muted);
        label.Margin = new Thickness(0, 0, 0, 3);
        return new StackPanel { Margin = margin, Children = { label, input } };
    }

    private static Thickness CellMargin(int index, int length) =>
        new(index == 0 ? 0 : 4, 0, index == length - 1 ? 0 : 4, 0);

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
