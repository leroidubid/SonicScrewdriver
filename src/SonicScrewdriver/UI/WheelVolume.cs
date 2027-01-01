using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SonicScrewdriver.UI;

/// <summary>Attached behavior: the mouse wheel over an element moves the given slider by 2 per notch (1 with Shift held).</summary>
public static class WheelVolume
{
    public const double StepPerNotch = 2;
    public const double FineStepPerNotch = 1;

    public static double Step(bool fine) => fine ? FineStepPerNotch : StepPerNotch;

    public static readonly DependencyProperty SliderProperty = DependencyProperty.RegisterAttached(
        "Slider", typeof(Slider), typeof(WheelVolume), new PropertyMetadata(null, OnSliderChanged));

    public static Slider? GetSlider(DependencyObject d) => (Slider?)d.GetValue(SliderProperty);
    public static void SetSlider(DependencyObject d, Slider? value) => d.SetValue(SliderProperty, value);

    private static readonly DependencyProperty RemainderProperty = DependencyProperty.RegisterAttached(
        "Remainder", typeof(double), typeof(WheelVolume), new PropertyMetadata(0.0));

    /// <summary>
    /// The whole levels a wheel delta is worth (120 is one notch). What is left over is kept in <paramref name="remainder"/>:
    /// touchpads and free wheels send small deltas that the rounding of the level would otherwise swallow.
    /// </summary>
    public static double Accumulate(ref double remainder, int delta, double step)
    {
        var total = Math.Round(remainder + delta / 120.0 * step, 6);
        var whole = Math.Truncate(total);
        remainder = total - whole;
        return whole;
    }

    private static void OnSliderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element) return;
        element.PreviewMouseWheel -= OnWheel;
        if (e.NewValue is not null) element.PreviewMouseWheel += OnWheel;
    }

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject d || GetSlider(d) is not { } slider) return;
        var remainder = (double)slider.GetValue(RemainderProperty);
        var change = Accumulate(ref remainder, e.Delta, Step(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)));
        slider.SetValue(RemainderProperty, remainder);
        if (change != 0) slider.Value = Math.Clamp(slider.Value + change, slider.Minimum, slider.Maximum);
        e.Handled = true;
    }
}
