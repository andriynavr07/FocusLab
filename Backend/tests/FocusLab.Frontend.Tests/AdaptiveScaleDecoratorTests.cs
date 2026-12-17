using System.Windows;
using FluentAssertions;
using Frontend.Controls;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>Масштаб робочої області на повному екрані й на пів екрана (#161).</summary>
public class AdaptiveScaleDecoratorTests
{
    [Fact]
    public void DesignSize_KeepsScaleOne()
    {
        var (scale, logical) = AdaptiveScaleDecorator.Fit(new Size(1440, 900), 900, 1200);

        scale.Should().Be(1);
        logical.Should().Be(new Size(1440, 900));
    }

    [Fact]
    public void FullHd_ScalesByHeightAndUsesWholeWidth()
    {
        var (scale, logical) = AdaptiveScaleDecorator.Fit(new Size(1920, 1080), 900, 1200);

        scale.Should().BeApproximately(1.2, 1e-9);
        logical.Width.Should().BeApproximately(1600, 1e-9);
        logical.Height.Should().BeApproximately(900, 1e-9);
    }

    [Fact]
    public void HalfScreen_ShrinksOnlyToMinimumWidth()
    {
        var (scale, logical) = AdaptiveScaleDecorator.Fit(new Size(960, 1040), 900, 1200);

        // Раніше Viewbox 1440×900 давав 0.67; тепер 0.8, і нічого не обрізано.
        scale.Should().BeApproximately(0.8, 1e-9);
        logical.Width.Should().BeApproximately(1200, 1e-9);
        logical.Height.Should().BeApproximately(1300, 1e-9);
    }

    [Fact]
    public void InfiniteSpace_FallsBackToDesignSize()
    {
        var (scale, logical) = AdaptiveScaleDecorator.Fit(new Size(double.PositiveInfinity, double.PositiveInfinity), 900, 1200);

        scale.Should().Be(1);
        logical.Should().Be(new Size(1200, 900));
    }
}
