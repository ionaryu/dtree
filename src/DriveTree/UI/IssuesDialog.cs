using System.Drawing.Drawing2D;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.UI;

/// <summary>Read-only explanation of exclusions, coverage, and folders that could not be read.</summary>
internal sealed class IssuesDialog : Form
{
    private readonly ScanResult _result;

    public IssuesDialog(ScanResult result)
    {
        _result = result;
        Text = "검사 내역 · DriveTree";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Theme.Background;
        ForeColor = Theme.Ink;
        Font = Theme.BodyFont;
        ClientSize = new Size(840, 590);
        MinimumSize = new Size(720, 500);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18, 16, 18, 14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 154f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));

        layout.Controls.Add(new SummaryView(result) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) }, 0, 0);

        var issuesLabel = new Label
        {
            Text = result.Issues.Count > 0
                ? $"접근하지 못했거나 읽지 못한 폴더  {result.Issues.Count:N0}개  ·  최대 1,000개까지 표시"
                : "읽지 못한 폴더 기록",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.LabelFont,
            ForeColor = Theme.Muted,
            UseMnemonic = false,
            Margin = new Padding(4, 0, 0, 4)
        };
        layout.Controls.Add(issuesLabel, 0, 1);

        if (result.Issues.Count > 0)
        {
            var listHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(3, 3, 3, 3), Margin = new Padding(0) };
            var list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                ForeColor = Theme.Ink,
                Font = Theme.SmallFont,
                ShowItemToolTips = true,
                AccessibleName = "읽지 못한 폴더 목록"
            };
            list.Columns.Add("경로", 540, HorizontalAlignment.Left);
            list.Columns.Add("이유", 230, HorizontalAlignment.Left);
            list.BeginUpdate();
            try
            {
                foreach (var issue in result.Issues)
                {
                    var item = new ListViewItem(issue.Path) { ToolTipText = issue.Path };
                    item.SubItems.Add(issue.Reason);
                    list.Items.Add(item);
                }
            }
            finally
            {
                list.EndUpdate();
            }
            list.Resize += (_, _) =>
            {
                if (list.Columns.Count == 2)
                    list.Columns[1].Width = Math.Max(160, list.ClientSize.Width - list.Columns[0].Width - 4);
            };
            listHost.Controls.Add(list);
            layout.Controls.Add(listHost, 0, 2);
        }
        else
        {
            var emptyHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Margin = new Padding(0) };
            var message = new Label
            {
                Dock = DockStyle.Fill,
                Text = "기록된 접근 거부·읽기 실패 폴더가 없습니다.\n\n" +
                       "검사 합계와 볼륨 사용량의 차이는 NTFS 메타데이터, 디렉터리 인덱스, 재분석 지점 내부처럼\n" +
                       "파일 크기로 집계하지 않는 영역에서 생길 수 있습니다. 필요하면 관리자 권한으로 다시 검사하세요.",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.BodyFont,
                ForeColor = Theme.Muted,
                UseMnemonic = false
            };
            emptyHost.Controls.Add(message);
            layout.Controls.Add(emptyHost, 0, 2);
        }

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background, Margin = new Padding(0) };
        var close = new RoundedButton
        {
            Text = "닫기",
            Style = ButtonStyle.Secondary,
            BackColor = Theme.Background,
            FontPointSize = 9.2f,
            Size = new Size(96, 36),
            Anchor = AnchorStyles.Right | AnchorStyles.Bottom
        };
        close.Click += (_, _) => Close();
        footer.Controls.Add(close);
        footer.Resize += (_, _) => close.Location = new Point(footer.Width - close.Width, footer.Height - close.Height - 6);
        layout.Controls.Add(footer, 0, 3);

        Controls.Add(layout);
        CancelButton = close;
        AcceptButton = close;
        Shown += (_, _) =>
        {
            close.Location = new Point(footer.Width - close.Width, footer.Height - close.Height - 6);
            close.Focus();
        };
    }

    private sealed class SummaryView : BufferedControl
    {
        private readonly ScanResult _result;

        public SummaryView(ScanResult result)
        {
            _result = result;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Background);
            Theme.DrawCardBackground(g, CardBounds, S(14));

            var pad = S(18);
            var r = _result;
            Theme.DrawLeft(g, "검사 요약", Theme.SubheadingFont, Theme.Ink,
                new RectangleF(pad, S(12), Width - pad * 2, S(24)));

            var engine = r.EngineName + (string.IsNullOrEmpty(r.FallbackReason) ? string.Empty : " (자동 대체)");
            var timeText = $"{engine}  ·  {r.CompletedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}  ·  {ByteSize.FormatElapsed(r.Duration)}";
            Theme.DrawLeft(g, timeText, Theme.SmallFont, Theme.Muted,
                new RectangleF(pad, S(38), Width - pad * 2, S(20)));

            var coverage = r.Volume is null ? (double?)null : r.CoverageOfUsed;
            var coverageText = coverage.HasValue ? ByteSize.FormatShare(coverage.Value) : "—";
            var line2 = $"검사 크기 {ByteSize.Format(r.ScannedAllocatedBytes)}  /  볼륨 사용 {ByteSize.Format(r.UsedBytes)} ({coverageText})  ·  남은 공간 {ByteSize.Format(r.FreeBytes)}  ·  전체 {ByteSize.Format(r.TotalBytes)}";
            Theme.DrawLeft(g, line2, Theme.SmallFont, Theme.InkSecondary,
                new RectangleF(pad, S(60), Width - pad * 2, S(20)));

            var line3 = $"파일 {r.Root.TotalFiles:N0}  ·  폴더 {r.Root.TotalDirectories:N0}  ·  제외 폴더 {r.SkippedDirectories:N0} (접근 거부 {r.AccessDeniedDirectories:N0})  ·  " +
                        $"정션/링크 {r.ReparseDirectories:N0}  ·  하드 링크 별칭 {r.HardLinkAliases:N0}  ·  고아 파일 {r.OrphanFiles:N0}";
            Theme.DrawLeft(g, line3, Theme.SmallFont, Theme.InkSecondary,
                new RectangleF(pad, S(82), Width - pad * 2, S(20)));

            var line4 = string.IsNullOrEmpty(r.FallbackReason)
                ? $"NTFS 메타데이터·연결 해제 항목으로 제외 {ByteSize.Format(r.ExcludedBytes)} ({r.ExcludedFiles:N0}개)  ·  해석 못한 MFT 레코드 {r.InvalidRecords:N0}"
                : r.FallbackReason!;
            Theme.DrawLeft(g, line4, Theme.TinyFont, string.IsNullOrEmpty(r.FallbackReason) ? Theme.Muted : Theme.AmberInk,
                new RectangleF(pad, S(108), Width - pad * 2, S(20)));
            if (!string.IsNullOrEmpty(r.FallbackReason))
            {
                Theme.DrawLeft(g, $"제외 크기 {ByteSize.Format(r.ExcludedBytes)} ({r.ExcludedFiles:N0}개)  ·  해석 못한 MFT 레코드 {r.InvalidRecords:N0}",
                    Theme.TinyFont, Theme.Muted, new RectangleF(pad, S(126), Width - pad * 2, S(18)));
            }
        }
    }
}
