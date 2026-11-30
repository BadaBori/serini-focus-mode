using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace FocusMode;

internal sealed class CountdownWindow : Window
{
    private readonly UnlockFlow flow;
    private readonly DispatcherTimer timer;
    private readonly Grid composition;
    private readonly TextBlock stage;
    private readonly TextBlock speech;
    private readonly Border speechPanel;
    private readonly TextBlock clock;
    private readonly TextBlock note;
    private readonly Border[] progress;
    private readonly Button next;
    private readonly Image? stretchArtwork;

    public CountdownWindow(int[] waits, Rectangle bounds, string heading, string finalAction, string[] dialogue,
        bool stretchPreset)
    {
        flow = new UnlockFlow(waits);
        Title = heading;
        FontFamily = Ui.Family;
        Cover(this, bounds, true);
        var screen = new Grid { Background = Ui.Ink };
        const double compositionWidth = 1440;
        composition = new Grid
        {
            Width = compositionWidth,
            Height = compositionWidth / Ui.ArtworkAspectRatio,
        };
        if (stretchPreset)
        {
            composition.Background = Ui.StretchBackdrop();
            stretchArtwork = new Image
            {
                Width = composition.Height,
                Height = composition.Height,
                HorizontalAlignment = HorizontalAlignment.Right,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false,
            };
            composition.Children.Add(stretchArtwork);
        }
        var content = new StackPanel
        {
            Width = 520,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(61, 0, 0, 0),
        };
        composition.Children.Add(content);
        screen.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = composition });
        Content = screen;

        var steps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 22) };
        stage = Ui.Text("", 34, Ui.Cream, bold: true);
        stage.Margin = new Thickness(0, 0, 18, 0);
        steps.Children.Add(stage);
        progress = new Border[waits.Length];
        for (int i = 0; i < progress.Length; i++)
        {
            progress[i] = new Border
            {
                Width = 55,
                Height = 16,
                Margin = new Thickness(0, 2, 6, 0),
                CornerRadius = new CornerRadius(8),
                VerticalAlignment = VerticalAlignment.Center,
            };
            steps.Children.Add(progress[i]);
        }
        content.Children.Add(steps);
        content.Children.Add(Ui.Text(heading, 47, Ui.Cream, bold: true));
        speech = Ui.Text("", 26, Ui.Cream, bold: true);
        speech.TextWrapping = TextWrapping.Wrap;
        speech.TextTrimming = TextTrimming.CharacterEllipsis;
        speech.MaxHeight = 142;
        speechPanel = new Border
        {
            Child = speech,
            Background = Ui.Ink,
            BorderBrush = Ui.Cyan,
            BorderThickness = new Thickness(4, 0, 0, 0),
            Margin = new Thickness(2, 13, 0, 0),
            Padding = new Thickness(13, 6, 10, 7),
        };
        content.Children.Add(speechPanel);
        clock = Ui.Text("", 131, Ui.Yellow, bold: true);
        clock.FontFamily = new FontFamily("Segoe UI");
        clock.LineHeight = 155;
        clock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        content.Children.Add(new Viewbox
        {
            Height = 155,
            HorizontalAlignment = HorizontalAlignment.Left,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Child = clock,
        });
        note = Ui.Text("", 23, Ui.Cream, bold: true);
        note.Margin = new Thickness(2, 7, 0, 27);
        content.Children.Add(note);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        var cancel = Ui.Button("잠금 유지", () =>
        {
            KeptLock = true;
            DialogResult = false;
        }, primary: true, size: 26);
        cancel.Margin = new Thickness(0, 0, 13, 0);
        actions.Children.Add(cancel);
        next = Ui.Button("다음 단계", () =>
        {
            if (flow.Advance())
            {
                if (flow.Complete)
                {
                    DialogResult = true;
                }
                else
                {
                    RefreshStage(finalAction, dialogue);
                }
            }
        }, size: 25);
        actions.Children.Add(next);
        content.Children.Add(actions);

        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                DialogResult = false;
                args.Handled = true;
            }
        };
        Loaded += (_, _) => cancel.Focus();
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => RefreshTimer();
        Closed += (_, _) => timer.Stop();
        RefreshStage(finalAction, dialogue);
        timer.Start();
    }

    public bool KeptLock { get; private set; }

    private void RefreshStage(string finalAction, string[] dialogue)
    {
        ImageSource artwork = Ui.StageArtwork(flow.Stage, stretchArtwork is not null);
        if (stretchArtwork is { } portrait)
        {
            portrait.Source = artwork;
        }
        else
        {
            composition.Background = Ui.Splash(artwork);
        }
        speech.Text = dialogue[flow.Stage];
        speechPanel.Visibility = string.IsNullOrWhiteSpace(speech.Text) ? Visibility.Collapsed : Visibility.Visible;
        stage.Text = $"{flow.Stage + 1} / {flow.Count}";
        for (int i = 0; i < progress.Length; i++)
        {
            progress[i].Background = i < flow.Stage ? Ui.Pink : i == flow.Stage ? Ui.Yellow : Ui.Blush;
        }
        next.Content = flow.Stage == flow.Count - 1 ? finalAction : "다음 단계";
        RefreshTimer();
    }

    private void RefreshTimer()
    {
        int remaining = flow.SecondsLeft;
        clock.Text = $"{remaining / 60:00}:{remaining % 60:00}";
        note.Text = remaining > 0 ? "대기 후 계속할 수 있어요."
            : flow.Stage == flow.Count - 1 ? "마지막 확인이에요." : "다음 단계로 계속할 수 있어요.";
        next.IsEnabled = remaining == 0;
    }

    public static Window CreateBackgroundCover(Rectangle bounds)
    {
        var window = new Window
        {
            Title = Ui.AppTitle,
            FontFamily = Ui.Family,
            Background = Ui.Ink,
            ShowActivated = false,
        };
        Cover(window, bounds, false);
        var text = Ui.Text("주 화면에서 계속해 주세요.", 28, Ui.Cream, bold: true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        window.Content = text;
        return window;
    }

    private static void Cover(Window window, Rectangle bounds, bool activate)
    {
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.ShowInTaskbar = false;
        window.Topmost = true;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = bounds.Width;
        window.Height = bounds.Height;
        window.Left = bounds.X;
        window.Top = bounds.Y;

        // Screen bounds are device pixels, so apply them directly to the window handle.
        window.Loaded += (_, _) => SetWindowPos(new WindowInteropHelper(window).Handle, new IntPtr(-1),
            bounds.X, bounds.Y, bounds.Width, bounds.Height, activate ? 0u : 0x0010u);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
