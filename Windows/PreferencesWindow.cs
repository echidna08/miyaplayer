using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;
using MiyaPlayer.Core;

namespace MiyaPlayer.Windows
{
    /// <summary>환경 설정 (F5).</summary>
    public class PreferencesWindow : Window
    {
        private readonly MainWindow _main;
        private readonly string _snapshot;
        private AppSettings S => Store.Settings;
        private readonly ListBox _nav = new() { Width = 150, Margin = new Thickness(6), Background = Brushes.Transparent };
        private readonly ContentControl _page = new();
        private readonly Dictionary<string, Func<UIElement>> _pages = new();
        private readonly List<(string id, string title)> _order = new();
        private bool _applied;

        public PreferencesWindow(MainWindow main, string page)
        {
            _main = main;
            _snapshot = Store.Snapshot();
            Ui.StyleWindow(this, "환경 설정", 780, 620, true);

            Add("general", "일반", General);
            Add("playback", "재생 / 구간 스킵", Playback);
            Add("mouse", "마우스", Mouse);
            Add("subtitle", "자막", Subtitle);
            Add("audio", "소리", Audio);
            Add("video", "영상 / 엔진", Video);
            Add("capture", "화면 캡처", Capture);
            Add("keys", "단축키", Keys);
            Add("assoc", "파일 연결", Assoc);

            foreach (var (id, title) in _order) _nav.Items.Add(new ListBoxItem { Content = title, Tag = id, Padding = new Thickness(8, 6, 8, 6) });
            _nav.SelectionChanged += (_, __) => ShowPage((_nav.SelectedItem as ListBoxItem)?.Tag as string);

            var ok = Ui.Btn("확인", () => { Apply(); _applied = true; DialogResult = true; }); ok.IsDefault = true;
            ok.Style = (Style)Application.Current.Resources["AccentButton"];
            var cancel = Ui.Btn("취소", () => DialogResult = false); cancel.IsCancel = true;
            var apply = Ui.Btn("적용", Apply);
            var reset = Ui.Btn("모두 기본값으로", () =>
            {
                if (!Ui.Confirm(this, "모든 설정을 기본값으로 되돌릴까요?\n최근 파일, 즐겨찾기, 사용자 프리셋은 그대로 둡니다.", "환경 설정 초기화", "기본값으로 되돌리기")) return;
                Store.ResetToDefaults();
                Apply();
                ShowPage((_nav.SelectedItem as ListBoxItem)?.Tag as string);
            });
            // docked right in this order → reads 확인 · 취소 · 적용 from left to right
            var bar = Ui.ButtonBar(apply, cancel, ok);
            DockPanel.SetDock(reset, Dock.Left); bar.Children.Add(reset);

            var dp = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            var navBorder = new Border { Background = Ui.Res("BgBrush"), Child = _nav };
            DockPanel.SetDock(navBorder, Dock.Left); dp.Children.Add(navBorder);
            dp.Children.Add(_page);
            Content = dp;

            var start = _order.FindIndex(o => o.id == page);
            _nav.SelectedIndex = start >= 0 ? start : 0;
            Closed += (_, __) => { if (!_applied && DialogResult != true) { Store.Restore(_snapshot); _main.OnSettingsChanged(); } else Store.Save(); };
        }

        private void Add(string id, string title, Func<UIElement> build) { _order.Add((id, title)); _pages[id] = build; }
        private void ShowPage(string id) { if (id != null && _pages.TryGetValue(id, out var b)) _page.Content = Ui.Scroll(b()); }

        private void Apply()
        {
            _main.OnSettingsChanged();
            Store.Save();
        }

        private static ComboBox EnumCombo<T>(string[] labels, T value, Action<T> set) where T : struct, Enum
        {
            var values = Enum.GetValues<T>();
            return Ui.Combo(labels, Array.IndexOf(values, value), i => set(values[i]));
        }

        // ───────────────────────────── pages ─────────────────────────────

        private UIElement General()
        {
            var accents = Ui.Combo(new[] { "청록", "파랑", "주황", "빨강", "보라", "초록", "분홍" }, S.AccentIndex, i => { S.AccentIndex = i; _main.ApplyAccent(); });
            var mpvPath = Ui.Box(S.MpvPath, v => S.MpvPath = v);
            mpvPath.FontFamily = Ui.PathFont;
            var browse = Ui.Btn("찾아보기...", () =>
            {
                var d = new OpenFileDialog { Filter = "mpv.exe|mpv.exe" };
                if (d.ShowDialog(this) == true) mpvPath.Text = d.FileName;
            });
            var mpvRow = new DockPanel(); DockPanel.SetDock(browse, Dock.Right); browse.Margin = new Thickness(8, 0, 0, 0); mpvRow.Children.Add(browse); mpvRow.Children.Add(mpvPath);
            return Ui.Stack(
                Ui.Group("실행",
                    Ui.Check("하나의 창으로만 실행 (파일을 열면 기존 창에서 재생)", S.SingleInstance, v => S.SingleInstance = v),
                    Ui.Check("재생 목록 유지하기 (다음 실행 시 복원)", S.KeepPlaylist, v => S.KeepPlaylist = v),
                    Ui.Check("플레이어 실행 시 전체 화면으로 자동 전환", S.FullscreenOnStart, v => S.FullscreenOnStart = v),
                    Ui.Check("영상 재생 시 창 크기를 영상 크기에 맞추기", S.ResizeWindowToVideo, v => S.ResizeWindowToVideo = v)),
                Ui.Group("표시",
                    Ui.Check("화면에 메시지(OSD) 표시", S.ShowOsd, v => S.ShowOsd = v),
                    Ui.Check("탐색바에 마우스를 올리면 미리보기 이미지 표시 (ffmpeg 필요)", S.SeekPreview, v => S.SeekPreview = v),
                    Ui.Check("탐색바에 책갈피 표시", S.ShowSeekBookmarks, v => S.ShowSeekBookmarks = v),
                    Ui.Check("작업 표시줄 아이콘에 재생 진행률 표시", S.ShowTaskbarProgress, v => S.ShowTaskbarProgress = v),
                    Ui.Row("컬러 테마", accents)),
                Ui.Group("재생 엔진",
                    Ui.Row("mpv 경로", mpvRow),
                    Ui.Text("비워 두면 자동으로 찾아요. 바꾸면 프로그램을 다시 시작해야 적용됩니다.", dim: true, wrap: true),
                    Ui.PathText("현재 사용 중: " + (_main.P.Mpv?.MpvPath ?? "-"))),
                Ui.Group("기록",
                    Ui.Wrap(
                        Ui.Btn("최근 파일 기록 지우기", () => { S.RecentFiles.Clear(); S.RecentUrls.Clear(); }),
                        Ui.Btn("이어보기 위치/책갈피 기록 모두 지우기", () =>
                        {
                            if (Ui.Confirm(this, "모든 파일의 이어보기 위치, 싱크, 책갈피 기록을 지울까요?", "기록 지우기", "모두 지우기"))
                            { Store.Memory.Clear(); Store.Save(); _main.RefreshBookmarks(); }
                        }),
                        Ui.Btn("설정 폴더 열기", () => Process.Start("explorer.exe", $"\"{Store.Dir}\"")))));
        }

        private UIElement Playback()
        {
            return Ui.Stack(
                Ui.Group("재생",
                    Ui.Check("파일 열 때 마지막 재생 위치부터 열기 (이어보기)", S.ResumePlayback, v => S.ResumePlayback = v),
                    Ui.Check("파일 하나를 열면 같은 폴더의 영상도 재생 목록에 추가", S.AutoAddFolderFiles, v => S.AutoAddFolderFiles = v),
                    Ui.Check("재생 실패 시 다음 파일 자동 재생", S.PlayNextOnError, v => S.PlayNextOnError = v),
                    Ui.Check("정지 시 미디어 파일 닫기", S.CloseOnStop, v => S.CloseOnStop = v),
                    Ui.Check("영상 재생 중 화면 보호기/절전 모드 실행하지 않음", S.PreventScreenSaver, v => S.PreventScreenSaver = v),
                    Ui.Check("배속 재생 시 목소리 보정", S.PitchCorrection, v => S.PitchCorrection = v),
                    Ui.Check("키프레임 단위로 이동하기 (빠르지만 덜 정확함)", S.KeyframeSeek, v => S.KeyframeSeek = v),
                    Ui.Row("반복 재생", EnumCombo(new[] { "반복 안 함", "전체 영상 반복", "영상 한 개 반복" }, S.Repeat, v => S.Repeat = v)),
                    Ui.Check("무작위 재생", S.Shuffle, v => S.Shuffle = v),
                    Ui.Row("항상 위에", EnumCombo(new[] { "사용 안 함", "항상 위에", "재생 시에만 위에" }, S.OnTop, v => S.OnTop = v))),
                Ui.Group("이동 간격",
                    Ui.Row("← / → 키", Ui.Number(S.SeekSmall, 1, 600, 1, v => S.SeekSmall = v, "초")),
                    Ui.Row("Ctrl + ← / →", Ui.Number(S.SeekMedium, 1, 3600, 5, v => S.SeekMedium = v, "초")),
                    Ui.Row("Shift + ← / →", Ui.Number(S.SeekLarge, 1, 7200, 10, v => S.SeekLarge = v, "초")),
                    Ui.Row("볼륨 조절 단위", Ui.Number(S.VolumeStep, 1, 25, 1, v => S.VolumeStep = v, "%"))),
                Ui.Group("구간 스킵 (오프닝/엔딩 건너뛰기)",
                    Ui.Check("구간 스킵 사용 (Shift+')", S.SectionSkipEnabled, v => S.SectionSkipEnabled = v),
                    Ui.Row("앞부분 건너뛰기", Ui.Number(S.SkipStartSeconds, 0, 3600, 1, v => S.SkipStartSeconds = v, "초")),
                    Ui.Row("뒷부분 건너뛰기", Ui.Number(S.SkipEndSeconds, 0, 3600, 1, v => S.SkipEndSeconds = v, "초")),
                    Ui.Text("예: 드라마 오프닝 90초, 엔딩 120초를 건너뛰고 다음 화로 넘어갑니다.", dim: true, wrap: true)));
        }

        private UIElement Mouse()
        {
            return Ui.Stack(Ui.Group("마우스 동작",
                Ui.Row("휠", EnumCombo(new[] { "볼륨 조절", "볼륨 조절(역방향)", "영상 앞/뒤로 이동", "영상 앞/뒤로 이동(역방향)", "재생 속도 조절", "사용 안 함" }, S.Wheel, v => S.Wheel = v)),
                Ui.Row("왼쪽 클릭", EnumCombo(new[] { "재생/일시정지", "사용 안 함" }, S.Click, v => S.Click = v)),
                Ui.Row("왼쪽 더블클릭", EnumCombo(new[] { "전체 화면", "꽉 찬 화면", "재생/일시정지", "사용 안 함" }, S.DoubleClick, v => S.DoubleClick = v)),
                Ui.Row("가운데 클릭", EnumCombo(new[] { "재생/일시정지", "음소거", "전체 화면", "사용 안 함" }, S.MiddleClick, v => S.MiddleClick = v)),
                Ui.Check("영상 화면을 드래그해서 창 이동", S.DragMovesWindow, v => S.DragMovesWindow = v),
                Ui.Text("오른쪽 클릭은 항상 메뉴를 엽니다. 마우스 뒤로/앞으로 버튼은 영상을 뒤로/앞으로 이동합니다.", dim: true, wrap: true)));
        }

        private FrameworkElement ColorRow(string label, Func<string> get, Action<string> set)
        {
            var swatch = new Border { Width = 26, Height = 20, BorderBrush = Ui.Res("BorderBrush"), BorderThickness = new Thickness(1), Margin = new Thickness(6, 0, 6, 0) };
            var box = new TextBox { Width = 110, Text = get() };
            void Update()
            {
                try { swatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(box.Text)); set(box.Text); } catch { }
            }
            box.TextChanged += (_, __) => Update();
            var pick = Ui.Btn("선택...", () =>
            {
                using var cd = new System.Windows.Forms.ColorDialog { FullOpen = true };
                try { var c = (Color)ColorConverter.ConvertFromString(box.Text); cd.Color = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); } catch { }
                if (cd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    var alpha = box.Text.Length == 9 ? box.Text.Substring(1, 2) : "FF";
                    box.Text = $"#{alpha}{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
                }
            });
            Update();
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(box); sp.Children.Add(swatch); sp.Children.Add(pick);
            return Ui.Row(label, sp);
        }

        private UIElement Subtitle()
        {
            var ko = XmlLanguage.GetLanguage("ko-kr");
            var fonts = Fonts.SystemFontFamilies
                .Select(f => f.FamilyNames.TryGetValue(ko, out var n) ? n : f.Source)
                .Distinct().OrderBy(n => n).ToList();
            var fontBox = new ComboBox { IsEditable = true, Text = S.SubFont, MinWidth = 220, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var f in fonts) fontBox.Items.Add(f);
            fontBox.Text = S.SubFont;
            fontBox.SelectionChanged += (_, __) => { if (fontBox.SelectedItem is string s) S.SubFont = s; };
            fontBox.LostFocus += (_, __) => { if (!string.IsNullOrWhiteSpace(fontBox.Text)) S.SubFont = fontBox.Text; };
            var codepages = new[] { "cp949", "auto", "utf-8", "euc-kr", "shift_jis", "gb18030", "big5", "cp1252" };
            var cp = Ui.Combo(new[] { "한국어 CP949 (UTF-8은 자동 인식, 권장)", "자동 감지 (한글 SMI가 깨질 수 있음)", "유니코드 (UTF-8)", "한국어 (EUC-KR)", "일본어 (Shift-JIS)", "중국어 간체 (GB18030)", "중국어 번체 (Big5)", "서유럽 (CP1252)" },
                Math.Max(0, Array.IndexOf(codepages, S.SubCodepage)), i => S.SubCodepage = codepages[i]);
            return Ui.Stack(
                Ui.Group("자막 불러오기",
                    Ui.Check("영상과 같은 이름의 자막 자동으로 열기 (smi, srt, ass 등)", S.SubAutoLoad, v => S.SubAutoLoad = v),
                    Ui.Row("우선 자막 언어", Ui.Box(S.SubLanguages, v => S.SubLanguages = v, 200)),
                    Ui.Row("자막 인코딩", cp)),
                Ui.Group("자막 글꼴",
                    Ui.Row("글꼴", fontBox),
                    Ui.Row("글자 크기", Ui.Number(S.SubFontSize, 10, 150, 1, v => S.SubFontSize = v)),
                    Ui.Check("굵게", S.SubBold, v => S.SubBold = v),
                    ColorRow("글자 색", () => S.SubColor, v => S.SubColor = v),
                    ColorRow("윤곽선 색", () => S.SubBorderColor, v => S.SubBorderColor = v),
                    Ui.Row("윤곽선 두께", Ui.Number(S.SubBorderSize, 0, 10, 0.5, v => S.SubBorderSize = v)),
                    Ui.Row("그림자 깊이", Ui.Number(S.SubShadow, 0, 10, 0.5, v => S.SubShadow = v)),
                    Ui.Check("자막 뒤에 배경 상자 표시", S.SubBackground, v => S.SubBackground = v),
                    ColorRow("배경 상자 색 (#AARRGGBB)", () => S.SubBackColor, v => S.SubBackColor = v),
                    Ui.Check("ASS/SSA 자막에도 위 스타일 강제 적용", S.SubOverrideAss, v => S.SubOverrideAss = v)),
                Ui.Group("자막 위치",
                    Ui.Row("세로 위치 (화면의 %)", Ui.Number(S.SubPos, 0, 150, 1, v => S.SubPos = v, "%")),
                    Ui.Row("아래 여백", Ui.Number(S.SubMarginY, 0, 300, 2, v => S.SubMarginY = v)),
                    Ui.Row("두 번째 자막 위치 (%)", Ui.Number(S.SecondarySubPos, 0, 150, 1, v => S.SecondarySubPos = v, "%"))));
        }

        private UIElement Audio()
        {
            var dev = new ComboBox { MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left };
            var names = new List<string>();
            dev.Items.Add("불러오는 중...");
            Loaded += async (_, __) => { };
            _ = LoadDevices();
            async System.Threading.Tasks.Task LoadDevices()
            {
                var list = _main.P.Mpv != null ? await _main.P.Mpv.GetAsync("audio-device-list") : null;
                dev.Items.Clear();
                if (list.HasValue && list.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var d in list.Value.EnumerateArray())
                    {
                        names.Add(d.GetProperty("name").GetString());
                        dev.Items.Add(d.TryGetProperty("description", out var de) ? de.GetString() : names[^1]);
                    }
                dev.SelectedIndex = names.IndexOf(S.AudioDevice);
                dev.SelectionChanged += (_, __) => { if (dev.SelectedIndex >= 0) S.AudioDevice = names[dev.SelectedIndex]; };
            }
            return Ui.Stack(
                Ui.Group("출력",
                    Ui.Row("출력 장치", dev),
                    Ui.Check("볼륨 조절 범위를 100%로 제한 (끄면 150%까지 증폭)", S.LimitVolume100, v => S.LimitVolume100 = v),
                    Ui.Check("WASAPI 배타 모드 (다른 프로그램 소리 차단, 비트퍼펙트)", S.ExclusiveAudio, v => S.ExclusiveAudio = v),
                    Ui.Check("AC3 / DTS 디지털(S/PDIF·HDMI) 패스스루", S.SpdifPassthrough, v => S.SpdifPassthrough = v)),
                Ui.Group("효과",
                    Ui.Check("이퀄라이저 사용", S.EqEnabled, v => S.EqEnabled = v),
                    Ui.Check("노멀라이저 사용", S.Normalizer, v => S.Normalizer = v),
                    Ui.Row("평준화 수준 (1~10)", Ui.Number(S.NormalizerLevel, 1, 10, 1, v => S.NormalizerLevel = (int)v)),
                    Ui.Text("이퀄라이저 밴드와 프리셋, 음성 제거/강조, 잔향, 입체 효과는 제어창(F7)에서 조절합니다.", dim: true, wrap: true)));
        }

        private UIElement Video()
        {
            var vos = new[] { "gpu-next", "gpu", "direct3d" };
            return Ui.Stack(
                Ui.Group("디코더 / 출력",
                    Ui.Check("하드웨어 가속 사용 (GPU 디코딩, CPU 사용량 감소)", S.HardwareDecoding, v => S.HardwareDecoding = v),
                    Ui.Row("하드웨어 디코더", Ui.Combo(new[] { "자동 - 메모리 절약 (권장)", "NVIDIA 우선 (메모리 더 씀)", "Windows 기본 (DXVA/D3D11)", "사용 안 함 (CPU 디코딩)" },
                        Math.Max(0, Array.IndexOf(new[] { "smart", "nvidia-first", "windows", "off" }, S.HwdecMode)),
                        i => S.HwdecMode = new[] { "smart", "nvidia-first", "windows", "off" }[i])),
                    Ui.Text("자동: 영상을 GPU 메모리에서 바로 그려 메모리를 절반가량 덜 씁니다. 화면이 멈출 수 있는 녹화 영상(oCam 등 H.264 Baseline)만 NVIDIA 디코더로 엽니다.", dim: true, wrap: true),
                    Ui.Check("가벼운 렌더링 (저사양 PC용, 확대 화질 약간 낮음 · 재시작 후 적용)", S.LightRendering, v => S.LightRendering = v),
                    Ui.Check("Windows 기본 제목 표시줄 사용 (창 크기 조절이 빠름 · 재시작 후 적용)", S.NativeTitleBar, v => S.NativeTitleBar = v),
                    Ui.Check("메뉴·버튼 화면을 CPU로 그리기 (창 크기 조절이 빠르고 GPU 사용 감소 · 재시작 후 적용)", S.UiSoftwareRendering, v => S.UiSoftwareRendering = v),
                    Ui.Row("영상 출력 방식", Ui.Combo(new[] { "gpu-next (권장, 고화질)", "gpu (호환성)", "direct3d (구형 그래픽카드)" }, Math.Max(0, Array.IndexOf(vos, S.VideoOutput)), i => S.VideoOutput = vos[i])),
                    Ui.Text("영상 출력 방식은 프로그램을 다시 시작하면 적용됩니다.", dim: true, wrap: true)),
                Ui.Group("영상 조정",
                    Ui.Wrap(Ui.Btn("제어창에서 밝기/필터 조절 (F7)", () => _main.ShowControlPanel("video")))));
        }

        private UIElement Capture()
        {
            var folder = Ui.Box(S.CaptureFolder, v => S.CaptureFolder = v);
            folder.FontFamily = Ui.PathFont;
            var browse = Ui.Btn("찾아보기...", () =>
            {
                var d = new OpenFolderDialog();
                if (d.ShowDialog(this) == true) folder.Text = d.FolderName;
            });
            var row = new DockPanel(); DockPanel.SetDock(browse, Dock.Right); browse.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(browse); row.Children.Add(folder);
            var formats = new[] { "png", "jpg", "webp" };
            return Ui.Stack(
                Ui.Group("화면 저장",
                    Ui.Row("저장 폴더", row),
                    Ui.Text("비워 두면 사진 폴더 안의 MiyaPlayer 폴더에 저장합니다.", dim: true, wrap: true),
                    Ui.PathText("현재: " + Store.CaptureDirPath),
                    Ui.Row("파일 형식", Ui.Combo(new[] { "PNG (무손실)", "JPG", "WebP" }, Math.Max(0, Array.IndexOf(formats, S.CaptureFormat)), i => S.CaptureFormat = formats[i])),
                    Ui.Row("JPG 품질", Ui.Number(S.JpegQuality, 10, 100, 1, v => S.JpegQuality = (int)v)),
                    Ui.Check("자막도 함께 저장", S.CaptureWithSubtitles, v => S.CaptureWithSubtitles = v)),
                Ui.Group("스냅샷 (Ctrl+Q)",
                    Ui.Row("가로 개수", Ui.Number(S.SnapshotColumns, 1, 10, 1, v => S.SnapshotColumns = (int)v)),
                    Ui.Row("세로 개수", Ui.Number(S.SnapshotRows, 1, 12, 1, v => S.SnapshotRows = (int)v))),
                Ui.Group("애니메이션 GIF (Ctrl+Shift+C)",
                    Ui.Row("가로 크기", Ui.Number(S.GifWidth, 120, 1920, 10, v => S.GifWidth = (int)v, "px")),
                    Ui.Row("초당 프레임", Ui.Number(S.GifFps, 1, 30, 1, v => S.GifFps = (int)v, "fps"))),
                Ui.PathText("ffmpeg: " + (FFmpeg.Path_ ?? "찾을 수 없음 (스냅샷·GIF·소리 캡처·미리보기에 필요)")));
        }

        private UIElement Keys()
        {
            var search = new TextBox();
            var list = new ListView { Height = 320 };
            var gv = new GridView();
            gv.Columns.Add(new GridViewColumn { Header = "분류", Width = 55, DisplayMemberBinding = new System.Windows.Data.Binding("Category") });
            gv.Columns.Add(new GridViewColumn { Header = "기능", Width = 290, DisplayMemberBinding = new System.Windows.Data.Binding("Label") });
            gv.Columns.Add(new GridViewColumn { Header = "단축키", Width = 170, DisplayMemberBinding = new System.Windows.Data.Binding("Keys") });
            list.View = gv;
            // last column takes the rest of the width (no empty filler column at the right)
            list.SizeChanged += (_, __) =>
            {
                var w = list.ActualWidth - gv.Columns[0].Width - gv.Columns[1].Width - SystemParameters.VerticalScrollBarWidth - 8;
                if (w > 80) gv.Columns[2].Width = w;
            };
            void Fill()
            {
                var q = search.Text.Trim();
                var sel = (list.SelectedItem as KeyRow)?.Id;
                var rows = _main.A.All.Where(a => q.Length == 0 || a.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Keys.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .Select(a => new KeyRow { Id = a.Id, Category = a.Category, Label = a.Label, Keys = a.Keys.Replace("|", ", ") + (S.KeyOverrides.ContainsKey(a.Id) ? "  *" : "") }).ToList();
                list.ItemsSource = rows;
                if (sel != null) list.SelectedItem = rows.FirstOrDefault(r => r.Id == sel);
            }
            search.TextChanged += (_, __) => Fill();

            var capture = new TextBox { Width = 150, IsReadOnly = true, Text = "", ToolTip = "여기를 클릭하고 원하는 키를 누르세요", Margin = new Thickness(0, 0, 8, 0) };
            string captured = null;
            capture.PreviewKeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                var g = ActionRegistry.GestureFromKey(key, Keyboard.Modifiers);
                if (g != null) { captured = g; capture.Text = g; var other = _main.A.FindByGesture(g); conflict.Text = other != null ? $"이미 사용 중: {other.Label}" : ""; }
                e.Handled = true;
            };
            // one row, 8px apart: [새 키][입력][바꾸기][추가][지우기][기본값] ……… [전체 기본값]
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var keyLabel = Ui.Text("새 키"); keyLabel.Margin = new Thickness(0, 0, 8, 0);
            left.Children.Add(keyLabel); left.Children.Add(capture);
            left.Children.Add(Ui.Btn("바꾸기", () => Set(false)));
            left.Children.Add(Ui.Btn("추가", () => Set(true)));
            left.Children.Add(Ui.Btn("지우기", () => { if (list.SelectedItem is KeyRow r) { S.KeyOverrides[r.Id] = ""; Done(); } }));
            left.Children.Add(Ui.Btn("기본값", () => { if (list.SelectedItem is KeyRow r) { S.KeyOverrides.Remove(r.Id); Done(); } }));
            var resetAll = Ui.Btn("전체 기본값", () => { S.KeyOverrides.Clear(); Done(); }); resetAll.Margin = new Thickness(0);
            var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = false };
            DockPanel.SetDock(resetAll, Dock.Right); bar.Children.Add(resetAll);
            DockPanel.SetDock(left, Dock.Left); bar.Children.Add(left);
            void Set(bool add)
            {
                if (list.SelectedItem is not KeyRow r || string.IsNullOrEmpty(captured)) return;
                // remove the gesture from any other action first
                var other = _main.A.FindByGesture(captured);
                if (other != null && other.Id != r.Id)
                    S.KeyOverrides[other.Id] = string.Join("|", other.Keys.Split('|').Where(k => ActionRegistry.Normalize(k.Trim()) != ActionRegistry.Normalize(captured)));
                var cur = _main.A[r.Id].Keys;
                S.KeyOverrides[r.Id] = add && cur.Length > 0 ? cur + "|" + captured : captured;
                Done();
            }
            void Done() { _main.A.Invalidate(); conflict.Text = ""; Fill(); }
            Fill();
            return Ui.Stack(
                Ui.Text("항목을 고르고 '새 키' 칸에서 키를 누르세요. * 표시는 바꾼 키입니다.", dim: true, wrap: true),
                Ui.Row("검색", search, 50), list, bar, conflict);
        }
        private readonly TextBlock conflict = new() { Foreground = Brushes.OrangeRed, Margin = new Thickness(0, 4, 0, 0) };
        private sealed class KeyRow { public string Id { get; set; } public string Category { get; set; } public string Label { get; set; } public string Keys { get; set; } }

        private UIElement Assoc()
        {
            var (registered, otherExe) = FileAssoc.Status();
            var stateText = !registered ? "등록 안 됨" : otherExe == null ? "등록됨" : "다른 위치의 MiyaPlayer로 등록됨";
            var state = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            state.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                Fill = registered && otherExe == null ? Ui.Res("AccentBrush") : Ui.Res("FgDimBrush") });
            state.Children.Add(Ui.Text("지금 상태: " + stateText, 13, bold: true));
            var message = Ui.Text(_assocMessage ?? "", dim: true, wrap: true);
            _assocMessage = null;
            void Done(string msg) { _assocMessage = msg; ShowPage("assoc"); }

            var accent = (Style)Application.Current.Resources["AccentButton"];
            var buttons = Ui.Wrap();
            if (registered && otherExe == null)
            {
                var open = Ui.Btn("기본 앱 설정 열기", () => Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true }));
                open.Style = accent;
                buttons.Children.Add(open);
                buttons.Children.Add(Ui.Btn("등록 해제", () => { FileAssoc.Unregister(MediaFiles.Video.Concat(MediaFiles.Audio)); Done("등록을 해제했습니다."); }));
            }
            else
            {
                var all = Ui.Btn("동영상 + 음악 등록", () => { FileAssoc.Register(MediaFiles.Video.Concat(MediaFiles.Audio)); Done("등록했습니다. '기본 앱 설정 열기'에서 MiyaPlayer를 고르면 기본 프로그램이 됩니다."); });
                all.Style = accent;
                buttons.Children.Add(all);
                buttons.Children.Add(Ui.Btn("동영상만 등록", () => { FileAssoc.Register(MediaFiles.Video); Done("동영상 확장자를 등록했습니다."); }));
            }
            return Ui.Stack(Ui.Group("파일 연결",
                state,
                otherExe != null ? WithMargin(Ui.PathText("등록된 경로: " + otherExe), new Thickness(16, -4, 0, 8)) : null,
                Ui.Text("동영상·음악 파일을 MiyaPlayer로 열 수 있게 등록합니다.", dim: true, wrap: true),
                Ui.Text("현재 사용자에게만 적용되고, 관리자 권한은 필요 없습니다.", dim: true, wrap: true),
                Ui.Text("기본 프로그램으로 쓰려면 등록한 뒤 Windows '기본 앱' 설정에서 MiyaPlayer를 고르세요.", dim: true, wrap: true),
                buttons,
                message));
        }
        private string _assocMessage;
        private static T WithMargin<T>(T e, Thickness m) where T : FrameworkElement { e.Margin = m; return e; }
    }

    /// <summary>Per-user file association under HKCU\Software\Classes.</summary>
    public static class FileAssoc
    {
        private const string ProgId = "MiyaPlayer.Media";
        [DllImport("shell32.dll")] private static extern void SHChangeNotify(int eventId, int flags, IntPtr a, IntPtr b);

        private const string CapKey = @"Software\MiyaPlayer\Capabilities";

        public static void Register(IEnumerable<string> exts, string exePath = null)
        {
            var exe = exePath ?? Environment.ProcessPath;
            var list = exts.ToList();
            var open = $"\"{exe}\" \"%1\"";
            // ProgID: what Explorer runs and which icon/type name it shows
            using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                k.SetValue("", "MiyaPlayer 미디어 파일");
                k.SetValue("FriendlyTypeName", "MiyaPlayer 미디어 파일");
                using (var ic = k.CreateSubKey("DefaultIcon")) ic.SetValue("", $"\"{exe}\",0");
                using (var sh = k.CreateSubKey(@"shell\open")) sh.SetValue("FriendlyAppName", "MiyaPlayer");
                using (var cmd = k.CreateSubKey(@"shell\open\command")) cmd.SetValue("", open);
            }
            // "연결 프로그램 → 다른 앱 선택" list
            using (var app = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\MiyaPlayer.exe"))
            {
                app.SetValue("FriendlyAppName", "MiyaPlayer");
                using (var ic = app.CreateSubKey("DefaultIcon")) ic.SetValue("", $"\"{exe}\",0");
                using (var cmd = app.CreateSubKey(@"shell\open\command")) cmd.SetValue("", open);
                using var st = app.CreateSubKey("SupportedTypes");
                foreach (var e in list) st.SetValue(e, "");
            }
            // per-extension "연결 프로그램" submenu entry
            foreach (var e in list)
                using (var k = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{e}\OpenWithProgids"))
                    k.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            // Settings → 기본 앱 (Default Apps) listing
            using (var cap = Registry.CurrentUser.CreateSubKey(CapKey))
            {
                cap.SetValue("ApplicationName", "MiyaPlayer");
                cap.SetValue("ApplicationDescription", "광고 없는 동영상 플레이어");
                cap.SetValue("ApplicationIcon", $"\"{exe}\",0");
                using var fa = cap.CreateSubKey("FileAssociations");
                foreach (var e in list) fa.SetValue(e, ProgId);
            }
            using (var ra = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                ra.SetValue("MiyaPlayer", CapKey);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>Is MiyaPlayer registered? otherExe = the registered exe when it is not this one (moved/old copy).</summary>
        public static (bool registered, string otherExe) Status()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{ProgId}\shell\open\command");
                var cmd = k?.GetValue("") as string;
                if (string.IsNullOrEmpty(cmd)) return (false, null);
                var exe = cmd.StartsWith("\"") ? cmd[1..cmd.IndexOf('"', 1)] : cmd.Split(' ')[0];
                return (true, string.Equals(exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ? null : exe);
            }
            catch { return (false, null); }
        }

        public static void Unregister(IEnumerable<string> exts)
        {
            foreach (var e in exts)
                using (var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{e}\OpenWithProgids", true))
                    k?.DeleteValue(ProgId, false);
            Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId}", false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\MiyaPlayer", false);
            using (var ra = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) ra?.DeleteValue("MiyaPlayer", false);
            Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\MiyaPlayer.exe", false);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
