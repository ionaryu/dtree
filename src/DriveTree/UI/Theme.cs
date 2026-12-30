using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DriveTree.UI;

internal static class Theme
{
    // Surfaces
    public static readonly Color Background = Color.FromArgb(243, 246, 251);
    public static readonly Color Surface = Color.White;
    public static readonly Color SurfaceSoft = Color.FromArgb(247, 249, 253);
    public static readonly Color SurfaceTint = Color.FromArgb(241, 246, 255);
    public static readonly Color Border = Color.FromArgb(226, 232, 242);
    public static readonly Color BorderStrong = Color.FromArgb(211, 220, 234);
    public static readonly Color Track = Color.FromArgb(234, 239, 247);

    // Ink
    public static readonly Color Ink = Color.FromArgb(24, 35, 54);
    public static readonly Color InkSecondary = Color.FromArgb(56, 71, 95);
    public static readonly Color Muted = Color.FromArgb(98, 112, 134);
    public static readonly Color Subtle = Color.FromArgb(142, 155, 174);

    // Brand and semantic colors
    public static readonly Color Navy = Color.FromArgb(12, 27, 50);
    public static readonly Color NavyMid = Color.FromArgb(21, 49, 88);
    public static readonly Color NavyLight = Color.FromArgb(31, 72, 124);
    public static readonly Color Accent = Color.FromArgb(36, 107, 253);
    public static readonly Color AccentDark = Color.FromArgb(24, 82, 206);
    public static readonly Color AccentPressed = Color.FromArgb(19, 66, 169);
    public static readonly Color AccentSoft = Color.FromArgb(233, 241, 255);
    public static readonly Color AccentSofter = Color.FromArgb(244, 248, 255);
    public static readonly Color Teal = Color.FromArgb(13, 148, 136);
    public static readonly Color Green = Color.FromArgb(21, 146, 104);
    public static readonly Color Amber = Color.FromArgb(224, 148, 24);
    public static readonly Color AmberSoft = Color.FromArgb(255, 248, 232);
    public static readonly Color AmberBorder = Color.FromArgb(243, 219, 171);
    public static readonly Color AmberInk = Color.FromArgb(107, 74, 16);
    public static readonly Color Red = Color.FromArgb(221, 69, 77);
    public static readonly Color RedSoft = Color.FromArgb(255, 238, 239);
    public static readonly Color BlueSoft = Color.FromArgb(236, 244, 255);
    public static readonly Color BlueBorder = Color.FromArgb(206, 224, 252);
    public static readonly Color BlueInk = Color.FromArgb(36, 78, 155);

    public static readonly Color[] Palette =
    [
        Color.FromArgb(37, 99, 235),
        Color.FromArgb(13, 148, 136),
        Color.FromArgb(124, 58, 237),
        Color.FromArgb(217, 119, 6),
        Color.FromArgb(225, 29, 72),
        Color.FromArgb(8, 145, 178),
        Color.FromArgb(79, 70, 229),
        Color.FromArgb(101, 163, 13),
        Color.FromArgb(219, 39, 119),
        Color.FromArgb(2, 132, 199),
        Color.FromArgb(180, 83, 9),
        Color.FromArgb(88, 101, 242)
    ];

    public static readonly Color[] LightPalette =
    [
        Color.FromArgb(219, 234, 254),
        Color.FromArgb(204, 251, 241),
        Color.FromArgb(237, 233, 254),
        Color.FromArgb(254, 243, 199),
        Color.FromArgb(255, 228, 230),
        Color.FromArgb(207, 250, 254),
        Color.FromArgb(224, 231, 255),
        Color.FromArgb(236, 252, 203),
        Color.FromArgb(252, 231, 243),
        Color.FromArgb(224, 242, 254)
    ];

    public static string UiFamily { get; } = ResolveFamily("Noto Sans KR", "Malgun Gothic", "Segoe UI");
    public static string DisplayFamily { get; } = ResolveFamily("Segoe UI Variable Display", "Segoe UI Semibold", "Segoe UI", UiFamily);
    public static string MonoFamily { get; } = ResolveFamily("Cascadia Mono", "Consolas", "Segoe UI");

    public static readonly Font BaseFont = new(UiFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font BodyFont = new(UiFamily, 9.2f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font SmallFont = new(UiFamily, 8.5f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font TinyFont = new(UiFamily, 7.9f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font LabelFont = new(UiFamily, 8.4f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font ButtonFont = new(UiFamily, 9.2f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font ButtonSmallFont = new(UiFamily, 8.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font TitleFont = new(UiFamily, 13.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font SectionTitleFont = new(UiFamily, 11.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font SubheadingFont = new(UiFamily, 10.2f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font HeroFont = new(UiFamily, 27f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font HeroCompactFont = new(UiFamily, 21f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font LandingTitleFont = new(UiFamily, 10.2f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font IconFont = new(UiFamily, 12f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font StatValueFont = new(DisplayFamily, 14.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font StatValueSmallFont = new(DisplayFamily, 12.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font StatLabelFont = new(UiFamily, 8.3f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font StatSubFont = new(UiFamily, 8.1f, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font DisplayFont = new(DisplayFamily, 11.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font BigNumberFont = new(DisplayFamily, 20f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font BrandFont = new(DisplayFamily, 16f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font ChipFont = new(UiFamily, 8.2f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font PathFont = new(UiFamily, 10.3f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font ScanTitleFont = new(UiFamily, 16.5f, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font LandingButtonFont = new(UiFamily, 10.2f, FontStyle.Bold, GraphicsUnit.Point);

    public const TextFormatFlags SingleLineLeft =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;

    public const TextFormatFlags SingleLineCenter =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
        TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis;

    public const TextFormatFlags SingleLineRight =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
        TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis;

    public const TextFormatFlags TopLeftEllipsis =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
        TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.EndEllipsis;

    public const TextFormatFlags WrapLeft =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.Left;

    public const TextFormatFlags WrapCenter =
        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.Top | TextFormatFlags.HorizontalCenter;

    private static HashSet<string>? _installed;

    private static string ResolveFamily(params string[] candidates)
    {
        if (_installed is null)
        {
            try
            {
                using var collection = new InstalledFontCollection();
                _installed = new HashSet<string>(collection.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        foreach (var candidate in candidates)
        {
            if (_installed.Contains(candidate))
                return candidate;
        }

        return SystemFonts.MessageBoxFont?.FontFamily.Name ?? "Segoe UI";
    }

    public static float S(Control control, float value) => value * control.DeviceDpi / 96f;

    public static int Si(Control control, float value) => (int)Math.Round(value * control.DeviceDpi / 96f);

    public static Color Blend(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Color Alpha(Color color, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);

    public static Color ColorForIndex(int index)
    {
        if (index < 0)
            return Color.FromArgb(148, 163, 184);
        return Palette[index % Palette.Length];
    }

    public static Color LightColorForIndex(int index) => LightPalette[Math.Abs(index) % LightPalette.Length];

    public static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0 || rect.Height <= 0)
            return path;

        radius = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f));
        if (radius <= 0.01f)
        {
            path.AddRectangle(rect);
            return path;
        }

        var diameter = radius * 2f;
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        using var path = RoundedRect(rect, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRounded(Graphics g, RectangleF rect, float radius, Color fill, Color border, float borderWidth = 1f)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        using var path = RoundedRect(rect, radius);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (borderWidth > 0)
        {
            using var pen = new Pen(border, borderWidth);
            g.DrawPath(pen, path);
        }
    }

    public static Size MeasureText(string text, Font font) =>
        TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

    public static int MeasureTextWidth(string text, Font font) => MeasureText(text, font).Width;

    public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF bounds, TextFormatFlags flags)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        TextRenderer.DrawText(g, text, font, Rectangle.Round(bounds), color, flags);
    }

    public static void DrawLeft(Graphics g, string text, Font font, Color color, RectangleF bounds) =>
        DrawText(g, text, font, color, bounds, SingleLineLeft);

    public static void DrawCenter(Graphics g, string text, Font font, Color color, RectangleF bounds) =>
        DrawText(g, text, font, color, bounds, SingleLineCenter);

    public static void DrawRight(Graphics g, string text, Font font, Color color, RectangleF bounds) =>
        DrawText(g, text, font, color, bounds, SingleLineRight);

    public static void DrawCardBackground(Graphics g, RectangleF bounds, float radius)
    {
        var rect = RectangleF.Inflate(bounds, -0.5f, -0.5f);
        DrawRounded(g, rect, radius, Surface, Border, 1f);
    }
}
