using System.Drawing;
using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming;
using EnterpriseUI.Theming.Themes;
using EnterpriseUI.WinForms;
using Xunit;

namespace EnterpriseUI.Tests.UI;

public class ThemeTokenBridgeTests
{
    [Fact]
    public void TranslucentAndShortColorTokensResolveOverTheSurface()
    {
        var fluent = BuiltInThemes.CreateFluent(ColorScheme.Light);
        var border = EnterpriseThemeEngine.GetColor(fluent, DesignTokens.BorderColor, Color.Magenta);
        Assert.NotEqual(Color.Magenta.ToArgb(), border.ToArgb());
        Assert.Equal(255, border.A);
        Assert.InRange(border.R, 230, 240);

        var custom = ThemeBuilder.Create("Short").BasedOn(ThemeType.Fluent)
            .WithToken("short", "#0af").WithToken("alpha-hex", "#00000080").WithToken("fn", "rgb(10, 20, 30)").Build();
        Assert.Equal(Color.FromArgb(0, 170, 255).ToArgb(), EnterpriseThemeEngine.GetColor(custom, "short", Color.Magenta).ToArgb());
        Assert.Equal(Color.FromArgb(10, 20, 30).ToArgb(), EnterpriseThemeEngine.GetColor(custom, "fn", Color.Magenta).ToArgb());
        var half = EnterpriseThemeEngine.GetColor(custom, "alpha-hex", Color.Magenta);
        Assert.InRange(half.R, 120, 135);
        Assert.Equal(Color.Magenta.ToArgb(), EnterpriseThemeEngine.GetColor(custom, "missing", Color.Magenta).ToArgb());
    }

    [Fact]
    public void LengthTokensAreReadAsPixels()
    {
        var ribbon = BuiltInThemes.CreateRibbon();
        Assert.Equal(24, EnterpriseThemeEngine.GetControlHeight(ribbon));
        Assert.Equal(0, EnterpriseThemeEngine.GetPixels(ribbon, DesignTokens.BorderRadius, 9));
        Assert.Equal(9, EnterpriseThemeEngine.GetPixels(ribbon, "missing", 9));
    }

    [Fact]
    public void ChromeRadiusAndPrimaryStatesFollowTheTheme()
    {
        Assert.Equal(0, Chrome.RadiusFor(BuiltInThemes.CreateRibbon()));
        Assert.Equal(6, Chrome.RadiusFor(BuiltInThemes.CreateSlate()));
        Assert.Equal(0, Chrome.RadiusFor(BuiltInThemes.CreateHighContrast(true)));

        var theme = BuiltInThemes.CreateFluent();
        var colors = ControlColors.FromTheme(theme);
        if (colors.HighContrast) return;
        Assert.Equal(ColorTranslator.FromHtml(theme.GetToken(DesignTokens.PrimaryHover)).ToArgb(), colors.PrimaryHover.ToArgb());
        Assert.Equal(ColorTranslator.FromHtml(theme.GetToken(DesignTokens.PrimaryActive)).ToArgb(), colors.PrimaryActive.ToArgb());
    }

    [Fact]
    public void ChromeStyleFollowsTheThemeShapeTokens()
    {
        Assert.Equal(ButtonShape.Pill, Chrome.StyleFor(BuiltInThemes.CreateAqua()).ButtonShape);
        Assert.Equal(GridLineStyle.None, Chrome.StyleFor(BuiltInThemes.CreateMetro()).GridLines);
        Assert.Equal(SurfaceFill.Gradient, Chrome.StyleFor(BuiltInThemes.CreateCrystal()).ButtonFill);
    }
}
