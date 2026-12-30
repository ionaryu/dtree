using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>Animated wait state shown while a scan runs, with live counters and the current path.</summary>
internal sealed class ScanningView : BufferedControl
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 55 };
    private string _targetPath = @"C:\";
    private string _engineHint = "폴더 탐색";
    private ScanProgress? _progress;
    private float _angle;
    private bool _disposed;

    public ScanningView()
    {
        TabStop = false;
        AccessibleName = "검사 진행 중";
        AccessibleRole = AccessibleRole.ProgressBar;
        _timer.Tick += (_, _) =>
        {
            if (!Visible)
                return;
            _angle = (_angle + 5.2f) % 360f;
            Invalidate();
        };
    }

    public void BeginScan(string targetPath, string engineHint)
    {
        _targetPath = targetPath;
        _engineHint = engineHint;
        _progress = null;
        _angle = 0;
        if (Visible)
            _timer.Start();
        Invalidate();
    }

    public void UpdateProgress(ScanProgress progress)
    {
        _progress = progress;
        Invalidate();
    }

    public void EndScan()
    {
        _timer.Stop();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
            _timer.Start();
        else
            _timer.Stop();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        if (Width < S(260) || Height < S(220))
            return;

        using var clipPath = Theme.RoundedRect(CardBounds, S(18));
        using var previousClip = g.Clip;
        g.SetClip(clipPath, CombineMode.Intersect);
        try
        {
            DrawContent(g);
        }
        finally
        {
            g.Clip = previousClip;
        }
    }

    private void DrawContent(Graphics g)
    {
        var compact = Height < S(430) || Width < S(640);
        var centerX = Width / 2f;
        var radius = compact ? S(37) : S(52);
        var centerY = compact
            ? S(64)
            : Math.Clamp(Height * 0.21f, radius + S(22), Math.Max(radius + S(22), Height - S(280)));

        // Faint concentric rings in the background add depth without competing with the scanner.
        using (var haloPen = new Pen(Color.FromArgb(7, 36, 107, 253), S(1.2f)))
        {
            for (var i = 1; i <= 3; i++)
            {
                var halo = radius + S(42) * i;
                g.DrawEllipse(haloPen, centerX - halo, centerY - halo, halo * 2, halo * 2);
            }
        }

        var ringRect = new RectangleF(centerX - radius, centerY - radius, radius * 2, radius * 2);
        using (var innerBrush = new SolidBrush(Color.FromArgb(240, 246, 255)))
            g.FillEllipse(innerBrush, ringRect);
        using (var ringTrack = new Pen(Theme.Track, S(8)))
            g.DrawEllipse(ringTrack, RectangleF.Inflate(ringRect, -S(4), -S(4)));

        var arcRect = RectangleF.Inflate(ringRect, -S(4), -S(4));
        using (var accentPen = new Pen(Theme.Accent, S(8)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(accentPen, arcRect, _angle, 104f);
        using (var tealPen = new Pen(Color.FromArgb(56, 189, 203), S(7)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(tealPen, arcRect, _angle + 132f, 54f);
        using (var softPen = new Pen(Color.FromArgb(147, 180, 247), S(6)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(softPen, arcRect, _angle + 208f, 36f);

        var logoSize = radius * 0.62f;
        IconPainter.DrawLogo(g, new RectangleF(centerX - logoSize / 2f, centerY - logoSize / 2f, logoSize, logoSize));

        var isDrive = PathUtil.IsDriveRoot(_targetPath);
        var driveLetter = PathUtil.GetDriveLetter(_targetPath);
        var title = isDrive
            ? $"{driveLetter}: 드라이브를 분석하고 있습니다"
            : "폴더의 공간을 분석하고 있습니다";
        var titleTop = centerY + radius + (compact ? S(12) : S(22));
        Theme.DrawCenter(g, title, Theme.ScanTitleFont, Theme.Ink,
            new RectangleF(S(24), titleTop, Width - S(48), S(34)));

        var subtitleTop = titleTop + S(34);
        var engineColor = _progress?.Engine == ScanEngineUsed.NtfsMft ? Theme.AccentDark : Theme.Muted;
        Theme.DrawCenter(g, _engineHint, Theme.SmallFont, engineColor,
            new RectangleF(S(24), subtitleTop, Width - S(48), S(20)));

        var statsTop = subtitleTop + S(28);
        var boxHeight = compact ? S(62) : S(78);
        var boxWidth = Math.Min(S(172), (Width - S(64) - S(24)) / 3f);
        var gap = S(12);
        var totalWidth = boxWidth * 3 + gap * 2;
        var startX = (Width - totalWidth) / 2f;

        var p = _progress;
        var cards = new (string Label, string Value)[]
        {
            ("찾은 크기", p is null ? "—" : ByteSize.Format(p.Bytes)),
            ("파일", p is null ? "—" : p.Files.ToString("N0")),
            ("경과 시간", ByteSize.FormatElapsed(p?.Elapsed ?? TimeSpan.Zero))
        };

        for (var i = 0; i < cards.Length; i++)
        {
            var box = new RectangleF(startX + i * (boxWidth + gap), statsTop, boxWidth, boxHeight);
            Theme.DrawRounded(g, box, S(14), Theme.SurfaceSoft, Theme.Border, 1f);
            Theme.DrawCenter(g, cards[i].Label, Theme.StatLabelFont, Theme.Muted,
                new RectangleF(box.X + S(8), box.Y + S(8), box.Width - S(16), S(18)));
            Theme.DrawCenter(g, cards[i].Value, Theme.StatValueFont, Theme.Ink,
                new RectangleF(box.X + S(8), box.Y + S(26), box.Width - S(16), S(30)));
        }

        var pathTop = statsTop + boxHeight + S(14);
        var currentPath = p is null || string.IsNullOrEmpty(p.CurrentPath) ? _targetPath : p.CurrentPath;
        var stage = p?.Stage ?? "검사를 준비하는 중";
        var pathText = string.Equals(stage, "공간 크기를 계산하는 중", StringComparison.Ordinal)
            ? stage
            : $"현재: {currentPath}";
        var hintTop = Height - S(34);
        if (pathTop + S(18) < hintTop)
        {
            Theme.DrawCenter(g, pathText, Theme.TinyFont, Theme.Muted,
                new RectangleF(S(40), pathTop, Width - S(80), S(18)));
        }

        if (!compact && hintTop > pathTop + S(28))
        {
            Theme.DrawCenter(g, "검사가 끝나면 폴더별 크기와 공간 분포를 보여 드립니다.", Theme.TinyFont, Theme.Subtle,
                new RectangleF(S(40), hintTop, Width - S(80), S(20)));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _timer.Stop();
            _timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
