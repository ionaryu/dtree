using System.Reflection;
using DriveTree.Core.Analysis;
using DriveTree.Core.Models;
using DriveTree.Core.Scanning;
using DriveTree.Core.Util;
using DriveTree.Services;

namespace DriveTree.UI;

internal sealed class MainForm : Form
{
    private const string ResultsHint = "Enter 열기  ·  Backspace 위로  ·  두 번 클릭 탐색";
    private const string LandingHint = "검사 시작을 누르면 폴더별 크기를 계산합니다";

    private readonly AppSettings _settings;
    private readonly string? _initialScanRoot;
    private readonly ScanEngineKind? _engineOverride;
    private readonly bool _isElevated;

    private readonly BrandHeader _header;
    private readonly Panel _bodyHost;
    private readonly ScanToolbar _toolbar;
    private readonly VolumeCard _volumeCard;
    private readonly NoticeBar _noticeBar;
    private readonly StatusBarView _statusBar;
    private readonly Panel _contentHost;
    private readonly LandingView _landing;
    private readonly ScanningView _scanningView;
    private readonly TableLayoutPanel _resultHost;
    private readonly FolderExplorer _explorer;
    private readonly TreemapView _treemap;
    private readonly SelectionCard _selectionCard;
    private readonly TableLayoutPanel _rightHost;

    private List<DriveOption> _drives = [];
    private string _targetPath = @"C:\";
    private ScanResult? _result;
    private DirNode? _currentFolder;
    private EntryView? _selectedEntry;
    private SizeMetric _metric = SizeMetric.Allocated;
    private CancellationTokenSource? _cts;
    private bool _scanRunning;
    private bool _exporting;
    private bool _closing;
    private bool _initialScanStarted;

    public MainForm(LaunchOptions options, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(options);
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _initialScanRoot = options.ScanRoot;
        _engineOverride = options.Engine;
        _isElevated = Elevation.IsElevated();

        AutoScaleMode = AutoScaleMode.None;
        Text = "DriveTree";
        BackColor = Theme.Background;
        ForeColor = Theme.Ink;
        Font = Theme.BaseFont;
        DoubleBuffered = true;
        KeyPreview = true;
        MinimumSize = new Size(1160, 780);
        ClientSize = new Size(1400, 900);
        StartPosition = FormStartPosition.CenterScreen;

        try
        {
            using var iconStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DriveTree.Assets.DriveTree.ico");
            if (iconStream is not null)
                Icon = new Icon(iconStream);
        }
        catch
        {
            // The embedded icon is optional for running the app.
        }

        _header = new BrandHeader { Dock = DockStyle.Top };
        _header.SetElevated(_isElevated);

        _bodyHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
        _toolbar = new ScanToolbar();
        _volumeCard = new VolumeCard();
        _noticeBar = new NoticeBar { Visible = false };
        _statusBar = new StatusBarView();
        _contentHost = new Panel { BackColor = Theme.Background };

        _landing = new LandingView { Dock = DockStyle.Fill };
        _scanningView = new ScanningView { Dock = DockStyle.Fill, Visible = false };

        _explorer = new FolderExplorer { Dock = DockStyle.Fill };
        _treemap = new TreemapView { Dock = DockStyle.Fill };
        _selectionCard = new SelectionCard { Dock = DockStyle.Fill };

        _rightHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Background
        };
        _rightHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _rightHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _rightHost.RowStyles.Add(new RowStyle(SizeType.Absolute, 196f));
        _rightHost.Controls.Add(_treemap, 0, 0);
        _rightHost.Controls.Add(_selectionCard, 0, 1);

        _resultHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0),
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Background,
            Visible = false
        };
        _resultHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57f));
        _resultHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 14f));
        _resultHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43f));
        _resultHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _resultHost.Controls.Add(_explorer, 0, 0);
        _resultHost.Controls.Add(_rightHost, 2, 0);

        _contentHost.Controls.Add(_landing);
        _contentHost.Controls.Add(_scanningView);
        _contentHost.Controls.Add(_resultHost);

        _bodyHost.Controls.Add(_toolbar);
        _bodyHost.Controls.Add(_volumeCard);
        _bodyHost.Controls.Add(_noticeBar);
        _bodyHost.Controls.Add(_statusBar);
        _bodyHost.Controls.Add(_contentHost);

        Controls.Add(_bodyHost);
        Controls.Add(_header);

        WireEvents();
        LoadDrives();
        ChooseInitialTarget();
        ApplyDpiMetrics();
        LayoutBody();
        LayoutResultHost();
        UpdateLandingConfiguration();
        UpdateWindowTitle();
        _statusBar.SetStatus("검사 준비됨", Theme.Subtle, LandingHint);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DwmChrome.Apply(Handle);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyDpiMetrics();
        RestoreWindowState();
        LayoutBody();
        LayoutResultHost();
        _header.Invalidate();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!string.IsNullOrWhiteSpace(_initialScanRoot) && !_initialScanStarted)
        {
            _initialScanStarted = true;
            BeginInvoke(new Action(() => { _ = StartScanAsync(_targetPath); }));
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyDpiMetrics();
        LayoutBody();
        LayoutResultHost();
        Invalidate(true);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        _cts?.Cancel();
        SaveWindowState();
        base.OnFormClosing(e);
    }

    private void WireEvents()
    {
        _bodyHost.Resize += (_, _) => LayoutBody();
        _contentHost.Resize += (_, _) => LayoutResultHost();

        _toolbar.DriveChosen += OnDriveChosen;
        _toolbar.BrowseRequested += BrowseForFolder;
        _toolbar.StartRequested += () => { _ = StartScanAsync(_targetPath); };
        _toolbar.CancelRequested += CancelScan;
        _toolbar.ElevateRequested += ElevateAndRestart;
        _toolbar.ReportRequested += () => { _ = SaveReportAsync(); };
        _landing.StartRequested += () => { _ = StartScanAsync(_targetPath); };

        _noticeBar.ActionClicked += ShowIssuesDialog;

        _explorer.SelectionChanged += OnExplorerSelectionChanged;
        _explorer.EntryActivated += ActivateEntry;
        _explorer.NavigateRequested += NavigateToFolder;
        _explorer.ContextRequested += ShowExplorerContextMenu;
        _explorer.MetricToggleRequested += ToggleMetric;

        _treemap.SelectionChanged += entry =>
        {
            if (!_scanRunning)
                _explorer.SelectEntry(entry);
        };
        _treemap.EntryActivated += ActivateEntry;

        _selectionCard.OpenRequested += OnSelectionOpenRequested;
        _selectionCard.NavigateRequested += entry => ActivateEntry(entry);
    }

    // ---------------------------------------------------------------------
    // Window and layout
    // ---------------------------------------------------------------------

    private void ApplyDpiMetrics()
    {
        MinimumSize = new Size(D(1160), D(780));
        _header.Height = D(72);
    }

    private void RestoreWindowState()
    {
        var saved = _settings;
        if (saved.HasSavedBounds && saved.WindowWidth >= 900 && saved.WindowHeight >= 650)
        {
            var rect = new Rectangle(saved.WindowX, saved.WindowY, saved.WindowWidth, saved.WindowHeight);
            var screen = Screen.AllScreens.FirstOrDefault(s => s.WorkingArea.IntersectsWith(rect));
            if (screen is not null)
            {
                var area = screen.WorkingArea;
                var width = Math.Min(rect.Width, area.Width);
                var height = Math.Min(rect.Height, area.Height);
                var x = Math.Min(Math.Max(rect.X, area.Left), area.Right - width);
                var y = Math.Min(Math.Max(rect.Y, area.Top), area.Bottom - height);
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(x, y, width, height);
                WindowState = saved.WindowMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
                return;
            }
        }

        if (DeviceDpi != 96)
        {
            ClientSize = new Size(Theme.Si(this, 1400), Theme.Si(this, 900));
            StartPosition = FormStartPosition.CenterScreen;
        }
        WindowState = FormWindowState.Maximized;
    }

    private void SaveWindowState()
    {
        try
        {
            _settings.LastTargetPath = _targetPath;
            _settings.WindowMaximized = WindowState == FormWindowState.Maximized;
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (bounds.Width >= 300 && bounds.Height >= 240)
            {
                _settings.HasSavedBounds = true;
                _settings.WindowX = bounds.X;
                _settings.WindowY = bounds.Y;
                _settings.WindowWidth = bounds.Width;
                _settings.WindowHeight = bounds.Height;
            }
            _settings.Save();
        }
        catch
        {
            // Never block closing because settings could not be written.
        }
    }

    private void LayoutBody()
    {
        if (_bodyHost.ClientSize.Width <= 0 || _bodyHost.ClientSize.Height <= 0)
            return;

        var s = DeviceDpi / 96f;
        int Px(float logical) => (int)Math.Round(logical * s);

        var horizontal = Px(22);
        var top = Px(14);
        var bottom = Px(10);
        var gap = Px(12);
        var width = Math.Max(Px(200), _bodyHost.ClientSize.Width - horizontal * 2);

        var y = top;
        _toolbar.SetBounds(horizontal, y, width, Px(78));
        y = _toolbar.Bottom + gap;

        _volumeCard.SetBounds(horizontal, y, width, Px(116));
        y = _volumeCard.Bottom + gap;

        if (_noticeBar.Visible)
        {
            _noticeBar.SetBounds(horizontal, y, width, Px(40));
            y = _noticeBar.Bottom + gap;
        }

        _statusBar.SetBounds(horizontal, _bodyHost.ClientSize.Height - bottom - Px(22), width, Px(22));
        var contentBottom = _statusBar.Top - Px(8);
        _contentHost.SetBounds(horizontal, y, width, Math.Max(Px(100), contentBottom - y));
    }

    private void LayoutResultHost()
    {
        var s = DeviceDpi / 96f;
        int Px(float logical) => (int)Math.Round(logical * s);
        _resultHost.ColumnStyles[1].Width = Px(14);
        _rightHost.RowStyles[1].Height = Px(196);
        _treemap.Margin = new Padding(0, 0, 0, Px(12));
    }

    private void ShowContent(Control control)
    {
        _landing.Visible = ReferenceEquals(control, _landing);
        _scanningView.Visible = ReferenceEquals(control, _scanningView);
        _resultHost.Visible = ReferenceEquals(control, _resultHost);
        control.BringToFront();
        if (ReferenceEquals(control, _resultHost))
            LayoutResultHost();
    }

    private int D(int logical) => Theme.Si(this, logical);

    // ---------------------------------------------------------------------
    // Target selection
    // ---------------------------------------------------------------------

    private void LoadDrives()
    {
        var list = new List<DriveOption>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                        continue;

                    var root = drive.Name.EndsWith('\\') ? drive.Name : drive.Name + "\\";
                    var letter = root.TrimEnd('\\', ':');
                    var label = string.Empty;
                    try
                    {
                        label = drive.VolumeLabel;
                    }
                    catch
                    {
                        // Removable media may not expose a label.
                    }

                    list.Add(new DriveOption
                    {
                        RootPath = root,
                        Letter = letter,
                        Label = label,
                        FreeBytes = drive.AvailableFreeSpace,
                        TotalBytes = drive.TotalSize
                    });
                }
                catch
                {
                    // A drive can disappear between enumeration and property access.
                }
            }
        }
        catch
        {
            // The picker remains empty; the current target stays usable.
        }

        list.Sort((a, b) => string.Compare(a.Letter, b.Letter, StringComparison.OrdinalIgnoreCase));
        _drives = list;
    }

    private void ChooseInitialTarget()
    {
        string target;
        if (!string.IsNullOrWhiteSpace(_initialScanRoot) && TryNormalizeDirectory(_initialScanRoot, out var fromArgs))
            target = fromArgs;
        else if (TryNormalizeDirectory(_settings.LastTargetPath, out var remembered))
            target = remembered;
        else if (Directory.Exists(@"C:\"))
            target = @"C:\";
        else
            target = _drives.Count > 0 ? _drives[0].RootPath : @"C:\";

        _targetPath = target;
        _toolbar.SetDrives(_drives, PathUtil.GetDriveRoot(target));
        _toolbar.SetTargetPath(target);
        _toolbar.SetResultAvailable(false);
        UpdateToolbarElevation();
        _volumeCard.SetPreview(VolumeSnapshot.TryCapture(target));
    }

    private static bool TryNormalizeDirectory(string? path, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
            return false;
        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            if (!Directory.Exists(full))
                return false;
            normalized = PathUtil.TrimTrailingSeparator(full);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OnDriveChosen(DriveOption drive)
    {
        if (!_scanRunning)
            SetTarget(drive.RootPath, clearResult: true);
    }

    private void BrowseForFolder()
    {
        if (_scanRunning)
            return;

        using var dialog = new FolderBrowserDialog
        {
            Description = "검사할 폴더를 선택하세요. 그 폴더와 하위 항목만 계산합니다.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
            SelectedPath = Directory.Exists(_targetPath) ? _targetPath : @"C:\"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            SetTarget(dialog.SelectedPath, clearResult: true);
    }

    private void SetTarget(string path, bool clearResult)
    {
        if (_scanRunning)
            return;
        if (!TryNormalizeDirectory(path, out var normalized))
        {
            ShowError("선택한 폴더를 찾을 수 없습니다.\n\n" + path);
            return;
        }

        _targetPath = normalized;
        _toolbar.SetDrives(_drives, PathUtil.GetDriveRoot(normalized));
        _toolbar.SetTargetPath(normalized);
        UpdateToolbarElevation();
        UpdateLandingConfiguration();
        UpdateWindowTitle();

        if (clearResult)
            ClearResult();
    }

    private void ClearResult()
    {
        _result = null;
        _currentFolder = null;
        _selectedEntry = null;
        _toolbar.SetResultAvailable(false);
        _treemap.Clear();
        _noticeBar.ClearNotice();
        _volumeCard.SetPreview(VolumeSnapshot.TryCapture(_targetPath));
        ShowContent(_landing);
        LayoutBody();
        _statusBar.SetStatus("검사 준비됨", Theme.Subtle, LandingHint);
    }

    private void UpdateToolbarElevation()
    {
        var canElevateUsefully = !_isElevated &&
                                 _engineOverride != ScanEngineKind.Directory &&
                                 ScanService.CanUseMft(_targetPath, isElevated: true);
        _toolbar.SetElevateAvailable(canElevateUsefully);
    }

    private void UpdateLandingConfiguration()
    {
        var eligibleWithAdmin = _engineOverride != ScanEngineKind.Directory &&
                                ScanService.CanUseMft(_targetPath, isElevated: true);
        _landing.Configure(_targetPath, _isElevated, eligibleWithAdmin);
    }

    private void UpdateWindowTitle()
    {
        try
        {
            if (PathUtil.IsDriveRoot(_targetPath))
            {
                Text = $"DriveTree — {PathUtil.GetDriveLetter(_targetPath)}: 공간 분석";
            }
            else
            {
                var name = PathUtil.GetDisplayName(_targetPath);
                if (name.Length > 28)
                    name = name[..27] + "…";
                Text = $"DriveTree — {name} 공간 분석";
            }
        }
        catch
        {
            Text = "DriveTree";
        }
    }

    // ---------------------------------------------------------------------
    // Scanning
    // ---------------------------------------------------------------------

    private async Task StartScanAsync(string targetPath)
    {
        if (_scanRunning)
            return;

        if (!TryNormalizeDirectory(targetPath, out var normalized))
        {
            ShowError("검사할 폴더를 찾을 수 없습니다.\n\n" + targetPath);
            return;
        }

        if (!string.Equals(normalized, _targetPath, StringComparison.OrdinalIgnoreCase))
        {
            SetTarget(normalized, clearResult: true);
        }
        _targetPath = normalized;

        if (_exporting)
        {
            _statusBar.SetStatus("보고서를 저장한 뒤 다시 시도하세요.", Theme.Amber, LandingHint);
            return;
        }

        _scanRunning = true;
        var cts = new CancellationTokenSource();
        _cts = cts;

        _toolbar.SetScanning(true);
        _scanningView.BeginScan(_targetPath, BuildEngineHint(_targetPath));
        ShowContent(_scanningView);
        _volumeCard.SetScanning(true);
        _noticeBar.ClearNotice();
        LayoutBody();
        _statusBar.SetStatus("검사를 준비하는 중…", Theme.Accent, "취소 버튼으로 중단할 수 있습니다");

        var progress = new Progress<ScanProgress>(OnScanProgress);
        var request = new ScanRequest
        {
            RootPath = _targetPath,
            Engine = _engineOverride ?? ScanEngineKind.Auto
        };

        ScanResult? result = null;
        Exception? error = null;
        var canceled = false;

        try
        {
            result = await Task.Run(() => ScanService.Scan(request, progress, cts.Token), cts.Token);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        catch (Exception ex)
        {
            error = ex;
            AppLog.Error($"Scan failed for {_targetPath}", ex);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
                _cts = null;
            cts.Dispose();
            _scanRunning = false;
            _scanningView.EndScan();
            _toolbar.SetScanning(false);
            _volumeCard.SetScanning(false);
        }

        if (_closing || IsDisposed)
            return;

        if (canceled)
        {
            RestoreAfterAbortedScan();
            if (_result is not null)
                _statusBar.SetStatus("검사를 취소했습니다. 이전 결과를 유지합니다.", Theme.Subtle, ResultsHint);
            else
                _statusBar.SetStatus("검사를 취소했습니다.", Theme.Subtle, LandingHint);
            return;
        }

        if (error is not null || result is null)
        {
            RestoreAfterAbortedScan();
            _statusBar.SetStatus("검사를 완료하지 못했습니다.", Theme.Red, _result is not null ? ResultsHint : LandingHint);
            ShowError("검사를 완료하지 못했습니다.\n\n" + (error?.Message ?? "알 수 없는 오류") +
                      $"\n\n자세한 내용은 로그에 기록했습니다.\n{AppLog.LogPath}");
            return;
        }

        _result = result;
        _targetPath = result.RootPath;
        _currentFolder = result.Root;
        _selectedEntry = null;
        _metric = SizeMetric.Allocated;

        LoadDrives();
        _toolbar.SetDrives(_drives, PathUtil.GetDriveRoot(_targetPath));
        _toolbar.SetTargetPath(_targetPath);
        _toolbar.SetResultAvailable(true);
        UpdateToolbarElevation();
        _volumeCard.SetResult(result);

        ShowContent(_resultHost);
        LoadFolder(result.Root);
        UpdateNotice();
        LayoutBody();
        UpdateCompletionStatus();
        UpdateWindowTitle();
        _explorer.Focus();

        AppLog.Info($"Scan complete: root={result.RootPath} engine={result.Engine} files={result.Root.TotalFiles} " +
                    $"allocated={result.Root.AllocatedSize} partial={result.IsPartial} duration={result.Duration.TotalSeconds:F1}s");
    }

    private string BuildEngineHint(string targetPath)
    {
        var requested = _engineOverride ?? ScanEngineKind.Auto;
        if (requested == ScanEngineKind.Directory)
            return _isElevated ? "폴더 탐색 · 관리자 권한" : "폴더 탐색 · 표준 권한";

        if (requested == ScanEngineKind.NtfsMft)
            return "NTFS 빠른 검사";

        if (ScanService.CanUseMft(targetPath))
            return "NTFS 빠른 검사 · 관리자 권한";
        if (ScanService.CanUseMft(targetPath, isElevated: true))
            return "폴더 탐색 · 표준 권한  (관리자 권한으로 다시 시작하면 더 빠르게 검사합니다)";
        return _isElevated ? "폴더 탐색 · 관리자 권한" : "폴더 탐색 · 표준 권한";
    }

    private void OnScanProgress(ScanProgress progress)
    {
        if (_closing || IsDisposed || !_scanRunning)
            return;

        _scanningView.UpdateProgress(progress);
        _volumeCard.SetProgress(progress);
        _statusBar.SetStatus(
            $"검사 중  ·  {progress.Files:N0}개 파일  ·  {ByteSize.Format(progress.Bytes)}  ·  {ByteSize.FormatElapsed(progress.Elapsed)}",
            Theme.Accent,
            "취소 버튼으로 중단할 수 있습니다");
    }

    private void CancelScan()
    {
        if (_cts is null || !_scanRunning)
            return;
        _cts.Cancel();
        _statusBar.SetStatus("검사를 취소하는 중…", Theme.Accent, "잠시만 기다려 주세요");
    }

    private void RestoreAfterAbortedScan()
    {
        if (_result is not null)
        {
            ShowContent(_resultHost);
            _volumeCard.SetResult(_result);
            _toolbar.SetResultAvailable(true);
            UpdateNotice();
            LayoutBody();
            UpdateCompletionStatus();
        }
        else
        {
            ShowContent(_landing);
            _volumeCard.SetPreview(VolumeSnapshot.TryCapture(_targetPath));
            _toolbar.SetResultAvailable(false);
            _noticeBar.ClearNotice();
            LayoutBody();
            UpdateLandingConfiguration();
            _statusBar.SetStatus("검사 준비됨", Theme.Subtle, LandingHint);
        }
    }

    private void ElevateAndRestart()
    {
        if (_scanRunning)
            return;

        var result = ElevationService.TryRestartElevated(_targetPath, out var error);
        switch (result)
        {
            case ElevationLaunchResult.Started:
                AppLog.Info($"Requested elevation for {_targetPath}");
                Close();
                break;
            case ElevationLaunchResult.Cancelled:
                _statusBar.SetStatus("관리자 권한 요청을 취소했습니다.", Theme.Subtle, _result is not null ? ResultsHint : LandingHint);
                break;
            default:
                ShowError("관리자 권한으로 다시 시작하지 못했습니다.\n\n" + (error ?? "알 수 없는 오류"));
                _statusBar.SetStatus("관리자 권한으로 다시 시작하지 못했습니다.", Theme.Red, _result is not null ? ResultsHint : LandingHint);
                break;
        }
    }

    // ---------------------------------------------------------------------
    // Result presentation
    // ---------------------------------------------------------------------

    private void LoadFolder(DirNode folder)
    {
        if (_result is null)
            return;

        _currentFolder = folder;
        _selectedEntry = null;
        var entries = folder.BuildEntries(_metric);
        _explorer.SetData(folder, entries, _metric);
        _treemap.SetData(entries, _metric, ScopeName(folder));
        _selectionCard.ShowFolderContext(folder, _result, _metric);
    }

    private static string ScopeName(DirNode folder)
    {
        if (folder.Parent is null && PathUtil.IsDriveRoot(folder.RootPath))
            return PathUtil.GetDriveLetter(folder.RootPath) + @":\";
        return string.IsNullOrEmpty(folder.Name) ? "(이름 없음)" : folder.Name;
    }

    private void NavigateToFolder(DirNode node)
    {
        if (_scanRunning || _result is null)
            return;
        if (node.IsSynthetic)
        {
            _statusBar.SetStatus("실제 경로가 없는 가상 폴더입니다.", Theme.Amber, ResultsHint);
            return;
        }
        LoadFolder(node);
        _explorer.Focus();
        if (_selectedEntry is null)
            UpdateCompletionStatus();
    }

    private void OnExplorerSelectionChanged(EntryView? entry)
    {
        _selectedEntry = entry;
        _treemap.SetSelected(entry);
        if (_result is null || _currentFolder is null)
            return;

        if (entry is null)
        {
            _selectionCard.ShowFolderContext(_currentFolder, _result, _metric);
            UpdateCompletionStatus();
            return;
        }

        _selectionCard.ShowEntry(entry, _currentFolder, _result, _metric);
        _statusBar.SetStatus(
            $"{entry.Name}  ·  {ByteSize.Format(entry.GetSize(_metric))}  ·  {ByteSize.FormatShare(entry.Share)}",
            Theme.Accent,
            ResultsHint);
    }

    private void ToggleMetric()
    {
        if (_scanRunning || _result is null || _currentFolder is null)
            return;
        _metric = _metric == SizeMetric.Allocated ? SizeMetric.Logical : SizeMetric.Allocated;
        LoadFolder(_currentFolder);
        _explorer.Focus();
        UpdateSelectionStatus();
    }

    private void UpdateSelectionStatus()
    {
        if (_selectedEntry is not null)
        {
            _statusBar.SetStatus(
                $"{_selectedEntry.Name}  ·  {ByteSize.Format(_selectedEntry.GetSize(_metric))}  ·  {ByteSize.FormatShare(_selectedEntry.Share)}",
                Theme.Accent,
                ResultsHint);
            return;
        }
        if (_currentFolder is not null)
            _statusBar.SetStatus(
                $"{ScopeName(_currentFolder)}  ·  {ByteSize.Format(_currentFolder.GetSize(_metric))}  ·  파일 {_currentFolder.TotalFiles:N0}개",
                Theme.InkSecondary,
                ResultsHint);
    }

    private void UpdateCompletionStatus()
    {
        if (_result is null)
            return;

        var result = _result;
        var tone = result.IsPartial || !string.IsNullOrEmpty(result.FallbackReason) ? Theme.Amber : Theme.Green;
        var text = $"{result.EngineName} 완료  ·  {ByteSize.Format(result.ScannedAllocatedBytes)}  ·  파일 {result.Root.TotalFiles:N0}개  ·  {ByteSize.FormatElapsed(result.Duration)}";
        if (result.IsPartial)
            text += "  ·  일부 폴더 제외";
        if (!string.IsNullOrEmpty(result.FallbackReason))
            text += "  ·  폴더 탐색으로 대체";
        _statusBar.SetStatus(text, tone, ResultsHint);
    }

    private void UpdateNotice()
    {
        if (_result is null || _scanRunning)
        {
            _noticeBar.ClearNotice();
            LayoutBody();
            return;
        }

        var result = _result;
        var parts = new List<string>();
        var info = false;

        if (!string.IsNullOrEmpty(result.FallbackReason))
            parts.Add(result.FallbackReason);

        if (result.AccessDeniedDirectories > 0)
            parts.Add($"관리자 권한이 없어 일부 폴더를 읽지 못했습니다. 접근 거부 {result.AccessDeniedDirectories:N0}개 · 결과가 실제 사용량보다 작을 수 있습니다.");
        if (result.UnreadableDirectories > 0)
            parts.Add($"읽지 못한 폴더가 {result.UnreadableDirectories:N0}개 있습니다.");
        if (result.InvalidRecords > 0)
            parts.Add($"해석하지 못한 MFT 레코드가 {result.InvalidRecords:N0}개 있습니다.");

        if (parts.Count == 0 && result.Volume is { UsedBytes: > 0 } volume)
        {
            var difference = volume.UsedBytes - result.Root.AllocatedSize;
            var threshold = Math.Max(volume.UsedBytes * 0.01, 256L * 1024 * 1024);
            if (difference > threshold)
            {
                parts.Add($"검사 합계가 볼륨 사용량보다 {ByteSize.Format(difference)} 적습니다. NTFS 메타데이터·디렉터리 인덱스·제외 항목은 파일 크기에 포함되지 않습니다.");
                info = result.Engine == ScanEngineUsed.NtfsMft;
            }
        }

        if (parts.Count == 0)
            _noticeBar.ClearNotice();
        else
            _noticeBar.ShowNotice(string.Join(" ", parts), info);
        LayoutBody();
    }

    private void ShowIssuesDialog()
    {
        if (_result is null)
            return;
        using var dialog = new IssuesDialog(_result) { Icon = Icon };
        dialog.ShowDialog(this);
    }

    // ---------------------------------------------------------------------
    // Actions on entries
    // ---------------------------------------------------------------------

    private void ActivateEntry(EntryView entry)
    {
        if (_scanRunning)
            return;

        if (entry.IsSynthetic)
        {
            _statusBar.SetStatus("실제 경로가 없는 가상 항목입니다.", Theme.Amber, ResultsHint);
            return;
        }

        if (entry.IsDirectory && entry.Directory is not null)
        {
            if (entry.Directory.IsReparsePoint)
            {
                var error = ShellService.OpenFolder(entry.GetFullPath());
                if (error is not null)
                {
                    ShowError("탐색기를 열지 못했습니다.\n\n" + error);
                    _statusBar.SetStatus("탐색기를 열지 못했습니다.", Theme.Red, ResultsHint);
                }
                else
                {
                    _statusBar.SetStatus("재분석 지점 내부는 검사하지 않았습니다. 탐색기에서 열었습니다.", Theme.Amber, ResultsHint);
                }
                return;
            }
            NavigateToFolder(entry.Directory);
            return;
        }

        if (entry.File is not null)
            OpenEntryInExplorer(entry);
    }

    private void OpenEntryInExplorer(EntryView entry)
    {
        if (!entry.CanOpenInExplorer)
        {
            _statusBar.SetStatus("이 항목은 실제 경로가 없어 탐색기에서 열 수 없습니다.", Theme.Amber, ResultsHint);
            return;
        }

        var error = entry.IsDirectory ? ShellService.OpenFolder(entry.GetFullPath()) : ShellService.RevealFile(entry.GetFullPath());
        if (error is not null)
        {
            ShowError("탐색기를 열지 못했습니다.\n\n" + error);
            _statusBar.SetStatus("탐색기를 열지 못했습니다.", Theme.Red, ResultsHint);
        }
        else
        {
            _statusBar.SetStatus(entry.IsDirectory ? "탐색기에서 폴더를 열었습니다." : "탐색기에서 파일 위치를 열었습니다.", Theme.Accent, ResultsHint);
        }
    }

    private void OnSelectionOpenRequested(EntryView? entry)
    {
        if (entry is not null)
        {
            OpenEntryInExplorer(entry);
            return;
        }

        if (_currentFolder is null)
            return;
        if (_currentFolder.IsSynthetic)
        {
            _statusBar.SetStatus("실제 경로가 없는 가상 폴더입니다.", Theme.Amber, ResultsHint);
            return;
        }

        var error = ShellService.OpenFolder(_currentFolder.GetFullPath());
        if (error is not null)
        {
            ShowError("탐색기를 열지 못했습니다.\n\n" + error);
            _statusBar.SetStatus("탐색기를 열지 못했습니다.", Theme.Red, ResultsHint);
        }
        else
        {
            _statusBar.SetStatus("탐색기에서 현재 폴더를 열었습니다.", Theme.Accent, ResultsHint);
        }
    }

    private void ShowExplorerContextMenu(EntryView? entry, Point screenPoint)
    {
        var menu = new ContextMenuStrip
        {
            Font = Theme.BodyFont,
            BackColor = Theme.Surface,
            ForeColor = Theme.Ink,
            ShowImageMargin = false
        };

        if (entry is not null)
        {
            var open = new ToolStripMenuItem(entry.IsDirectory ? "탐색기에서 열기" : "파일 위치 열기")
            {
                Enabled = entry.CanOpenInExplorer
            };
            open.Click += (_, _) => OpenEntryInExplorer(entry);
            menu.Items.Add(open);

            if (entry.IsDirectory && entry.Directory is { IsSynthetic: false, IsReparsePoint: false })
            {
                var enter = new ToolStripMenuItem("이 폴더로 들어가기");
                enter.Click += (_, _) => NavigateToFolder(entry.Directory);
                menu.Items.Add(enter);
            }

            menu.Items.Add(new ToolStripSeparator());
            var copy = new ToolStripMenuItem("경로 복사") { Enabled = entry.CanOpenInExplorer };
            copy.Click += (_, _) => CopyPathToClipboard(entry.GetFullPath());
            menu.Items.Add(copy);
        }
        else
        {
            if (_currentFolder is not null)
            {
                var open = new ToolStripMenuItem("현재 폴더를 탐색기에서 열기") { Enabled = !_currentFolder.IsSynthetic };
                open.Click += (_, _) => OnSelectionOpenRequested(null);
                menu.Items.Add(open);

                var copy = new ToolStripMenuItem("현재 폴더 경로 복사") { Enabled = !_currentFolder.IsSynthetic };
                copy.Click += (_, _) => CopyPathToClipboard(_currentFolder.GetFullPath());
                menu.Items.Add(copy);

                if (_currentFolder.Parent is not null)
                {
                    menu.Items.Add(new ToolStripSeparator());
                    var up = new ToolStripMenuItem("상위 폴더로");
                    up.Click += (_, _) => NavigateToFolder(_currentFolder.Parent);
                    menu.Items.Add(up);
                }
            }
        }

        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(screenPoint);
    }

    private void CopyPathToClipboard(string path)
    {
        try
        {
            Clipboard.SetText(path);
            _statusBar.SetStatus("경로를 클립보드에 복사했습니다.", Theme.Green, ResultsHint);
        }
        catch (Exception ex)
        {
            ShowError("경로를 복사하지 못했습니다.\n\n" + ex.Message);
            _statusBar.SetStatus("경로를 복사하지 못했습니다.", Theme.Red, ResultsHint);
        }
    }

    // ---------------------------------------------------------------------
    // Reports
    // ---------------------------------------------------------------------

    private async Task SaveReportAsync()
    {
        if (_result is null || _scanRunning || _exporting)
            return;

        var result = _result;
        var baseName = "DriveTree-" + SanitizeFileName(PathUtil.IsDriveRoot(result.RootPath)
            ? PathUtil.GetDriveLetter(result.RootPath) + "-drive"
            : PathUtil.GetDisplayName(result.RootPath)) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm");

        using var dialog = new SaveFileDialog
        {
            Title = "보고서 저장",
            Filter = "JSON 보고서 (*.json)|*.json|CSV 폴더 목록 (*.csv)|*.csv",
            FilterIndex = 1,
            FileName = baseName,
            AddExtension = true,
            OverwritePrompt = true,
            RestoreDirectory = true
        };
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (Directory.Exists(documents))
            dialog.InitialDirectory = documents;

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var path = dialog.FileName;
        var asJson = dialog.FilterIndex != 2;

        _exporting = true;
        _toolbar.SetReportEnabled(false);
        _statusBar.SetStatus("보고서를 저장하는 중…", Theme.Accent, ResultsHint);
        try
        {
            await Task.Run(() =>
            {
                if (asJson)
                    ReportExporter.WriteJson(result, path);
                else
                    ReportExporter.WriteCsv(result, path);
            });
            if (!_closing && !IsDisposed)
            {
                _statusBar.SetStatus($"보고서를 저장했습니다: {path}", Theme.Green, ResultsHint);
                _toolbar.SetReportEnabled(true);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error($"Report export failed: {path}", ex);
            if (!_closing && !IsDisposed)
            {
                ShowError("보고서를 저장하지 못했습니다.\n\n" + ex.Message);
                _statusBar.SetStatus("보고서를 저장하지 못했습니다.", Theme.Red, ResultsHint);
                _toolbar.SetReportEnabled(true);
            }
        }
        finally
        {
            _exporting = false;
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) || c == '\\' || c == '/' || c == ':' ? '_' : c).ToArray();
        var cleaned = new string(chars).Trim('_', ' ');
        if (string.IsNullOrEmpty(cleaned))
            cleaned = "scan";
        return cleaned.Length > 40 ? cleaned[..40] : cleaned;
    }

    private void ShowError(string message)
    {
        MessageBox.Show(this, message, "DriveTree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
