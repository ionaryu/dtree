using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

internal sealed class BrandHeader : BufferedControl
{
    private bool _elevated;

    public BrandHeader()
    {
        Height = 72;
        TabStop = false;
        AccessibleName = "DriveTree 디스크 공간 분석";
    }

    public void SetElevated(bool elevated)
    {
        if (_elevated == elevated)
            return;
        _elevated = elevated;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var background = new LinearGradientBrush(
                   new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                   Theme.Navy,
                   Theme.NavyLight,
                   8f))
        {
            g.FillRectangle(background, ClientRectangle);
        }

        // Soft decorative rings echo the donut on the volume card.
        var ringSize = S(210);
        using (var ringPen = new Pen(Color.FromArgb(18, 255, 255, 255), S(24)))
        {
            g.DrawEllipse(ringPen, Width - ringSize - S(70), -ringSize * 0.55f, ringSize, ringSize);
            g.DrawEllipse(ringPen, Width - ringSize * 0.58f - S(34), Height * 0.45f, ringSize * 0.58f, ringSize * 0.58f);
        }

        var logoRect = new RectangleF(S(24), (Height - S(38)) / 2f, S(38), S(38));
        IconPainter.DrawLogo(g, logoRect);

        var textX = logoRect.Right + S(12);
        Theme.DrawText(g, "DriveTree", Theme.BrandFont, Color.White,
            new RectangleF(textX, Height / 2f - S(22), S(220), S(26)), Theme.SingleLineLeft);
        Theme.DrawText(g, "디스크 공간 분석", Theme.SmallFont, Color.FromArgb(178, 202, 234),
            new RectangleF(textX + 1, Height / 2f + S(5), S(240), S(18)), Theme.SingleLineLeft);

        var badgeText = _elevated ? "관리자 권한" : "표준 권한";
        var badgeFont = Theme.ChipFont;
        var badgeTextWidth = Theme.MeasureTextWidth(badgeText, badgeFont);
        var badgeWidth = badgeTextWidth + S(36);
        var badgeRect = new RectangleF(Width - S(24) - badgeWidth, (Height - S(28)) / 2f, badgeWidth, S(28));
        Theme.FillRounded(g, badgeRect, S(14), Color.FromArgb(34, 255, 255, 255));
        using (var borderPen = new Pen(Color.FromArgb(44, 255, 255, 255), 1f))
        using (var badgePath = Theme.RoundedRect(badgeRect, S(14)))
        {
            g.DrawPath(borderPen, badgePath);
        }

        var dot = _elevated ? Color.FromArgb(84, 226, 165) : Color.FromArgb(248, 200, 104);
        using (var dotBrush = new SolidBrush(dot))
            g.FillEllipse(dotBrush, badgeRect.X + S(12), badgeRect.Y + badgeRect.Height / 2f - S(3.5f), S(7), S(7));
        Theme.DrawText(g, badgeText, badgeFont, Color.FromArgb(236, 244, 255),
            new RectangleF(badgeRect.X + S(24), badgeRect.Y, badgeRect.Width - S(28), badgeRect.Height), Theme.SingleLineLeft);

        var versionText = $"v{AppInfo.Version}  ·  .NET 11";
        Theme.DrawText(g, versionText, Theme.TinyFont, Color.FromArgb(160, 185, 220),
            new RectangleF(badgeRect.X - S(180), (Height - S(18)) / 2f, S(166), S(18)), Theme.SingleLineRight);
    }
}

internal sealed class StatusBarView : BufferedControl
{
    private string _text = "준비됨";
    private string _hint = string.Empty;
    private Color _tone = Theme.Subtle;

    public StatusBarView()
    {
        Height = 24;
        TabStop = false;
        AccessibleRole = AccessibleRole.StatusBar;
    }

    public void SetStatus(string text, Color? tone = null, string? hint = null)
    {
        _text = text;
        _tone = tone ?? Theme.Subtle;
        if (hint is not null)
            _hint = hint;
        AccessibleDescription = text;
        Invalidate();
    }

    public void SetHint(string hint)
    {
        _hint = hint;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        using (var dot = new SolidBrush(_tone))
            g.FillEllipse(dot, 2, Height / 2f - S(3), S(6), S(6));

        var hintWidth = string.IsNullOrEmpty(_hint) ? 0 : Theme.MeasureTextWidth(_hint, Theme.TinyFont) + S(16);
        var textWidth = Math.Max(0, Width - S(18) - hintWidth - S(8));
        Theme.DrawText(g, _text, Theme.SmallFont, Theme.Muted, new RectangleF(S(15), 0, textWidth, Height), Theme.SingleLineLeft);
        if (hintWidth > 0)
        {
            Theme.DrawText(g, _hint, Theme.TinyFont, Theme.Subtle,
                new RectangleF(Width - hintWidth, 0, hintWidth - S(2), Height), Theme.SingleLineRight);
        }
    }
}

internal sealed class NoticeBar : BufferedControl
{
    private string _text = string.Empty;
    private bool _info;
    private string _actionText = "검사 내역 보기";
    private RectangleF _actionRect;
    private bool _actionHover;
    private bool _actionPressed;

    public NoticeBar()
    {
        Height = 40;
        TabStop = true;
        AccessibleRole = AccessibleRole.Alert;
        Cursor = Cursors.Default;
        SetStyle(ControlStyles.Selectable, true);
    }

    public event Action? ActionClicked;

    public void ShowNotice(string text, bool info)
    {
        _text = text;
        _info = info;
        Visible = true;
        Invalidate();
    }

    public void ClearNotice()
    {
        _text = string.Empty;
        if (Visible)
            Visible = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        var background = _info ? Theme.BlueSoft : Theme.AmberSoft;
        var border = _info ? Theme.BlueBorder : Theme.AmberBorder;
        var ink = _info ? Theme.BlueInk : Theme.AmberInk;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        Theme.DrawRounded(g, rect, S(12), background, border, 1f);

        var badge = new RectangleF(S(14), (Height - S(20)) / 2f, S(20), S(20));
        IconPainter.DrawNoticeBadge(g, badge, _info);

        var actionWidth = Theme.MeasureTextWidth(_actionText, Theme.ButtonSmallFont) + S(26);
        var actionHeight = S(28);
        _actionRect = new RectangleF(Width - S(10) - actionWidth, (Height - actionHeight) / 2f, actionWidth, actionHeight);
        var textX = badge.Right + S(10);
        var textRight = _actionRect.X - S(10);
        Theme.DrawText(g, _text, Theme.SmallFont, ink, new RectangleF(textX, 0, Math.Max(0, textRight - textX), Height), Theme.SingleLineLeft);

        var actionFill = _actionPressed
            ? (_info ? Color.FromArgb(206, 224, 252) : Color.FromArgb(243, 219, 171))
            : _actionHover
                ? Color.FromArgb(235, 255, 255, 255)
                : Color.FromArgb(150, 255, 255, 255);
        Theme.DrawRounded(g, _actionRect, S(9), actionFill, _info ? Theme.BlueBorder : Theme.AmberBorder, 1f);
        Theme.DrawCenter(g, _actionText, Theme.ButtonSmallFont, ink, _actionRect);

        if (Focused && ShowFocusCues)
        {
            using var focusPath = Theme.RoundedRect(RectangleF.Inflate(rect, -S(3), -S(3)), S(9));
            using var focusPen = new Pen(Theme.Alpha(Theme.Accent, 170), 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, focusPath);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var over = _actionRect.Contains(e.Location);
        if (over != _actionHover)
        {
            _actionHover = over;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _actionHover = false;
        _actionPressed = false;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _actionRect.Contains(e.Location))
        {
            _actionPressed = true;
            Focus();
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_actionPressed)
        {
            _actionPressed = false;
            Invalidate();
            if (_actionRect.Contains(e.Location))
                ActionClicked?.Invoke();
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            ActionClicked?.Invoke();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }
}

internal sealed class VolumeCard : BufferedControl
{
    private VolumeSnapshot? _volume;
    private ScanResult? _result;
    private ScanProgress? _progress;
    private bool _scanning;

    public VolumeCard()
    {
        Height = 116;
        TabStop = false;
        AccessibleRole = AccessibleRole.Grouping;
        AccessibleName = "볼륨 사용량과 검사 요약";
    }

    public void SetPreview(VolumeSnapshot? volume)
    {
        _volume = volume;
        _result = null;
        _progress = null;
        _scanning = false;
        Invalidate();
    }

    public void SetScanning(bool scanning)
    {
        _scanning = scanning;
        if (!scanning)
            _progress = null;
        Invalidate();
    }

    public void SetProgress(ScanProgress progress)
    {
        _progress = progress;
        Invalidate();
    }

    public void SetResult(ScanResult result)
    {
        _result = result;
        _volume = result.Volume ?? VolumeSnapshot.TryCapture(result.RootPath);
        _progress = null;
        _scanning = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        if (Width < S(420) || Height < S(70))
            return;

        var sidePad = S(22);
        var contentWidth = Math.Min(Width - sidePad * 2, S(1500));
        var offsetX = (Width - contentWidth) / 2f;
        DrawDonut(g, offsetX);

        var titleX = offsetX + S(126);
        var statsX = offsetX + Math.Max(S(482), contentWidth * 0.452f);
        var titleRect = new RectangleF(titleX, S(20), Math.Max(0, statsX - titleX - S(22)), S(28));
        var displayName = _volume?.DisplayName ?? "드라이브 정보 없음";
        Theme.DrawLeft(g, displayName, Theme.TitleFont, Theme.Ink, titleRect);

        var subtitle = _volume is null
            ? "드라이브 정보를 읽을 수 없습니다."
            : $"{ByteSize.Format(_volume.UsedBytes)} 사용 중  ·  {ByteSize.Format(_volume.FreeBytes)} 남음  /  {ByteSize.Format(_volume.TotalBytes)}";
        Theme.DrawLeft(g, subtitle, Theme.SmallFont, Theme.Muted, new RectangleF(titleX, S(49), titleRect.Width, S(22)));

        var statusLine = _scanning
            ? "공간을 계산하고 있습니다"
            : _result is null ? "아직 검사하지 않았습니다" : $"{_result.EngineName} 완료";
        var statusColor = _scanning ? Theme.Accent : _result is null ? Theme.Subtle : Theme.InkSecondary;
        var statusDot = _scanning ? Theme.Accent : _result is null ? Theme.Subtle : Theme.Green;
        using (var dotBrush = new SolidBrush(statusDot))
            g.FillEllipse(dotBrush, titleX, S(83), S(7), S(7));
        Theme.DrawLeft(g, statusLine, Theme.TinyFont, statusColor, new RectangleF(titleX + S(13), S(76), titleRect.Width - S(13), S(20)));

        // Right-hand statistics strip.
        var separatorX = statsX - S(18);
        using (var separator = new Pen(Theme.Track, 1f))
            g.DrawLine(separator, separatorX, S(22), separatorX, Height - S(22));

        var columns = BuildColumns();
        var columnArea = offsetX + contentWidth - S(20) - statsX;
        var columnWidth = columnArea / 4f;
        for (var i = 0; i < columns.Length; i++)
        {
            var x = statsX + columnWidth * i;
            if (i > 0)
            {
                using var divider = new Pen(Theme.Track, 1f);
                g.DrawLine(divider, x - S(6), S(28), x - S(6), Height - S(28));
            }

            var innerX = x + (i == 0 ? 2 : S(12));
            var innerWidth = columnWidth - S(18);
            Theme.DrawLeft(g, columns[i].Label, Theme.StatLabelFont, Theme.Muted, new RectangleF(innerX, S(21), innerWidth, S(20)));
            Theme.DrawLeft(g, columns[i].Value, Theme.StatValueFont, columns[i].ValueColor, new RectangleF(innerX, S(43), innerWidth, S(32)));
            Theme.DrawLeft(g, columns[i].Sub, Theme.StatSubFont, Theme.Subtle, new RectangleF(innerX, S(79), innerWidth, S(20)));
        }
    }

    private (string Label, string Value, string Sub, Color ValueColor)[] BuildColumns()
    {
        var free = _volume is null ? "—" : ByteSize.Format(_volume.FreeBytes);
        var total = _volume is null ? string.Empty : "전체 " + ByteSize.Format(_volume.TotalBytes);

        if (_scanning || _progress is not null)
        {
            var p = _progress;
            return
            [
                ("찾은 크기", p is null ? "—" : ByteSize.Format(p.Bytes), p?.Stage ?? "준비 중", Theme.Ink),
                ("파일", p is null ? "—" : p.Files.ToString("N0"), p is null ? string.Empty : "폴더 " + p.Directories.ToString("N0"), Theme.Ink),
                ("걸린 시간", ByteSize.FormatElapsed(p?.Elapsed ?? TimeSpan.Zero), p?.EngineName ?? "검사 중", Theme.Ink),
                ("남은 공간", free, total, Theme.Ink)
            ];
        }

        if (_result is not null)
        {
            var coverage = ByteSize.FormatShare(_result.CoverageOfUsed);
            return
            [
                ("검사한 크기", ByteSize.Format(_result.ScannedAllocatedBytes), "볼륨 사용의 " + coverage, Theme.Ink),
                ("파일", _result.Root.TotalFiles.ToString("N0"), "폴더 " + _result.Root.TotalDirectories.ToString("N0"), Theme.Ink),
                ("걸린 시간", ByteSize.FormatElapsed(_result.Duration), _result.EngineName, Theme.Ink),
                ("남은 공간", free, total, _result.FreeBytes < _result.TotalBytes * 0.1 && _result.TotalBytes > 0 ? Theme.Red : Theme.Ink)
            ];
        }

        return
        [
            ("검사한 크기", "—", "검사를 시작하세요", Theme.Ink),
            ("파일", "—", string.Empty, Theme.Ink),
            ("걸린 시간", "—", string.Empty, Theme.Ink),
            ("남은 공간", free, total, Theme.Ink)
        ];
    }

    private void DrawDonut(Graphics g, float offsetX)
    {
        var size = S(84);
        var rect = new RectangleF(offsetX + S(24), (Height - size) / 2f, size, size);
        var ringWidth = S(9.5f);
        var fraction = _volume is null ? 0 : Math.Clamp(_volume.UsedFraction, 0, 1);
        var ringRect = RectangleF.Inflate(rect, -ringWidth / 2f, -ringWidth / 2f);

        using (var trackPen = new Pen(Theme.Track, ringWidth))
            g.DrawEllipse(trackPen, ringRect);

        var ringColor = fraction >= 0.92 ? Theme.Red : fraction >= 0.85 ? Theme.Amber : Theme.Accent;
        if (fraction > 0.001)
        {
            using var valuePen = new Pen(ringColor, ringWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(valuePen, ringRect, -90f, (float)(360.0 * fraction));
        }

        var percent = fraction * 100;
        var percentText = (percent < 10 && percent > 0 ? percent.ToString("0.0") : Math.Round(percent).ToString("0")) + "%";
        Theme.DrawCenter(g, percentText, Theme.StatValueFont, Theme.Ink,
            new RectangleF(rect.X, rect.Y + size * 0.24f, rect.Width, size * 0.32f));
        Theme.DrawCenter(g, "사용 중", Theme.TinyFont, Theme.Muted,
            new RectangleF(rect.X, rect.Y + size * 0.57f, rect.Width, S(18)));
    }
}
