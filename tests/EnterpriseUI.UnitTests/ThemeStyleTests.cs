using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;
using EnterpriseUI.Theming.Themes;
using Xunit;

namespace EnterpriseUI.Tests.Unit;

public class ThemeStyleTests
{
    [Fact]
    public void ManagerRegistersEveryFamilyInBothSchemes()
    {
        var manager = new ThemeManager();
        var names = manager.AvailableThemes.Select(theme => theme.Name).ToHashSet();
        foreach (var family in new[] { "Aqua", "Crystal", "Metro" })
        {
            Assert.Contains($"{family}-Light", names);
            Assert.Contains($"{family}-Dark", names);
        }
    }

    [Theory]
    [InlineData(ColorScheme.Light)]
    [InlineData(ColorScheme.Dark)]
    public void AquaHasPillGlossyButtons(ColorScheme scheme)
    {
        var style = ThemeStyle.FromTheme(BuiltInThemes.CreateAqua(scheme));
        Assert.Equal(ButtonShape.Pill, style.ButtonShape);
        Assert.Equal(SurfaceFill.Glossy, style.ButtonFill);
    }

    [Fact]
    public void MetroIsSquareFlatAndHasNoGridLines()
    {
        var style = ThemeStyle.FromTheme(BuiltInThemes.CreateMetro(ColorScheme.Light));
        Assert.Equal(ButtonShape.Rectangle, style.ButtonShape);
        Assert.Equal(SurfaceFill.Flat, style.ButtonFill);
        Assert.Equal(GridLineStyle.None, style.GridLines);
    }

    [Fact]
    public void CrystalUsesGradientButtons()
    {
        var style = ThemeStyle.FromTheme(BuiltInThemes.CreateCrystal(ColorScheme.Light));
        Assert.Equal(SurfaceFill.Gradient, style.ButtonFill);
    }

    [Fact]
    public void FamiliesAreVisuallyDistinct()
    {
        var shapes = new[]
        {
            BuiltInThemes.CreateFluent(), BuiltInThemes.CreateMaterial(), BuiltInThemes.CreateRibbon(),
            BuiltInThemes.CreateAqua(), BuiltInThemes.CreateMetro(), BuiltInThemes.CreateCrystal()
        }.Select(theme => ThemeStyle.FromTheme(theme)).Select(s => (s.ButtonShape, s.ButtonFill, s.GridLines, s.Selection, s.Tabs)).Distinct().Count();
        Assert.True(shapes >= 5, "Families should differ in more than colour.");
    }

    [Fact]
    public void StyleTokensOverrideTheBaseFamily()
    {
        var theme = ThemeBuilder.Create("Round").BasedOn(ThemeType.Metro)
            .WithToken(DesignTokens.ButtonShape, "pill").WithToken(DesignTokens.GridLines, "horizontal").Build();
        var style = ThemeStyle.FromTheme(theme);
        Assert.Equal(ButtonShape.Pill, style.ButtonShape);
        Assert.Equal(GridLineStyle.Horizontal, style.GridLines);
    }

    [Fact]
    public void UnknownStyleTokenValuesFallBackToDefaults()
    {
        var theme = ThemeBuilder.Create("Odd").BasedOn(ThemeType.Fluent).WithToken(DesignTokens.ButtonShape, "hexagon").Build();
        Assert.Equal(new ThemeStyle().ButtonShape, ThemeStyle.FromTheme(theme).ButtonShape);
    }
}
