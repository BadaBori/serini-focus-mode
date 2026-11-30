using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace FocusMode;

internal sealed class PortraitRotation : Border
{
    private static readonly (string File, string Name, bool CropRight)[] Characters =
    [
        ("Cast/SerinLeaning.png", "턱을 괸 세린", false),
        ("Cast/Serin.png", "세린", false),
        ("Cast/Sea.png", "세아", false),
        ("Cast/Arin.png", "아린", false),
        ("Cast/Nayeri.png", "나예리", false),
        ("Cast/Hayang.png", "하양", false),
        ("Cast/Cover.png", "두 인물 일러스트", false),
        ("Cast/SerinStretch.png", "팔을 들어 올린 세린", false),
        ..Ui.SerinScenes,
    ];

    private readonly Image portrait = new() { Stretch = Stretch.Uniform };
    private readonly int[] order = Enumerable.Range(0, Characters.Length).ToArray();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(12) };
    private int next = Characters.Length;
    private int current = -1;

    public PortraitRotation()
    {
        Width = 379;
        HorizontalAlignment = HorizontalAlignment.Right;
        Margin = new Thickness(0, 20, 27, 20);
        BorderBrush = Ui.Ink;
        BorderThickness = new Thickness(4);
        Background = Brushes.White;
        Padding = new Thickness(6);
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Child = portrait;
        RenderOptions.SetBitmapScalingMode(portrait, BitmapScalingMode.HighQuality);

        timer.Tick += (_, _) => Advance();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Advance();
                timer.Start();
            }
            else
            {
                timer.Stop();
                portrait.Source = null;
            }
        };
    }

    private void Advance()
    {
        if (next == order.Length)
        {
            Random.Shared.Shuffle(order.AsSpan());
            if (order[0] == current)
            {
                (order[0], order[1]) = (order[1], order[0]);
            }
            next = 0;
        }

        current = order[next++];
        var character = Characters[current];
        // Let the renderer resample the original pixels at the monitor's display size.
        portrait.Source = Ui.LoadPortrait(character.File, decodeHeight: 0, cropRight: character.CropRight);
        AutomationProperties.SetName(portrait, character.Name);
        if (SystemParameters.ClientAreaAnimation)
        {
            portrait.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(200)));
        }
    }
}
