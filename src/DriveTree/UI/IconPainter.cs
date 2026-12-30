using System.Drawing.Drawing2D;

namespace DriveTree.UI;

internal static class IconPainter
{
    public static void DrawLogo(Graphics g, RectangleF rect)
    {
        var radius = rect.Width * 0.27f;
        using (var path = Theme.RoundedRect(rect, radius))
        using (var gradient = new LinearGradientBrush(
                   new RectangleF(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2),
                   Color.FromArgb(44, 116, 255),
                   Color.FromArgb(22, 190, 212),
                   48f))
        {
            g.FillPath(gradient, path);
        }

        var pad = rect.Width * 0.21f;
        var x = rect.X + pad;
        var y = rect.Y + pad;
        var w = rect.Width - pad * 2;
        var h = rect.Height - pad * 2;
        var tileRadius = w * 0.085f;

        var tiles = new (float X, float Y, float W, float H, int Alpha)[]
        {
            (0f, 0f, 0.50f, 1f, 250),
            (0.565f, 0f, 0.435f, 0.385f, 205),
            (0.565f, 0.46f, 0.18f, 0.54f, 170),
            (0.785f, 0.46f, 0.215f, 0.225f, 225),
            (0.785f, 0.735f, 0.215f, 0.265f, 130)
        };

        foreach (var tile in tiles)
        {
            var tileRect = new RectangleF(x + tile.X * w, y + tile.Y * h, tile.W * w, tile.H * h);
            Theme.FillRounded(g, tileRect, tileRadius, Color.FromArgb(tile.Alpha, 255, 255, 255));
        }
    }

    public static void DrawFolder(Graphics g, RectangleF rect, bool dimmed = false)
    {
        var back = dimmed ? Color.FromArgb(201, 184, 145) : Color.FromArgb(225, 156, 20);
        var front = dimmed ? Color.FromArgb(231, 220, 197) : Color.FromArgb(250, 199, 72);
        var highlight = dimmed ? Color.FromArgb(240, 232, 215) : Color.FromArgb(255, 222, 133);

        var x = rect.X + rect.Width * 0.04f;
        var y = rect.Y + rect.Height * 0.09f;
        var w = rect.Width * 0.92f;
        var h = rect.Height * 0.86f;
        var r = Math.Max(1.5f, w * 0.11f);
        var tabEnd = x + w * 0.40f;
        var tabSlope = x + w * 0.50f;
        var tabY = y + h * 0.15f;

        using (var backPath = new GraphicsPath())
        {
            backPath.StartFigure();
            backPath.AddArc(x, y, r * 2, r * 2, 180, 90);
            backPath.AddLine(x + r, y, tabEnd, y);
            backPath.AddLine(tabEnd, y, tabSlope, tabY);
            backPath.AddLine(tabSlope, tabY, x + w - r, tabY);
            backPath.AddArc(x + w - r * 2, tabY, r * 2, r * 2, 270, 90);
            backPath.AddLine(x + w, tabY + r, x + w, y + h - r);
            backPath.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
            backPath.AddLine(x + w - r, y + h, x + r, y + h);
            backPath.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            backPath.AddLine(x, y + h - r, x, y + r);
            backPath.CloseFigure();
            using var brush = new SolidBrush(back);
            g.FillPath(brush, backPath);
        }

        var frontRect = new RectangleF(x + w * 0.02f, y + h * 0.32f, w * 0.96f, h * 0.68f);
        Theme.FillRounded(g, frontRect, r * 1.15f, front);
        var highlightRect = new RectangleF(frontRect.X + r, frontRect.Y + Math.Max(1f, h * 0.07f), frontRect.Width - r * 2, Math.Max(1f, h * 0.075f));
        Theme.FillRounded(g, highlightRect, highlightRect.Height / 2f, highlight);
    }

    public static void DrawFile(Graphics g, RectangleF rect, string name, bool dimmed = false)
    {
        var accent = CategoryColor(name);
        if (dimmed)
            accent = Theme.Blend(accent, Theme.Surface, 0.55);

        var x = rect.X + rect.Width * 0.14f;
        var y = rect.Y + rect.Height * 0.06f;
        var w = rect.Width * 0.72f;
        var h = rect.Height * 0.88f;
        var fold = w * 0.34f;
        var r = Math.Max(2f, w * 0.11f);

        using var page = new GraphicsPath();
        page.StartFigure();
        page.AddArc(x, y, r * 2, r * 2, 180, 90);
        page.AddLine(x + r, y, x + w - fold, y);
        page.AddLine(x + w - fold, y, x + w, y + fold);
        page.AddLine(x + w, y + fold, x + w, y + h - r);
        page.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
        page.AddLine(x + w - r, y + h, x + r, y + h);
        page.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
        page.AddLine(x, y + h - r, x, y + r);
        page.CloseFigure();

        using (var fill = new SolidBrush(dimmed ? Color.FromArgb(248, 250, 253) : Color.White))
            g.FillPath(fill, page);
        using (var pen = new Pen(dimmed ? Theme.Border : Theme.BorderStrong, Math.Max(1f, rect.Width * 0.055f)))
            g.DrawPath(pen, page);

        using (var foldPath = new GraphicsPath())
        {
            foldPath.AddPolygon(new[]
            {
                new PointF(x + w - fold, y + 0.5f),
                new PointF(x + w - fold, y + fold - r * 0.3f),
                new PointF(x + w - r * 0.3f, y + fold),
                new PointF(x + w - 0.5f, y + fold)
            });
            using var foldBrush = new SolidBrush(dimmed ? Theme.Border : Color.FromArgb(230, 237, 247));
            g.FillPath(foldBrush, foldPath);
        }

        var barRect = new RectangleF(x + w * 0.16f, y + h * 0.55f, w * 0.56f, Math.Max(2.5f, h * 0.14f));
        Theme.FillRounded(g, barRect, barRect.Height / 2f, accent);
        var lineRect = new RectangleF(barRect.X, barRect.Y - h * 0.15f, w * 0.68f, Math.Max(1.1f, h * 0.055f));
        Theme.FillRounded(g, lineRect, lineRect.Height / 2f, dimmed ? Theme.Border : Color.FromArgb(207, 218, 233));
    }

    public static Color CategoryColor(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return extension switch
        {
            ".mp4" or ".mkv" or ".mov" or ".avi" or ".wmv" or ".webm" or ".m4v" or ".mpg" or ".mpeg" => Color.FromArgb(124, 92, 252),
            ".iso" or ".img" or ".vhd" or ".vhdx" or ".vmdk" or ".wim" or ".esd" or ".vdi" or ".dmp" => Color.FromArgb(37, 99, 235),
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".bz2" or ".xz" or ".cab" or ".zst" => Color.FromArgb(217, 139, 18),
            ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp" or ".bmp" or ".svg" or ".ico" or ".heic" or ".psd" => Color.FromArgb(13, 159, 154),
            ".mp3" or ".wav" or ".flac" or ".aac" or ".m4a" or ".ogg" or ".wma" or ".opus" => Color.FromArgb(219, 75, 140),
            ".exe" or ".dll" or ".sys" or ".com" or ".msix" or ".appx" or ".msi" or ".bat" or ".cmd" or ".ps1" => Color.FromArgb(224, 82, 92),
            ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".md" or ".csv" or ".json" or ".xml" => Color.FromArgb(100, 116, 139),
            _ => Color.FromArgb(124, 146, 177)
        };
    }

    public static void DrawEntryIcon(Graphics g, RectangleF rect, bool isDirectory, string name, bool dimmed, bool reparse = false)
    {
        if (isDirectory)
            DrawFolder(g, rect, dimmed);
        else
            DrawFile(g, rect, name, dimmed);

        if (reparse)
        {
            var badge = new RectangleF(rect.Right - rect.Width * 0.42f, rect.Bottom - rect.Height * 0.42f, rect.Width * 0.46f, rect.Height * 0.46f);
            using var brush = new SolidBrush(Theme.Amber);
            g.FillEllipse(brush, badge);
            using var pen = new Pen(Color.White, Math.Max(1f, rect.Width * 0.055f));
            using var link = new GraphicsPath();
            link.AddArc(badge.X + badge.Width * 0.18f, badge.Y + badge.Height * 0.30f, badge.Width * 0.36f, badge.Height * 0.42f, 40, 230);
            link.AddArc(badge.X + badge.Width * 0.46f, badge.Y + badge.Height * 0.30f, badge.Width * 0.36f, badge.Height * 0.42f, 220, 230);
            g.DrawPath(pen, link);
        }
    }

    public static void DrawNoticeBadge(Graphics g, RectangleF rect, bool info)
    {
        var color = info ? Theme.Accent : Theme.Amber;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, rect);
        var mark = info ? "i" : "!";
        var font = new Font(Theme.DisplayFamily, Math.Max(7.5f, rect.Height * 0.68f * 72f / Math.Max(1, g.DpiY)), FontStyle.Bold, GraphicsUnit.Point);
        try
        {
            Theme.DrawCenter(g, mark, font, Color.White, rect);
        }
        finally
        {
            font.Dispose();
        }
    }

    public static void DrawCheckBadge(Graphics g, RectangleF rect, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, rect);
        using var pen = new Pen(Color.White, Math.Max(1.6f, rect.Width * 0.11f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        var points = new[]
        {
            new PointF(rect.X + rect.Width * 0.27f, rect.Y + rect.Height * 0.52f),
            new PointF(rect.X + rect.Width * 0.44f, rect.Y + rect.Height * 0.68f),
            new PointF(rect.X + rect.Width * 0.74f, rect.Y + rect.Height * 0.34f)
        };
        g.DrawLines(pen, points);
    }

    public static void DrawChevron(Graphics g, RectangleF rect, Color color, bool right = true)
    {
        using var pen = new Pen(color, Math.Max(1.4f, rect.Width * 0.12f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        if (right)
        {
            g.DrawLines(pen,
            [
                new PointF(rect.X + rect.Width * 0.36f, rect.Y + rect.Height * 0.22f),
                new PointF(rect.X + rect.Width * 0.66f, rect.Y + rect.Height * 0.5f),
                new PointF(rect.X + rect.Width * 0.36f, rect.Y + rect.Height * 0.78f)
            ]);
        }
        else
        {
            g.DrawLines(pen,
            [
                new PointF(rect.X + rect.Width * 0.64f, rect.Y + rect.Height * 0.22f),
                new PointF(rect.X + rect.Width * 0.34f, rect.Y + rect.Height * 0.5f),
                new PointF(rect.X + rect.Width * 0.64f, rect.Y + rect.Height * 0.78f)
            ]);
        }
    }

    public static void DrawSortGlyph(Graphics g, RectangleF rect, Color color, bool descending = true)
    {
        using var pen = new Pen(color, Math.Max(1.3f, rect.Width * 0.1f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        if (descending)
        {
            g.DrawLine(pen, rect.X + rect.Width * 0.5f, rect.Y + rect.Height * 0.2f, rect.X + rect.Width * 0.5f, rect.Y + rect.Height * 0.8f);
            g.DrawLines(pen,
            [
                new PointF(rect.X + rect.Width * 0.28f, rect.Y + rect.Height * 0.58f),
                new PointF(rect.X + rect.Width * 0.5f, rect.Y + rect.Height * 0.82f),
                new PointF(rect.X + rect.Width * 0.72f, rect.Y + rect.Height * 0.58f)
            ]);
        }
    }
}
