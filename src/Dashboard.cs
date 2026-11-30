using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace FocusMode;

internal sealed class Dashboard : Window
{
    private readonly TextBlock heroFirst = Ui.Text("", 81, Ui.Cream, bold: true);
    private readonly TextBlock heroSecond = Ui.Text("", 86, Ui.Yellow, bold: true);
    private readonly TextBlock heroNote = Ui.Text("", 22, Ui.Cream, bold: true);
    private readonly TextBlock period = Ui.Text(" ", 14, Ui.Muted);
    private readonly TextBlock appCount = Ui.Text("", 17, bold: true);
    private readonly Border[] dayTiles = new Border[7];
    private readonly TextBlock[] dayNames = new TextBlock[7];
    private readonly Button action;

    public Dashboard(Action openOptions, Action changeLock, Action hide)
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        const double windowWidth = 864;
        const double contentWidth = windowWidth - Ui.ChromeWidth;
        Grid chrome = Ui.Chrome(this, Ui.AppTitle, windowWidth, double.PositiveInfinity, showMinimize: true);
        var layout = new Grid { Width = contentWidth };
        Closing += (_, args) =>
        {
            if (!AllowClose)
            {
                args.Cancel = true;
                hide();
            }
        };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized)
            {
                hide();
                WindowState = WindowState.Normal;
            }
        };

        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var hero = new Grid
        {
            Height = contentWidth / Ui.ArtworkAspectRatio,
            Background = CreateBackdrop(),
            ClipToBounds = true,
        };
        hero.Children.Add(new PortraitRotation());
        var headline = new StackPanel { Margin = new Thickness(43, 0, 0, 5), VerticalAlignment = VerticalAlignment.Center };
        heroFirst.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        heroFirst.LineHeight = 90;
        heroSecond.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        heroSecond.LineHeight = 96;
        heroNote.TextWrapping = TextWrapping.Wrap;
        heroNote.Margin = new Thickness(4, 16, 0, 0);
        headline.Children.Add(heroFirst);
        headline.Children.Add(heroSecond);
        headline.Children.Add(heroNote);
        hero.Children.Add(new Viewbox
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            StretchDirection = StretchDirection.DownOnly,
            Child = new Grid { Width = 435, Height = 345, Children = { headline } },
            Width = 405,
        });
        layout.Children.Add(hero);

        var footer = new StackPanel { Margin = new Thickness(24, 15, 24, 19) };
        var week = new UniformGrid { Columns = 7, Rows = 1 };
        for (int i = 0; i < dayTiles.Length; i++)
        {
            dayNames[i] = Ui.Text(Ui.Days[i], 21, bold: true);
            dayNames[i].HorizontalAlignment = HorizontalAlignment.Center;
            dayNames[i].VerticalAlignment = VerticalAlignment.Center;
            dayTiles[i] = new Border
            {
                Child = dayNames[i],
                Height = 43,
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 6 ? 0 : 4, 0),
                BorderThickness = new Thickness(1.5),
                BorderBrush = Ui.Plum,
            };
            week.Children.Add(dayTiles[i]);
        }
        footer.Children.Add(week);
        period.Margin = new Thickness(0, 8, 0, 10);
        footer.Children.Add(period);
        footer.Children.Add(new Border { Height = 1, Background = Ui.Plum, Opacity = 0.45 });

        var actions = new DockPanel { Margin = new Thickness(0, 13, 0, 0), LastChildFill = true };
        action = Ui.Button("잠금 풀기", changeLock, primary: true, size: 21);
        action.MinWidth = 145;
        DockPanel.SetDock(action, Dock.Right);
        actions.Children.Add(action);
        var options = Ui.Button("옵션", openOptions, size: 19);
        options.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(options, Dock.Right);
        actions.Children.Add(options);
        appCount.VerticalAlignment = VerticalAlignment.Center;
        actions.Children.Add(appCount);
        footer.Children.Add(actions);
        Grid.SetRow(footer, 1);
        layout.Children.Add(footer);

        chrome.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = layout });
        layout.Measure(new Size(contentWidth, double.PositiveInfinity));
        double contentHeight = layout.DesiredSize.Height;
        double scale = Math.Min(1, Math.Min((Width - Ui.ChromeWidth) / contentWidth,
            (Height - Ui.ChromeHeight) / contentHeight));
        Width = Ui.ChromeWidth + contentWidth * scale;
        Height = Ui.ChromeHeight + contentHeight * scale;
    }

    public bool AllowClose { get; set; }

    private static Brush CreateBackdrop()
    {
        var scene = new DrawingGroup();
        scene.Children.Add(new GeometryDrawing(Ui.ColorBrush("#320333"), null,
            new RectangleGeometry(new Rect(0, 0, 858, 483))));
        AddAccent("#68064F", "M 497,0 H 858 V 483 H 352 Z");
        AddAccent("#EC197E", "M 527,0 H 858 V 483 H 408 Z");
        AddAccent("#3BD5DA", "M 773,0 H 858 V 276 L 646,483 H 511 Z");
        AddAccent("#FFEC62", "M 858,289 V 483 H 667 Z");
        AddAccent("#A31C68", "M 0,0 H 190 L 0,53 Z M 0,483 H 251 L 0,431 Z");
        AddAccent("#F23287", "M 0,0 H 92 L 0,25 Z M 0,483 H 105 L 0,462 Z");
        var brush = new DrawingBrush(scene);
        brush.Freeze();
        return brush;

        void AddAccent(string color, string points) =>
            scene.Children.Add(new GeometryDrawing(Ui.ColorBrush(color), null, Geometry.Parse(points)));
    }

    public void Update(Settings settings, DateTime now)
    {
        bool locked = settings.IsLocked(now);
        bool manual = settings.ManualLock;
        bool exception = !locked && settings.ActiveSlot(now) is not null;
        bool weekdayLock = locked && !manual && settings.Days == 31;
        heroFirst.Text = manual ? "수동" : locked ? weekdayLock ? "평일" : "일정"
            : exception ? "일시" : "집중 모드";
        heroSecond.Text = weekdayLock ? "잠금중!" : locked ? "잠금 중" : exception ? "해제됨" : "대기 중";
        heroNote.Text = settings.Programs.Count == 0 ? "옵션에서 차단할 앱을 추가하세요."
            : locked ? "지정한 게임과 앱을 내가 막아주께!"
            : exception ? "현재 잠금 시간대가 끝나면 일정으로 돌아가요." : "설정한 시간에 잠금이 시작돼요.";
        for (int i = 0; i < dayTiles.Length; i++)
        {
            bool isLockedDay = settings.IsDaySelected(i);
            dayTiles[i].Background = isLockedDay ? Ui.Plum : Ui.Cyan;
            dayNames[i].Foreground = isLockedDay ? Ui.Cream : Ui.Ink;
            dayTiles[i].ToolTip = isLockedDay ? $"{Ui.Days[i]}요일 잠금 일정 있음" : $"{Ui.Days[i]}요일 잠금 일정 없음";
        }

        if (settings.Days == 0)
        {
            period.Text = "자동 잠금 일정 없음";
        }
        else
        {
            string days = string.Join("·", Ui.Days.Where((_, i) => settings.IsDaySelected(i)));
            string overnight = settings.EndMinute <= settings.StartMinute ? "다음 날 " : "";
            period.Text = $"{days}  {Settings.FormatMinute(settings.StartMinute)} – {overnight}{Settings.FormatMinute(settings.EndMinute)}";
        }

        appCount.Text = $"제한 앱 {settings.Programs.Count}개";
        action.Content = locked ? "잠금 풀기" : "지금 잠그기";
    }
}
