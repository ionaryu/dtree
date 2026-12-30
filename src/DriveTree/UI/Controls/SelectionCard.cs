using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>Bottom-right detail card for the selected row, or the current folder when nothing is selected.</summary>
internal sealed class SelectionCard : BufferedControl
{
    private readonly RoundedButton _openButton;
    private readonly RoundedButton _navigateButton;

    private EntryView? _entry;
    private DirNode? _folder;
    private ScanResult? _result;
    private SizeMetric _metric = SizeMetric.Allocated;
    private bool _context;
    private bool _disposed;

    public SelectionCard()
    {
        TabStop = false;
        AccessibleName = "선택한 항목 상세";

        _openButton = new RoundedButton
        {
            Text = "탐색기에서 열기",
            Style = ButtonStyle.Secondary,
            FontPointSize = 8.7f,
            CornerRadius = 10,
            TabIndex = 0
        };
        _navigateButton = new RoundedButton
        {
            Text = "폴더로 들어가기",
            Style = ButtonStyle.Soft,
            FontPointSize = 8.7f,
            CornerRadius = 10,
            TabIndex = 1,
            Visible = false
        };
        _openButton.Click += (_, _) => OpenRequested?.Invoke(_context ? null : _entry);
        _navigateButton.Click += (_, _) =>
        {
            if (_entry is not null)
                NavigateRequested?.Invoke(_entry);
        };
        Controls.Add(_openButton);
        Controls.Add(_navigateButton);
    }

    public event Action<EntryView?>? OpenRequested;

    public event Action<EntryView>? NavigateRequested;

    public void ShowFolderContext(DirNode folder, ScanResult result, SizeMetric metric)
    {
        _folder = folder;
        _result = result;
        _metric = metric;
        _entry = null;
        _context = true;
        ApplyButtons();
    }

    public void ShowEntry(EntryView entry, DirNode folder, ScanResult result, SizeMetric metric)
    {
        _folder = folder;
        _result = result;
        _metric = metric;
        _entry = entry;
        _context = false;
        ApplyButtons();
    }

    private void ApplyButtons()
    {
        var canOpen = _context || (_entry?.CanOpenInExplorer ?? false);
        var canNavigate = !_context && _entry is { IsDirectory: true, IsSynthetic: false, IsReparsePoint: false };
        _openButton.Visible = canOpen;
        _openButton.Text = _context || _entry?.IsDirectory == true ? "탐색기에서 열기" : "파일 위치 열기";
        _navigateButton.Visible = canNavigate;
        PerformLayout();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_openButton is null || _navigateButton is null)
            return;

        var height = Si(34);
        var y = Height - Si(47);
        var right = Width - Si(18);
        var gap = Si(8);

        if (_openButton.Visible)
        {
            var width = Math.Max(Si(108), Theme.MeasureTextWidth(_openButton.Text, Theme.ButtonSmallFont) + Si(28));
            _openButton.SetBounds(right - width, y, width, height);
            right = _openButton.Left - gap;
        }

        if (_navigateButton.Visible)
        {
            var width = Math.Max(Si(116), Theme.MeasureTextWidth(_navigateButton.Text, Theme.ButtonSmallFont) + Si(28));
            _navigateButton.SetBounds(right - width, y, width, height);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        if (_folder is null || Height < S(150) || Width < S(260))
            return;

        var pad = S(20);
        var context = _context || _entry is null;
        var entry = _entry;

        Theme.DrawLeft(g, context ? "현재 폴더" : "선택한 항목", Theme.LabelFont, Theme.Muted,
            new RectangleF(pad, S(13), S(160), S(20)));

        // A compact badge explains special rows without taking a separate line.
        string? badge = context
            ? null
            : entry!.IsSynthetic ? "가상 폴더"
            : entry.IsReparsePoint ? "재분석 지점"
            : entry.IsHardLinkAlias ? "하드 링크" : null;
        var nameRight = Width - pad;
        if (!string.IsNullOrEmpty(badge))
        {
            var badgeWidth = Theme.MeasureTextWidth(badge, Theme.TinyFont) + S(18);
            var badgeRect = new RectangleF(Width - pad - badgeWidth, S(12), badgeWidth, S(22));
            Theme.FillRounded(g, badgeRect, S(8), Theme.AmberSoft);
            Theme.DrawCenter(g, badge, Theme.TinyFont, Theme.AmberInk, badgeRect);
            nameRight = badgeRect.X - S(8);
        }

        var iconSize = S(26);
        var iconRect = new RectangleF(pad, S(39), iconSize, iconSize);
        if (context)
            IconPainter.DrawFolder(g, iconRect, _folder.IsReparsePoint || _folder.IsSynthetic);
        else
            IconPainter.DrawEntryIcon(g, iconRect, entry!.IsDirectory, entry.Name, entry.IsHardLinkAlias || entry.IsReparsePoint || entry.IsSynthetic, entry.IsReparsePoint);

        var displayName = context ? FolderDisplayName(_folder) : entry!.Name;
        Theme.DrawLeft(g, displayName, Theme.SectionTitleFont, Theme.Ink,
            new RectangleF(pad + iconSize + S(10), S(31), Math.Max(0, nameRight - (pad + iconSize + S(10))), S(30)));

        var path = context ? _folder.GetFullPath() : entry!.GetFullPath();
        if (!string.IsNullOrEmpty(entry?.Note) && !context)
            path += "  ·  " + entry.Note;
        Theme.DrawLeft(g, path, Theme.SmallFont, Theme.Muted,
            new RectangleF(pad, S(60), Width - pad * 2, S(20)));

        using (var line = new Pen(Theme.Track, 1f))
            g.DrawLine(line, pad, S(87), Width - pad, S(87));

        var logical = context ? _folder.LogicalSize : entry!.LogicalSize;
        var allocated = context ? _folder.AllocatedSize : entry!.AllocatedSize;
        double share;
        if (context)
        {
            var total = _result?.Root.GetSize(_metric) ?? 0;
            share = total > 0 ? _folder.GetSize(_metric) / (double)total : 0;
        }
        else
        {
            share = entry!.Share;
        }

        var columns = new (string Label, string Value, Color ValueColor)[]
        {
            ("파일 크기", ByteSize.Format(logical), Theme.Ink),
            ("디스크 사용", ByteSize.Format(allocated), Theme.Ink),
            (context ? "검사 합계 비중" : "현재 폴더 비중", ByteSize.FormatShare(share), Theme.AccentDark)
        };
        var columnWidth = (Width - pad * 2) / 3f;
        for (var i = 0; i < columns.Length; i++)
        {
            var x = pad + columnWidth * i;
            if (i > 0)
            {
                using var divider = new Pen(Theme.Track, 1f);
                g.DrawLine(divider, x - S(4), S(97), x - S(4), S(137));
            }
            var innerX = x + (i == 0 ? 0 : S(10));
            var innerWidth = columnWidth - (i == 0 ? S(10) : S(18));
            Theme.DrawLeft(g, columns[i].Label, Theme.StatLabelFont, Theme.Muted, new RectangleF(innerX, S(94), innerWidth, S(18)));
            Theme.DrawLeft(g, columns[i].Value, Theme.StatValueSmallFont, columns[i].ValueColor, new RectangleF(innerX, S(112), innerWidth, S(28)));
        }
    }

    private static string FolderDisplayName(DirNode folder)
    {
        if (folder.Parent is null && PathUtil.IsDriveRoot(folder.RootPath))
            return PathUtil.GetDriveLetter(folder.RootPath) + ":";
        return string.IsNullOrEmpty(folder.Name) ? "(이름 없음)" : folder.Name;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
            _disposed = true;
        base.Dispose(disposing);
    }
}
