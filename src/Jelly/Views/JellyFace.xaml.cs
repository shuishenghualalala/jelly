using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Jelly.Views;

public partial class JellyFace : UserControl
{
    public JellyFace()
    {
        InitializeComponent();
    }

    public void PlayLookAround()
    {
        var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(-6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(130)), easeOut));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(-6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420)), easeOut));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(550))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(760)),
            new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }));
        EyesShift.BeginAnimation(TranslateTransform.XProperty, anim);
    }
}
