using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MiyaPlayer.Core;

namespace MiyaPlayer.Windows
{
    /// <summary>재생 정보 (Ctrl+F1): file, stream and live playback statistics.</summary>
    public class MediaInfoWindow : Window, IPlayerAware
    {
        private static MediaInfoWindow _instance;
        private readonly MainWindow _main;
        private readonly TextBox _file = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas, Malgun Gothic"), BorderThickness = new Thickness(0), TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly TextBox _live = new() { IsReadOnly = true, FontFamily = new FontFamily("Consolas, Malgun Gothic"), BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

        public static void ShowFor(MainWindow main)
        {
            if (_instance == null) { _instance = new MediaInfoWindow(main); _instance.Show(); }
            else _instance.Activate();
        }

        private MediaInfoWindow(MainWindow main)
        {
            _main = main;
            Owner = main;
            Ui.StyleWindow(this, "재생 정보", 620, 560, true);
            var tabs = new TabControl { Margin = new Thickness(8) };
            tabs.Items.Add(new TabItem { Header = "파일 정보", Content = _file });
            tabs.Items.Add(new TabItem { Header = "재생 정보", Content = _live });
            var copy = Ui.Btn("복사", () => { try { Clipboard.SetText(_file.Text + "\n\n" + _live.Text); } catch { } });
            var close = Ui.Btn("닫기", Close); close.IsCancel = true;
            var dp = new DockPanel();
            var bar = Ui.ButtonBar(close, copy);
            DockPanel.SetDock(bar, Dock.Bottom);
            dp.Children.Add(bar); dp.Children.Add(tabs);
            Content = dp;
            _timer.Tick += async (_, __) => await RefreshLive();
            Loaded += async (_, __) => { await RefreshFile(); await RefreshLive(); _timer.Start(); };
            Closed += (_, __) => { _timer.Stop(); _instance = null; };
        }

        public async void OnFileChanged() => await RefreshFile();

        private async System.Threading.Tasks.Task<string> G(string prop) => await _main.P.Mpv.GetStringAsync(prop) ?? "-";

        private async System.Threading.Tasks.Task RefreshFile()
        {
            var P = _main.P;
            if (P.Stopped) { _file.Text = "재생 중인 파일이 없습니다."; return; }
            var sb = new StringBuilder();
            var path = P.CurrentPath;
            sb.AppendLine("■ 파일");
            sb.AppendLine($"  경로        : {path}");
            if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                sb.AppendLine($"  크기        : {Fmt.Size(fi.Length)} ({fi.Length:N0} 바이트)");
                sb.AppendLine($"  수정한 날짜 : {fi.LastWriteTime}");
            }
            sb.AppendLine($"  컨테이너    : {await G("file-format")}");
            sb.AppendLine($"  재생 시간   : {Fmt.TimeMs(P.Duration)}");
            sb.AppendLine($"  제목        : {await G("media-title")}");
            sb.AppendLine($"  챕터        : {P.Chapters.Count}개");
            sb.AppendLine();
            sb.AppendLine("■ 영상");
            sb.AppendLine($"  코덱        : {await G("video-format")}  ({await G("video-codec")})");
            sb.AppendLine($"  해상도      : {await G("video-params/w")} x {await G("video-params/h")}  (표시 {P.VideoW} x {P.VideoH})");
            sb.AppendLine($"  화면 비율   : {await G("video-params/aspect")}");
            sb.AppendLine($"  프레임      : {await G("container-fps")} fps");
            sb.AppendLine($"  픽셀 형식   : {await G("video-params/pixelformat")}  {await G("video-params/hw-pixelformat")}");
            sb.AppendLine($"  색 공간     : {await G("video-params/colormatrix")} / {await G("video-params/primaries")} / {await G("video-params/gamma")}");
            sb.AppendLine($"  색 범위     : {await G("video-params/colorlevels")}");
            sb.AppendLine();
            sb.AppendLine("■ 소리");
            sb.AppendLine($"  코덱        : {await G("audio-codec-name")}  ({await G("audio-codec")})");
            sb.AppendLine($"  샘플링      : {await G("audio-params/samplerate")} Hz");
            sb.AppendLine($"  채널        : {await G("audio-params/channel-count")} ({await G("audio-params/hr-channels")})");
            sb.AppendLine($"  샘플 형식   : {await G("audio-params/format")}");
            sb.AppendLine();
            sb.AppendLine("■ 트랙");
            foreach (var t in P.Tracks)
                sb.AppendLine($"  [{(t.Type == "video" ? "영상" : t.Type == "audio" ? "소리" : "자막")}] {t.Display}{(t.Selected ? "  ◀ 선택됨" : "")}{(t.ExternalFile != null ? "  " + t.ExternalFile : "")}");
            var meta = await _main.P.Mpv.GetAsync("filtered-metadata");
            if (meta.HasValue && meta.Value.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                sb.AppendLine();
                sb.AppendLine("■ 메타데이터");
                foreach (var p in meta.Value.EnumerateObject()) sb.AppendLine($"  {p.Name,-12}: {p.Value}");
            }
            _file.Text = sb.ToString();
        }

        private async System.Threading.Tasks.Task RefreshLive()
        {
            var P = _main.P;
            if (P.Stopped) { _live.Text = "재생 중인 파일이 없습니다."; return; }
            var sb = new StringBuilder();
            sb.AppendLine($"재생 위치          : {Fmt.TimeMs(P.Position)} / {Fmt.TimeMs(P.Duration)}");
            sb.AppendLine($"재생 속도          : {P.Speed:0.00}x");
            sb.AppendLine($"하드웨어 가속      : {await G("hwdec-current")}");
            sb.AppendLine($"영상 출력          : {await G("current-vo")}  ({await G("current-gpu-context")})");
            sb.AppendLine($"출력 fps           : {await G("estimated-vf-fps")}  / 화면 {await G("display-fps")} Hz");
            sb.AppendLine($"영상 비트레이트    : {Kbps(await G("video-bitrate"))}");
            sb.AppendLine($"소리 비트레이트    : {Kbps(await G("audio-bitrate"))}");
            sb.AppendLine($"버린 프레임        : 출력 {await G("frame-drop-count")} / 디코더 {await G("decoder-frame-drop-count")}");
            sb.AppendLine($"A/V 싱크 차이      : {await G("avsync")}");
            sb.AppendLine($"자막 싱크          : {P.SubDelay:+0.000;-0.000;0} 초");
            sb.AppendLine($"소리 싱크          : {P.AudioDelay:+0.000;-0.000;0} 초");
            sb.AppendLine($"소리 출력          : {await G("current-ao")}  {await G("audio-device")}");
            sb.AppendLine($"버퍼(캐시)         : {await G("demuxer-cache-duration")} 초");
            sb.AppendLine($"영상 필터          : {await G("vf")}");
            sb.AppendLine($"소리 필터          : {await G("af")}");
            _live.Text = sb.ToString();
        }

        private static string Kbps(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, Fmt.Inv, out var b) ? $"{b / 1000:0} kbps" : "-";
    }

    /// <summary>프로그램 정보 + 단축키 목록.</summary>
    public class AboutWindow : Window
    {
        public AboutWindow(MainWindow main)
        {
            Ui.StyleWindow(this, "프로그램 정보", 640, 620, true);
            var tabs = new TabControl { Margin = new Thickness(8) };
            var about = Ui.Stack(
                Ui.Text("MiyaPlayer 1.0", 22, bold: true),
                Ui.Text("광고 없는 개인용 동영상 플레이어", dim: true),
                new Border { Height = 14 },
                Ui.Text("· 재생 엔진: mpv (LGPL) — FFmpeg 기반, 거의 모든 동영상/음악/자막 형식 지원", wrap: true),
                Ui.Text("· 썸네일 · GIF · 소리 캡처 · 스냅샷: ffmpeg (설치되어 있을 때)", wrap: true),
                Ui.Text("· 설정 위치: " + Store.Dir, wrap: true),
                Ui.Text("· 캡처 저장 위치: " + Store.CaptureDirPath, wrap: true),
                Ui.Text("· mpv 위치: " + (main.P.Mpv?.MpvPath ?? "-"), wrap: true),
                Ui.Text("· ffmpeg 위치: " + (FFmpeg.Path_ ?? "없음"), wrap: true),
                new Border { Height = 14 },
                Ui.Text("광고, 온라인 서비스, 로그인, 데이터 수집 기능이 전혀 없습니다.", wrap: true));
            about.Margin = new Thickness(16);
            tabs.Items.Add(new TabItem { Header = "정보", Content = about });

            var search = new TextBox { Margin = new Thickness(0, 0, 0, 6) };
            var list = new ListView { Background = Brushes.Transparent, Foreground = Ui.Res("FgBrush"), BorderThickness = new Thickness(0) };
            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "분류", Width = 60, DisplayMemberBinding = new System.Windows.Data.Binding("Category") });
            gv.Columns.Add(new GridViewColumn { Header = "기능", Width = 300, DisplayMemberBinding = new System.Windows.Data.Binding("Label") });
            gv.Columns.Add(new GridViewColumn { Header = "단축키", Width = 200, DisplayMemberBinding = new System.Windows.Data.Binding("Keys") });
            list.View = gv;
            void Fill()
            {
                var q = search.Text.Trim();
                list.ItemsSource = main.A.All.Where(a => q.Length == 0 || a.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Keys.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .Select(a => new { a.Category, a.Label, Keys = a.Keys.Replace("|", ", ") }).ToList();
            }
            search.TextChanged += (_, __) => Fill();
            Fill();
            var dp = new DockPanel { Margin = new Thickness(8) };
            var hint = Ui.Text("검색:", dim: true);
            var top = new DockPanel(); DockPanel.SetDock(hint, Dock.Left); hint.Margin = new Thickness(0, 0, 6, 6); top.Children.Add(hint); top.Children.Add(search);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top); dp.Children.Add(list);
            tabs.Items.Add(new TabItem { Header = "단축키", Content = dp });

            var close = Ui.Btn("닫기", Close); close.IsCancel = true; close.IsDefault = true;
            var root = new DockPanel();
            var bar = Ui.ButtonBar(close); DockPanel.SetDock(bar, Dock.Bottom);
            root.Children.Add(bar); root.Children.Add(tabs);
            Content = root;
        }
    }

    /// <summary>책갈피 편집 (B).</summary>
    public class BookmarkWindow : Window
    {
        public BookmarkWindow(MainWindow main)
        {
            Ui.StyleWindow(this, "책갈피 편집", 480, 440, true);
            Owner = main;
            var P = main.P;
            var mem = Store.GetMemory(P.CurrentPath, true);
            var list = new ListBox { Margin = new Thickness(10) };
            void Fill()
            {
                list.Items.Clear();
                foreach (var b in mem.Bookmarks.OrderBy(b => b.Time))
                    list.Items.Add(new ListBoxItem { Content = $"[{Fmt.TimeMs(b.Time)}]   {b.Title}", Tag = b });
                main.RefreshBookmarks();
                Store.Save();
            }
            Bookmark Sel() => (list.SelectedItem as ListBoxItem)?.Tag as Bookmark;
            list.MouseDoubleClick += (_, __) => { if (Sel() is { } b) P.SeekAbsolute(b.Time); };
            var buttons = new WrapPanel { Margin = new Thickness(10, 0, 10, 4) };
            buttons.Children.Add(Ui.Btn("현재 위치 추가", () => { mem.Bookmarks.Add(new Bookmark { Time = P.Position, Title = $"책갈피 {mem.Bookmarks.Count + 1}" }); Fill(); }));
            buttons.Children.Add(Ui.Btn("이동", () => { if (Sel() is { } b) P.SeekAbsolute(b.Time); }));
            buttons.Children.Add(Ui.Btn("이름 바꾸기", () =>
            {
                if (Sel() is not { } b) return;
                var n = InputBox.Show(this, "책갈피 이름", "책갈피 이름", b.Title);
                if (n != null) { b.Title = n; Fill(); }
            }));
            buttons.Children.Add(Ui.Btn("현재 위치로 변경", () => { if (Sel() is { } b) { b.Time = P.Position; Fill(); } }));
            buttons.Children.Add(Ui.Btn("삭제", () => { if (Sel() is { } b) { mem.Bookmarks.Remove(b); Fill(); } }));
            buttons.Children.Add(Ui.Btn("모두 삭제", () =>
            {
                if (Ui.Confirm(this, "이 파일의 책갈피를 모두 삭제할까요?", "책갈피", "모두 삭제")) { mem.Bookmarks.Clear(); Fill(); }
            }));
            var close = Ui.Btn("닫기", Close); close.IsCancel = true;
            var dp = new DockPanel();
            var bar = Ui.ButtonBar(close); DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            DockPanel.SetDock(buttons, Dock.Bottom); dp.Children.Add(buttons);
            var title = Ui.Text(Path.GetFileName(P.CurrentPath ?? ""), dim: true); title.Margin = new Thickness(12, 10, 12, 0);
            DockPanel.SetDock(title, Dock.Top); dp.Children.Add(title);
            dp.Children.Add(list);
            Content = dp;
            Fill();
        }
    }

    /// <summary>즐겨찾기 관리 (Alt+F).</summary>
    public class FavoritesWindow : Window
    {
        public FavoritesWindow(MainWindow main)
        {
            Ui.StyleWindow(this, "즐겨찾기 관리", 560, 420, true);
            Owner = main;
            var S = Store.Settings;
            var list = new ListBox { Margin = new Thickness(10) };
            void Fill(int sel = -1)
            {
                list.Items.Clear();
                foreach (var f in S.Favorites) list.Items.Add(new ListBoxItem { Content = (Directory.Exists(f) ? "📁  " : "🎞  ") + f, Tag = f });
                if (sel >= 0 && sel < list.Items.Count) list.SelectedIndex = sel;
                Store.Save();
            }
            string Sel() => (list.SelectedItem as ListBoxItem)?.Tag as string;
            void Open(bool append) { if (Sel() is { } f) { main.P.Open(new[] { f }, append); if (!append) Close(); } }
            list.MouseDoubleClick += (_, __) => Open(false);
            var buttons = new WrapPanel { Margin = new Thickness(10, 0, 10, 4) };
            buttons.Children.Add(Ui.Btn("열기", () => Open(false)));
            buttons.Children.Add(Ui.Btn("재생 목록에 추가", () => Open(true)));
            buttons.Children.Add(Ui.Btn("파일 추가", () =>
            {
                var d = new OpenFileDialog { Filter = MediaFiles.FileFilter, Multiselect = true };
                if (d.ShowDialog(this) == true) { S.Favorites.AddRange(d.FileNames.Where(f => !S.Favorites.Contains(f))); Fill(); }
            }));
            buttons.Children.Add(Ui.Btn("폴더 추가", () =>
            {
                var d = new OpenFolderDialog();
                if (d.ShowDialog(this) == true && !S.Favorites.Contains(d.FolderName)) { S.Favorites.Add(d.FolderName); Fill(); }
            }));
            buttons.Children.Add(Ui.Btn("위로", () =>
            {
                var i = list.SelectedIndex; if (i <= 0) return;
                (S.Favorites[i - 1], S.Favorites[i]) = (S.Favorites[i], S.Favorites[i - 1]); Fill(i - 1);
            }));
            buttons.Children.Add(Ui.Btn("아래로", () =>
            {
                var i = list.SelectedIndex; if (i < 0 || i >= S.Favorites.Count - 1) return;
                (S.Favorites[i + 1], S.Favorites[i]) = (S.Favorites[i], S.Favorites[i + 1]); Fill(i + 1);
            }));
            buttons.Children.Add(Ui.Btn("삭제", () => { var i = list.SelectedIndex; if (i >= 0) { S.Favorites.RemoveAt(i); Fill(Math.Min(i, S.Favorites.Count - 1)); } }));
            var close = Ui.Btn("닫기", Close); close.IsCancel = true;
            var dp = new DockPanel();
            var bar = Ui.ButtonBar(close); DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            DockPanel.SetDock(buttons, Dock.Bottom); dp.Children.Add(buttons);
            dp.Children.Add(list);
            Content = dp;
            Fill();
        }
    }
}
