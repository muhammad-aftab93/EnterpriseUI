using System.Drawing;
using System.Drawing.Text;
using EnterpriseUI.WinForms;
using Xunit;

namespace EnterpriseUI.Tests.Accessibility;

public class ChromeRenderingTests
{
    private static readonly int[] ExpectedSteps = { 2, 4, 6, 8, 12, 16, 20, 24, 32 };

    [Fact]
    public void SpacingScaleIsAscendingAndUsesTheDocumentedSteps()
    {
        var steps = new[] { Spacing.Xxs, Spacing.Xs, Spacing.Sm, Spacing.Md, Spacing.Lg, Spacing.Xl, Spacing.Xxl, Spacing.Huge, Spacing.Max };
        Assert.Equal(ExpectedSteps, steps);
    }

    [Theory]
    [InlineData(96f, 2f)]
    [InlineData(144f, 3f)]
    [InlineData(192f, 4f)]
    [InlineData(240f, 5f)]
    public void FocusRingWidthScalesWithDpi(float dpi, float expected)
    {
        using var bitmap = new Bitmap(10, 10);
        bitmap.SetResolution(dpi, dpi);
        using var g = Graphics.FromImage(bitmap);
        Assert.Equal(expected, Chrome.FocusWidthFor(g), 3);
    }

    [Fact]
    public void PrepareEnablesAntiAliasingAndGridFittedClearType()
    {
        using var bitmap = new Bitmap(10, 10);
        using var g = Graphics.FromImage(bitmap);
        Chrome.Prepare(g);
        Assert.Equal(System.Drawing.Drawing2D.SmoothingMode.AntiAlias, g.SmoothingMode);
        Assert.Equal(TextRenderingHint.ClearTypeGridFit, g.TextRenderingHint);
    }
}
