using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using MiyaPlayer.Core;
using MiyaPlayer.Interop;
using MiyaPlayer.Windows;

namespace MiyaPlayer
{
    public partial class MainWindow
    {
        private double _gifStart = -1;
        private double _audioCapStart = -1;
        private ICollectionView _plView;

        // ───────────────────────────── open ─────────────────────────────

        internal void OpenFiles(bool append = false)
        {
            var dlg = new OpenFileDialog { Filter = MediaFiles.FileFilter, Multiselect = true, Title = append ? "재생 목록에 파일 추가" : "파일 열기" };
            if (Directory.Exists(S.LastOpenFolder)) dlg.InitialDirectory = S.LastOpenFolder;
            if (dlg.ShowDialog(this) != true) return;
            S.LastOpenFolder = Path.GetDirectoryName(dlg.FileNames[0]);
            P.Open(dlg.FileNames, append);
        }

        internal void OpenFolder(bool append = false)
        {
            var dlg = new OpenFolderDialog { Title = append ? "재생 목록에 폴더 추가" : "폴더 열기", Multiselect = true };
            if (Directory.Exists(S.LastOpenFolder)) dlg.InitialDirectory = S.LastOpenFolder;
            if (dlg.ShowDialog(this) != true) return;
            S.LastOpenFolder = dlg.FolderNames[0];
            P.Open(dlg.FolderNames, append);
        }

        private void OpenUrlDialog()
        {
            var url = InputBox.Show(this, "주소 열기", "재생할 주소(URL)를 입력하세요.\n(http, https, rtmp, rtsp 스트림 · 유튜브 등은 yt-dlp가 설치되어 있어야 합니다)",
                S.RecentUrls.FirstOrDefault() ?? "", S.RecentUrls);
            if (string.IsNullOrWhiteSpace(url)) return;
            url = url.Trim();
            S.RecentUrls.Remove(url); S.RecentUrls.Insert(0, url);
            if (S.RecentUrls.Count > 20) S.RecentUrls.RemoveRange(20, S.RecentUrls.Count - 20);
            P.Open(new[] { url });
        }

        private void OpenSubtitleDialog(bool secondary)
        {
            var dlg = new OpenFileDialog { Filter = MediaFiles.SubFilter, Title = secondary ? "두 번째 자막 열기" : "자막 파일 열기" };
            var cur = P.CurrentPath;
            if (!string.IsNullOrEmpty(cur) && File.Exists(cur)) dlg.InitialDirectory = Path.GetDirectoryName(cur);
            if (dlg.ShowDialog(this) == true) P.AddSubtitle(dlg.FileName, secondary);
        }

        private void OpenAudioDialog()
        {
            var dlg = new OpenFileDialog { Filter = "오디오 파일|" + string.Join(";", MediaFiles.Audio.Select(e => "*" + e)) + "|모든 파일|*.*", Title = "외부 오디오 파일 열기" };
            if (dlg.ShowDialog(this) == true) P.AddAudioFile(dlg.FileName);
        }

        private void OpenDvdDialog()
        {
            var dlg = new OpenFolderDialog { Title = "DVD 폴더(VIDEO_TS 또는 드라이브) 선택" };
            if (dlg.ShowDialog(this) != true) return;
            P.Open(new[] { "dvd://" + dlg.FolderName });
        }

        internal void CloseMedia()
        {
            if (IsFullscreen) SetFullscreen(false);
            P.Stop();
        }

        // ───────────────────────────── favorites / bookmarks ─────────────────────────────

        private void AddFavorite(bool folder)
        {
            var cur = P.CurrentPath;
            if (string.IsNullOrEmpty(cur)) return;
            var target = folder && File.Exists(cur) ? Path.GetDirectoryName(cur) : cur;
            if (!S.Favorites.Contains(target, StringComparer.OrdinalIgnoreCase)) S.Favorites.Add(target);
            Store.Save();
            P.Osd("즐겨찾기에 추가: " + Path.GetFileName(target.TrimEnd('\\')));
        }

        private void ShowFavorites() => new FavoritesWindow(this).ShowDialog();

        private void AddBookmark()
        {
            var mem = Store.GetMemory(P.CurrentPath, true);
            if (mem == null) return;
            mem.Bookmarks.Add(new Bookmark { Time = P.Position, Title = $"책갈피 {mem.Bookmarks.Count + 1}" });
            mem.Bookmarks.Sort((a, b) => a.Time.CompareTo(b.Time));
            mem.LastPlayed = DateTime.Now;
            Store.Save();
            RefreshBookmarks();
            P.Osd($"책갈피 추가: {Fmt.Time(P.Position)}");
        }

        private void JumpBookmark(int dir)
        {
            var mem = Store.GetMemory(P.CurrentPath, false);
            if (mem == null || mem.Bookmarks.Count == 0) { P.Osd("책갈피가 없습니다"); return; }
            var list = mem.Bookmarks.OrderBy(b => b.Time).ToList();
            var target = dir > 0 ? list.FirstOrDefault(b => b.Time > P.Position + 1) : list.LastOrDefault(b => b.Time < P.Position - 1);
            if (target == null) { P.Osd(dir > 0 ? "다음 책갈피가 없습니다" : "이전 책갈피가 없습니다"); return; }
            P.SeekAbsolute(target.Time);
            P.Osd($"책갈피: {target.Title} [{Fmt.Time(target.Time)}]");
        }

        private void ShowBookmarks() => new BookmarkWindow(this).ShowDialog();

        private void GotoDialog()
        {
            var s = InputBox.Show(this, "이동할 위치 직접 입력", $"이동할 시간을 입력하세요. (전체 {Fmt.Time(P.Duration, true)})\n예: 1:23:45, 83:20, 300, 50%", Fmt.Time(P.Position, true));
            if (string.IsNullOrWhiteSpace(s)) return;
            s = s.Trim();
            if (s.EndsWith("%") && double.TryParse(s.TrimEnd('%'), System.Globalization.NumberStyles.Float, Fmt.Inv, out var pct))
                P.SeekAbsolute(P.Duration * Math.Clamp(pct, 0, 100) / 100);
            else if (Fmt.TryParseTime(s, out var sec)) P.SeekAbsolute(sec);
            else P.Osd("시간 형식이 올바르지 않습니다");
        }

        private void CustomAspectDialog()
        {
            var s = InputBox.Show(this, "사용자 정의 비율", "화면 비율을 입력하세요. (예: 21:9, 2.39:1, 1.5)", P.AspectMode == "-1" ? "21:9" : P.AspectMode);
            if (!string.IsNullOrWhiteSpace(s)) P.SetAspect(s.Trim());
        }

        private void ShowSubtitleExplorer() => SubtitleExplorerWindow.ShowFor(this);

        // ───────────────────────────── capture ─────────────────────────────

        private async void CaptureCopy()
        {
            var tmp = P.TempShot();
            var f = await P.ScreenshotAsync(tmp);
            if (f == null) { P.Osd("화면 복사 실패"); return; }
            try
            {
                var bmp = LoadBitmap(f);
                Clipboard.SetImage(bmp);
                P.Osd("현재 화면을 클립보드에 복사했습니다");
            }
            catch (Exception ex) { P.Osd("화면 복사 실패: " + ex.Message); }
            finally { TryDelete(f); }
        }

        private async void CaptureSave()
        {
            var f = await P.ScreenshotAsync();
            P.Osd(f != null ? "화면 저장: " + Path.GetFileName(f) : "화면 저장 실패", 2000);
        }

        private async void CaptureBurst(int count, double interval)
        {
            P.Osd($"연속 화면 저장 시작 ({count}장)");
            int ok = 0;
            for (int i = 0; i < count && !P.Stopped; i++)
            {
                if (await P.ScreenshotAsync() != null) ok++;
                await Task.Delay(TimeSpan.FromSeconds(interval));
            }
            P.Osd($"연속 화면 저장 완료: {ok}장 → {Store.CaptureDir}", 2500);
        }

        private async void CaptureRegion()
        {
            var tmp = P.TempShot();
            var wasPaused = P.Paused;
            P.Pause();
            var f = await P.ScreenshotAsync(tmp);
            if (f == null) { P.Osd("화면 캡처 실패"); return; }
            var bmp = LoadBitmap(f);
            TryDelete(f);
            var w = new RegionCaptureWindow(bmp) { Owner = this };
            if (w.ShowDialog() == true && w.Result != null)
            {
                var ext = S.CaptureFormat == "jpg" ? "jpg" : "png";
                var name = Path.Combine(Store.CaptureDir, $"{SafeBaseName()}_{Fmt.FileTime(P.Position)}_part.{ext}");
                SaveBitmap(w.Result, name);
                P.Osd("부분 화면 저장: " + Path.GetFileName(name), 2000);
            }
            if (!wasPaused) P.Play();
        }

        private void OpenCaptureFolder() => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Store.CaptureDir}\"") { UseShellExecute = true });

        private string SafeBaseName()
        {
            var cur = P.CurrentPath;
            var n = string.IsNullOrEmpty(cur) || MediaFiles.IsUrl(cur) ? "capture" : Path.GetFileNameWithoutExtension(cur);
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        internal static BitmapSource LoadBitmap(string file)
        {
            var bmp = new BitmapImage();
            using (var fs = File.OpenRead(file))
            {
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = fs; bmp.EndInit();
            }
            bmp.Freeze();
            return bmp;
        }

        internal void SaveBitmap(BitmapSource bmp, string file)
        {
            BitmapEncoder enc = Path.GetExtension(file).ToLowerInvariant() is ".jpg" or ".jpeg"
                ? new JpegBitmapEncoder { QualityLevel = S.JpegQuality }
                : new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(file);
            enc.Save(fs);
        }

        private static void TryDelete(string f) { try { File.Delete(f); } catch { } }

        private async void MakeSnapshotSheet()
        {
            var file = P.CurrentPath;
            if (!FFmpeg.Available) { P.Osd("스냅샷을 만들려면 ffmpeg가 필요합니다"); return; }
            if (string.IsNullOrEmpty(file) || !File.Exists(file) || P.Duration <= 0) { P.Osd("로컬 동영상 파일에서만 만들 수 있습니다"); return; }
            int cols = Math.Clamp(S.SnapshotColumns, 1, 10), rows = Math.Clamp(S.SnapshotRows, 1, 12);
            int n = cols * rows;
            P.Osd($"스냅샷 만드는 중... ({n}장)", 3000);
            var times = Enumerable.Range(1, n).Select(i => P.Duration * i / (n + 1)).ToArray();
            var frames = new BitmapSource[n];
            var sem = new System.Threading.SemaphoreSlim(4);
            await Task.WhenAll(Enumerable.Range(0, n).Select(async i =>
            {
                await sem.WaitAsync();
                try
                {
                    var bytes = await FFmpeg.FrameAsync(file, times[i], 400, default);
                    if (bytes != null)
                    {
                        var b = new BitmapImage();
                        b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(bytes); b.EndInit(); b.Freeze();
                        frames[i] = b;
                    }
                }
                finally { sem.Release(); }
            }));
            var first = frames.FirstOrDefault(f => f != null);
            if (first == null) { P.Osd("스냅샷 생성 실패"); return; }

            double tw = 400, th = tw * first.PixelHeight / first.PixelWidth, gap = 6, header = 86;
            double W = cols * tw + (cols + 1) * gap, H = header + rows * th + (rows + 1) * gap;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x16, 0x17, 0x1B)), null, new Rect(0, 0, W, H));
                var tf = new Typeface("Malgun Gothic");
                var fi = new FileInfo(file);
                var info = $"{fi.Name}\n크기: {Fmt.Size(fi.Length)}   재생 시간: {Fmt.Time(P.Duration, true)}   해상도: {P.VideoW}x{P.VideoH}";
                dc.DrawText(new FormattedText(info, Fmt.Inv, FlowDirection.LeftToRight, tf, 17, Brushes.White, 1.0) { MaxTextWidth = W - 24 }, new Point(12, 12));
                for (int i = 0; i < n; i++)
                {
                    int r = i / cols, c = i % cols;
                    var x = gap + c * (tw + gap); var y = header + gap + r * (th + gap);
                    if (frames[i] != null) dc.DrawImage(frames[i], new Rect(x, y, tw, th));
                    var ft = new FormattedText(Fmt.Time(times[i], true), Fmt.Inv, FlowDirection.LeftToRight, tf, 14, Brushes.White, 1.0);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0)), null, new Rect(x + tw - ft.Width - 10, y + th - ft.Height - 6, ft.Width + 8, ft.Height + 2));
                    dc.DrawText(ft, new Point(x + tw - ft.Width - 6, y + th - ft.Height - 5));
                }
            }
            var rtb = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var outFile = Path.Combine(Store.CaptureDir, $"{SafeBaseName()}_snapshot.{(S.CaptureFormat == "jpg" ? "jpg" : "png")}");
            SaveBitmap(rtb, outFile);
            P.Osd("스냅샷 저장: " + Path.GetFileName(outFile), 2500);
            try { Process.Start(new ProcessStartInfo(outFile) { UseShellExecute = true }); } catch { }
        }

        private void ToggleGif()
        {
            var file = P.CurrentPath;
            if (_gifStart < 0)
            {
                if (!FFmpeg.Available || string.IsNullOrEmpty(file) || !File.Exists(file)) { P.Osd("GIF는 ffmpeg가 있고 로컬 파일일 때만 만들 수 있습니다", 2500); return; }
                _gifStart = P.Position;
                P.Osd("애니메이션 GIF 만들기 시작 (Ctrl+Shift+C로 중지)", 2000);
                UpdateStatus();
                return;
            }
            var start = _gifStart; var end = P.Position;
            _gifStart = -1; UpdateStatus();
            if (end <= start + 0.2) { P.Osd("GIF 구간이 너무 짧습니다"); return; }
            if (end - start > 60) end = start + 60;
            var outFile = Path.Combine(Store.CaptureDir, $"{SafeBaseName()}_{Fmt.FileTime(start)}.gif");
            P.Osd($"GIF 만드는 중... ({end - start:0.#}초)", 3000);
            var vf = $"fps={S.GifFps},scale={S.GifWidth}:-1:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4";
            _ = RunExport(new[] { "-hide_banner", "-loglevel", "error", "-y", "-ss", Fmt.N(start), "-t", Fmt.N(end - start), "-i", file, "-vf", vf, "-loop", "0", outFile }, outFile, "GIF");
        }

        private void ToggleAudioCapture()
        {
            var file = P.CurrentPath;
            if (_audioCapStart < 0)
            {
                if (!FFmpeg.Available || string.IsNullOrEmpty(file) || !File.Exists(file)) { P.Osd("소리 캡처는 ffmpeg가 있고 로컬 파일일 때만 가능합니다", 2500); return; }
                // with an A-B loop set, capture that section immediately
                if (P.AbA >= 0 && P.AbB > P.AbA)
                {
                    ExportAudio(file, P.AbA, P.AbB);
                    return;
                }
                _audioCapStart = P.Position;
                P.Osd("소리 캡처 시작 (Shift+G로 중지)", 2000);
                UpdateStatus();
                return;
            }
            var s = _audioCapStart; var e = P.Position;
            _audioCapStart = -1; UpdateStatus();
            if (e <= s + 0.2) { P.Osd("캡처 구간이 너무 짧습니다"); return; }
            ExportAudio(file, s, e);
        }

        private void ExportAudio(string file, double start, double end)
        {
            var audioTracks = P.Tracks.Where(t => t.Type == "audio" && !t.External).ToList();
            var sel = audioTracks.FindIndex(t => t.Selected);
            var outFile = Path.Combine(Store.CaptureDir, $"{SafeBaseName()}_{Fmt.FileTime(start)}.mp3");
            P.Osd($"소리 저장 중... ({end - start:0.#}초)", 2500);
            _ = RunExport(new[] { "-hide_banner", "-loglevel", "error", "-y", "-ss", Fmt.N(start), "-t", Fmt.N(end - start), "-i", file,
                "-map", $"0:a:{Math.Max(0, sel)}", "-vn", "-c:a", "libmp3lame", "-q:a", "2", outFile }, outFile, "소리");
        }

        private async Task RunExport(string[] args, string outFile, string what)
        {
            try
            {
                var r = await FFmpeg.RunAsync(args);
                if (r.code == 0 && File.Exists(outFile)) P.Osd($"{what} 저장 완료: {Path.GetFileName(outFile)}", 3000);
                else P.Osd($"{what} 저장 실패: {r.stderr?.Split('\n').FirstOrDefault()}", 3000);
            }
            catch (Exception ex) { P.Osd($"{what} 저장 실패: {ex.Message}", 3000); }
        }

        private async void SetWallpaper(int style)
        {
            if (style < 0)
            {
                Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, "", Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
                P.Osd("바탕 화면 배경을 지웠습니다");
                return;
            }
            var file = Path.Combine(Store.Dir, $"wallpaper_{DateTime.Now:yyyyMMddHHmmss}.png");
            foreach (var old in Directory.GetFiles(Store.Dir, "wallpaper_*.png")) TryDelete(old);
            if (await P.ScreenshotAsync(file, false) == null) { P.Osd("바탕 화면 설정 실패"); return; }
            using (var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                key?.SetValue("WallpaperStyle", style == 2 ? "2" : "0");
                key?.SetValue("TileWallpaper", style == 1 ? "1" : "0");
            }
            Native.SystemParametersInfo(Native.SPI_SETDESKWALLPAPER, 0, file, Native.SPIF_UPDATEINIFILE | Native.SPIF_SENDCHANGE);
            P.Osd("바탕 화면 배경으로 설정했습니다");
        }

        // ───────────────────────────── shutdown / exit ─────────────────────────────

        private void CycleAfter(bool shutdown)
        {
            if (shutdown)
                S.After = S.After switch { AfterPlayback.ShutdownAfterFile => AfterPlayback.ShutdownAfterList, AfterPlayback.ShutdownAfterList => AfterPlayback.Nothing, _ => AfterPlayback.ShutdownAfterFile };
            else
                S.After = S.After switch { AfterPlayback.ExitAfterFile => AfterPlayback.ExitAfterList, AfterPlayback.ExitAfterList => AfterPlayback.Nothing, _ => AfterPlayback.ExitAfterFile };
            P.Osd(S.After switch
            {
                AfterPlayback.ExitAfterFile => "파일 재생 완료 후 프로그램 종료",
                AfterPlayback.ExitAfterList => "목록 재생 완료 후 프로그램 종료",
                AfterPlayback.ShutdownAfterFile => "파일 재생 완료 후 시스템 종료",
                AfterPlayback.ShutdownAfterList => "목록 재생 완료 후 시스템 종료",
                _ => "재생 완료 후 동작 해제"
            }, 2000);
            UpdateStatus();
        }

        private void ShutdownCountdown()
        {
            var w = new CountdownWindow(30) { Owner = this };
            if (w.ShowDialog() == true)
            {
                Store.Save();
                Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
            }
            else
            {
                S.After = AfterPlayback.Nothing;
                UpdateStatus();
            }
        }

        // ───────────────────────────── windows ─────────────────────────────

        internal void ShowPrefs(string page = null)
        {
            var w = new PreferencesWindow(this, page) { Owner = this };
            w.ShowDialog();
        }

        internal void ShowControlPanel(string tab = null) => ControlPanelWindow.ShowFor(this, tab);
        private void ShowMediaInfo() => MediaInfoWindow.ShowFor(this);
        private void ShowAbout() => new AboutWindow(this) { Owner = this }.ShowDialog();

        /// <summary>Called after preferences are applied.</summary>
        internal void OnSettingsChanged()
        {
            RegisterActions();
            P.ApplyEngineSettings();
            ApplyAccent();
            ApplyOnTop();
            OnPlayerChanged("volume");
            OnPlayerChanged("repeat");
            UpdateStatus();
            RefreshBookmarks();
        }

        // ───────────────────────────── playlist panel ─────────────────────────────

        private void WirePlaylist()
        {
            _plView = CollectionViewSource.GetDefaultView(P.Playlist);
            PlaylistBox.ItemsSource = _plView;
            PlSearch.TextChanged += (_, __) =>
            {
                var q = PlSearch.Text.Trim();
                PlSearchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                _plView.Filter = q.Length == 0 ? null : o => ((PlaylistItem)o).Title.Contains(q, StringComparison.OrdinalIgnoreCase);
            };
            PlaylistBox.MouseDoubleClick += (_, e) =>
            {
                if (PlaylistBox.SelectedItem is PlaylistItem it && e.OriginalSource is FrameworkElement fe && fe.DataContext == it)
                    P.PlayIndex(P.Playlist.IndexOf(it));
            };
            PlClose.Click += (_, __) => SetPlaylistVisible(false);
            PlAddFile.Click += (_, __) => OpenFiles(true);
            PlAddFolder.Click += (_, __) => OpenFolder(true);
            PlRemove.Click += (_, __) => RemoveSelected();
            PlUp.Click += (_, __) => MoveSelected(-1);
            PlDown.Click += (_, __) => MoveSelected(1);
            PlSort.Click += (_, __) => ShowMenuAt(PlSort,
                Custom("오름차순으로 정렬", () => P.SortPlaylist(false, false)),
                Custom("내림차순으로 정렬", () => P.SortPlaylist(true, false)),
                Custom("폴더별로 정렬하기", () => P.SortPlaylist(false, true)));
            PlSave.Click += (_, __) => SavePlaylistDialog();
            PlMore.Click += (_, __) => ShowPlaylistMenu(PlMore);
            PlaylistBox.MouseRightButtonUp += (_, e) => { ShowPlaylistMenu(null); e.Handled = true; };
            Splitter.DragCompleted += (_, __) => S.PlaylistWidth = PlaylistCol.ActualWidth;

            // drag to reorder + drop files
            Point dragStart = default; PlaylistItem dragItem = null;
            PlaylistBox.PreviewMouseLeftButtonDown += (_, e) =>
            {
                dragStart = e.GetPosition(PlaylistBox);
                dragItem = (e.OriginalSource as FrameworkElement)?.DataContext as PlaylistItem;
            };
            PlaylistBox.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || dragItem == null || PlSearch.Text.Length > 0) return;
                var p = e.GetPosition(PlaylistBox);
                if (Math.Abs(p.Y - dragStart.Y) < 6) return;
                var item = dragItem; dragItem = null;
                DragDrop.DoDragDrop(PlaylistBox, new DataObject("miya-pl", item), DragDropEffects.Move);
            };
            PlaylistBox.Drop += (_, e) =>
            {
                var target = (e.OriginalSource as FrameworkElement)?.DataContext as PlaylistItem;
                if (e.Data.GetDataPresent("miya-pl"))
                {
                    var item = (PlaylistItem)e.Data.GetData("miya-pl");
                    var to = target != null ? P.Playlist.IndexOf(target) : P.Playlist.Count - 1;
                    P.MovePlaylistItem(P.Playlist.IndexOf(item), to);
                    PlaylistBox.SelectedItem = item;
                }
                else if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    P.Open((string[])e.Data.GetData(DataFormats.FileDrop), append: true);
                }
                e.Handled = true;
            };
            PlaylistBox.DragOver += (_, e) =>
            {
                e.Effects = e.Data.GetDataPresent("miya-pl") ? DragDropEffects.Move : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
        }

        private bool HandlePlaylistKey(Key key, ModifierKeys mods)
        {
            if (key == Key.Enter && mods == ModifierKeys.None && PlaylistBox.SelectedItem is PlaylistItem it) { P.PlayIndex(P.Playlist.IndexOf(it)); return true; }
            if (key == Key.Delete && mods == ModifierKeys.None) { RemoveSelected(); return true; }
            if (key == Key.Delete && mods == ModifierKeys.Shift) { RecycleSelected(); return true; }
            if (key == Key.A && mods == ModifierKeys.Control) { PlaylistBox.SelectAll(); return true; }
            return false;
        }

        private List<PlaylistItem> SelectedItems => PlaylistBox.SelectedItems.Cast<PlaylistItem>().ToList();

        private void RemoveSelected()
        {
            var sel = SelectedItems;
            if (sel.Count == 0) return;
            var idx = PlaylistBox.SelectedIndex;
            P.RemoveFromPlaylist(sel);
            if (P.Playlist.Count > 0) PlaylistBox.SelectedIndex = Math.Min(idx, P.Playlist.Count - 1);
        }

        private void RecycleSelected()
        {
            var sel = SelectedItems.Where(i => File.Exists(i.Path)).ToList();
            if (sel.Count == 0) return;
            if (!Ui.Confirm(this, $"선택한 파일 {sel.Count}개를 휴지통으로 보낼까요?", "휴지통으로 삭제", "휴지통으로 보내기")) return;
            foreach (var i in sel)
            {
                if (string.Equals(i.Path, P.CurrentPath, StringComparison.OrdinalIgnoreCase)) P.Stop();
                try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(i.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
                catch (Exception ex) { Ui.Alert(this, ex.Message, "삭제 실패", true); }
            }
            P.RemoveFromPlaylist(sel);
        }

        private void MoveSelected(int dir)
        {
            if (PlaylistBox.SelectedItem is not PlaylistItem it || PlSearch.Text.Length > 0) return;
            var i = P.Playlist.IndexOf(it);
            P.MovePlaylistItem(i, Math.Clamp(i + dir, 0, P.Playlist.Count - 1));
            PlaylistBox.SelectedItem = it;
            PlaylistBox.ScrollIntoView(it);
        }

        private void SavePlaylistDialog()
        {
            var dlg = new SaveFileDialog { Filter = "M3U 재생 목록|*.m3u8;*.m3u", FileName = "재생목록.m3u8", Title = "재생 목록 저장" };
            if (dlg.ShowDialog(this) == true) { P.SavePlaylistFile(dlg.FileName); Toast("재생 목록 저장: " + Path.GetFileName(dlg.FileName)); }
        }

        private void OpenPlaylistDialog()
        {
            var dlg = new OpenFileDialog { Filter = "재생 목록|*.m3u;*.m3u8;*.pls;*.asx;*.wpl;*.xspf", Title = "재생 목록 열기" };
            if (dlg.ShowDialog(this) == true) P.Open(new[] { dlg.FileName });
        }

        private void ShowPlaylistMenu(FrameworkElement anchor)
        {
            var sel = SelectedItems;
            var one = sel.Count == 1 ? sel[0] : null;
            var items = new object[]
            {
                Custom("재생", () => { if (one != null) P.PlayIndex(P.Playlist.IndexOf(one)); }, false, one != null, "Enter"),
                "-",
                Custom("목록에서 삭제", RemoveSelected, false, sel.Count > 0, "Del"),
                Custom("선택 안 된 파일 삭제", () => P.RemoveFromPlaylist(P.Playlist.Except(sel)), false, sel.Count > 0),
                Custom("존재하지 않는 파일 삭제", () => P.RemoveFromPlaylist(P.Playlist.Where(i => i.Missing))),
                Custom("전체 항목 목록에서 삭제", () => P.RemoveFromPlaylist(P.Playlist)),
                Custom("휴지통으로 삭제", RecycleSelected, false, sel.Count > 0, "Shift+Del"),
                "-",
                Custom("선택 파일 폴더 열기", () => { if (one != null && File.Exists(one.Path)) Process.Start("explorer.exe", $"/select,\"{one.Path}\""); }, false, one != null),
                Custom("파일명 수정...", () => RenameItem(one), false, one != null && File.Exists(one.Path)),
                Custom("파일 정보...", () => ShowItemInfo(one), false, one != null),
                "-",
                Custom("파일 추가...", () => OpenFiles(true)),
                Custom("폴더 추가...", () => OpenFolder(true)),
                Custom("주소 추가...", () =>
                {
                    var url = InputBox.Show(this, "주소 추가", "재생 목록에 추가할 주소(URL)", "");
                    if (!string.IsNullOrWhiteSpace(url)) P.Open(new[] { url.Trim() }, append: true);
                }),
                "-",
                Custom("오름차순으로 정렬", () => P.SortPlaylist(false, false)),
                Custom("내림차순으로 정렬", () => P.SortPlaylist(true, false)),
                Custom("폴더별로 정렬하기", () => P.SortPlaylist(false, true)),
                "-",
                Custom("전체 선택", () => PlaylistBox.SelectAll(), false, true, "Ctrl+A"),
                Custom("선택 반전", () =>
                {
                    var keep = P.Playlist.Except(sel).ToList();
                    PlaylistBox.SelectedItems.Clear();
                    foreach (var k in keep) PlaylistBox.SelectedItems.Add(k);
                }),
                "-",
                Custom("재생 목록 열기...", OpenPlaylistDialog),
                Custom("재생 목록 저장...", SavePlaylistDialog),
                Custom("재생 목록 유지하기 (다음 실행 시 복원)", () => S.KeepPlaylist = !S.KeepPlaylist, S.KeepPlaylist),
                "-",
                Mi("repeat.none"), Mi("repeat.all"), Mi("repeat.one"), Mi("shuffle"),
            };
            var cm = new ContextMenu();
            foreach (var i in items) cm.Items.Add(i is string s && s == "-" ? new Separator() : i);
            if (anchor != null) { cm.PlacementTarget = anchor; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Top; }
            else cm.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _openMenu = cm;
            cm.IsOpen = true;
        }

        private void RenameItem(PlaylistItem it)
        {
            if (it == null) return;
            var newName = InputBox.Show(this, "파일명 수정", "새 파일 이름", Path.GetFileName(it.Path));
            if (string.IsNullOrWhiteSpace(newName) || newName == Path.GetFileName(it.Path)) return;
            var dest = Path.Combine(Path.GetDirectoryName(it.Path), newName.Trim());
            bool isCurrent = string.Equals(it.Path, P.CurrentPath, StringComparison.OrdinalIgnoreCase) && !P.Stopped;
            double pos = P.Position;
            try
            {
                if (isCurrent) P.Stop();
                File.Move(it.Path, dest);
                var idx = P.Playlist.IndexOf(it);
                var ni = PlaylistItem.From(dest);
                P.Playlist[idx] = ni;
                if (Store.Memory.Remove(it.Path, out var mem)) Store.Memory[dest] = mem;
                if (isCurrent) { P.PlayIndex(idx); P.SeekAbsolute(pos); }
            }
            catch (Exception ex) { Ui.Alert(this, ex.Message, "파일명 수정 실패", true); }
        }

        private void ShowItemInfo(PlaylistItem it)
        {
            if (it == null) return;
            if (string.Equals(it.Path, P.CurrentPath, StringComparison.OrdinalIgnoreCase) && !P.Stopped) { ShowMediaInfo(); return; }
            var text = it.Path;
            if (File.Exists(it.Path))
            {
                var fi = new FileInfo(it.Path);
                text = $"이름: {fi.Name}\n폴더: {fi.DirectoryName}\n크기: {Fmt.Size(fi.Length)} ({fi.Length:N0} 바이트)\n수정한 날짜: {fi.LastWriteTime}";
                var mem = Store.GetMemory(it.Path, false);
                if (mem != null) text += $"\n마지막 재생: {mem.LastPlayed}\n이어보기 위치: {Fmt.Time(mem.Position, true)}\n책갈피: {mem.Bookmarks.Count}개";
            }
            Ui.Alert(this, text, "파일 정보", true);
        }

        private void UpdatePlaylistCount()
        {
            PlEmpty.Visibility = P.Playlist.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            PlCount.Text = P.Playlist.Count > 0 ? $"{(P.CurrentIndex >= 0 ? P.CurrentIndex + 1 : 0)} / {P.Playlist.Count}" : "";
        }

        private void ScrollPlaylistToCurrent()
        {
            if (P.CurrentIndex >= 0 && P.CurrentIndex < P.Playlist.Count && PlaylistPanel.Visibility == Visibility.Visible)
                PlaylistBox.ScrollIntoView(P.Playlist[P.CurrentIndex]);
        }

        internal void SetPlaylistVisible(bool on, bool save = true)
        {
            if (on && IsFullscreen) SetFullscreen(false);
            if (save) S.PlaylistVisible = on;
            if (on == (PlaylistPanel.Visibility == Visibility.Visible)) return;
            var growWindow = WindowState == WindowState.Normal && !IsFullscreen;
            var w = Math.Clamp(S.PlaylistWidth, 200, 600);
            if (on)
            {
                PlaylistPanel.Visibility = Visibility.Visible;
                Splitter.Visibility = Visibility.Visible;
                SplitterCol.Width = new GridLength(4);
                PlaylistCol.Width = new GridLength(w);
                if (growWindow) Width += w + 4;
                ScrollPlaylistToCurrent();
            }
            else
            {
                if (PlaylistCol.ActualWidth > 0) S.PlaylistWidth = PlaylistCol.ActualWidth;
                var cur = PlaylistCol.ActualWidth + 4;
                PlaylistPanel.Visibility = Visibility.Collapsed;
                Splitter.Visibility = Visibility.Collapsed;
                SplitterCol.Width = new GridLength(0);
                PlaylistCol.Width = new GridLength(0);
                if (growWindow) Width = Math.Max(MinWidth, Width - cur);
                Keyboard.Focus(this);
            }
        }

        private void TogglePlaylist() => SetPlaylistVisible(PlaylistPanel.Visibility != Visibility.Visible);

        private void FocusPlaylistSearch()
        {
            SetPlaylistVisible(true);
            PlSearch.Focus();
            PlSearch.SelectAll();
        }
    }
}
