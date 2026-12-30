using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>
/// Owner-drawn folder listing with a breadcrumb, virtualized rows, proportional usage bars and
/// keyboard navigation. It deliberately exposes a small event surface to the main window.
/// </summary>
internal sealed class FolderExplorer : BufferedControl
{
    private readonly VScrollBar _scrollBar;
    private readonly ToolTip _toolTip = new() { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 9000 };
    private readonly List<(RectangleF Bounds, DirNode Node)> _breadcrumbHits = [];

    private DirNode? _folder;
    private List<EntryView> _items = [];
    private SizeMetric _metric = SizeMetric.Allocated;
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;
    private int _scrollRow;
    private bool _settingScroll;
    private bool _metricHover;
    private bool _disposed;
    private string _tooltipText = string.Empty;

    private float _rowHeight;
    private float _rowsTop;
    private float _rowsBottom;
    private float _contentRight;
    private int _visibleRows = 1;
    private RectangleF _metricPillRect;

    public FolderExplorer()
    {
        TabStop = true;
        Cursor = Cursors.Default;
        AccessibleName = "폴더 목록";
        AccessibleDescription = "폴더와 파일을 크기순으로 보여 줍니다. 방향키로 이동하고 Enter로 엽니다.";
        SetStyle(ControlStyles.Selectable, true);

        _scrollBar = new VScrollBar
        {
            Visible = false,
            TabStop = false,
            Minimum = 0,
            SmallChange = 1,
            LargeChange = 1
        };
        _scrollBar.Scroll += (_, _) =>
        {
            if (_settingScroll)
                return;
            _scrollRow = _scrollBar.Value;
            Invalidate();
        };
        Controls.Add(_scrollBar);
        UpdateMetrics();
    }

    public event Action<EntryView?>? SelectionChanged;

    public event Action<EntryView>? EntryActivated;

    public event Action<DirNode>? NavigateRequested;

    public event Action<EntryView?, Point>? ContextRequested;

    public event Action? MetricToggleRequested;

    public DirNode? Folder => _folder;

    public SizeMetric Metric => _metric;

    public EntryView? SelectedEntry =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

    public void SetData(DirNode folder, IReadOnlyList<EntryView> items, SizeMetric metric)
    {
        _folder = folder;
        _items = items as List<EntryView> ?? [.. items];
        _metric = metric;
        _selectedIndex = -1;
        _hoverIndex = -1;
        _scrollRow = 0;
        _breadcrumbHits.Clear();
        _tooltipText = string.Empty;
        _toolTip.SetToolTip(this, string.Empty);
        UpdateMetrics();
        UpdateScrollBar();
        UpdateMetrics();
        Invalidate();
    }

    public void SelectEntry(EntryView? entry, bool ensureVisible = true, bool raiseEvent = true)
    {
        int index;
        if (entry is null)
        {
            index = -1;
        }
        else
        {
            index = _items.IndexOf(entry);
            if (index < 0)
                return;
        }

        if (index == _selectedIndex)
        {
            if (index >= 0 && ensureVisible)
            {
                EnsureVisible(index);
                Invalidate();
            }
            return;
        }

        _selectedIndex = index;
        if (index >= 0 && ensureVisible)
            EnsureVisible(index);
        UpdateScrollBar();
        Invalidate();
        if (raiseEvent)
            SelectionChanged?.Invoke(SelectedEntry);
    }

    public void RefreshFromDisk() => Invalidate();

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateMetrics();
        UpdateScrollBar();
        UpdateMetrics();
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateMetrics();
        UpdateScrollBar();
        UpdateMetrics();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        UpdateMetrics();
        UpdateScrollBar();
        UpdateMetrics();

        if (_folder is null || Width < S(220) || Height < S(160))
            return;

        var pad = S(20);
        _breadcrumbHits.Clear();
        var title = BuildTitle(_folder);

        // Title row
        var titleIcon = new RectangleF(pad, S(17), S(22), S(22));
        IconPainter.DrawFolder(g, titleIcon, _folder.IsReparsePoint);
        var pillText = _metric == SizeMetric.Allocated ? "기준: 디스크 사용 ▾" : "기준: 파일 크기 ▾";
        var pillWidth = Math.Max(S(126), Theme.MeasureTextWidth(pillText, Theme.ButtonSmallFont) + S(24));
        _metricPillRect = new RectangleF(_contentRight - pillWidth, S(14), pillWidth, S(28));
        var titleRect = new RectangleF(titleIcon.Right + S(8), S(14), Math.Max(0, _metricPillRect.X - titleIcon.Right - S(18)), S(28));
        Theme.DrawLeft(g, title, Theme.TitleFont, Theme.Ink, titleRect);

        Theme.DrawRounded(g, _metricPillRect, S(9), _metricHover ? Theme.AccentSoft : Color.White,
            _metricHover || Focused ? Theme.Accent : Theme.BorderStrong, 1f);
        Theme.DrawCenter(g, pillText, Theme.ButtonSmallFont, _metricHover ? Theme.AccentDark : Theme.InkSecondary, _metricPillRect);

        // Summary row
        var summary = $"하위 폴더 {_folder.TotalDirectories:N0}  ·  파일 {_folder.TotalFiles:N0}  ·  {ByteSize.Format(_folder.GetSize(_metric))}";
        var sortText = "큰 항목부터";
        var sortWidth = Theme.MeasureTextWidth(sortText, Theme.TinyFont) + S(18);
        Theme.DrawLeft(g, summary, Theme.SmallFont, Theme.Muted, new RectangleF(pad, S(47), Math.Max(0, _contentRight - pad - sortWidth - S(10)), S(20)));
        var sortRect = new RectangleF(_contentRight - sortWidth, S(47), sortWidth - S(14), S(20));
        Theme.DrawRight(g, sortText, Theme.TinyFont, Theme.Subtle, sortRect);
        IconPainter.DrawSortGlyph(g, new RectangleF(_contentRight - S(13), S(51), S(13), S(13)), Theme.Subtle);

        DrawBreadcrumb(g, pad);

        // Column headers and shared column geometry
        var columns = ComputeColumns(pad);
        Theme.DrawLeft(g, "이름", Theme.TinyFont, Theme.Subtle, new RectangleF(columns.NameX, S(108), Math.Max(0, columns.BarX - columns.NameX - S(8)), S(22)));
        Theme.DrawLeft(g, "비중", Theme.TinyFont, Theme.Subtle, new RectangleF(columns.BarX, S(108), columns.BarWidth, S(22)));
        Theme.DrawRight(g, "크기", Theme.TinyFont, Theme.Subtle, new RectangleF(columns.SizeX, S(108), columns.SizeWidth, S(22)));
        Theme.DrawRight(g, "비율", Theme.TinyFont, Theme.Subtle, new RectangleF(columns.PercentX, S(108), columns.PercentWidth, S(22)));

        if (_items.Count == 0)
        {
            DrawEmptyState(g);
            return;
        }

        _rowHeight = S(44);
        _rowsTop = S(134);
        _rowsBottom = Height - S(12);
        var listHeight = Math.Max(0, _rowsBottom - _rowsTop);
        g.SetClip(new RectangleF(0, _rowsTop, Width, listHeight));
        var lastRow = Math.Min(_items.Count - 1, _scrollRow + _visibleRows);
        for (var i = Math.Max(0, _scrollRow); i <= lastRow; i++)
        {
            var rowTop = _rowsTop + (i - _scrollRow) * _rowHeight;
            DrawRow(g, _items[i], i, rowTop, pad, columns);
        }
        g.ResetClip();

        if (Focused && ShowFocusCues)
        {
            using var focusPath = Theme.RoundedRect(RectangleF.Inflate(CardBounds, -S(3), -S(3)), S(15));
            using var focusPen = new Pen(Theme.Alpha(Theme.Accent, 150), 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, focusPath);
        }
    }

    private void DrawBreadcrumb(Graphics g, float pad)
    {
        if (_folder is null)
            return;

        var chain = new List<DirNode>();
        for (var node = _folder; node is not null; node = node.Parent)
            chain.Add(node);
        chain.Reverse();

        var labels = new List<(DirNode Node, string Label, float Width)>(chain.Count);
        foreach (var node in chain)
        {
            var label = node.Parent is null && PathUtil.IsDriveRoot(node.RootPath)
                ? PathUtil.GetDriveLetter(node.RootPath) + ":"
                : node.Name;
            if (string.IsNullOrEmpty(label))
                label = node.Parent is null ? "루트" : "(이름 없음)";
            labels.Add((node, label, Theme.MeasureTextWidth(label, Theme.SmallFont)));
        }

        const float separatorWidth = 16f;
        var available = _contentRight - pad;
        var total = 0f;
        foreach (var label in labels)
            total += label.Width + S(separatorWidth);
        total -= S(separatorWidth);

        var visible = new List<(DirNode? Node, string Label, bool Ellipsis, float Width)>();
        if (total <= available)
        {
            foreach (var label in labels)
                visible.Add((label.Node, label.Label, false, label.Width));
        }
        else
        {
            var ellipsisWidth = S(20);
            visible.Add((labels[0].Node, labels[0].Label, false, labels[0].Width));
            visible.Add((null, "…", true, ellipsisWidth));
            var used = labels[0].Width + ellipsisWidth + S(separatorWidth) * 2;
            var tail = new List<(DirNode Node, string Label, float Width)>();
            for (var i = labels.Count - 1; i >= 1; i--)
            {
                var needed = labels[i].Width + S(separatorWidth);
                if (used + needed > available && tail.Count > 0)
                    break;
                tail.Insert(0, labels[i]);
                used += needed;
            }
            foreach (var item in tail)
                visible.Add((item.Node, item.Label, false, item.Width));
        }

        var x = pad;
        var top = S(75);
        var height = S(24);
        for (var i = 0; i < visible.Count; i++)
        {
            var item = visible[i];
            if (i > 0)
            {
                IconPainter.DrawChevron(g, new RectangleF(x, top + S(5), S(13), S(13)), Theme.Subtle);
                x += S(separatorWidth);
            }

            var rect = new RectangleF(x, top, item.Width + S(4), height);
            var isCurrent = i == visible.Count - 1;
            if (item.Ellipsis)
            {
                Theme.DrawLeft(g, "…", Theme.SmallFont, Theme.Subtle, rect);
            }
            else if (item.Node is not null)
            {
                if (isCurrent)
                {
                    Theme.DrawLeft(g, item.Label, Theme.SmallFont, Theme.Ink, rect);
                }
                else
                {
                    Theme.DrawLeft(g, item.Label, Theme.SmallFont, Theme.Accent, rect);
                    _breadcrumbHits.Add((new RectangleF(x - S(2), top - S(2), item.Width + S(8), height + S(4)), item.Node));
                }
            }
            x += item.Width + S(4);
        }
    }

    private (float NameX, float BarX, float BarWidth, float SizeX, float SizeWidth, float PercentX, float PercentWidth) ComputeColumns(float pad)
    {
        var percentWidth = S(58);
        var sizeWidth = S(94);
        var gap = S(12);
        var barWidth = Math.Clamp((_contentRight - pad) * 0.16f, S(64), S(150));
        var percentX = _contentRight - percentWidth;
        var sizeX = percentX - gap - sizeWidth;
        var barX = sizeX - gap - barWidth;
        var nameX = pad + S(38);
        return (nameX, barX, barWidth, sizeX, sizeWidth, percentX, percentWidth);
    }

    private void DrawRow(Graphics g, EntryView entry, int index, float rowTop, float pad, (float NameX, float BarX, float BarWidth, float SizeX, float SizeWidth, float PercentX, float PercentWidth) columns)
    {
        var selected = index == _selectedIndex;
        var hovered = index == _hoverIndex;
        var rowHeight = _rowHeight;
        var rowRect = new RectangleF(pad - S(8), rowTop + S(2), _contentRight - pad + S(12), rowHeight - S(4));
        if (selected)
            Theme.FillRounded(g, rowRect, S(11), Theme.AccentSoft);
        else if (hovered)
            Theme.FillRounded(g, rowRect, S(11), Theme.SurfaceSoft);

        if (selected)
        {
            var bar = new RectangleF(rowRect.X + S(3), rowRect.Y + S(10), S(3), rowRect.Height - S(20));
            Theme.FillRounded(g, bar, S(1.5f), Theme.Accent);
        }

        var iconSize = S(22);
        var iconRect = new RectangleF(pad + S(2), rowTop + (rowHeight - iconSize) / 2f, iconSize, iconSize);
        var dimmed = entry.IsHardLinkAlias || entry.IsReparsePoint || entry.IsSynthetic;
        IconPainter.DrawEntryIcon(g, iconRect, entry.IsDirectory, entry.Name, dimmed, entry.IsReparsePoint);

        var nameRect = new RectangleF(columns.NameX, rowTop, Math.Max(0, columns.BarX - columns.NameX - S(10)), rowHeight);
        var nameColor = selected ? Theme.Ink : dimmed ? Theme.Muted : Theme.InkSecondary;
        Theme.DrawLeft(g, entry.Name, Theme.BodyFont, nameColor, nameRect);

        // Usage bar
        var barHeight = S(7);
        var barTop = rowTop + (rowHeight - barHeight) / 2f;
        var trackRect = new RectangleF(columns.BarX, barTop, columns.BarWidth, barHeight);
        Theme.FillRounded(g, trackRect, barHeight / 2f, Theme.Track);
        var share = Math.Clamp(entry.Share, 0, 1);
        if (share > 0)
        {
            var fillWidth = Math.Max(S(3), columns.BarWidth * (float)share);
            fillWidth = Math.Min(columns.BarWidth, fillWidth);
            var fillColor = entry.IsDirectory ? Theme.Accent : dimmed ? Theme.Subtle : Theme.Teal;
            Theme.FillRounded(g, new RectangleF(columns.BarX, barTop, fillWidth, barHeight), barHeight / 2f, fillColor);
        }

        var sizeText = ByteSize.Format(entry.GetSize(_metric));
        Theme.DrawRight(g, sizeText, Theme.SmallFont, selected ? Theme.Ink : Theme.InkSecondary,
            new RectangleF(columns.SizeX, rowTop, columns.SizeWidth, rowHeight));
        Theme.DrawRight(g, ByteSize.FormatShare(entry.Share), Theme.TinyFont, Theme.Muted,
            new RectangleF(columns.PercentX, rowTop, columns.PercentWidth, rowHeight));
    }

    private void DrawEmptyState(Graphics g)
    {
        if (_folder is null)
            return;

        var top = S(134);
        var bottom = Height - S(12);
        var centerY = (top + bottom) / 2f;

        string title;
        string description;
        if (_folder is { IsSynthetic: true })
        {
            title = "연결 정보가 없는 항목입니다";
            description = "NTFS 부모 참조를 확인하지 못한 파일이 이 가상 폴더에 모입니다.";
        }
        else if (_folder is { IsReparsePoint: true })
        {
            title = "재분석 지점 내부는 검사하지 않았습니다";
            description = "정션·심볼릭 링크는 중복 계산을 막기 위해 펼치지 않습니다. 탐색기에서 열어 확인할 수 있습니다.";
        }
        else
        {
            title = "폴더가 비어 있습니다";
            description = "이 폴더에는 하위 폴더나 파일이 없습니다.";
        }

        var iconBox = S(64);
        var iconRect = new RectangleF((Width - iconBox) / 2f, centerY - S(92), iconBox, iconBox);
        Theme.FillRounded(g, iconRect, S(20), Theme.AccentSoft);
        var folderRect = new RectangleF(iconRect.X + S(17), iconRect.Y + S(18), S(30), S(28));
        IconPainter.DrawFolder(g, folderRect, _folder.IsReparsePoint || _folder.IsSynthetic);

        Theme.DrawCenter(g, title, Theme.SubheadingFont, Theme.Ink,
            new RectangleF(S(24), centerY - S(16), Width - S(48), S(26)));
        var descWidth = Math.Min(S(420), Width - S(64));
        Theme.DrawText(g, description, Theme.SmallFont, Theme.Muted,
            new RectangleF((Width - descWidth) / 2f, centerY + S(14), descWidth, S(48)), Theme.WrapCenter);
    }

    private static string BuildTitle(DirNode folder)
    {
        if (folder.Parent is null && PathUtil.IsDriveRoot(folder.RootPath))
            return PathUtil.GetDriveLetter(folder.RootPath) + ":";
        return string.IsNullOrEmpty(folder.Name) ? "(이름 없음)" : folder.Name;
    }

    private void UpdateMetrics()
    {
        if (Width <= 0 || Height <= 0)
            return;

        _rowHeight = S(44);
        _rowsTop = S(134);
        _rowsBottom = Height - S(12);
        var listHeight = Math.Max(S(44), _rowsBottom - _rowsTop);
        _visibleRows = Math.Max(1, (int)Math.Floor(listHeight / _rowHeight));

        if (_scrollBar is not null)
        {
            var scrollTop = (int)_rowsTop;
            var scrollHeight = Math.Max(0, (int)(_rowsBottom - _rowsTop));
            _scrollBar.SetBounds((int)Math.Round(Width - S(18) - _scrollBar.Width), scrollTop, _scrollBar.Width, scrollHeight);
        }

        _contentRight = Width - S(20) - (_scrollBar is { Visible: true } ? _scrollBar.Width + S(6) : 0);
    }

    private void UpdateScrollBar()
    {
        if (_scrollBar is null)
            return;

        var maxScroll = Math.Max(0, _items.Count - _visibleRows);
        _scrollRow = Math.Clamp(_scrollRow, 0, maxScroll);
        var shouldShow = _items.Count > _visibleRows;
        _settingScroll = true;
        try
        {
            _scrollBar.Visible = shouldShow;
            _scrollBar.Minimum = 0;
            _scrollBar.Maximum = Math.Max(0, _items.Count - 1);
            _scrollBar.LargeChange = Math.Max(1, _visibleRows);
            _scrollBar.SmallChange = 1;
            _scrollBar.Value = Math.Min(_scrollBar.Maximum, _scrollRow);
        }
        finally
        {
            _settingScroll = false;
        }
    }

    private void EnsureVisible(int index)
    {
        var maxScroll = Math.Max(0, _items.Count - _visibleRows);
        if (index < _scrollRow)
            _scrollRow = index;
        else if (index >= _scrollRow + _visibleRows)
            _scrollRow = index - _visibleRows + 1;
        _scrollRow = Math.Clamp(_scrollRow, 0, maxScroll);
        UpdateScrollBar();
    }

    private void ScrollBy(int rows)
    {
        if (_items.Count <= _visibleRows)
            return;
        var maxScroll = Math.Max(0, _items.Count - _visibleRows);
        _scrollRow = Math.Clamp(_scrollRow + rows, 0, maxScroll);
        UpdateScrollBar();
        _hoverIndex = -1;
        Invalidate();
    }

    private int HitTestRow(Point point)
    {
        if (_items.Count == 0 || point.Y < _rowsTop || point.Y >= _rowsBottom)
            return -1;
        var index = _scrollRow + (int)Math.Floor((point.Y - _rowsTop) / _rowHeight);
        if (index < 0 || index >= _items.Count)
            return -1;
        return index;
    }

    private DirNode? HitTestBreadcrumb(Point point)
    {
        for (var i = _breadcrumbHits.Count - 1; i >= 0; i--)
        {
            if (_breadcrumbHits[i].Bounds.Contains(point))
                return _breadcrumbHits[i].Node;
        }
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var metricHover = _metricPillRect.Contains(e.Location);
        if (metricHover != _metricHover)
        {
            _metricHover = metricHover;
            Invalidate();
        }

        var breadcrumb = HitTestBreadcrumb(e.Location);
        var row = _rowsTop > 0 && e.Y >= _rowsTop ? HitTestRow(e.Location) : -1;
        if (row != _hoverIndex)
        {
            _hoverIndex = row;
            Invalidate();
        }

        Cursor = metricHover || breadcrumb is not null ? Cursors.Hand : Cursors.Default;
        UpdateTooltip(row);
    }

    private void UpdateTooltip(int row)
    {
        var tip = string.Empty;
        if (row >= 0 && row < _items.Count)
        {
            var entry = _items[row];
            tip = $"{entry.Name}\n디스크 사용 {ByteSize.Format(entry.AllocatedSize)} · 파일 크기 {ByteSize.Format(entry.LogicalSize)}";
            if (!string.IsNullOrEmpty(entry.Note))
                tip += "\n" + entry.Note;
            else if (entry.IsDirectory)
                tip += $"\n하위 폴더 {entry.Directory!.TotalDirectories:N0}개 · 파일 {entry.Directory.TotalFiles:N0}개";
        }

        if (tip == _tooltipText)
            return;
        _tooltipText = tip;
        _toolTip.SetToolTip(this, tip);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_metricHover)
        {
            _metricHover = false;
            Invalidate();
        }
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Invalidate();
        }
        Cursor = Cursors.Default;
        _tooltipText = string.Empty;
        _toolTip.SetToolTip(this, string.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        Focus();
        if (_metricPillRect.Contains(e.Location))
        {
            MetricToggleRequested?.Invoke();
            return;
        }

        if (e.Y < _rowsTop)
        {
            var target = HitTestBreadcrumb(e.Location);
            if (target is not null)
                NavigateRequested?.Invoke(target);
            return;
        }

        var index = HitTestRow(e.Location);
        SelectEntry(index >= 0 ? _items[index] : null, ensureVisible: false);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left)
            return;
        if (_metricPillRect.Contains(e.Location))
            return;

        if (e.Y < _rowsTop)
        {
            var target = HitTestBreadcrumb(e.Location);
            if (target is not null)
                NavigateRequested?.Invoke(target);
            return;
        }

        var index = HitTestRow(e.Location);
        if (index >= 0)
            EntryActivated?.Invoke(_items[index]);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Right)
            return;

        EntryView? entry = null;
        if (_rowsTop > 0 && e.Y >= _rowsTop)
        {
            var index = HitTestRow(e.Location);
            if (index >= 0)
            {
                entry = _items[index];
                SelectEntry(entry, ensureVisible: false);
            }
        }
        ContextRequested?.Invoke(entry, PointToScreen(e.Location));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollBy(e.Delta > 0 ? -3 : 3);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_items.Count == 0)
        {
            if (e.KeyCode == Keys.Back && _folder?.Parent is not null)
            {
                NavigateRequested?.Invoke(_folder.Parent);
                e.Handled = true;
            }
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Down:
                SelectEntry(_items[Math.Min(_items.Count - 1, _selectedIndex < 0 ? 0 : _selectedIndex + 1)]);
                e.Handled = true;
                break;
            case Keys.Up:
                SelectEntry(_items[Math.Max(0, _selectedIndex <= 0 ? 0 : _selectedIndex - 1)]);
                e.Handled = true;
                break;
            case Keys.PageDown:
                SelectEntry(_items[Math.Min(_items.Count - 1, (_selectedIndex < 0 ? 0 : _selectedIndex) + _visibleRows)]);
                e.Handled = true;
                break;
            case Keys.PageUp:
                SelectEntry(_items[Math.Max(0, (_selectedIndex < 0 ? 0 : _selectedIndex) - _visibleRows)]);
                e.Handled = true;
                break;
            case Keys.Home:
                SelectEntry(_items[0]);
                e.Handled = true;
                break;
            case Keys.End:
                SelectEntry(_items[^1]);
                e.Handled = true;
                break;
            case Keys.Enter:
                if (SelectedEntry is { } entry)
                    EntryActivated?.Invoke(entry);
                e.Handled = true;
                break;
            case Keys.Back:
                if (_folder?.Parent is not null)
                {
                    NavigateRequested?.Invoke(_folder.Parent);
                    e.Handled = true;
                }
                break;
        }
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown
            ? true
            : base.IsInputKey(keyData);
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
