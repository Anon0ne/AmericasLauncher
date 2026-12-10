// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AmericasLauncher;

public partial class MainWindow
{
    /// <summary>
    /// The busy bar of the Launch page: a highlight that slides from the left edge to the right edge of the track and
    /// starts again. It is animated across the real track width, so the reset happens while it is clipped out of view.
    /// </summary>
    private void WireProgressSweep()
    {
        DependencyPropertyDescriptor.FromProperty(ProgressBar.IsIndeterminateProperty, typeof(ProgressBar))
            .AddValueChanged(Progress, (_, _) => UpdateProgressSweep());
        Progress.SizeChanged += (_, _) => UpdateProgressSweep();
        UpdateProgressSweep();
    }

    private void UpdateProgressSweep()
    {
        var glow = Progress.Template?.FindName("PART_GlowRect", Progress) as Border;
        var track = Progress.Template?.FindName("PART_Track", Progress) as Grid;
        if (glow?.RenderTransform is not TranslateTransform move || track == null) return;

        if (!Progress.IsIndeterminate)
        {
            move.BeginAnimation(TranslateTransform.XProperty, null);
            return;
        }
        var width = track.ActualWidth;
        if (width <= 0) return;
        var glowWidth = glow.Width;
        var sweep = new DoubleAnimation(-glowWidth, width, TimeSpan.FromSeconds(1.6))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        move.BeginAnimation(TranslateTransform.XProperty, sweep);
    }
}
