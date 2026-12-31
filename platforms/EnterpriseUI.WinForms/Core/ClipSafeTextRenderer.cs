namespace EnterpriseUI.WinForms;

/// <summary>
/// Stands in for <see cref="System.Windows.Forms.TextRenderer"/> inside this assembly (see the <c>Using</c> alias in the project file).
/// GDI text ignores the Graphics clip region unless <see cref="TextFormatFlags.PreserveGraphicsClipping"/> is set, so clipped text bleeds outside its clip.
/// </summary>
internal static class ClipSafeTextRenderer
{
    private static TextFormatFlags Clipped(TextFormatFlags flags) => flags | TextFormatFlags.PreserveGraphicsClipping;

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, TextFormatFlags flags) =>
        System.Windows.Forms.TextRenderer.DrawText(dc, text, font, bounds, foreColor, Clipped(flags));

    public static void DrawText(IDeviceContext dc, string? text, Font? font, Rectangle bounds, Color foreColor, Color backColor, TextFormatFlags flags) =>
        System.Windows.Forms.TextRenderer.DrawText(dc, text, font, bounds, foreColor, backColor, Clipped(flags));

    public static Size MeasureText(string? text, Font? font) =>
        System.Windows.Forms.TextRenderer.MeasureText(text, font);

    public static Size MeasureText(string? text, Font? font, Size proposedSize, TextFormatFlags flags) =>
        System.Windows.Forms.TextRenderer.MeasureText(text, font, proposedSize, flags);

    public static Size MeasureText(IDeviceContext dc, string? text, Font? font, Size proposedSize, TextFormatFlags flags) =>
        System.Windows.Forms.TextRenderer.MeasureText(dc, text, font, proposedSize, flags);
}
