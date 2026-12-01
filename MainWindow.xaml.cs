using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using MiyaPlayer.Core;
using MiyaPlayer.Interop;
using MiyaPlayer.Windows;

namespace MiyaPlayer
{
    public partial class MainWindow : Window
    {
        public static readonly Color[] Accents =
        {
            Color.FromRgb(0x2B, 0xB3, 0xA3), Color.FromRgb(0x3D, 0x8B, 0xFD), Color.FromRgb(0xF5, 0x9E, 0x0B),
            Color.FromRgb(0xF0, 0x6A, 0x7C), Color.FromRgb(0xA7, 0x8B, 0xFA), Color.FromRgb(0x22, 0xC5, 0x5E), Color.FromRgb(0xEC, 0x48, 0x99)
        };

        internal readonly Player P = new();
        internal readonly ActionRegistry A = new();
        private AppSettings S => Store.Settings;
        private VideoHost _video;
        private IntPtr _hwnd;

        // window modes
        private bool _fullscreen, _fullWindow;
        private Rect _restoreBounds;
        private WindowState _restoreState;
        private bool _restorePlaylist;
        private ControlsOverlay _overlay;

        // mouse
        private Point _downPt;
        private bool _leftDown, _dragStarted;
        private readonly DispatcherTimer _clickTimer;
        private readonly DispatcherTimer _hideTimer;
        private DateTime _lastMouseMove = DateTime.MinValue;

        private bool _showRemaining;
        private bool _resizedForFile;
        private readonly DispatcherTimer _toastTimer;
        private readonly DispatcherTimer _sizeDebounce;
        private CancellationTokenSource _thumbCts;
        private readonly Dictionary<string, BitmapSource> _thumbCache = new();

        public MainWindow()
        {
            InitializeComponent();
            ApplyAccent();
            if (S.NativeTitleBar)
            {
                // native frame: Windows/DWM draws and resizes the frame (cheaper live resize than WindowChrome)
                System.Windows.Shell.WindowChrome.SetWindowChrome(this, null);
                TitleBar.Visibility = Visibility.Collapsed;
                BtnMenu.Visibility = Visibility.Visible;
                SourceInitialized += (_, __) => Ui.UseDarkTitleBar(this, 0x251F1D);
            }

            if (!double.IsNaN(S.WindowLeft) && !double.IsNaN(S.WindowTop))
            {
                var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
                if (vs.Contains(new Point(S.WindowLeft + 50, S.WindowTop + 20)))
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    Left = S.WindowLeft; Top = S.WindowTop;
                }
                else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = Math.Max(MinWidth, S.WindowWidth);
            Height = Math.Max(MinHeight, S.WindowHeight);

            _video = new VideoHost();
            VideoArea.Children.Insert(1, _video);

            _clickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Native.GetDoubleClickTime() + 10) };
            _clickTimer.Tick += (_, __) => { _clickTimer.Stop(); OnSingleClick(); };
            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _hideTimer.Tick += (_, __) => AutoHideTick();
            _hideTimer.Start();
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _toastTimer.Tick += (_, __) => { _toastTimer.Stop(); ToastBorder.Visibility = Visibility.Collapsed; };
            _sizeDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _sizeDebounce.Tick += (_, __) => { _sizeDebounce.Stop(); TryResizeToVideo(); };

            RegisterActions();
            WireUi();

            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(_hwnd).AddHook(WndHook);
            };
            Loaded += async (_, __) => { NameIconButtons(this); await StartEngineAsync(); MemoryTrim.Schedule(); };
            Closing += (_, __) => OnClosingWindow();
            StateChanged += (_, __) => OnStateChanged();
            App.FilesReceived += files =>
            {
                // "/cmd:<actionId>" runs a player action (scripting / remote control from the command line)
                var cmds = files.Where(f => f.StartsWith("/cmd:", StringComparison.OrdinalIgnoreCase)).Select(f => f[5..]).ToList();
                var media = files.Where(f => !f.StartsWith("/cmd:", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (media.Length > 0)
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    Activate();
                    P.Open(media);
                }
                foreach (var c in cmds) RunCommandLine(c);
            };
        }

        private void RunCommandLine(string c)
        {
            if (c.StartsWith("seek=", StringComparison.OrdinalIgnoreCase) && Fmt.TryParseTime(c[5..], out var t)) { P.SeekAbsolute(t); return; }
            if (c.StartsWith("volume=", StringComparison.OrdinalIgnoreCase) && double.TryParse(c[7..], System.Globalization.NumberStyles.Float, Fmt.Inv, out var v)) { P.SetVolume(v); return; }
            if (c.StartsWith("open=", StringComparison.OrdinalIgnoreCase)) { P.Open(new[] { c[5..] }); return; }
            if (c.StartsWith("append=", StringComparison.OrdinalIgnoreCase)) { P.Open(new[] { c[7..] }, append: true); return; }
            if (!A.Run(c)) P.Osd("알 수 없는 명령: " + c);
        }

        // ───────────────────────────── engine start ─────────────────────────────

        private async Task StartEngineAsync()
        {
            try
            {
                await P.StartAsync(_video.VideoHandle);
            }
            catch (Exception ex)
            {
                _video.Visibility = Visibility.Collapsed;
                LogoError.Text = ex.Message;
                return;
            }
                        _ = Task.Run(() => FFmpeg.Path_); // locate ffmpeg in the background (used for previews)
            P.Changed += OnPlayerChanged;
            P.FileLoaded += OnFileLoaded;
            P.PlaylistEnded += OnPlaylistEnded;
            P.FileEnded += OnFileEnded;
            P.Message += msg => { if (P.Stopped) Toast(msg); };
            P.Mpv.Exited += () => { LogoError.Text = "재생 엔진(mpv)이 종료되었습니다. 프로그램을 다시 시작하세요."; _video.Visibility = Visibility.Collapsed; };

            _ = Task.Delay(400).ContinueWith(_ => Dispatcher.Invoke(_video.DisableChildInput));
            _ = Task.Delay(1500).ContinueWith(_ => Dispatcher.Invoke(_video.DisableChildInput));
            UpdateAll();

            var startCmds = App.StartupFiles.Where(f => f.StartsWith("/cmd:", StringComparison.OrdinalIgnoreCase)).Select(f => f[5..]).ToList();
            var startMedia = App.StartupFiles.Where(f => !f.StartsWith("/cmd:", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (startMedia.Length > 0) P.Open(startMedia);
            else if (S.KeepPlaylist && S.LastPlaylist.Count > 0)
            {
                foreach (var p in S.LastPlaylist) P.Playlist.Add(PlaylistItem.From(p));
                P.MarkCurrent(S.LastPlaylistIndex);
                UpdatePlaylistCount();
            }
            if (S.PlaylistVisible) SetPlaylistVisible(true);
            if (S.FullscreenOnStart) SetFullscreen(true);
            ApplyOnTop();
            foreach (var c in startCmds) RunCommandLine(c);
        }

        private void OnClosingWindow()
        {
            if (_fullscreen || _fullWindow) SetFullscreen(false);
            if (WindowState == WindowState.Normal)
            {
                S.WindowLeft = Left; S.WindowTop = Top; S.WindowWidth = Width; S.WindowHeight = Height;
            }
            else
            {
                S.WindowLeft = RestoreBounds.Left; S.WindowTop = RestoreBounds.Top; S.WindowWidth = RestoreBounds.Width; S.WindowHeight = RestoreBounds.Height;
            }
            P.SavePosition(false);
            S.LastPlaylist = P.Playlist.Select(i => i.Path).ToList();
            S.LastPlaylistIndex = P.CurrentIndex;
            Store.Save();
            _overlay?.Close();
            foreach (Window w in Application.Current.Windows) if (w != this) try { w.Close(); } catch { }
            P.Mpv?.Dispose();
        }

        // ───────────────────────────── UI wiring ─────────────────────────────

        private void WireUi()
        {
            MainMenuButton.Click += (_, __) => ShowMainMenu(MainMenuButton);
            MinButton.Click += (_, __) => WindowState = WindowState.Minimized;
            MaxButton.Click += (_, __) => ToggleMaximize();
            CloseButton.Click += (_, __) => Close();
            PinButton.Click += (_, __) => A.Run("ontop.always");
            TitleBar.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) ToggleMaximize(); };

            BtnMenu.Click += (_, __) => ShowMainMenu(BtnMenu);
            BtnPlay.Click += (_, __) => A.Run("play.toggle");
            LogoOpenFile.Click += (_, __) => A.Run("open.file");
            LogoOpenFolder.Click += (_, __) => A.Run("open.folder");
            BtnStop.Click += (_, __) => A.Run("play.stop");
            BtnPrev.Click += (_, __) => A.Run("pl.prev");
            BtnNext.Click += (_, __) => A.Run("pl.next");
            BtnOpen.Click += (_, __) => A.Run("open.file");
            BtnOpen.MouseRightButtonUp += (_, e) => { ShowOpenMenu(BtnOpen); e.Handled = true; };
            BtnRepeat.Click += (_, __) => P.CycleRepeat();
            BtnShuffle.Click += (_, __) => P.ToggleShuffle();
            BtnSub.Click += (_, __) => ShowSubtitleMenu(BtnSub);
            BtnPlaylist.Click += (_, __) => A.Run("playlist");
            // less-used controls live in one menu instead of five always-visible icons
            BtnMore.Click += (_, __) => ShowMenuAt(BtnMore,
                Mi("repeat.none"), Mi("repeat.all"), Mi("repeat.one"), Mi("shuffle"), "-",
                Mi("cap.save"), Mi("panel"), Mi("prefs"));
            BtnFull.Click += (_, __) => A.Run("fullscreen");
            BtnMute.Click += (_, __) => A.Run("mute");
            VolBar.ValueChanged += v => P.SetVolume(v);
            TimeText.MouseLeftButtonUp += (_, __) => { _showRemaining = !_showRemaining; UpdateTime(); };

            Seek.SeekDragging += t => { P.SeekAbsolute(t, true); UpdateTime(t); };
            Seek.SeekRequested += t => P.SeekAbsolute(t);
            Seek.HoverChanged += OnSeekHover;

            ThumbPrev.Click += (_, __) => A.Run("pl.prev");
            ThumbPlay.Click += (_, __) => A.Run("play.toggle");
            ThumbNext.Click += (_, __) => A.Run("pl.next");
            ThumbPrev.ImageSource = GlyphImage("");
            ThumbNext.ImageSource = GlyphImage("");
            ThumbPlay.ImageSource = GlyphImage("");

            // video mouse
            _video.LeftDown += pt => { _leftDown = true; _dragStarted = false; _downPt = pt; };
            _video.LeftUp += pt =>
            {
                var wasDrag = _dragStarted;
                _leftDown = false; _dragStarted = false;
                if (!wasDrag && !P.Stopped && S.Click == ClickAction.PlayPause) _clickTimer.Start();
            };
            _video.LeftDoubleClick += _ => { _clickTimer.Stop(); OnDoubleClick(); };
            _video.RightClick += _ => ShowContextMenu();
            _video.MiddleClick += OnMiddleClick;
            _video.XButton += b => P.SeekRelative(b == 1 ? -S.SeekSmall : S.SeekSmall);
            _video.Wheel += OnWheel;
            _video.MouseMoved += OnVideoMouseMove;
            LogoPanel.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) A.Run("open.file"); };
            LogoPanel.MouseRightButtonUp += (_, __) => ShowContextMenu();
            VideoArea.PreviewMouseWheel += (_, e) => { OnWheel(e.Delta); e.Handled = true; };

            PreviewKeyDown += OnKeyDown;
            Drop += OnDrop;
            DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };

            WirePlaylist();
        }

        /// <summary>Icon-only buttons show a glyph; give screen readers the tooltip text as the name (WCAG 4.1.2).</summary>
        private static void NameIconButtons(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                NameIconButtons(VisualTreeHelper.GetChild(root, i));
            if (root is Button b && b.ToolTip is string tip && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(b)))
                System.Windows.Automation.AutomationProperties.SetName(b, tip);
        }

        private static ImageSource GlyphImage(string glyph)
        {
            var ft = new FormattedText(glyph, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16, Brushes.White, 1.0);
            var geo = ft.BuildGeometry(new Point(0, 0));
            var dg = new GeometryDrawing(Brushes.White, null, geo);
            var di = new DrawingImage(dg);
            di.Freeze();
            return di;
        }

        internal void ApplyAccent()
        {
            var c = Accents[Math.Clamp(S.AccentIndex, 0, Accents.Length - 1)];
            var b = new SolidColorBrush(c); b.Freeze();
            Application.Current.Resources["AccentBrush"] = b;
            if (Seek != null) { Seek.AccentBrush = b; Seek.InvalidateVisual(); }
            if (VolBar != null) { VolBar.AccentBrush = b; VolBar.InvalidateVisual(); }
        }

        // ───────────────────────────── player → UI ─────────────────────────────

        private void UpdateAll()
        {
            foreach (var w in new[] { "time", "duration", "pause", "volume", "idle", "title", "ab", "speed", "repeat", "chapters", "playlist" })
                OnPlayerChanged(w);
        }

        private void OnPlayerChanged(string what)
        {
            switch (what)
            {
                case "time":
                    if (!Seek.IsDragging) { Seek.Position = P.Position; UpdateTime(); }
                    Seek.CacheEnd = P.CacheEnd;
                    UpdateTaskbar();
                    break;
                case "duration": Seek.Duration = P.Duration; UpdateTime(); break;
                case "pause":
                    var glyph = P.Paused || P.Stopped ? "" : "";
                    BtnPlay.Content = glyph;
                    ThumbPlay.ImageSource = GlyphImage(glyph);
                    UpdateTaskbar();
                    ApplyOnTop();
                    break;
                case "volume":
                    VolBar.Maximum = S.LimitVolume100 ? 100 : 150;
                    VolBar.Value = P.Volume;
                    VolText.Text = P.Muted ? "음소거" : $"{P.Volume:0}%";
                    BtnMute.Content = P.Muted || P.Volume <= 0 ? "" : (P.Volume < 34 ? "" : P.Volume < 67 ? "" : "");
                    break;
                case "idle":
                case "path":
                case "title":
                    var stopped = P.Stopped;
                    _video.Visibility = stopped ? Visibility.Collapsed : Visibility.Visible;
                    // focus must not stay on a hidden empty-screen button (Space/Enter would reach it)
                    if (!stopped && LogoPanel.IsKeyboardFocusWithin) Keyboard.Focus(this);
                    LogoPanel.Visibility = stopped ? Visibility.Visible : Visibility.Collapsed;
                    if (stopped) RefreshLogoRecent();
                    var name = stopped ? "" : (MediaFiles.IsUrl(P.CurrentPath ?? "") ? (P.MediaTitle ?? P.CurrentPath) : Path.GetFileName(P.CurrentPath ?? P.MediaTitle ?? ""));
                    TitleText.Text = name;
                    Title = string.IsNullOrEmpty(name) ? "MiyaPlayer" : $"{name} - MiyaPlayer";
                    if (stopped) { Seek.Duration = 0; Seek.Position = 0; UpdateTime(); UpdateTaskbar(); }
                    OnPlayerChanged("pause");
                    UpdateTransportEnabled();
                    if (!stopped) _video.DisableChildInput();
                    break;
                case "ab":
                    Seek.SetLoop(P.AbA, P.AbB);
                    UpdateStatus();
                    break;
                case "speed": UpdateStatus(); break;
                case "repeat":
                    BtnRepeat.Content = S.Repeat == RepeatMode.One ? "" : "";
                    // toggles: on = accent, off = dim text (not the 38% "disabled" look)
                    BtnRepeat.SetResourceReference(ForegroundProperty, S.Repeat == RepeatMode.None ? "FgDimBrush" : "AccentBrush");
                    BtnRepeat.ToolTip = S.Repeat switch { RepeatMode.None => "반복 안 함", RepeatMode.All => "전체 영상 반복", _ => "영상 한 개 반복" };
                    BtnShuffle.SetResourceReference(ForegroundProperty, S.Shuffle ? "AccentBrush" : "FgDimBrush");
                    BtnShuffle.ToolTip = S.Shuffle ? "무작위 재생 켬" : "무작위 재생 끔";
                    BtnRepeat.Visibility = S.Repeat == RepeatMode.None ? Visibility.Collapsed : Visibility.Visible;
                    BtnShuffle.Visibility = S.Shuffle ? Visibility.Visible : Visibility.Collapsed;
                    StateGroup.Visibility = S.Repeat == RepeatMode.None && !S.Shuffle ? Visibility.Collapsed : Visibility.Visible;
                    break;
                case "chapters":
                    Seek.SetChapters(P.Chapters.Select(c => c.Time).ToList());
                    UpdateTransportEnabled();
                    break;
                case "playlist":
                    UpdatePlaylistCount();
                    UpdateTransportEnabled();
                    break;
                case "size":
                    // dwidth/dheight arrive as separate events: wait until both settle
                    _sizeDebounce.Stop(); _sizeDebounce.Start();
                    break;
            }
        }

        /// <summary>Actions that need a loaded file look (and are) disabled while nothing is playing.</summary>
        private void UpdateTransportEnabled()
        {
            var playing = !P.Stopped;
            BtnStop.IsEnabled = playing;
            BtnSub.IsEnabled = playing;
            var canSkip = P.Playlist.Count > 1 || (playing && P.Chapters.Count > 1);
            BtnPrev.IsEnabled = canSkip;
            BtnNext.IsEnabled = canSkip;
            BtnPlay.IsEnabled = playing || P.Playlist.Count > 0;
            Seek.IsEnabled = playing;
            Seek.Opacity = playing ? 1 : 0.38;
            TimeText.Opacity = playing ? 1 : 0.38;
        }

        private void UpdateTime(double? pos = null)
        {
            var p = pos ?? P.Position;
            if (P.Stopped) { TimeText.Text = "00:00 / 00:00"; return; }
            var hours = P.Duration >= 3600;
            TimeText.Text = _showRemaining
                ? $"-{Fmt.Time(Math.Max(0, P.Duration - p), hours)} / {Fmt.Time(P.Duration, hours)}"
                : $"{Fmt.Time(p, hours)} / {Fmt.Time(P.Duration, hours)}";
        }

        private void UpdateStatus()
        {
            var parts = new List<string>();
            if (Math.Abs(P.Speed - 1) > 0.001) parts.Add($"{P.Speed:0.0#}x");
            if (P.AbA >= 0 && P.AbB >= 0) parts.Add($"A-B {Fmt.Time(P.AbA)}~{Fmt.Time(P.AbB)}");
            else if (P.AbA >= 0) parts.Add($"A {Fmt.Time(P.AbA)}~");
            if (S.SectionSkipEnabled) parts.Add("구간 스킵");
            if (_gifStart >= 0) parts.Add("● GIF 녹화 중");
            if (_audioCapStart >= 0) parts.Add("● 소리 캡처 중");
            if (S.After != AfterPlayback.Nothing) parts.Add(S.After switch
            {
                AfterPlayback.ExitAfterFile => "재생 후 종료", AfterPlayback.ExitAfterList => "목록 후 종료",
                AfterPlayback.ShutdownAfterFile => "재생 후 시스템 종료", _ => "목록 후 시스템 종료"
            });
            StatusText.Text = string.Join("   ", parts);
        }

        private void UpdateTaskbar()
        {
            if (!S.ShowTaskbarProgress || P.Stopped || P.Duration <= 0) { Taskbar.ProgressState = TaskbarItemProgressState.None; return; }
            Taskbar.ProgressState = P.Paused ? TaskbarItemProgressState.Paused : TaskbarItemProgressState.Normal;
            Taskbar.ProgressValue = Math.Clamp(P.Position / P.Duration, 0, 1);
        }

        private void OnFileLoaded()
        {
            _resizedForFile = false;
            _thumbCache.Clear();
            MemoryTrim.Schedule(4000);
            RefreshBookmarks();
            _video.DisableChildInput();
            UpdateStatus();

            foreach (var w in OwnedWindows.OfType<IPlayerAware>()) w.OnFileChanged();
            foreach (Window w in Application.Current.Windows) if (w is IPlayerAware pa && w.Owner != this) pa.OnFileChanged();
            if (P.CurrentIndex >= 0 && P.CurrentIndex < P.Playlist.Count && P.Duration > 0)
                P.Playlist[P.CurrentIndex].DurationText = Fmt.Time(P.Duration);
            ScrollPlaylistToCurrent();
        }

        internal void RefreshBookmarks()
        {
            var mem = Store.GetMemory(P.CurrentPath, false);
            Seek.SetBookmarks(S.ShowSeekBookmarks && mem != null ? mem.Bookmarks.Select(b => b.Time).ToList() : null);
        }

        private void OnFileEnded()
        {
            if (S.After == AfterPlayback.ExitAfterFile) { Dispatcher.BeginInvoke(new Action(Close)); }
            else if (S.After == AfterPlayback.ShutdownAfterFile) { P.Pause(); ShutdownCountdown(); }
        }

        private void OnPlaylistEnded()
        {
            if (S.After == AfterPlayback.ExitAfterList) Dispatcher.BeginInvoke(new Action(Close));
            else if (S.After == AfterPlayback.ShutdownAfterList) ShutdownCountdown();
        }

        internal void Toast(string text)
        {
            ToastText.Text = text;
            ToastBorder.Visibility = Visibility.Visible;
            _toastTimer.Stop(); _toastTimer.Start();
        }

        // ───────────────────────────── seek preview ─────────────────────────────

        private async void OnSeekHover(double t, Point p)
        {
            if (t < 0 || P.Stopped || P.Duration <= 0) { SeekPopup.IsOpen = false; return; }
            SeekPreviewText.Text = Fmt.Time(t, P.Duration >= 3600);
            var path = P.CurrentPath;
            bool thumbs = S.SeekPreview && FFmpeg.Available && P.HasVideo && !string.IsNullOrEmpty(path) && File.Exists(path) && !_fullscreenOverlayActive;
            SeekPreviewImage.Visibility = thumbs ? Visibility.Visible : Visibility.Collapsed;
            SeekPopup.PlacementTarget = Seek;
            SeekPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            var w = thumbs ? 198 : 70;
            SeekPopup.HorizontalOffset = Math.Clamp(p.X - w / 2.0, -10, Seek.ActualWidth - w + 10);
            SeekPopup.VerticalOffset = -4;
            SeekPopup.IsOpen = true;
            if (!thumbs) return;

            var key = $"{Math.Round(t / 2) * 2:0}";
            if (_thumbCache.TryGetValue(key, out var cached)) { SeekPreviewImage.Source = cached; return; }
            _thumbCts?.Cancel();
            var cts = _thumbCts = new CancellationTokenSource();
            try
            {
                await Task.Delay(90, cts.Token);
                var bytes = await FFmpeg.FrameAsync(path, Math.Round(t / 2) * 2, 192, cts.Token);
                if (cts.IsCancellationRequested || bytes == null) return;
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = new MemoryStream(bytes); bmp.EndInit(); bmp.Freeze();
                if (_thumbCache.Count >= 60) _thumbCache.Clear(); // ~88 KB each
                _thumbCache[key] = bmp;
                if (SeekPopup.IsOpen) SeekPreviewImage.Source = bmp;
            }
            catch (TaskCanceledException) { }
            catch (OperationCanceledException) { }
            catch { }
        }

        // ───────────────────────────── mouse ─────────────────────────────

        private void OnSingleClick()
        {
            if (P.Stopped) return;
            if (S.Click == ClickAction.PlayPause) P.PlayPause();
        }

        private void OnDoubleClick()
        {
            if (P.Stopped) { A.Run("open.file"); return; }
            switch (S.DoubleClick)
            {
                case DoubleClickAction.Fullscreen: A.Run("fullscreen"); break;
                case DoubleClickAction.FullWindow: A.Run("fullwindow"); break;
                case DoubleClickAction.PlayPause: P.PlayPause(); break;
            }
        }

        private void OnMiddleClick()
        {
            switch (S.MiddleClick)
            {
                case MiddleClickAction.PlayPause: P.PlayPause(); break;
                case MiddleClickAction.Mute: P.ToggleMute(); break;
                case MiddleClickAction.Fullscreen: A.Run("fullscreen"); break;
            }
        }

        private void OnWheel(int delta)
        {
            if (P.Vr360) { P.VrZoom(delta > 0 ? -5 : 5); return; }
            int dir = delta > 0 ? 1 : -1;
            switch (S.Wheel)
            {
                case WheelAction.Volume: P.VolumeStep(dir); break;
                case WheelAction.VolumeReverse: P.VolumeStep(-dir); break;
                case WheelAction.Seek: P.SeekRelative(dir * S.SeekSmall); break;
                case WheelAction.SeekReverse: P.SeekRelative(-dir * S.SeekSmall); break;
                case WheelAction.Speed: P.SpeedStep(dir * 0.1); break;
            }
        }

        private void OnVideoMouseMove(Point pt, bool leftHeld)
        {
            _lastMouseMove = DateTime.Now;
            if (_video.HideCursor) { _video.HideCursor = false; Native.SetCursor(Native.LoadCursor(IntPtr.Zero, (IntPtr)32512)); }

            if (leftHeld && _leftDown && !_dragStarted)
            {
                var d = Math.Abs(pt.X - _downPt.X) + Math.Abs(pt.Y - _downPt.Y);
                if (d > 5)
                {
                    _dragStarted = true;
                    _clickTimer.Stop();
                    if (!P.Vr360 && S.DragMovesWindow && !_fullscreen && !_fullWindow && WindowState == WindowState.Normal)
                    {
                        _leftDown = false;
                        Native.ReleaseCapture();
                        Native.SendMessage(_hwnd, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
                        return;
                    }
                }
            }
            if (leftHeld && P.Vr360 && _dragStarted)
            {
                P.VrLook(-(pt.X - _downPt.X) * 0.15, (pt.Y - _downPt.Y) * 0.15);
                _downPt = pt;
            }

            if ((_fullscreen || _fullWindow) && _overlay != null)
            {
                Native.GetCursorPos(out var sp);
                var src = PresentationSource.FromVisual(this);
                var dip = src?.CompositionTarget.TransformFromDevice.Transform(new Point(sp.X, sp.Y)) ?? new Point(sp.X, sp.Y);
                if (dip.Y > Top + ActualHeight - 150) ShowOverlay();
            }
        }

        private bool _fullscreenOverlayActive => false;

        private void AutoHideTick()
        {
            var idle = (DateTime.Now - _lastMouseMove).TotalSeconds;
            if ((_fullscreen || _fullWindow))
            {
                if (idle > 2.2 && !P.Stopped)
                {
                    if (_overlay != null && _overlay.IsVisible && !_overlay.IsMouseOver && !SeekPopup.IsOpen && !AnyMenuOpen) _overlay.Hide();
                    if (!_video.HideCursor && (_overlay == null || !_overlay.IsVisible) && !AnyMenuOpen)
                    {
                        _video.HideCursor = true;
                        Native.GetCursorPos(out var sp);
                        Native.SetCursor(IntPtr.Zero);
                    }
                }
            }
        }

        private bool AnyMenuOpen => _openMenu != null && _openMenu.IsOpen;

        // ───────────────────────────── keyboard ─────────────────────────────

        /// <summary>Up to three recent files that still exist, as one-click rows on the empty screen.</summary>
        private void RefreshLogoRecent()
        {
            LogoRecent.Children.Clear();
            foreach (var path in S.RecentFiles.Where(f => !MediaFiles.IsUrl(f)).Take(8).Where(File.Exists).Take(3))
            {
                var row = new DockPanel();
                var folder = new TextBlock { Text = Path.GetFileName(Path.GetDirectoryName(path)) ?? "", Foreground = (Brush)FindResource("FgDimBrush"),
                    FontSize = 12, Margin = new Thickness(16, 0, 0, 0), MaxWidth = 120, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(folder, Dock.Right);
                row.Children.Add(folder);
                row.Children.Add(new TextBlock { Text = Path.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                var b = new Button { Content = row, Style = (Style)FindResource("RowButton"), ToolTip = path };
                System.Windows.Automation.AutomationProperties.SetName(b, "최근 재생: " + Path.GetFileName(path));
                var p = path;
                b.Click += (_, __) => P.Open(new[] { p });
                LogoRecent.Children.Add(b);
            }
            LogoRecentPanel.Visibility = LogoRecent.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            // a focused, visible button (empty screen) gets Enter/Space itself instead of the player shortcut
            if (e.OriginalSource is Button fb && fb.IsVisible && Keyboard.Modifiers == ModifierKeys.None && key is Key.Enter or Key.Space) return;
            if (e.OriginalSource is TextBox) { if (key == Key.Escape) { Keyboard.Focus(this); e.Handled = true; } return; }
            var mods = Keyboard.Modifiers;
            if (PlaylistBox.IsKeyboardFocusWithin && mods == ModifierKeys.None &&
                (key is Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown))
                return;
            if (PlaylistBox.IsKeyboardFocusWithin && HandlePlaylistKey(key, mods)) { e.Handled = true; return; }

            var g = ActionRegistry.GestureFromKey(key, mods);
            if (g == null) return;
            var a = A.FindByGesture(g);
            if (a != null)
            {
                e.Handled = true;
                A.Run(a.Id);
            }
        }

        private IntPtr WndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_APPCOMMAND)
            {
                var cmd = (Native.HiWord(lParam) & ~0xF000);
                switch (cmd)
                {
                    case 14: A.Run("play.toggle"); handled = true; return (IntPtr)1;   // MEDIA_PLAY_PAUSE
                    case 46: P.Play(); handled = true; return (IntPtr)1;                // MEDIA_PLAY
                    case 47: P.Pause(); handled = true; return (IntPtr)1;               // MEDIA_PAUSE
                    case 13: A.Run("play.stop"); handled = true; return (IntPtr)1;      // MEDIA_STOP
                    case 11: A.Run("pl.next"); handled = true; return (IntPtr)1;        // NEXTTRACK
                    case 12: A.Run("pl.prev"); handled = true; return (IntPtr)1;        // PREVIOUSTRACK
                    case 49: P.SeekRelative(S.SeekSmall); handled = true; return (IntPtr)1;  // FAST_FORWARD
                    case 50: P.SeekRelative(-S.SeekSmall); handled = true; return (IntPtr)1; // REWIND
                }
            }
            return IntPtr.Zero;
        }

        // ───────────────────────────── drag & drop ─────────────────────────────

        private void OnDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0) return;
            if (!P.Stopped && files.All(f => MediaFiles.Subtitle.Contains(Path.GetExtension(f))))
            {
                foreach (var f in files) P.AddSubtitle(f);
                return;
            }
            var append = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            P.Open(files, append);
            Activate();
        }

        // ───────────────────────────── window modes ─────────────────────────────

        private void OnStateChanged()
        {
            if (WindowState == WindowState.Minimized) MemoryTrim.Schedule(500);
            Root.Margin = !S.NativeTitleBar && WindowState == WindowState.Maximized && !_fullscreen && !_fullWindow ? new Thickness(7) : new Thickness(0);
            MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
        }

        private void ToggleMaximize()
        {
            if (_fullscreen || _fullWindow) { SetFullscreen(false); return; }
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        internal void SetFullscreen(bool on, bool fullWindow = false)
        {
            if (on == (_fullscreen || _fullWindow) && fullWindow == _fullWindow) return;
            if (on && (_fullscreen || _fullWindow)) SetFullscreen(false);
            if (on)
            {
                _restoreState = WindowState;
                _restoreBounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
                _restorePlaylist = PlaylistPanel.Visibility == Visibility.Visible;
                if (_restorePlaylist) SetPlaylistVisible(false, save: false);
                _fullscreen = !fullWindow; _fullWindow = fullWindow;
                TitleBar.Visibility = Visibility.Collapsed;
                ControlBarHost.Child = null;
                _overlay ??= new ControlsOverlay(this);
                _overlay.SetBar(ControlBar);
                WindowState = WindowState.Normal;
                ResizeMode = ResizeMode.NoResize;
                if (S.NativeTitleBar) WindowStyle = WindowStyle.None;
                var r = Native.GetMonitorRect(_hwnd, workArea: fullWindow);
                var src = PresentationSource.FromVisual(this);
                var m = src.CompositionTarget.TransformFromDevice;
                var tl = m.Transform(new Point(r.Left, r.Top));
                var br = m.Transform(new Point(r.Right, r.Bottom));
                Root.Margin = new Thickness(0);
                Left = tl.X; Top = tl.Y; Width = br.X - tl.X; Height = br.Y - tl.Y;
                BtnFull.Content = "";
                _lastMouseMove = DateTime.Now;
                ShowOverlay();
            }
            else
            {
                _fullscreen = _fullWindow = false;
                _overlay?.Hide();
                _overlay?.SetBar(null);
                ControlBarHost.Child = ControlBar;
                if (!S.NativeTitleBar) TitleBar.Visibility = Visibility.Visible;
                ResizeMode = ResizeMode.CanResize;
                if (S.NativeTitleBar) WindowStyle = WindowStyle.SingleBorderWindow;
                _video.HideCursor = false;
                Left = _restoreBounds.Left; Top = _restoreBounds.Top; Width = _restoreBounds.Width; Height = _restoreBounds.Height;
                WindowState = _restoreState == WindowState.Minimized ? WindowState.Normal : _restoreState;
                if (_restorePlaylist) SetPlaylistVisible(true, save: false);
                BtnFull.Content = "";
                if (P.FitMode == "fill" && _fillFromFullscreen) { P.SetFit("keep"); _fillFromFullscreen = false; }
            }
            OnStateChanged();
        }

        private bool _fillFromFullscreen;
        internal bool IsFullscreen => _fullscreen || _fullWindow;

        private void ShowOverlay()
        {
            if (_overlay == null || !(_fullscreen || _fullWindow)) return;
            _overlay.ShowAt(new Rect(Left, Top, ActualWidth, ActualHeight));
        }

        internal void ApplyOnTop()
        {
            var on = S.OnTop == OnTopMode.Always || (S.OnTop == OnTopMode.WhilePlaying && !P.Paused && !P.Stopped);
            if (Topmost != on) Topmost = on;
            PinButton.Foreground = S.OnTop == OnTopMode.Never ? (Brush)FindResource("FgBrush") : (Brush)FindResource("AccentBrush");
            PinButton.Content = S.OnTop == OnTopMode.Never ? "" : "";
        }

        /// <summary>Size the window so the video area is <paramref name="scale"/> × video size.</summary>
        internal void SizeWindowToVideo(double scale)
        {
            if (P.VideoW <= 0 || P.VideoH <= 0 || IsFullscreen) return;
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var src = PresentationSource.FromVisual(this);
            var m = src.CompositionTarget.TransformFromDevice;
            var vid = m.Transform(new Point(P.VideoW * scale, P.VideoH * scale));
            ApplyVideoAreaSize(vid.X, vid.Y, clampToScreen: true);
        }

        private void ApplyVideoAreaSize(double vw, double vh, bool clampToScreen)
        {
            var chromeW = ActualWidth - VideoArea.ActualWidth;
            var chromeH = ActualHeight - VideoArea.ActualHeight;
            var wa = Native.GetMonitorRect(_hwnd, true);
            var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var tl = m.Transform(new Point(wa.Left, wa.Top));
            var br = m.Transform(new Point(wa.Right, wa.Bottom));
            var maxW = (br.X - tl.X) - chromeW;
            var maxH = (br.Y - tl.Y) - chromeH;
            if (clampToScreen && (vw > maxW || vh > maxH))
            {
                var k = Math.Min(maxW / vw, maxH / vh);
                vw *= k; vh *= k;
            }
            var newW = Math.Max(MinWidth, vw + chromeW);
            var newH = Math.Max(MinHeight, vh + chromeH);
            // keep the window centred on its old centre, inside the work area
            var cx = Left + ActualWidth / 2; var cy = Top + ActualHeight / 2;
            Width = newW; Height = newH;
            Left = Math.Clamp(cx - newW / 2, tl.X, Math.Max(tl.X, br.X - newW));
            Top = Math.Clamp(cy - newH / 2, tl.Y, Math.Max(tl.Y, br.Y - newH));
        }

        internal void FitWindowToVideoAspect()
        {
            if (P.VideoW <= 0 || P.VideoH <= 0 || IsFullscreen) return;
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var aspect = (double)P.VideoW / P.VideoH;
            var vw = VideoArea.ActualWidth;
            ApplyVideoAreaSize(vw, vw / aspect, clampToScreen: true);
        }

        private void TryResizeToVideo()
        {
            if (_resizedForFile || !S.ResizeWindowToVideo || P.VideoW <= 0 || P.VideoH <= 0 || IsFullscreen || WindowState != WindowState.Normal) return;
            _resizedForFile = true;
            // fit to 100% but never larger than 80% of the work area
            var wa = Native.GetMonitorRect(_hwnd, true);
            var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var waSize = m.Transform(new Point(wa.Right - wa.Left, wa.Bottom - wa.Top));
            var vid = m.Transform(new Point(P.VideoW, P.VideoH));
            var k = Math.Min(1, Math.Min(waSize.X * 0.8 / vid.X, waSize.Y * 0.8 / vid.Y));
            ApplyVideoAreaSize(vid.X * k, vid.Y * k, clampToScreen: true);
        }

        internal void MoveWindow(double dx, double dy)
        {
            if (IsFullscreen || WindowState != WindowState.Normal) return;
            Left += dx; Top += dy;
        }

        internal void SnapWindow(int corner)
        {
            if (IsFullscreen) return;
            if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
            var wa = Native.GetMonitorRect(_hwnd, true);
            var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
            var tl = m.Transform(new Point(wa.Left, wa.Top));
            var br = m.Transform(new Point(wa.Right, wa.Bottom));
            double x = corner switch { 7 or 1 => tl.X, 9 or 3 => br.X - ActualWidth, _ => (tl.X + br.X - ActualWidth) / 2 };
            double y = corner switch { 7 or 9 => tl.Y, 1 or 3 => br.Y - ActualHeight, _ => (tl.Y + br.Y - ActualHeight) / 2 };
            Left = x; Top = y;
        }

        internal void ScaleWindow(double k)
        {
            if (IsFullscreen || WindowState != WindowState.Normal) return;
            var cx = Left + ActualWidth / 2; var cy = Top + ActualHeight / 2;
            Width = Math.Max(MinWidth, ActualWidth * k); Height = Math.Max(MinHeight, ActualHeight * k);
            Left = cx - Width / 2; Top = cy - Height / 2;
        }

        internal void FitDesktop()
        {
            if (IsFullscreen) return;
            WindowState = WindowState.Normal;
            if (P.VideoW > 0) ApplyVideoAreaSize(P.VideoW * 10, P.VideoH * 10, clampToScreen: true);
            else WindowState = WindowState.Maximized;
        }
    }
}
