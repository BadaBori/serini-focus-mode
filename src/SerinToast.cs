using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FocusMode;

internal enum SerinNoticeKind { Blocked, LockStarted, LockEnded, LockKept }

internal sealed class SerinToast : Window
{
    private static readonly (string File, string Name)[][] Scenes =
    [
        [("Block1.png", "닫힌 자물쇠를 든 세린"),
         ("Block2.png", "자물쇠 방패를 든 세린"),
         ("Block3.png", "고개를 끄덕이는 세린")],
        [("Start1.png", "모래시계를 든 세린"),
         ("Start2.png", "시간표를 든 세린"),
         ("Start3.png", "책상 램프 옆의 세린")],
        [("End1.png", "열린 자물쇠 옆의 세린"),
         ("End2.png", "찻잔을 든 세린"),
         ("End3.png", "어깨 너머로 돌아보는 세린")],
        [("Kept1.png", "부드럽게 토닥이는 세린"),
         ("Kept2.png", "눈을 감고 미소 짓는 세린"),
         ("Kept3.png", "가슴에 손을 얹고 응원하는 세린")],
    ];
    private static readonly Lazy<BitmapSource> GeneralPortrait = new(() => Ui.LoadPortrait("SerinPopup.png", 320, false));
    private static readonly Lazy<BitmapSource>[][] Portraits = Scenes.Select(group => group.Select(scene =>
        new Lazy<BitmapSource>(() => Ui.LoadPortrait($"Notices/{scene.File}", 320, false))).ToArray()).ToArray();
    private static readonly int[] PreviousScenes = Scenes.Select(_ => -1).ToArray();

    public SerinToast(string heading, string message, SerinNoticeKind? kind, int? sceneIndex = null)
    {
        Title = "세린 알림";
        Width = 416;
        Height = 132;
        Icon = Ui.Icon;
        FontFamily = Ui.Family;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 16;
        Top = workArea.Bottom - Height - 16;

        var row = new DockPanel { LastChildFill = true, Background = Ui.Cream };
        var (image, description) = kind is { } noticeKind && sceneIndex is { } selected
            ? (Portrait(noticeKind, selected), Scenes[(int)noticeKind][selected].Name)
            : PickPortrait(kind);
        var illustration = new Image { Source = image, Width = 124, Stretch = Stretch.UniformToFill };
        AutomationProperties.SetName(illustration, description);
        DockPanel.SetDock(illustration, Dock.Left);
        row.Children.Add(illustration);

        var textArea = new Grid();
        textArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
        textArea.RowDefinitions.Add(new RowDefinition());
        var header = new DockPanel { Background = Ui.Pink, LastChildFill = true };
        var dismiss = Ui.Button("×", Close, size: 21);
        dismiss.Background = Brushes.Transparent;
        dismiss.BorderThickness = new Thickness(0);
        dismiss.Foreground = Brushes.White;
        dismiss.Padding = new Thickness(8, 0, 8, 1);
        AutomationProperties.SetName(dismiss, "알림 닫기");
        DockPanel.SetDock(dismiss, Dock.Right);
        header.Children.Add(dismiss);
        var title = Ui.Text($"세린  ·  {heading}", 14, Brushes.White, bold: true);
        title.Margin = new Thickness(11, 0, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(title);
        textArea.Children.Add(header);

        var body = Ui.Text(message, 15, bold: true);
        body.Margin = new Thickness(12, 8, 10, 7);
        body.VerticalAlignment = VerticalAlignment.Center;
        body.TextWrapping = TextWrapping.Wrap;
        body.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(body, 1);
        textArea.Children.Add(body);
        row.Children.Add(textArea);
        Content = new Border { BorderBrush = Ui.Ink, BorderThickness = new Thickness(3), Child = row };

        var hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        hide.Tick += (_, _) => Close();
        Closed += (_, _) => hide.Stop();
        Loaded += (_, _) => hide.Start();
    }

    private static (BitmapSource Source, string Name) PickPortrait(SerinNoticeKind? kind)
    {
        if (kind is null)
        {
            return (GeneralPortrait.Value, "세린");
        }

        int group = (int)kind.Value;
        int previous = PreviousScenes[group];
        int count = Portraits[group].Length;
        int index = Random.Shared.Next(previous < 0 ? count : count - 1);
        if (previous >= 0 && index >= previous)
        {
            index++;
        }
        PreviousScenes[group] = index;
        return (Portrait(kind.Value, index), Scenes[group][index].Name);
    }

    public static BitmapSource Portrait(SerinNoticeKind kind, int index) => Portraits[(int)kind][index].Value;
}
