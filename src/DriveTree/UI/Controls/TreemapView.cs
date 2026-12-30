using System.Drawing.Drawing2D;
using DriveTree.Core.Analysis;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>Squarified treemap of the current folder's immediate children, with top-tile overflow aggregation.</summary>
internal sealed class TreemapView : BufferedControl
{
    private const int MaxDirectTiles = 40;

    private sealed class Tile
    {
        public required string Name { get; init; }
        public required double Size { get; init; }
        public required double Share { get; init; }
        public required Color Color { get; init; }
        public EntryView? Entry { get; init; }
    }

    private readonly ToolTip _toolTip = new() { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 9000 };
    private readonly List<(Tile Tile, RectangleF Rect)> _hits = [];
    private List<Tile> _tiles = [];
    private EntryView? _selected;
    private Tile? _hoverTile;
    private string _scopeName = string.Empty;
    private string _metricText = "디스크 사용";
    private bool _disposed;

    public TreemapView()
    {
        TabStop = true;
        AccessibleName = "공간 분포 트리맵";
        AccessibleDescription = "현재 폴더의 하위 항목을 크기 비율에 따라 타일로 보여 줍니다.";
        SetStyle(ControlStyles.Selectable, true);
    }

    public event Action<EntryView>? SelectionChanged;

    public event Action<EntryView>? EntryActivated;

    public void SetData(IReadOnlyList<EntryView> items, SizeMetric metric, string scopeName)
    {
        _scopeName = scopeName;
        _metricText = metric == SizeMetric.Allocated ? "디스크 사용" : "파일 크기";
        _selected = null;
        _hoverTile = null;
        _toolTip.SetToolTip(this, string.Empty);
        _hits.Clear();

        var positive = new List<(EntryView Entry, long Size)>();
        var total = 0.0;
        foreach (var entry in items)
        {
            var size = entry.GetSize(metric);
            if (size <= 0)
                continue;
            positive.Add((entry, size));
            total += size;
        }
        positive.Sort((a, b) => b.Size.CompareTo(a.Size));

        var tiles = new List<Tile>();
        var direct = Math.Min(MaxDirectTiles, positive.Count);
        for (var i = 0; i < direct; i++)
        {
            var (entry, size) = positive[i];
            tiles.Add(new Tile
            {
                Name = entry.Name,
                Size = size,
                Share = total > 0 ? size / total : 0,
                Color = Theme.ColorForIndex(i),
                Entry = entry
            });
        }

        if (positive.Count > direct)
        {
            if (positive.Count == direct + 1)
            {
                var (entry, size) = positive[^1];
                tiles.Add(new Tile
                {
                    Name = entry.Name,
                    Size = size,
                    Share = total > 0 ? size / total : 0,
                    Color = Theme.ColorForIndex(direct),
                    Entry = entry
                });
            }
            else
            {
                var remainder = 0.0;
                for (var i = direct; i < positive.Count; i++)
                    remainder += positive[i].Size;
                tiles.Add(new Tile
                {
                    Name = $"기타 {positive.Count - direct:N0}개",
                    Size = remainder,
                    Share = total > 0 ? remainder / total : 0,
                    Color = Color.FromArgb(148, 163, 184),
                    Entry = null
                });
            }
        }

        _tiles = tiles;
        Invalidate();
    }

    public void SetSelected(EntryView? entry)
    {
        if (ReferenceEquals(_selected, entry))
            return;
        _selected = entry;
        Invalidate();
    }

    public void Clear()
    {
        _tiles = [];
        _selected = null;
        _hits.Clear();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        var pad = S(20);
        _hits.Clear();
        Theme.DrawLeft(g, "공간 분포", Theme.SectionTitleFont, Theme.Ink, new RectangleF(pad, S(14), Width - pad * 2, S(26)));

        var subtitle = string.IsNullOrEmpty(_scopeName)
            ? $"{_metricText} 기준"
            : $"{_scopeName} 바로 아래 항목  ·  {_metricText} 기준";
        Theme.DrawLeft(g, subtitle, Theme.SmallFont, Theme.Muted, new RectangleF(pad, S(43), Width - pad * 2, S(20)));

        var top = S(73);
        var area = new RectangleF(pad, top, Width - pad * 2, Height - top - S(16));
        if (area.Width < S(40) || area.Height < S(40))
            return;

        if (_tiles.Count == 0)
        {
            DrawEmpty(g, area);
            return;
        }

        var weights = new double[_tiles.Count];
        for (var i = 0; i < _tiles.Count; i++)
            weights[i] = _tiles[i].Size;
        var rects = TreemapLayout.Compute(weights, area.X, area.Y, area.Width, area.Height);
        var gap = S(2.5f);

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            var raw = rects[i];
            var rect = new RectangleF(
                (float)raw.X + gap / 2f,
                (float)raw.Y + gap / 2f,
                (float)raw.Width - gap,
                (float)raw.Height - gap);
            if (rect.Width < S(2) || rect.Height < S(2))
                continue;

            var selected = tile.Entry is not null && ReferenceEquals(tile.Entry, _selected);
            var hovered = ReferenceEquals(tile, _hoverTile);
            var fill = tile.Color;
            if (hovered)
                fill = Theme.Blend(fill, Color.White, 0.14);
            else if (selected)
                fill = Theme.Blend(fill, Color.White, 0.08);

            var radius = Math.Max(0f, Math.Min(S(7), Math.Min(rect.Width, rect.Height) * 0.18f));
            Theme.FillRounded(g, rect, radius, fill);

            if (selected)
            {
                var borderRect = RectangleF.Inflate(rect, -S(0.8f), -S(0.8f));
                using var borderPath = Theme.RoundedRect(borderRect, Math.Max(0, radius - S(0.5f)));
                using var borderPen = new Pen(Color.White, Math.Max(1.5f, S(2f)));
                g.DrawPath(borderPen, borderPath);
            }
            else if (hovered)
            {
                var borderRect = RectangleF.Inflate(rect, -S(0.6f), -S(0.6f));
                using var borderPath = Theme.RoundedRect(borderRect, Math.Max(0, radius - S(0.5f)));
                using var borderPen = new Pen(Color.FromArgb(100, 255, 255, 255), Math.Max(1f, S(1.2f)));
                g.DrawPath(borderPen, borderPath);
            }

            if (rect.Width > S(54) && rect.Height > S(28))
            {
                var textPad = S(8);
                var nameRect = new RectangleF(rect.X + textPad, rect.Y + (rect.Height > S(48) ? S(6) : (rect.Height - S(18)) / 2f), rect.Width - textPad * 2, S(20));
                if (nameRect.Width > S(18))
                    Theme.DrawText(g, tile.Name, Theme.ButtonSmallFont, Color.White, nameRect, Theme.TopLeftEllipsis);
                if (rect.Height > S(52) && rect.Width > S(86))
                {
                    var detail = $"{ByteSize.Format((long)tile.Size)}  ·  {ByteSize.FormatShare(tile.Share)}";
                    Theme.DrawLeft(g, detail, Theme.TinyFont, Color.FromArgb(224, 255, 255, 255),
                        new RectangleF(rect.X + textPad, rect.Y + S(27), rect.Width - textPad * 2, S(18)));
                }
            }

            _hits.Add((tile, rect));
        }

        if (Focused && ShowFocusCues)
        {
            using var focusPath = Theme.RoundedRect(RectangleF.Inflate(CardBounds, -S(3), -S(3)), S(15));
            using var focusPen = new Pen(Theme.Alpha(Theme.Accent, 150), 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, focusPath);
        }
    }

    private void DrawEmpty(Graphics g, RectangleF area)
    {
        var centerX = area.X + area.Width / 2f;
        var centerY = area.Y + area.Height / 2f;
        var mutedTiles = new[]
        {
            (new RectangleF(centerX - S(46), centerY - S(44), S(52), S(36)), Theme.LightColorForIndex(0)),
            (new RectangleF(centerX + S(9), centerY - S(44), S(37), S(20)), Theme.LightColorForIndex(1)),
            (new RectangleF(centerX + S(9), centerY - S(20), S(18), S(25)), Theme.LightColorForIndex(3)),
            (new RectangleF(centerX + S(31), centerY - S(20), S(15), S(10)), Theme.LightColorForIndex(4)),
            (new RectangleF(centerX - S(46), centerY - S(4), S(52), S(15)), Theme.LightColorForIndex(5)),
            (new RectangleF(centerX + S(9), centerY - S(6), S(37), S(17)), Theme.LightColorForIndex(2))
        };
        foreach (var (rect, color) in mutedTiles)
            Theme.FillRounded(g, rect, S(4), color);

        var textTop = centerY + S(30);
        Theme.DrawCenter(g, "표시할 공간 분포가 없습니다", Theme.SubheadingFont, Theme.InkSecondary,
            new RectangleF(area.X, textTop, area.Width, S(24)));
        Theme.DrawCenter(g, "크기가 0보다 큰 항목이 있어야 타일이 그려집니다.", Theme.SmallFont, Theme.Muted,
            new RectangleF(area.X, textTop + S(24), area.Width, S(20)));
    }

    private Tile? HitTest(Point point)
    {
        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (_hits[i].Rect.Contains(point))
                return _hits[i].Tile;
        }
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var tile = HitTest(e.Location);
        if (ReferenceEquals(tile, _hoverTile))
            return;

        _hoverTile = tile;
        if (tile is null)
        {
            _toolTip.SetToolTip(this, string.Empty);
            Cursor = Cursors.Default;
        }
        else
        {
            var tip = $"{tile.Name}\n{ByteSize.Format((long)tile.Size)} · {ByteSize.FormatShare(tile.Share)}";
            if (tile.Entry is not null)
            {
                tip += tile.Entry.IsDirectory
                    ? "\n두 번 클릭하면 폴더로 들어갑니다."
                    : "\n두 번 클릭하면 탐색기에서 파일 위치를 엽니다.";
                if (!string.IsNullOrEmpty(tile.Entry.Note))
                    tip += "\n" + tile.Entry.Note;
                Cursor = Cursors.Hand;
            }
            else
            {
                tip += "\n나머지 항목의 합계입니다.";
                Cursor = Cursors.Default;
            }
            _toolTip.SetToolTip(this, tip);
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverTile is not null)
        {
            _hoverTile = null;
            _toolTip.SetToolTip(this, string.Empty);
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Focus();
        var tile = HitTest(e.Location);
        if (tile?.Entry is not null)
            SelectionChanged?.Invoke(tile.Entry);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left)
            return;
        var tile = HitTest(e.Location);
        if (tile?.Entry is not null)
            EntryActivated?.Invoke(tile.Entry);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    public void SetSelectedEntrySilently(EntryView? entry)
    {
        SetSelected(entry);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
