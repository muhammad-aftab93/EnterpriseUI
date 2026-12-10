using EnterpriseUI.Abstractions.Theming;
using EnterpriseUI.Theming.Themes;

namespace EnterpriseUI.Theming;

/// <summary>
/// Fluent Theme Builder API for custom brand and design system construction.
/// </summary>
public sealed class ThemeBuilder
{
    private readonly string _name;
    private ThemeType _baseType = ThemeType.Default;
    private ColorScheme _scheme = ColorScheme.Light;
    private ITheme? _baseTheme;
    private string? _accent;
    private ThemeDensity? _density;
    private readonly Dictionary<string, string> _overrides = new(StringComparer.OrdinalIgnoreCase);

    private ThemeBuilder(string name)
    {
        _name = name;
    }

    public static ThemeBuilder Create(string name) => new(name);

    public ThemeBuilder BasedOn(ThemeType baseType)
    {
        _baseTheme = null;
        _baseType = baseType;
        return this;
    }

    public ThemeBuilder BasedOn(ITheme baseTheme)
    {
        ArgumentNullException.ThrowIfNull(baseTheme);
        _baseTheme = baseTheme;
        _baseType = baseTheme.Type;
        _scheme = baseTheme.Scheme;
        return this;
    }

    public ThemeBuilder WithColorScheme(ColorScheme scheme)
    {
        _scheme = scheme;
        return this;
    }

    public ThemeBuilder WithPrimaryColor(string hexColor, string? hover = null, string? active = null, string? text = null)
    {
        _overrides[DesignTokens.Primary] = hexColor;
        if (hover != null) _overrides[DesignTokens.PrimaryHover] = hover;
        if (active != null) _overrides[DesignTokens.PrimaryActive] = active;
        if (text != null) _overrides[DesignTokens.PrimaryText] = text;
        return this;
    }

    public ThemeBuilder WithFontFamily(string fontFamily)
    {
        _overrides[DesignTokens.FontFamily] = fontFamily;
        return this;
    }

    /// <summary>Applies a swatch name (see <see cref="ThemeAccents.Swatches"/>) or a #rrggbb accent; derived colors keep the contrast the controls need.</summary>
    public ThemeBuilder WithAccent(string swatchOrHex)
    {
        _ = ThemeAccents.Resolve(swatchOrHex, _scheme);
        _accent = swatchOrHex;
        return this;
    }

    public ThemeBuilder WithSecondaryAccent(string hexColor)
    {
        _overrides[DesignTokens.AccentSecondary] = hexColor;
        return this;
    }

    public ThemeBuilder WithDensity(ThemeDensity density)
    {
        _density = density;
        return this;
    }

    public ThemeBuilder WithBorderRadius(string radius, string? sm = null, string? lg = null)
    {
        _overrides[DesignTokens.BorderRadius] = radius;
        if (sm != null) _overrides[DesignTokens.BorderRadiusSm] = sm;
        if (lg != null) _overrides[DesignTokens.BorderRadiusLg] = lg;
        return this;
    }

    public ThemeBuilder WithToken(string key, string value)
    {
        _overrides[key] = value;
        return this;
    }

    public Theme Build()
    {
        Theme baseTheme = _baseType switch
        {
            ThemeType.Fluent => BuiltInThemes.CreateFluent(_scheme),
            ThemeType.Material => BuiltInThemes.CreateMaterial(_scheme),
            ThemeType.Ribbon => BuiltInThemes.CreateRibbon(_scheme),
            ThemeType.Horizon => BuiltInThemes.CreateHorizon(_scheme),
            ThemeType.Glacier => BuiltInThemes.CreateGlacier(_scheme),
            ThemeType.Slate => BuiltInThemes.CreateSlate(_scheme),
            ThemeType.Aqua => BuiltInThemes.CreateAqua(_scheme),
            ThemeType.Crystal => BuiltInThemes.CreateCrystal(_scheme),
            ThemeType.Metro => BuiltInThemes.CreateMetro(_scheme),
            ThemeType.HighContrast => BuiltInThemes.CreateHighContrast(_scheme != ColorScheme.Light),
            _ => BuiltInThemes.CreateDefault(_scheme)
        };

        var mergedTokens = (_baseTheme?.DesignTokens ?? baseTheme.DesignTokens).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        if (_density != null || _accent != null)
        {
            ITheme working = new Theme(_name, _baseType, _scheme, mergedTokens);
            if (_density != null) working = ThemeAccents.Apply(working, _density.Value);
            if (_accent != null) working = ThemeAccents.Apply(working, _accent);
            mergedTokens = working.DesignTokens.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        }
        foreach (var (k, v) in _overrides)
        {
            mergedTokens[k] = v;
        }

        return new Theme(_name, _baseType, _scheme, mergedTokens);
    }
}

/// <summary>
/// Runtime theme manager with instant hot-swapping and subscriber notification.
/// </summary>
public sealed class ThemeManager : IThemeManager
{
    private static readonly Lazy<ThemeManager> _instance = new(() => new ThemeManager());
    public static ThemeManager Instance => _instance.Value;

    private readonly Dictionary<string, ITheme> _registeredThemes = new(StringComparer.OrdinalIgnoreCase);
    private ITheme _currentTheme;
    private ITheme _baseTheme;
    private string? _accent;
    private ThemeDensity _density = ThemeDensity.Comfortable;

    public event EventHandler<ITheme>? ThemeChanged;

    /// <summary>The theme controls paint with: the applied theme with the accent and density overrides on top.</summary>
    public ITheme CurrentTheme => _currentTheme;

    /// <summary>The applied theme as registered, without accent or density overrides.</summary>
    public ITheme BaseTheme => _baseTheme;

    /// <summary>Swatch name or #rrggbb accent applied over every theme except high contrast; null when none.</summary>
    public string? Accent => _accent;

    public ThemeDensity Density => _density;
    public IReadOnlyCollection<ITheme> AvailableThemes => _registeredThemes.Values;

    public ThemeManager()
    {
        // Register default themes
        RegisterTheme(BuiltInThemes.CreateFluent(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateFluent(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateMaterial(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateMaterial(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateRibbon(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateRibbon(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateHorizon(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateHorizon(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateGlacier(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateGlacier(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateSlate(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateSlate(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateAqua(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateAqua(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateCrystal(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateCrystal(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateMetro(ColorScheme.Light));
        RegisterTheme(BuiltInThemes.CreateMetro(ColorScheme.Dark));
        RegisterTheme(BuiltInThemes.CreateHighContrast(isDark: true));
        RegisterTheme(BuiltInThemes.CreateHighContrast(isDark: false));

        _baseTheme = _currentTheme = _registeredThemes["Fluent-Light"];
    }

    public void RegisterTheme(ITheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _registeredThemes[theme.Name] = theme;
    }

    /// <summary>Removes a registered theme; the applied theme cannot be removed.</summary>
    public bool UnregisterTheme(string themeName)
    {
        if (string.Equals(_baseTheme.Name, themeName, StringComparison.OrdinalIgnoreCase)) return false;
        return _registeredThemes.Remove(themeName);
    }

    public void ApplyTheme(ITheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _registeredThemes[theme.Name] = theme;
        _baseTheme = theme;
        _currentTheme = WithOverrides(theme);
        ThemeChanged?.Invoke(this, _currentTheme);
    }

    /// <summary>Applies an accent (swatch name or #rrggbb) over the current and every later theme; null removes it.</summary>
    public void SetAccent(string? swatchOrHex)
    {
        if (!string.IsNullOrWhiteSpace(swatchOrHex)) _ = ThemeAccents.Resolve(swatchOrHex!, _baseTheme.Scheme);
        var accent = string.IsNullOrWhiteSpace(swatchOrHex) ? null : swatchOrHex!.Trim();
        if (string.Equals(accent, _accent, StringComparison.OrdinalIgnoreCase)) return;
        _accent = accent;
        Reapply();
    }

    public void SetDensity(ThemeDensity density)
    {
        if (density == _density) return;
        _density = density;
        Reapply();
    }

    private void Reapply()
    {
        _currentTheme = WithOverrides(_baseTheme);
        ThemeChanged?.Invoke(this, _currentTheme);
    }

    private ITheme WithOverrides(ITheme theme)
    {
        var result = theme;
        if (_density != ThemeDensity.Comfortable) result = ThemeAccents.Apply(result, _density);
        if (_accent != null) result = ThemeAccents.Apply(result, _accent);
        return result;
    }

    public void ApplyTheme(string themeName)
    {
        if (_registeredThemes.TryGetValue(themeName, out var theme))
        {
            ApplyTheme(theme);
        }
        else
        {
            throw new KeyNotFoundException($"Theme '{themeName}' is not registered.");
        }
    }

    public Theme ImportTheme(string json, bool apply = false)
    {
        var document = ThemeDocument.FromJson(json);
        var theme = document.Build(name => _registeredThemes.GetValueOrDefault(name));
        if (apply) ApplyTheme(theme);
        else RegisterTheme(theme);
        return theme;
    }

    public string ExportTheme(string version = "1.0.0") => ThemeDocument.FromTheme(CurrentTheme, version).ToJson();

    public async Task<Theme> ReloadThemeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var file = new FileInfo(filePath);
        if (file.Length > 1048576) throw new InvalidDataException("Theme files must be at most 1 MiB.");
        var json = await File.ReadAllTextAsync(filePath, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        return ImportTheme(json, apply: true);
    }

    public void SetColorScheme(ColorScheme scheme)
    {
        var targetType = _baseTheme.Type;
        var matching = _registeredThemes.Values.FirstOrDefault(t => t.Type == targetType && t.Scheme == scheme);
        if (matching != null)
        {
            ApplyTheme(matching);
        }
    }
}

