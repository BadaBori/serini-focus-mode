using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace FocusMode;

internal sealed class ScheduleFields : StackPanel
{
    private readonly ToggleButton[] days = new ToggleButton[7];
    private readonly TextBox start;
    private readonly TextBox end;

    public ScheduleFields(LockSchedule schedule)
    {
        var weekdays = new UniformGrid { Rows = 1, Margin = new Thickness(0, 9, 0, 12) };
        for (int day = 0; day < days.Length; day++)
        {
            days[day] = new ToggleButton
            {
                Content = Ui.Days[day],
                IsChecked = schedule.IsDaySelected(day),
                Style = (Style)Application.Current.FindResource("DayToggle"),
                Height = 39,
                FontSize = 16,
                Margin = CellMargin(day, days.Length),
            };
            AutomationProperties.SetName(days[day], Ui.Days[day] + "요일 잠금");
            weekdays.Children.Add(days[day]);
        }
        Children.Add(weekdays);

        var times = new UniformGrid { Rows = 1, Columns = 2 };
        start = Ui.Input(Settings.FormatMinute(schedule.StartMinute), "잠금 시작 시간");
        end = Ui.Input(Settings.FormatMinute(schedule.EndMinute), "잠금 종료 시간");
        times.Children.Add(Labeled("시작 시간", start, CellMargin(0, 2)));
        times.Children.Add(Labeled("종료 시간", end, CellMargin(1, 2)));
        Children.Add(times);
    }

    public LockSchedule? Read(Window? owner = null)
    {
        if (!Settings.TryParseMinute(start.Text, false, out int startMinute))
        {
            ShowError(owner, start, "시작 시간을 HH:mm 형식으로 입력하세요. 예: 09:00");
            return null;
        }
        if (!Settings.TryParseMinute(end.Text, true, out int endMinute))
        {
            ShowError(owner, end, "종료 시간을 HH:mm 형식으로 입력하세요. 자정은 24:00으로 입력할 수 있어요.");
            return null;
        }

        int selected = 0;
        for (int day = 0; day < days.Length; day++)
        {
            if (days[day].IsChecked == true)
            {
                selected |= 1 << day;
            }
        }
        return new LockSchedule(selected, startMinute, endMinute);
    }

    internal static FrameworkElement Labeled(string caption, TextBox input, Thickness margin)
    {
        var label = Ui.Text(caption, 12.5, Ui.Muted);
        label.Margin = new Thickness(0, 0, 0, 3);
        return new StackPanel { Margin = margin, Children = { label, input } };
    }

    internal static Thickness CellMargin(int index, int count) =>
        new(index == 0 ? 0 : 4, 0, index == count - 1 ? 0 : 4, 0);

    private static void ShowError(Window? owner, TextBox input, string message)
    {
        if (owner is null)
        {
            return;
        }
        MessageBox.Show(owner, message, Ui.AppTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
        input.Focus();
        input.SelectAll();
    }
}

internal sealed class ItemScheduleWindow : Window
{
    public ItemScheduleWindow(string label, LockSchedule common, LockSchedule? individual)
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var chrome = Ui.Chrome(this, "항목 상세 설정", 540, 360, showMinimize: false);
        var body = new StackPanel { Margin = new Thickness(19, 16, 19, 12) };
        var target = Ui.Text(label, 19, bold: true);
        target.TextTrimming = TextTrimming.CharacterEllipsis;
        target.ToolTip = label;
        body.Children.Add(target);

        var enabled = new CheckBox
        {
            Content = "이 항목에 별도 일정 사용",
            IsChecked = individual.HasValue,
            FontSize = 15,
            Margin = new Thickness(0, 13, 0, 7),
        };
        body.Children.Add(enabled);
        var fields = new ScheduleFields(individual ?? common) { IsEnabled = individual.HasValue };
        enabled.Checked += (_, _) => fields.IsEnabled = true;
        enabled.Unchecked += (_, _) => fields.IsEnabled = false;
        body.Children.Add(fields);
        var hint = Ui.Text("별도 일정을 끄면 옵션에 저장한 공통 일정을 따라요.", 12, Ui.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 10, 0, 9);
        body.Children.Add(hint);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(Ui.Button("취소", Close));
        var save = Ui.Button("적용", () =>
        {
            Result = enabled.IsChecked == true ? fields.Read(this) : null;
            if (enabled.IsChecked != true || Result.HasValue)
            {
                DialogResult = true;
            }
        }, primary: true);
        save.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(save);
        body.Children.Add(actions);
        chrome.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    public LockSchedule? Result { get; private set; }
}
