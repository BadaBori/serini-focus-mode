using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FocusMode;

internal static class Ui
{
    private const double CaptionHeight = 38;
    private const double FrameThickness = 3;
    public const double ChromeWidth = 2 * FrameThickness;
    public const double ChromeHeight = CaptionHeight + 2 * FrameThickness;
    public const string AppTitle = "세리니가 마가주께!";

    public static readonly Brush Ink = ColorBrush("#3A043A");
    public static readonly Brush Plum = ColorBrush("#62045E");
    public static readonly Brush Cream = ColorBrush("#FFF9E9");
    public static readonly Brush Pink = ColorBrush("#E90078");
    public static readonly Brush Yellow = ColorBrush("#FFF41B");
    public static readonly Brush Cyan = ColorBrush("#AAFBF8");
    public static readonly Brush Blush = ColorBrush("#FFD8EC");
    public static readonly Brush Muted = ColorBrush("#795270");
    public static readonly FontFamily Family = new("Malgun Gothic");
    public static readonly ImageSource Artwork = LoadImage("Serin.png");
    public static double ArtworkAspectRatio => Artwork.Width / Artwork.Height;
    public static readonly ImageSource Icon = LoadImage("FocusMode.ico");
    public static readonly string[] Days = ["월", "화", "수", "목", "금", "토", "일"];
    public static readonly (string File, string Name, bool CropRight)[] SerinScenes =
    [
        ("Cast/SerinLock.png", "자물쇠를 건네는 세린", true),
        ("Cast/SerinPlanner.png", "시간표를 펼친 세린", true),
        ("Cast/SerinBeside.png", "옆자리에 앉은 세린", true),
    ];

    public static Brush ColorBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }

    private static ImageSource LoadImage(string asset)
    {
        var source = new BitmapImage(new Uri($"pack://application:,,,/Assets/{asset}"));
        source.Freeze();
        return source;
    }

    public static BitmapSource LoadPortrait(string asset, int decodeHeight, bool cropRight)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/Assets/{asset}");
        image.DecodePixelHeight = decodeHeight;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        if (!cropRight)
        {
            return image;
        }

        int left = image.PixelWidth * 45 / 100;
        var cropped = new CroppedBitmap(image, new Int32Rect(left, 0, image.PixelWidth - left, image.PixelHeight));
        cropped.Freeze();
        return cropped;
    }

    public static TextBlock Text(string content, double size, Brush? color = null, bool bold = false) => new()
    {
        Text = content,
        FontSize = size,
        Foreground = color ?? Ink,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
    };

    public static Button Button(string label, Action click, bool primary = false, double size = 16)
    {
        var button = new Button
        {
            Content = label,
            FontSize = size,
            FontWeight = FontWeights.Bold,
            Foreground = primary ? Brushes.White : Ink,
            Background = primary ? Pink : Cream,
            BorderBrush = Ink,
            BorderThickness = new Thickness(2),
            Padding = new Thickness(18, 8, 18, 9),
        };
        button.Click += (_, _) => click();
        return button;
    }

    public static TextBox Input(string value, string label)
    {
        var input = new TextBox
        {
            Text = value,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Foreground = Ink,
            Background = Brushes.White,
            BorderBrush = Plum,
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(9, 5, 9, 6),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(input, label);
        return input;
    }

    public static ImageSource StageArtwork(int stage, bool stretchPreset) => LoadImage(
        stretchPreset ? $"SerinStages/Stretch/{stage + 1}.png" : $"SerinStages/{stage + 1}.png");

    public static ImageBrush StretchBackdrop() => new(LoadImage("SerinStages/OpeningStretch.png"))
    {
        Viewbox = new Rect(0, 0, 0.4, 1),
        Stretch = Stretch.Fill,
    };

    public static ImageBrush Splash(ImageSource? artwork = null) => new(artwork ?? Artwork)
    {
        Stretch = Stretch.Uniform,
        AlignmentX = AlignmentX.Center,
        AlignmentY = AlignmentY.Center,
    };

    public static Grid Chrome(Window window, string title, double width, double height, bool showMinimize)
    {
        window.Title = title;
        window.Icon = Icon;
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.FontFamily = Family;
        window.Background = Cream;
        window.Width = Math.Min(width, Math.Max(460, SystemParameters.WorkArea.Width - 24));
        window.Height = Math.Min(height, Math.Max(400, SystemParameters.WorkArea.Height - 32));

        var layout = new DockPanel { LastChildFill = true };
        var bar = new DockPanel { Background = Blush, Height = CaptionHeight };
        DockPanel.SetDock(bar, Dock.Top);
        layout.Children.Add(bar);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 5, 3) };
        DockPanel.SetDock(controls, Dock.Right);
        if (showMinimize)
        {
            controls.Children.Add(CaptionButton("–", "최소화", () => window.WindowState = WindowState.Minimized));
        }
        controls.Children.Add(CaptionButton("×", "닫기", window.Close));
        bar.Children.Add(controls);

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(new Image { Source = Icon, Width = 19, Height = 19, Margin = new Thickness(12, 0, 8, 0) });
        brand.Children.Add(Text(title, 15, bold: true));
        bar.Children.Add(brand);
        bar.MouseLeftButtonDown += (_, args) =>
        {
            if (args.LeftButton == MouseButtonState.Pressed)
            {
                window.DragMove();
            }
        };

        var content = new Grid();
        layout.Children.Add(content);
        window.Content = new Border { BorderThickness = new Thickness(FrameThickness), BorderBrush = Plum, Child = layout };
        return content;
    }

    private static Button CaptionButton(string text, string name, Action action)
    {
        var button = Button(text, action, size: 21);
        button.Width = 43;
        button.Padding = new Thickness(0);
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        AutomationProperties.SetName(button, name);
        return button;
    }
}
