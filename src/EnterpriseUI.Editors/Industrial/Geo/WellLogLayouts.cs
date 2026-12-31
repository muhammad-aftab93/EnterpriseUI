namespace EnterpriseUI.Editors.Industrial;

/// <summary>Builds sensible default track layouts for the curves found in a log.</summary>
public static class WellLogLayouts
{
    private static readonly string[] GammaNames = { "GR", "GRC", "SGR", "CGR" };
    private static readonly string[] CaliperNames = { "CALI", "CAL", "HCAL", "BS" };
    private static readonly string[] ResistivityNames = { "RT", "ILD", "RLLD", "LLD", "RD", "RES", "ILM", "LLS", "RS", "MSFL", "RXO" };
    private static readonly string[] DensityNames = { "RHOB", "RHOZ", "DEN" };
    private static readonly string[] NeutronNames = { "NPHI", "TNPH", "NPOR", "PHIN" };
    private static readonly string[] SonicNames = { "DT", "DTC", "AC" };

    private static WellLogCurve? First(WellLogData data, string[] names) => names.Select(data.Find).FirstOrDefault(c => c != null);

    /// <summary>A depth track followed by gamma ray and caliper, resistivity (logarithmic) and porosity tracks, for whichever of those curves exist.</summary>
    public static IList<WellLogTrackSpec> Standard(WellLogData data)
    {
        var tracks = new List<WellLogTrackSpec> { new("Depth", WellLogTrackKind.Depth) { Width = 0.6, ShowGrid = false } };
        var gr = First(data, GammaNames);
        var cal = First(data, CaliperNames);
        if (gr != null || cal != null)
        {
            var t = new WellLogTrackSpec("Gamma ray / caliper");
            if (gr != null)
            {
                gr.TryGetRange(out _, out var max);
                var style = new WellLogCurveStyle(gr.Mnemonic, unchecked((int)0xFF2E8B57), 0, Math.Max(150, Math.Ceiling(max / 50) * 50)) { Fill = WellLogFill.ToLeftEdge, FillColorArgb = unchecked((int)0x552E8B57) };
                t.Curves.Add(style);
            }

            if (cal != null) t.Curves.Add(new WellLogCurveStyle(cal.Mnemonic, unchecked((int)0xFF7A4B21), 6, 16) { Dashed = true, LineWidth = 1.2f });
            tracks.Add(t);
        }

        var resistivity = ResistivityNames.Select(data.Find).Where(c => c != null).Cast<WellLogCurve>().Take(3).ToList();
        if (resistivity.Count > 0)
        {
            var t = new WellLogTrackSpec("Resistivity") { ShowGrid = true };
            var colors = new[] { unchecked((int)0xFFD42B1E), unchecked((int)0xFF1B6EC2), unchecked((int)0xFF8E44AD) };
            for (var i = 0; i < resistivity.Count; i++) t.Curves.Add(new WellLogCurveStyle(resistivity[i].Mnemonic, colors[i], 0.2, 2000, logarithmic: true));
            tracks.Add(t);
        }

        var density = First(data, DensityNames);
        var neutron = First(data, NeutronNames);
        var sonic = First(data, SonicNames);
        if (density != null || neutron != null || sonic != null)
        {
            var t = new WellLogTrackSpec("Porosity / density");
            if (neutron != null)
            {
                var style = new WellLogCurveStyle(neutron.Mnemonic, unchecked((int)0xFF1B6EC2), 0.45, -0.15) { Dashed = true };
                if (density != null)
                {
                    style.Fill = WellLogFill.BetweenCurves;
                    style.FillAgainst = density.Mnemonic;
                    style.FillColorArgb = unchecked((int)0x66F2D530);
                    style.FillColorBelowArgb = unchecked((int)0x66808080);
                }

                t.Curves.Add(style);
            }

            if (density != null) t.Curves.Add(new WellLogCurveStyle(density.Mnemonic, unchecked((int)0xFFD42B1E), 1.95, 2.95));
            if (sonic != null && density == null && neutron == null) t.Curves.Add(new WellLogCurveStyle(sonic.Mnemonic, unchecked((int)0xFF2B7BEA), 140, 40));
            tracks.Add(t);
        }

        return tracks;
    }
}

/// <summary>A picked boundary on a seismic section: one time or depth value per trace (NaN where not picked).</summary>
public sealed record SeismicHorizon(string Name, int ColorArgb, double[] Values);
