using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Frontend.Controls;

/// <summary>
/// Масштабує макет, намальований під висоту <see cref="DesignHeight"/>, на все вікно (#161).
/// На відміну від Viewbox з фіксованими 1440×900, ширина макета не фіксована: вміст займає всю ширину вікна.
/// Масштаб береться з висоти, як і раніше, але логічна ширина не стає меншою за <see cref="MinDesignWidth"/>:
/// у вузькому вікні (пів екрана) макет зменшується рівно настільки, щоб нічого не обрізалося.
/// </summary>
public sealed class AdaptiveScaleDecorator : Decorator
{
    public static readonly DependencyProperty DesignHeightProperty = DependencyProperty.Register(
        nameof(DesignHeight), typeof(double), typeof(AdaptiveScaleDecorator),
        new FrameworkPropertyMetadata(900.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MinDesignWidthProperty = DependencyProperty.Register(
        nameof(MinDesignWidth), typeof(double), typeof(AdaptiveScaleDecorator),
        new FrameworkPropertyMetadata(1200.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private readonly ScaleTransform _scale = new();

    public AdaptiveScaleDecorator() => ClipToBounds = true;

    public double DesignHeight { get => (double)GetValue(DesignHeightProperty); set => SetValue(DesignHeightProperty, value); }
    public double MinDesignWidth { get => (double)GetValue(MinDesignWidthProperty); set => SetValue(MinDesignWidthProperty, value); }

    /// <summary>Масштаб і логічний розмір макета для доступного місця. Окремо, щоб покрити тестами.</summary>
    public static (double Scale, Size Logical) Fit(Size available, double designHeight, double minDesignWidth)
    {
        if (double.IsInfinity(available.Width) || double.IsInfinity(available.Height)
            || available.Width <= 0 || available.Height <= 0)
            return (1, new Size(minDesignWidth, designHeight));

        var scale = available.Height / designHeight;
        if (available.Width / scale < minDesignWidth)
            scale = available.Width / minDesignWidth;

        return (scale, new Size(available.Width / scale, available.Height / scale));
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is null) return new Size();
        var (scale, logical) = Fit(constraint, DesignHeight, MinDesignWidth);
        Child.Measure(logical);
        return double.IsInfinity(constraint.Width) || double.IsInfinity(constraint.Height)
            ? new Size(logical.Width * scale, logical.Height * scale)
            : constraint;
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is null) return arrangeSize;
        var (scale, logical) = Fit(arrangeSize, DesignHeight, MinDesignWidth);
        _scale.ScaleX = _scale.ScaleY = scale;
        Child.RenderTransform = _scale;
        Child.Arrange(new Rect(logical));
        return arrangeSize;
    }
}
