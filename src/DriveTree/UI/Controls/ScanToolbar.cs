using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

internal sealed class DriveOption
{
    public required string RootPath { get; init; }

    public required string Letter { get; init; }

    public string Label { get; init; } = string.Empty;

    public long FreeBytes { get; init; }

    public long TotalBytes { get; init; }

    public string AccessibleText =>
        $"{Letter}: {(string.IsNullOrWhiteSpace(Label) ? "로컬 디스크" : Label)}, 남은 공간 {ByteSize.Format(FreeBytes)}, 전체 {ByteSize.Format(TotalBytes)}";
}

/// <summary>Top control strip: drive, folder picker, target path and scan/report/admin actions.</summary>
internal sealed class ScanToolbar : BufferedControl
{
    private readonly ComboBox _driveCombo;
    private readonly RoundedButton _browseButton;
    private readonly RoundedButton _startButton;
    private readonly RoundedButton _cancelButton;
    private readonly RoundedButton _elevateButton;
    private readonly RoundedButton _reportButton;
    private readonly Label _captionLabel;
    private readonly Label _pathLabel;
    private readonly ToolTip _toolTip = new() { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 9000 };

    private List<DriveOption> _drives = [];
    private bool _suppressDriveEvent;
    private bool _scanning;
    private bool _elevateAvailable;
    private bool _hasResult;
    private bool _disposed;

    public ScanToolbar()
    {
        Height = 78;
        TabStop = false;
        AccessibleName = "검사 대상과 실행";

        _driveCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed,
            IntegralHeight = false,
            TabIndex = 0,
            AccessibleName = "드라이브 선택",
            AccessibleDescription = "검사할 드라이브를 고릅니다."
        };
        _driveCombo.Font = new Font(Theme.UiFamily, 9.4f, FontStyle.Regular, GraphicsUnit.Point);
        _driveCombo.ItemHeight = Theme.Si(this, 30);
        _driveCombo.DrawItem += DrawDriveItem;
        _driveCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (_suppressDriveEvent || _driveCombo.SelectedIndex < 0 || _driveCombo.SelectedIndex >= _drives.Count)
                return;
            DriveChosen?.Invoke(_drives[_driveCombo.SelectedIndex]);
        };
        _driveCombo.Enter += (_, _) => Invalidate();
        _driveCombo.Leave += (_, _) => Invalidate();

        _captionLabel = new Label
        {
            Text = "검사 대상",
            AutoSize = true,
            BackColor = Color.White,
            ForeColor = Theme.Muted,
            Font = Theme.TinyFont,
            UseMnemonic = false
        };
        _pathLabel = new Label
        {
            AutoSize = false,
            BackColor = Color.White,
            ForeColor = Theme.Ink,
            Font = Theme.PathFont,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            AccessibleName = "현재 검사 대상 경로"
        };

        _browseButton = MakeButton("폴더 선택", ButtonStyle.Secondary, 92, 9f);
        _startButton = MakeButton("검사 시작", ButtonStyle.Primary, 132, 9.6f);
        _cancelButton = MakeButton("취소", ButtonStyle.Secondary, 84, 9.2f);
        _elevateButton = MakeButton("관리자 권한으로 재시작", ButtonStyle.Ghost, 180, 8.8f);
        _reportButton = MakeButton("보고서 저장", ButtonStyle.Ghost, 102, 9f);
        _cancelButton.Visible = false;
        _reportButton.Visible = false;
        _elevateButton.Visible = false;

        _browseButton.Click += (_, _) => BrowseRequested?.Invoke();
        _startButton.Click += (_, _) => StartRequested?.Invoke();
        _cancelButton.Click += (_, _) => CancelRequested?.Invoke();
        _elevateButton.Click += (_, _) => ElevateRequested?.Invoke();
        _reportButton.Click += (_, _) => ReportRequested?.Invoke();

        _toolTip.SetToolTip(_driveCombo, "검사할 드라이브를 선택합니다.");
        _toolTip.SetToolTip(_browseButton, "다른 폴더를 골라 그 안만 검사합니다.");
        _toolTip.SetToolTip(_startButton, "선택한 대상의 폴더별 크기를 측정합니다.");
        _toolTip.SetToolTip(_cancelButton, "진행 중인 검사를 취소합니다.");
        _toolTip.SetToolTip(_elevateButton, "관리자 권한으로 다시 시작해 NTFS 빠른 검사와 보호된 폴더 읽기를 사용합니다.");
        _toolTip.SetToolTip(_reportButton, "검사 결과를 JSON 또는 CSV 파일로 저장합니다.");

        Controls.AddRange([_driveCombo, _captionLabel, _pathLabel, _browseButton, _startButton, _cancelButton, _elevateButton, _reportButton]);
        _driveCombo.GotFocus += (_, _) => Invalidate();
        _driveCombo.LostFocus += (_, _) => Invalidate();
    }

    public event Action<DriveOption>? DriveChosen;

    public event Action? BrowseRequested;

    public event Action? StartRequested;

    public event Action? CancelRequested;

    public event Action? ElevateRequested;

    public event Action? ReportRequested;

    private RoundedButton MakeButton(string text, ButtonStyle style, int logicalWidth, float pointSize)
    {
        var button = new RoundedButton
        {
            Text = text,
            Style = style,
            FontPointSize = pointSize,
            CornerRadius = 11,
            Tag = logicalWidth
        };
        return button;
    }

    public void SetDrives(IReadOnlyList<DriveOption> drives, string? rootToSelect)
    {
        _drives = [.. drives];
        _suppressDriveEvent = true;
        try
        {
            _driveCombo.BeginUpdate();
            _driveCombo.Items.Clear();
            foreach (var drive in _drives)
                _driveCombo.Items.Add(drive.AccessibleText);
            _driveCombo.EndUpdate();

            var index = -1;
            if (!string.IsNullOrEmpty(rootToSelect))
            {
                for (var i = 0; i < _drives.Count; i++)
                {
                    if (string.Equals(_drives[i].RootPath, rootToSelect, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
            }
            if (index < 0 && string.IsNullOrEmpty(rootToSelect))
                index = _drives.FindIndex(d => d.Letter.Equals("C", StringComparison.OrdinalIgnoreCase));
            _driveCombo.SelectedIndex = index;
            _driveCombo.DropDownHeight = Theme.Si(this, 30) * Math.Min(Math.Max(_drives.Count, 1), 8) + Theme.Si(this, 8);
        }
        finally
        {
            _suppressDriveEvent = false;
        }
        PerformLayout();
        Invalidate();
    }

    public void SetTargetPath(string path)
    {
        _pathLabel.Text = path;
        _pathLabel.AccessibleDescription = path;
        _toolTip.SetToolTip(_pathLabel, path);
        Invalidate();
    }

    public void SetScanning(bool scanning)
    {
        _scanning = scanning;
        _driveCombo.Enabled = !scanning;
        _browseButton.Enabled = !scanning;
        _startButton.Enabled = !scanning;
        _startButton.Text = scanning ? "검사 중" : "검사 시작";
        _cancelButton.Visible = scanning;
        _elevateButton.Visible = !scanning && _elevateAvailable;
        _reportButton.Visible = !scanning && _hasResult;
        _pathLabel.ForeColor = scanning ? Theme.Muted : Theme.Ink;
        _captionLabel.ForeColor = scanning ? Theme.Subtle : Theme.Muted;
        PerformLayout();
        Invalidate();
    }

    public void SetElevateAvailable(bool available)
    {
        _elevateAvailable = available;
        _elevateButton.Visible = !_scanning && available;
        PerformLayout();
    }

    public void SetResultAvailable(bool available)
    {
        _hasResult = available;
        _reportButton.Visible = !_scanning && available;
        PerformLayout();
    }

    public void SetReportEnabled(bool enabled)
    {
        _reportButton.Enabled = enabled;
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        _driveCombo.ItemHeight = Theme.Si(this, 30);
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_driveCombo is null || _browseButton is null || _startButton is null)
            return;

        var pad = Si(18);
        var buttonHeight = Si(38);
        var top = Math.Max(0, (Height - buttonHeight) / 2);

        // Drive picker + folder button on the left.
        var comboWidth = Si(250);
        var comboTop = Math.Max(0, (Height - _driveCombo.Height) / 2);
        _driveCombo.SetBounds(pad, comboTop, comboWidth, _driveCombo.Height);
        _browseButton.SetBounds(_driveCombo.Right + Si(8), top, Si(92), buttonHeight);

        // Action buttons from the right edge inward.
        var right = Width - pad;
        void Place(RoundedButton button, int logicalWidth)
        {
            if (!button.Visible)
                return;
            var width = Si(logicalWidth);
            button.SetBounds(right - width, top, width, buttonHeight);
            right = button.Left - Si(8);
        }

        Place(_startButton, 132);
        Place(_cancelButton, 84);
        Place(_reportButton, 102);
        Place(_elevateButton, 184);

        var textX = _browseButton.Right + Si(18);
        var textRight = Math.Max(textX, right - Si(8));
        _captionLabel.Location = new Point(textX, Math.Max(0, Height / 2 - Si(21)));
        _pathLabel.SetBounds(textX, Math.Max(0, Height / 2 - Si(5)), Math.Max(0, textRight - textX), Si(27));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);
        Theme.DrawCardBackground(g, CardBounds, S(18));

        // The combo box is not focus-drawn by the flat style; give it a visible rounded frame.
        if (_driveCombo.Visible)
        {
            var comboFrame = new RectangleF(_driveCombo.Left - S(5), _driveCombo.Top - S(2), _driveCombo.Width + S(10), _driveCombo.Height + S(4));
            var focused = _driveCombo.Focused;
            Theme.DrawRounded(g, comboFrame, S(11), Color.White, focused ? Theme.Accent : Theme.BorderStrong, focused ? 1.6f : 1f);
        }
    }

    private void DrawDriveItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _drives.Count)
            return;

        var drive = _drives[e.Index];
        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var bounds = e.Bounds;
        using (var background = new SolidBrush(selected ? Theme.AccentSoft : Color.White))
            e.Graphics.FillRectangle(background, bounds);

        var letterRect = new RectangleF(bounds.X + Theme.S(this, 10), bounds.Y, Theme.S(this, 38), bounds.Height);
        var freeText = ByteSize.Format(drive.FreeBytes) + " 남음";
        var freeWidth = Math.Min(bounds.Width * 0.48f, Theme.MeasureTextWidth(freeText, Theme.SmallFont) + Theme.S(this, 8));
        var freeRect = new RectangleF(bounds.Right - freeWidth - Theme.S(this, 10), bounds.Y, freeWidth, bounds.Height);
        var labelX = letterRect.Right + Theme.S(this, 2);
        var labelRect = new RectangleF(labelX, bounds.Y, Math.Max(0, freeRect.X - labelX - Theme.S(this, 6)), bounds.Height);

        var label = string.IsNullOrWhiteSpace(drive.Label) ? "로컬 디스크" : drive.Label;
        Theme.DrawLeft(e.Graphics, drive.Letter + ":", Theme.StatValueSmallFont, Theme.Ink, letterRect);
        Theme.DrawLeft(e.Graphics, label, Theme.SmallFont, Theme.InkSecondary, labelRect);
        Theme.DrawRight(e.Graphics, freeText, Theme.SmallFont, selected ? Theme.AccentDark : Theme.Muted, freeRect);

        if ((e.State & DrawItemState.ComboBoxEdit) != 0 && _driveCombo.Focused)
        {
            using var pen = new Pen(Theme.Accent, 1.5f);
            e.Graphics.DrawRectangle(pen, bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3);
        }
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
