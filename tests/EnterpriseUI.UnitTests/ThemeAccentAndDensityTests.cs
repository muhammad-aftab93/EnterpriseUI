using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Grids;
using EnterpriseUI.Theming;
using EnterpriseUI.Theming.Themes;
using Xunit;

namespace EnterpriseUI.Tests.Unit;

public class ThemeAccentAndDensityTests
{
    public static IEnumerable<object[]> FamiliesAndSwatches()
    {
        foreach (var scheme in new[] { ColorScheme.Light, ColorScheme.Dark })
        {
            var families = new[]
            {
                BuiltInThemes.CreateFluent(scheme), BuiltInThemes.CreateMaterial(scheme), BuiltInThemes.CreateRibbon(scheme),
                BuiltInThemes.CreateHorizon(scheme), BuiltInThemes.CreateGlacier(scheme), BuiltInThemes.CreateSlate(scheme),
                BuiltInThemes.CreateAqua(scheme), BuiltInThemes.CreateCrystal(scheme), BuiltInThemes.CreateMetro(scheme)
            };
            foreach (var family in families)
                foreach (var swatch in ThemeAccents.Swatches)
                    yield return new object[] { family, swatch.Name };
        }
    }

    [Theory]
    [MemberData(nameof(FamiliesAndSwatches))]
    public void EverySwatchOnEveryFamilyKeepsTheGridPaletteAccessible(ITheme family, string swatch)
    {
        var themed = ThemeAccents.Apply(family, swatch);
        var failures = GridAccessibility.Audit(themed).Where(check => !check.Passes).Select(check => $"{check.Name}: {check.Ratio:0.00} < {check.Required}").ToList();
        Assert.True(failures.Count == 0, $"{family.Name}+{swatch}: {string.Join("; ", failures)}");
        Assert.Equal(family.Name, themed.Name);
        Assert.Equal(family.GetToken(DesignTokens.Surface), themed.GetToken(DesignTokens.Surface));
    }

    [Theory]
    [InlineData("#ffeb3b", ColorScheme.Light)]
    [InlineData("#1a237e", ColorScheme.Dark)]
    public void CustomAccentsAreMovedUntilTheyAreVisibleOnTheSurface(string accent, ColorScheme scheme)
    {
        var family = BuiltInThemes.CreateFluent(scheme);
        var themed = ThemeAccents.Apply(family, accent);
        var primary = GridPalette.Resolve(themed, DesignTokens.Primary, "#000000", null);
        var surface = GridPalette.Resolve(themed, DesignTokens.Surface, "#FFFFFF", null);
        Assert.True(GridPalette.ContrastRatio(primary, surface) >= 3.0);
        Assert.True(GridPalette.ContrastRatio(themed.GetToken(DesignTokens.PrimaryText), primary) >= 4.5);
    }

    [Fact]
    public void AccentsLeaveHighContrastThemesAlone()
    {
        var hc = BuiltInThemes.CreateHighContrast(true);
        var themed = ThemeAccents.Apply(hc, "Teal");
        Assert.All(hc.DesignTokens, token => Assert.Equal(token.Value, themed.GetToken(token.Key)));
    }

    [Fact]
    public void UnknownAccentsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => ThemeAccents.Apply(BuiltInThemes.CreateFluent(), "not-a-color"));
        Assert.Throws<ArgumentException>(() => ThemeBuilder.Create("Bad").WithAccent("#12"));
        Assert.Throws<ArgumentException>(() => new ThemeManager().SetAccent("chartreuse-ish"));
    }

    [Fact]
    public void ManagerKeepsTheAccentAcrossThemesAndSchemesWithoutChangingRegisteredThemes()
    {
        var manager = new ThemeManager();
        var registeredPrimary = manager.AvailableThemes.Single(theme => theme.Name == "Fluent-Light").GetToken(DesignTokens.Primary);
        var changes = new List<ITheme>();
        manager.ThemeChanged += (_, theme) => changes.Add(theme);

        manager.SetAccent("Green");
        Assert.Equal("Green", manager.Accent);
        Assert.NotEqual(registeredPrimary, manager.CurrentTheme.GetToken(DesignTokens.Primary));
        Assert.Equal(registeredPrimary, manager.BaseTheme.GetToken(DesignTokens.Primary));

        manager.ApplyTheme("Ribbon-Light");
        Assert.Equal("Ribbon-Light", manager.CurrentTheme.Name);
        Assert.Equal(ThemeAccents.Apply(manager.BaseTheme, "Green").GetToken(DesignTokens.Primary), manager.CurrentTheme.GetToken(DesignTokens.Primary));

        manager.SetColorScheme(ColorScheme.Dark);
        Assert.Equal("Ribbon-Dark", manager.CurrentTheme.Name);
        Assert.Equal(ThemeAccents.Swatches.Single(swatch => swatch.Name == "Green").Dark, manager.CurrentTheme.GetToken(DesignTokens.Primary), ignoreCase: true);

        manager.SetAccent(null);
        Assert.Null(manager.Accent);
        Assert.Same(manager.BaseTheme, manager.CurrentTheme);
        Assert.Equal(registeredPrimary, manager.AvailableThemes.Single(theme => theme.Name == "Fluent-Light").GetToken(DesignTokens.Primary));
        Assert.Equal(4, changes.Count);

        manager.SetAccent(null);
        Assert.Equal(4, changes.Count);
    }

    [Fact]
    public void DensityScalesHeightPaddingAndFontWithoutLosingTheFamily()
    {
        var family = BuiltInThemes.CreateFluent();
        var compact = ThemeAccents.Apply(family, ThemeDensity.Compact);
        var spacious = ThemeAccents.Apply(family, ThemeDensity.Spacious);

        static int Px(ITheme theme, string token) => int.Parse(theme.GetToken(token).Replace("px", ""));
        Assert.True(Px(compact, DesignTokens.ControlHeight) < Px(family, DesignTokens.ControlHeight));
        Assert.True(Px(spacious, DesignTokens.ControlHeight) > Px(family, DesignTokens.ControlHeight));
        Assert.True(Px(compact, DesignTokens.ControlPaddingX) < Px(family, DesignTokens.ControlPaddingX));
        Assert.Equal("compact", compact.GetToken(DesignTokens.Density));
        Assert.Equal(family.GetToken(DesignTokens.Primary), compact.GetToken(DesignTokens.Primary));
        Assert.Equal(family.GetToken(DesignTokens.BorderRadius), spacious.GetToken(DesignTokens.BorderRadius));

        var manager = new ThemeManager();
        manager.SetDensity(ThemeDensity.Compact);
        Assert.Equal(Px(compact, DesignTokens.ControlHeight), Px(manager.CurrentTheme, DesignTokens.ControlHeight));
        Assert.Equal(ThemeDensity.Compact, manager.Density);
    }

    [Fact]
    public void BuilderAppliesDensityAndAccentBeforeExplicitTokens()
    {
        var theme = ThemeBuilder.Create("Brand").BasedOn(ThemeType.Slate).WithColorScheme(ColorScheme.Dark)
            .WithDensity(ThemeDensity.Compact).WithAccent("Pink").WithSecondaryAccent("#00b294")
            .WithToken(DesignTokens.ControlHeight, "40px").Build();

        Assert.Equal(ThemeType.Slate, theme.Type);
        Assert.Equal("40px", theme.GetToken(DesignTokens.ControlHeight));
        Assert.Equal("#00b294", theme.GetToken(DesignTokens.AccentSecondary));
        Assert.Equal("compact", theme.GetToken(DesignTokens.Density));
        Assert.NotEqual(BuiltInThemes.CreateSlate(ColorScheme.Dark).GetToken(DesignTokens.Primary), theme.GetToken(DesignTokens.Primary));
        Assert.Equal(BuiltInThemes.CreateSlate(ColorScheme.Dark).GetToken(DesignTokens.Surface), theme.GetToken(DesignTokens.Surface));
    }

    [Fact]
    public void SlateIsADistinctFamilyWithASecondAccentAndATintedHeader()
    {
        var light = BuiltInThemes.CreateSlate(ColorScheme.Light);
        var dark = BuiltInThemes.CreateSlate(ColorScheme.Dark);
        Assert.Equal(ThemeType.Slate, light.Type);
        Assert.Equal("Slate-Light", light.Name);
        Assert.Equal("Slate-Dark", dark.Name);
        Assert.NotEqual(light.GetToken(DesignTokens.AccentSecondary), dark.GetToken(DesignTokens.AccentSecondary));
        Assert.NotEqual(light.GetToken(DesignTokens.Surface), light.GetToken(DesignTokens.HeaderBack));
        Assert.NotEqual(BuiltInThemes.CreateHorizon().GetToken(DesignTokens.BorderRadius), light.GetToken(DesignTokens.BorderRadius));
        Assert.Contains("--eui-accent-secondary:", light.ToCssVariables());
    }

    [Fact]
    public void OptionalStateTokensOverrideTheDerivedGridColors()
    {
        var plain = GridPalette.FromTheme(BuiltInThemes.CreateFluent());
        var themed = GridPalette.FromTheme(ThemeBuilder.Create("States").BasedOn(ThemeType.Fluent)
            .WithToken(DesignTokens.HeaderBack, "#e8f0fe").WithToken(DesignTokens.HoverBack, "#f1f5ff")
            .WithToken(DesignTokens.SelectionBack, "#c7d9ff").WithToken(DesignTokens.FocusRing, "#003a8c").Build());

        Assert.Equal("#E8F0FE", themed.Header);
        Assert.Equal("#F1F5FF", themed.HoverBack);
        Assert.Equal("#C7D9FF", themed.SelectionBack);
        Assert.Equal("#003A8C", themed.FocusRing);
        Assert.NotEqual(plain.Header, themed.Header);
        Assert.NotEqual(plain.SelectionBack, themed.SelectionBack);
    }

    [Fact]
    public void StateTokensAreIgnoredInHighContrast()
    {
        var hc = ThemeBuilder.Create("HC").BasedOn(ThemeType.HighContrast).WithToken(DesignTokens.SelectionBack, "#123456").WithToken(DesignTokens.FocusRing, "#654321").Build();
        var palette = GridPalette.FromTheme(hc);
        Assert.Equal(palette.Primary, palette.SelectionBack);
        Assert.Equal(palette.Text, palette.FocusRing);
    }
}
