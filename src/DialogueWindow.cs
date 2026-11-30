using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace FocusMode;

internal sealed class DialogueWindow : Window
{
    public DialogueWindow(DialogueSettings current, Action<string, string, Window?, SerinNoticeKind?> preview)
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var chrome = Ui.Chrome(this, "세린 대사 편집", 600, 680, showMinimize: false);
        var panel = new DockPanel();
        chrome.Children.Add(panel);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 7, 16, 12),
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        var openingMode = new ComboBox
        {
            ItemsSource = new[] { "해제할 때마다 무작위", "기본 세린만", "팔을 든 세린만" },
            SelectedIndex = (int)current.UnlockOpening,
            MinWidth = 156,
            Padding = new Thickness(7, 4, 7, 4),
            Foreground = Ui.Ink,
        };
        AutomationProperties.SetName(openingMode, "잠금 해제 프리셋");
        var openingRow = new DockPanel { Margin = new Thickness(16, 12, 16, 4) };
        DockPanel.SetDock(openingMode, Dock.Right);
        openingRow.Children.Add(openingMode);
        var modeLabel = Ui.Text("잠금 해제 프리셋", 15, bold: true);
        modeLabel.VerticalAlignment = VerticalAlignment.Center;
        openingRow.Children.Add(modeLabel);
        DockPanel.SetDock(openingRow, Dock.Top);
        panel.Children.Add(openingRow);
        var presetHint = Ui.Text("해제 화면에서 고른 프리셋이 5단계까지 이어져요.", 13, Ui.Muted);
        presetHint.Margin = new Thickness(16, 0, 16, 4);
        presetHint.TextWrapping = TextWrapping.Wrap;
        DockPanel.SetDock(presetHint, Dock.Top);
        panel.Children.Add(presetHint);

        var tabs = new TabControl { Margin = new Thickness(15, 6, 15, 0), Background = Ui.Cream, Foreground = Ui.Ink };
        panel.Children.Add(tabs);
        var body = AddTab(tabs, "알림");
        var enabled = new CheckBox
        {
            Content = "세린 알림 표시",
            IsChecked = current.Enabled,
            Foreground = Ui.Ink,
            Padding = new Thickness(6, 0, 0, 0),
            FontSize = 15,
        };
        body.Children.Add(enabled);
        var hint = Ui.Text("한 줄에 대사 하나를 쓰면 번갈아 보여줘요. {앱}에는 앱 이름, {시간}에는 잠금 종료 시각이 들어가요.", 13, Ui.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 8, 0, 5);
        body.Children.Add(hint);

        TextBox blocked = AddField(body, "앱이 차단됐을 때", current.Blocked, SerinNoticeKind.Blocked);
        TextBox locked = AddField(body, "잠금이 시작됐을 때", current.Locked, SerinNoticeKind.LockStarted);
        TextBox unlocked = AddField(body, "잠금이 풀렸을 때", current.Unlocked, SerinNoticeKind.LockEnded);
        var keptPresets = AddTab(tabs, "잠금 유지");
        var keptHint = Ui.Text("한 줄에 대사를 하나씩 쓰면 알림마다 한 줄을 무작위로 골라요. 대사가 비어 있는 그림은 건너뛰어요.", 13, Ui.Muted);
        keptHint.TextWrapping = TextWrapping.Wrap;
        keptHint.Margin = new Thickness(0, 0, 0, 10);
        keptPresets.Children.Add(keptHint);
        string[] keptLabels = ["토닥토닥", "다정한 미소", "따뜻한 응원"];
        TextBox[] keptInputs = current.Kept.Select((lines, index) =>
        {
            TextBox input = AddIllustratedField(keptPresets, keptLabels[index], lines,
                SerinToast.Portrait(SerinNoticeKind.LockKept, index), cropRight: false);
            input.AcceptsReturn = true;
            input.Height = 58;
            input.MaxLength = 1200;
            input.VerticalContentAlignment = VerticalAlignment.Top;
            input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            return input;
        }).ToArray();
        TextBox[] stageInputs = AddStages(AddTab(tabs, "기본 세린"), current.Stages, false);
        TextBox[] stretchInputs = AddStages(AddTab(tabs, "팔을 든 세린"), current.GetStretchStages(), true);

        footer.Children.Add(Ui.Button("닫기", Close));
        Button save = Ui.Button("적용", () =>
        {
            Result = new DialogueSettings
            {
                Enabled = enabled.IsChecked == true,
                Blocked = blocked.Text,
                Locked = locked.Text,
                Unlocked = unlocked.Text,
                Kept = keptInputs.Select(input => input.Text).ToArray(),
                Stages = stageInputs.Select(input => input.Text).ToArray(),
                UnlockOpening = (UnlockOpeningMode)openingMode.SelectedIndex,
                StretchStages = stretchInputs.Select(input => input.Text).ToArray(),
            };
            DialogResult = true;
        }, primary: true);
        save.Margin = new Thickness(8, 0, 0, 0);
        footer.Children.Add(save);

        TextBox AddField(Panel parent, string heading, string value, SerinNoticeKind kind)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 5) };
            var input = Ui.Input(value ?? "", heading);
            string? previousPreview = null;
            var sample = Ui.Button("미리보기", () =>
            {
                previousPreview = DialogueSettings.Pick(input.Text, "게임", "23:00", previousPreview);
                preview(heading, previousPreview ?? "이 상황의 알림 대사가 비어 있어요.", this, kind);
            }, size: 11);
            sample.Padding = new Thickness(9, 3, 9, 3);
            DockPanel.SetDock(sample, Dock.Right);
            row.Children.Add(sample);
            var label = Ui.Text(heading, 15, bold: true);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            parent.Children.Add(row);
            input.Height = 88;
            input.AcceptsReturn = true;
            input.TextWrapping = TextWrapping.Wrap;
            input.VerticalContentAlignment = VerticalAlignment.Top;
            input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            input.MaxLength = 1200;
            input.FontSize = 13;
            input.FontWeight = FontWeights.Normal;
            parent.Children.Add(input);
            return input;
        }
    }

    private static TextBox[] AddStages(Panel parent, string[] lines, bool stretchPreset)
    {
        return lines.Select((line, stage) => AddIllustratedField(parent, $"{stage + 1}단계", line,
            Ui.StageArtwork(stage, stretchPreset), cropRight: !stretchPreset)).ToArray();
    }

    private static TextBox AddIllustratedField(Panel parent, string heading, string value, ImageSource artwork, bool cropRight)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var portrait = new Border
        {
            Width = 74,
            Height = 74,
            BorderBrush = Ui.Ink,
            BorderThickness = new Thickness(1),
            Background = new ImageBrush(artwork)
            {
                Viewbox = cropRight ? new Rect(0.49, 0, 0.51, 1) : new Rect(0, 0, 1, 1),
                Stretch = cropRight ? Stretch.UniformToFill : Stretch.Uniform,
            },
        };
        DockPanel.SetDock(portrait, Dock.Left);
        row.Children.Add(portrait);
        var editor = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var label = Ui.Text(heading, 15, bold: true);
        label.Margin = new Thickness(0, 0, 0, 4);
        editor.Children.Add(label);
        var input = Ui.Input(value, heading + " 대사");
        input.MaxLength = 72;
        input.FontSize = 14;
        input.TextWrapping = TextWrapping.Wrap;
        input.FontWeight = FontWeights.Normal;
        editor.Children.Add(input);
        row.Children.Add(editor);
        parent.Children.Add(row);
        return input;
    }

    private static StackPanel AddTab(TabControl tabs, string title)
    {
        var content = new StackPanel { Margin = new Thickness(12, 11, 12, 6) };
        tabs.Items.Add(new TabItem
        {
            Header = title,
            Content = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            },
        });
        return content;
    }

    public DialogueSettings? Result { get; private set; }
}
