using System.Drawing.Drawing2D;
using DriveTree.Core.Analysis;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>Empty-state hero shown before the first scan, with an illustrative treemap and one primary action.</summary>
internal sealed class LandingView : BufferedControl
{
    private string _targetPath = @"C:\";
    private bool _isElevated;
    private bool _mftEligible;
    private string _buttonLabel = "검사 시작";
    private RectangleF _buttonRect;
    private bool _buttonHover;
    private bool _buttonPressed;

    public LandingView()
    {
        TabStop = true;
        AccessibleName = "검사 시작";
        AccessibleDescription = "아직 검사 결과가 없습니다. Enter를 누르거나 검사 시작 단추를 눌러 공간 분석을 시작합니다.";
        SetStyle(ControlStyles.Selectable, true);
    }

    public event Action? StartRequested;

    public void Configure(string targetPath, bool isElevated, bool mftEligible)
    {
        _targetPath = targetPath;
        _isElevated = isElevated;
        _mftEligible = mftEligible;
        _buttonLabel = IsDriveTarget(targetPath)
            ? PathUtil.GetDriveLetter(targetPath) + ": 검사 시작"
            : "이 폴더 검사 시작";
        Invalidate();
    }

    private static bool IsDriveTarget(string path) => PathUtil.IsDriveRoot(path);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        if (Width < S(300) || Height < S(180))
            return;

        var compact = Height < S(520) || Width < S(900);
        var contentWidth = Math.Min(Width - S(104), S(1320));
        var contentLeft = (Width - contentWidth) / 2f;
        var illustrationWidth = compact ? 0 : Math.Clamp(contentWidth * 0.36f, S(330), S(500));
        var illustrationHeight = compact ? 0 : Math.Min(Height - S(100), S(500));
        var illustrationRect = new RectangleF(contentLeft + contentWidth - illustrationWidth, (Height - illustrationHeight) / 2f, illustrationWidth, illustrationHeight);
        var leftWidth = compact ? contentWidth : illustrationRect.X - contentLeft - S(38);
        var buttonHeight = compact ? S(46) : S(52);
        var heroFont = compact ? Theme.HeroCompactFont : Theme.HeroFont;

        var driveLetter = PathUtil.GetDriveLetter(_targetPath);
        var titleLine1 = IsDriveTarget(_targetPath) ? $"{driveLetter}:의 공간은" : "이 폴더의 공간은";
        const string titleLine2 = "어디로 갔을까요?";
        var bodyText = compact
            ? "폴더별 크기와 공간 분포를 한눈에 확인하세요."
            : "폴더별 크기와 공간 분포를 한눈에 보고, 불필요하게 큰 항목을 바로 찾아보세요.";
        var bodyFont = Theme.BodyFont;
        var bodyWidth = Math.Min(leftWidth, S(500));
        var bodySize = TextRenderer.MeasureText(bodyText, bodyFont, new Size(Math.Max(40, (int)bodyWidth), 0),
            TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        var bodyBlockHeight = Math.Max(S(22), bodySize.Height + S(4));

        var eyebrowHeight = compact ? 0f : S(20);
        var lineHeight = heroFont.GetHeight(g);
        var featureRowHeight = S(46);
        var featureBlockHeight = compact ? 0f : featureRowHeight * 3 + S(12);
        var noteText = BuildNote();
        var noteHeight = S(22);

        var totalHeight = eyebrowHeight + (compact ? 0 : S(14)) + lineHeight * 2 + S(14) + bodyBlockHeight + S(20) +
                          featureBlockHeight + (compact ? S(8) : S(24)) + buttonHeight + S(10) + noteHeight;
        if (totalHeight > Height - S(32) && !compact)
        {
            // Let the simple layout take over on short cards.
            compact = true;
            illustrationWidth = 0;
            illustrationHeight = 0;
            contentWidth = Math.Min(Width - S(104), S(1320));
            contentLeft = (Width - contentWidth) / 2f;
            leftWidth = contentWidth;
            buttonHeight = S(46);
            heroFont = Theme.HeroCompactFont;
            eyebrowHeight = 0;
            featureBlockHeight = 0;
            lineHeight = heroFont.GetHeight(g);
            totalHeight = lineHeight * 2 + S(12) + bodyBlockHeight + S(14) + buttonHeight + S(10) + noteHeight;
        }

        var top = Math.Max(S(18), (Height - totalHeight) / 2f - S(4));
        var x = contentLeft;
        if (!compact)
        {
            DrawIllustration(g, illustrationRect);
            Theme.DrawLeft(g, "디스크 공간 분석  ·  DriveTree", Theme.LabelFont, Theme.Accent,
                new RectangleF(x, top, leftWidth, S(20)));
            top += eyebrowHeight + S(14);
        }

        Theme.DrawLeft(g, titleLine1, heroFont, Theme.Ink, new RectangleF(x, top - S(2), leftWidth, lineHeight));
        top += lineHeight;
        Theme.DrawLeft(g, titleLine2, heroFont, Theme.Ink, new RectangleF(x, top - S(2), leftWidth, lineHeight));
        top += lineHeight + S(14);

        Theme.DrawText(g, bodyText, bodyFont, Theme.Muted, new RectangleF(x, top, bodyWidth, bodyBlockHeight), Theme.WrapLeft);
        top += bodyBlockHeight + (compact ? S(8) : S(20));

        if (!compact)
        {
            DrawFeature(g, x, top, "폴더별 크기를 큰 항목부터", "막대와 비율로 한눈에 비교합니다.");
            top += featureRowHeight;
            DrawFeature(g, x, top, "공간 분포를 트리맵으로", "어디에 용량이 몰려 있는지 바로 보입니다.");
            top += featureRowHeight;
            DrawFeature(g, x, top, "제외 항목까지 투명하게", "접근 거부·정션·하드 링크를 결과에 표시합니다.");
            top += featureRowHeight + S(12) + S(24);
        }

        // Primary action
        var textWidth = Theme.MeasureTextWidth(_buttonLabel, Theme.LandingButtonFont);
        var buttonWidth = Math.Max(S(176), textWidth + S(82));
        _buttonRect = new RectangleF(x, top, buttonWidth, buttonHeight);
        var buttonColor = _buttonPressed
            ? Theme.AccentPressed
            : _buttonHover ? Color.FromArgb(29, 96, 232) : Theme.Accent;
        Theme.FillRounded(g, new RectangleF(_buttonRect.X, _buttonRect.Y + S(4), _buttonRect.Width, _buttonRect.Height), S(14), Color.FromArgb(26, 36, 107, 253));
        Theme.FillRounded(g, _buttonRect, S(14), buttonColor);
        Theme.DrawText(g, _buttonLabel, Theme.LandingButtonFont, Color.White,
            new RectangleF(_buttonRect.X + S(22), _buttonRect.Y, _buttonRect.Width - S(54), _buttonRect.Height),
            Theme.SingleLineLeft);
        // Arrow
        var arrowCenterX = _buttonRect.Right - S(30);
        var arrowCenterY = _buttonRect.Y + _buttonRect.Height / 2f;
        using (var arrowPen = new Pen(Color.White, Math.Max(1.8f, S(1.9f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLine(arrowPen, arrowCenterX - S(8), arrowCenterY, arrowCenterX + S(8), arrowCenterY);
            g.DrawLines(arrowPen,
            [
                new PointF(arrowCenterX + S(1), arrowCenterY - S(7)),
                new PointF(arrowCenterX + S(8), arrowCenterY),
                new PointF(arrowCenterX + S(1), arrowCenterY + S(7))
            ]);
        }
        top += buttonHeight + S(10);

        Theme.DrawLeft(g, noteText, Theme.TinyFont, Theme.Subtle, new RectangleF(x, top, leftWidth, noteHeight));

        if (Focused && ShowFocusCues)
        {
            using var focusPath = Theme.RoundedRect(RectangleF.Inflate(CardBounds, -S(3), -S(3)), S(15));
            using var focusPen = new Pen(Theme.Alpha(Theme.Accent, 160), 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, focusPath);
        }
    }

    private string BuildNote()
    {
        if (_mftEligible)
        {
            return _isElevated
                ? "관리자 권한으로 NTFS 빠른 검사를 사용할 수 있습니다."
                : "관리자 권한으로 다시 시작하면 NTFS 빠른 검사로 더 빠르게 검사합니다.";
        }

        return IsDriveTarget(_targetPath)
            ? "이 드라이브는 폴더 탐색 방식으로 검사합니다."
            : "선택한 폴더와 그 하위 항목만 계산합니다.";
    }

    private void DrawFeature(Graphics g, float x, float top, string title, string description)
    {
        var badge = new RectangleF(x, top + S(3), S(20), S(20));
        IconPainter.DrawCheckBadge(g, badge, Theme.Accent);
        Theme.DrawLeft(g, title, Theme.LandingTitleFont, Theme.Ink, new RectangleF(x + S(30), top, Width, S(21)));
        Theme.DrawLeft(g, description, Theme.SmallFont, Theme.Muted, new RectangleF(x + S(30), top + S(19), Width, S(19)));
    }

    private void DrawIllustration(Graphics g, RectangleF rect)
    {
        if (rect.Width < S(180) || rect.Height < S(180))
            return;

        Theme.DrawRounded(g, rect, S(24), Theme.AccentSofter, Color.FromArgb(222, 233, 252), 1f);

        var pad = S(24);
        var inner = new RectangleF(rect.X + pad, rect.Y + pad, rect.Width - pad * 2, rect.Height - pad * 2);
        Theme.DrawLeft(g, "공간 분포", Theme.ButtonSmallFont, Theme.AccentDark, new RectangleF(inner.X, inner.Y, inner.Width, S(20)));
        Theme.DrawRight(g, "예시", Theme.TinyFont, Theme.Subtle, new RectangleF(inner.X, inner.Y, inner.Width, S(20)));

        var map = new RectangleF(inner.X, inner.Y + S(30), inner.Width, inner.Height - S(30));
        double[] weights = [38, 18, 13, 10, 8, 6, 4, 3];
        string[] names = ["Users", "Windows", "Program Files", "Games", "Data", "Media", "기타", ""];
        var rects = TreemapLayout.Compute(weights, map.X, map.Y, map.Width, map.Height);
        var gap = S(5);
        for (var i = 0; i < rects.Count; i++)
        {
            var tile = new RectangleF((float)rects[i].X + gap / 2f, (float)rects[i].Y + gap / 2f, (float)rects[i].Width - gap, (float)rects[i].Height - gap);
            if (tile.Width < S(2) || tile.Height < S(2))
                continue;
            var color = Theme.ColorForIndex(i);
            Theme.FillRounded(g, tile, S(10), color);
            if (tile.Width > S(74) && tile.Height > S(34) && i < names.Length && names[i].Length > 0)
            {
                Theme.DrawLeft(g, names[i], Theme.ButtonSmallFont, Color.White,
                    new RectangleF(tile.X + S(10), tile.Y + S(7), tile.Width - S(20), S(20)));
                if (tile.Height > S(62) && tile.Width > S(110))
                {
                    var barWidth = Math.Min(tile.Width - S(20), Math.Max(S(30), tile.Width * 0.44f));
                    Theme.FillRounded(g, new RectangleF(tile.X + S(10), tile.Y + S(31), barWidth, S(5)), S(2.5f), Color.FromArgb(80, 255, 255, 255));
                }
            }
        }

        // A small floating callout adds depth and reinforces what the map is for.
        var calloutWidth = Math.Min(rect.Width - S(28), S(284));
        var calloutHeight = S(58);
        var callout = new RectangleF(rect.X + (rect.Width - calloutWidth) / 2f, rect.Bottom - calloutHeight - S(8), calloutWidth, calloutHeight);
        Theme.FillRounded(g, new RectangleF(callout.X, callout.Y + S(4), callout.Width, callout.Height), S(14), Color.FromArgb(22, 24, 35, 54));
        Theme.DrawRounded(g, callout, S(14), Color.White, Color.FromArgb(222, 232, 246), 1f);
        var dot = new RectangleF(callout.X + S(14), callout.Y + S(19), S(20), S(20));
        Theme.FillRounded(g, dot, S(6), Theme.AccentSoft);
        using (var dotBrush = new SolidBrush(Theme.Accent))
            g.FillEllipse(dotBrush, dot.X + S(6), dot.Y + S(6), S(8), S(8));
        Theme.DrawLeft(g, "가장 큰 폴더를 바로 찾습니다", Theme.ButtonSmallFont, Theme.Ink,
            new RectangleF(callout.X + S(42), callout.Y + S(10), callout.Width - S(54), S(20)));
        Theme.DrawLeft(g, "DriveTree 공간 분석 예시", Theme.TinyFont, Theme.Muted,
            new RectangleF(callout.X + S(42), callout.Y + S(29), callout.Width - S(54), S(18)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hover = _buttonRect.Contains(e.Location);
        if (hover != _buttonHover)
        {
            _buttonHover = hover;
            Cursor = hover ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _buttonHover = false;
        _buttonPressed = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _buttonRect.Contains(e.Location))
        {
            _buttonPressed = true;
            Focus();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_buttonPressed)
            return;
        _buttonPressed = false;
        Invalidate();
        if (_buttonRect.Contains(e.Location))
            StartRequested?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            StartRequested?.Invoke();
            e.Handled = true;
        }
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
}
