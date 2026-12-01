using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiyaPlayer.Core;

namespace MiyaPlayer.Windows
{
    /// <summary>제어창 (F7): video adjustments, 10-band equalizer and audio effects, subtitle and section controls.</summary>
    public class ControlPanelWindow : Window, IPlayerAware
    {
        private static ControlPanelWindow _instance;
        private readonly MainWindow _main;
        private Player P => _main.P;
        private AppSettings S => Store.Settings;
        private readonly TabControl _tabs = new() { Margin = new Thickness(6) };
        private bool _sync;
        private readonly List<Action> _refreshers = new();

        public static void ShowFor(MainWindow main, string tab)
        {
            if (_instance == null) { _instance = new ControlPanelWindow(main); _instance.Show(); }
            else _instance.Activate();
            _instance.SelectTab(tab);
        }

        private ControlPanelWindow(MainWindow main)
        {
            _main = main;
            Owner = main;
            Ui.StyleWindow(this, "제어창", 560, 600, true);
            _tabs.Items.Add(new TabItem { Header = "영상", Tag = "video", Content = Ui.Scroll(BuildVideo()) });
            _tabs.Items.Add(new TabItem { Header = "소리 / 이퀄라이저", Tag = "audio", Content = Ui.Scroll(BuildAudio()) });
            _tabs.Items.Add(new TabItem { Header = "자막", Tag = "sub", Content = Ui.Scroll(BuildSub()) });
            _tabs.Items.Add(new TabItem { Header = "재생 / 구간 반복", Tag = "section", Content = Ui.Scroll(BuildSection()) });
            Content = _tabs;
            P.Changed += OnPlayerChanged;
            Closed += (_, __) => { P.Changed -= OnPlayerChanged; _instance = null; };
            PreviewKeyDown += (_, e) => { if (e.Key is System.Windows.Input.Key.F7 or System.Windows.Input.Key.Escape) { Close(); e.Handled = true; } };
            RefreshAll();
        }

        private void SelectTab(string tab)
        {
            if (tab == null) return;
            foreach (TabItem t in _tabs.Items) if ((string)t.Tag == tab) _tabs.SelectedItem = t;
        }

        private void OnPlayerChanged(string what)
        {
            if (what == "time") { _timeRefresh?.Invoke(); return; }
            RefreshAll();
        }
        private Action _timeRefresh;

        public void OnFileChanged() => RefreshAll();

        private void RefreshAll()
        {
            _sync = true;
            try { foreach (var r in _refreshers) r(); }
            finally { _sync = false; }
        }

        private (FrameworkElement, Slider) Sl(string label, double min, double max, Func<double> get, Action<double> set, Func<double, string> fmt = null, double tick = 1, Action reset = null)
        {
            var (panel, slider) = Ui.LabeledSlider(label, min, max, get(), v => { if (!_sync) set(v); }, fmt, tick, reset);
            _refreshers.Add(() => slider.Value = get());
            return (panel, slider);
        }

        private CheckBox Ck(string label, Func<bool> get, Action toggle)
        {
            var c = new CheckBox { Content = Ui.LabelContent(label), IsChecked = get() };
            System.Windows.Automation.AutomationProperties.SetName(c, label);
            c.Checked += (_, __) => { if (!_sync && !get()) toggle(); };
            c.Unchecked += (_, __) => { if (!_sync && get()) toggle(); };
            _refreshers.Add(() => c.IsChecked = get());
            return c;
        }

        // ───────────────────────────── 영상 ─────────────────────────────

        private UIElement BuildVideo()
        {
            var sp = new StackPanel();
            string Pct(double v) => $"{v:+0;-0;0}%";
            var adj = Ui.Group("영상 밝기 / 색상",
                Sl("밝기", -100, 100, () => P.Brightness, v => P.SetVideoProp("brightness", (int)v), Pct, 1, () => P.SetVideoProp("brightness", 0)).Item1,
                Sl("대비", -100, 100, () => P.Contrast, v => P.SetVideoProp("contrast", (int)v), Pct, 1, () => P.SetVideoProp("contrast", 0)).Item1,
                Sl("채도", -100, 100, () => P.Saturation, v => P.SetVideoProp("saturation", (int)v), Pct, 1, () => P.SetVideoProp("saturation", 0)).Item1,
                Sl("색상", -100, 100, () => P.Hue, v => P.SetVideoProp("hue", (int)v), Pct, 1, () => P.SetVideoProp("hue", 0)).Item1,
                Sl("감마", -100, 100, () => P.Gamma, v => P.SetVideoProp("gamma", (int)v), Pct, 1, () => P.SetVideoProp("gamma", 0)).Item1,
                Ui.Wrap(Ui.Btn("모두 기본값으로 (Q)", P.ResetVideoAdjust)));
            sp.Children.Add(adj);

            sp.Children.Add(Ui.Group("영상 필터",
                Ck("부드럽게 (Ctrl+L)", () => P.Smooth, () => P.ToggleFilter("smooth")),
                Ck("선명하게 (Ctrl+M)", () => P.Sharpen, () => P.ToggleFilter("sharpen")),
                Ck("노이즈 제거 (Ctrl+N)", () => P.Denoise, () => P.ToggleFilter("denoise")),
                Ck("디인터레이스", () => P.Deinterlace, () => P.ToggleFilter("deinterlace")),
                Ck("360도 영상 보기 (드래그로 시점 이동)", () => P.Vr360, P.ToggleVr360)));

            var rot = Ui.Combo(new[] { "사용 안 함", "90˚", "180˚", "270˚" }, P.Rotation / 90, i => { if (!_sync) P.SetRotation(i * 90); });
            _refreshers.Add(() => rot.SelectedIndex = Math.Clamp(P.Rotation / 90, 0, 3));
            var aspects = new[] { "-1", "4:3", "16:9", "1.85:1", "2.35:1" };
            var ar = Ui.Combo(new[] { "원본 영상 비율", "4:3", "16:9", "1.85:1", "2.35:1" }, Math.Max(0, Array.IndexOf(aspects, P.AspectMode)), i => { if (!_sync) P.SetAspect(aspects[i]); });
            _refreshers.Add(() => { var i = Array.IndexOf(aspects, P.AspectMode); if (i >= 0) ar.SelectedIndex = i; });
            var fits = new[] { "keep", "fill", "stretch" };
            var fit = Ui.Combo(new[] { "원본 영상 비율 유지", "비율 유지(꽉 찬 화면)", "비율 유지 안 함" }, Math.Max(0, Array.IndexOf(fits, P.FitMode)), i => { if (!_sync) P.SetFit(fits[i]); });
            _refreshers.Add(() => fit.SelectedIndex = Math.Max(0, Array.IndexOf(fits, P.FitMode)));
            sp.Children.Add(Ui.Group("화면",
                Ck("좌우 반전 (Ctrl+H)", () => P.FlipH, () => P.ToggleFlip(true)),
                Ck("상하 반전 (Ctrl+Y)", () => P.FlipV, () => P.ToggleFlip(false)),
                Ui.Row("영상 회전", rot, 110),
                Ui.Row("화면 비율", ar, 110),
                Ui.Row("화면 맞춤", fit, 110),
                Sl("영상 확대", -1, 2, () => P.Zoom, v => { P.ZoomStep(v - P.Zoom); }, v => $"{Math.Pow(2, v) * 100:0}%", 0.05, P.ResetPanScan).Item1,
                Ui.Wrap(Ui.Btn("팬&스캔 기본값", P.ResetPanScan), Ui.Btn("잘라내기 해제", P.ResetCrop))));
            return sp;
        }

        // ───────────────────────────── 소리 ─────────────────────────────

        private UIElement BuildAudio()
        {
            var sp = new StackPanel();

            // equalizer
            var eqOn = Ck("이퀄라이저 사용 (Shift+E)", () => S.EqEnabled, P.ToggleEq);
            var presets = Player.BuiltInEq.Concat(S.CustomEqPresets).ToList();
            var presetBox = new ComboBox { MinWidth = 180, Margin = new Thickness(10, 0, 6, 0) };
            void FillPresets()
            {
                presets = Player.BuiltInEq.Concat(S.CustomEqPresets).ToList();
                presetBox.Items.Clear();
                foreach (var p in presets) presetBox.Items.Add(p.Name);
                presetBox.SelectedIndex = presets.FindIndex(p => p.Name == S.EqPresetName);
            }
            FillPresets();
            presetBox.SelectionChanged += (_, __) =>
            {
                if (_sync || presetBox.SelectedIndex < 0) return;
                var p = presets[presetBox.SelectedIndex];
                if (!S.EqEnabled) S.EqEnabled = true;
                P.SetEq(p.Gains, p.Name);
            };
            var head = new WrapPanel();
            head.Children.Add(eqOn);
            head.Children.Add(presetBox);

            var bands = new Grid { Height = 190, Margin = new Thickness(0, 8, 0, 4) };
            var sliders = new Slider[10];
            for (int i = 0; i < 10; i++)
            {
                bands.ColumnDefinitions.Add(new ColumnDefinition());
                var idx = i;
                var col = new DockPanel { Margin = new Thickness(2, 0, 2, 0) };
                var lbl = Ui.Text(Player.EqLabels[i], 11, dim: true); lbl.HorizontalAlignment = HorizontalAlignment.Center;
                var val = Ui.Text("0", 10.5, dim: true); val.HorizontalAlignment = HorizontalAlignment.Center;
                var s = new Slider { Orientation = Orientation.Vertical, Minimum = -12, Maximum = 12, TickFrequency = 0.5, IsSnapToTickEnabled = true, Value = S.EqGains[i], HorizontalAlignment = HorizontalAlignment.Center, Focusable = false };
                s.ValueChanged += (_, e) =>
                {
                    val.Text = $"{e.NewValue:+0.#;-0.#;0}";
                    if (_sync) return;
                    var g = (double[])S.EqGains.Clone(); g[idx] = e.NewValue;
                    if (!S.EqEnabled) S.EqEnabled = true;
                    P.SetEq(g, "사용자 지정");
                };
                s.MouseDoubleClick += (_, __) => s.Value = 0;
                sliders[i] = s;
                DockPanel.SetDock(lbl, Dock.Bottom); col.Children.Add(lbl);
                DockPanel.SetDock(val, Dock.Top); col.Children.Add(val);
                col.Children.Add(s);
                Grid.SetColumn(col, i);
                bands.Children.Add(col);
            }
            _refreshers.Add(() =>
            {
                for (int i = 0; i < 10; i++) sliders[i].Value = S.EqGains[i];
                var pi = presets.FindIndex(p => p.Name == S.EqPresetName);
                presetBox.SelectedIndex = pi;
            });
            var eqButtons = Ui.Wrap(
                Ui.Btn("초기화", () => P.SetEq(new double[10], "기본(플랫)")),
                Ui.Btn("프리셋으로 저장...", () =>
                {
                    var n = InputBox.Show(this, "이퀄라이저 프리셋 저장", "프리셋 이름", "내 프리셋");
                    if (string.IsNullOrWhiteSpace(n)) return;
                    S.CustomEqPresets.RemoveAll(p => p.Name == n);
                    S.CustomEqPresets.Add(new EqPreset { Name = n, Gains = (double[])S.EqGains.Clone() });
                    S.EqPresetName = n;
                    FillPresets(); Store.Save();
                }),
                Ui.Btn("선택 프리셋 삭제", () =>
                {
                    var n = presetBox.SelectedItem as string;
                    if (S.CustomEqPresets.RemoveAll(p => p.Name == n) > 0) { FillPresets(); Store.Save(); }
                    else Ui.Alert(this, "기본 프리셋은 삭제할 수 없습니다.", "이퀄라이저");
                }));
            sp.Children.Add(Ui.Group("이퀄라이저 (10밴드, 더블클릭으로 0dB)", head, bands, eqButtons));

            // effects
            var voice = Ui.Combo(new[] { "사용 안 함", "음성 제거 (노래방)", "음성 강조" }, S.VoiceFilter, i => { if (!_sync) P.SetVoiceFilter(i); });
            _refreshers.Add(() => voice.SelectedIndex = S.VoiceFilter);
            sp.Children.Add(Ui.Group("소리 효과",
                Ck("노멀라이저 (소리 크기 평준화, Shift+N)", () => S.Normalizer, P.ToggleNormalizer),
                Sl("평준화 수준", 1, 10, () => S.NormalizerLevel, v => P.NormalizerStep((int)v - S.NormalizerLevel)).Item1,
                Ck("잔향 효과 (Shift+R)", () => S.Reverb, P.ToggleReverb),
                Ck("입체 효과 (Shift+S)", () => S.Stereo, P.ToggleStereo),
                Ui.Row("음성 필터", voice, 90),
                Sl("좌우 균형", -1, 1, () => P.Balance, v => P.SetBalance(v), v => v == 0 ? "가운데" : v < 0 ? $"왼쪽 {-v * 100:0}%" : $"오른쪽 {v * 100:0}%", 0.05, () => P.SetBalance(0)).Item1));

            sp.Children.Add(Ui.Group("볼륨 / 싱크 / 속도",
                Sl("볼륨", 0, S.LimitVolume100 ? 100 : 150, () => P.Volume, v => P.SetVolume(v), v => $"{v:0}%").Item1,
                Sl("소리 싱크", -5, 5, () => P.AudioDelay, v => P.Mpv.Set("audio-delay", Math.Round(v, 2)), v => $"{v:+0.0#;-0.0#;0}초", 0.05, () => P.AudioDelayStep(0)).Item1,
                Sl("재생 속도", 0.25, 4, () => P.Speed, v => P.Mpv.Set("speed", Math.Round(v, 2)), v => $"{v:0.00}x", 0.05, () => P.SetSpeed(1)).Item1,
                Ck("배속 재생 시 목소리 보정", () => S.PitchCorrection, P.TogglePitchCorrection),
                Sl("Audio Pitch", -12, 12, () => P.PitchSemitones, v => P.PitchStep((int)v - P.PitchSemitones), v => $"{v:+0;-0;0} 키", 1, () => P.PitchStep(0)).Item1));
            return sp;
        }

        // ───────────────────────────── 자막 ─────────────────────────────

        private UIElement BuildSub()
        {
            var sp = new StackPanel();
            var track = new ComboBox { MinWidth = 260 };
            var track2 = new ComboBox { MinWidth = 260 };
            List<Track> subs = new();
            _refreshers.Add(() =>
            {
                subs = P.Tracks.Where(t => t.Type == "sub").ToList();
                track.Items.Clear(); track2.Items.Clear();
                track.Items.Add("사용 안 함"); track2.Items.Add("사용 안 함");
                foreach (var t in subs) { track.Items.Add(t.Display); track2.Items.Add(t.Display); }
                var sel = subs.FindIndex(t => t.Selected);
                track.SelectedIndex = sel + 1;
                track2.SelectedIndex = 0;
            });
            track.SelectionChanged += (_, __) => { if (!_sync && track.SelectedIndex >= 0) P.SelectTrack("sub", track.SelectedIndex == 0 ? 0 : subs[track.SelectedIndex - 1].Id); };
            track2.SelectionChanged += (_, __) => { if (!_sync && track2.SelectedIndex >= 0) P.SelectTrack("sub2", track2.SelectedIndex == 0 ? 0 : subs[track2.SelectedIndex - 1].Id); };

            sp.Children.Add(Ui.Group("자막 선택",
                Ui.Row("자막", track, 90),
                Ui.Row("두 번째 자막", track2, 90),
                Ck("자막 보이기 (Alt+H)", () => P.SubVisible, P.ToggleSubs),
                Ck("두 번째 자막 보이기", () => P.SecondarySubVisible, P.ToggleSecondarySubs),
                Ui.Wrap(Ui.Btn("자막 파일 열기...", () => _main.A.Run("open.sub")), Ui.Btn("자막 탐색기...", () => _main.A.Run("sub.explorer")))));

            sp.Children.Add(Ui.Group("자막 위치 / 크기",
                Sl("크기", 0.3, 3, () => P.SubScale, v => P.Mpv.Set("sub-scale", Math.Round(v, 2)), v => $"{v * 100:0}%", 0.05, () => P.SubScaleStep(0)).Item1,
                Sl("세로 위치", 0, 150, () => P.SubPos, v => P.Mpv.Set("sub-pos", Math.Round(v)), v => $"{v:0}%", 1, () => P.Mpv.Set("sub-pos", S.SubPos)).Item1,
                Ck("굵은 글씨 (Alt+B)", () => S.SubBold, P.ToggleSubBold),
                Ui.Wrap(Ui.Btn("왼쪽 정렬", () => P.SubAlign(-1)), Ui.Btn("가운데", () => P.SubAlign(0)), Ui.Btn("오른쪽 정렬", () => P.SubAlign(1)), Ui.Btn("기본 위치", P.ResetSubPosition))));

            sp.Children.Add(Ui.Group("자막 싱크",
                Sl("싱크", -30, 30, () => P.SubDelay, v => P.Mpv.Set("sub-delay", Math.Round(v, 2)), v => $"{v:+0.0#;-0.0#;0}초", 0.05, () => P.SubDelayStep(0)).Item1,
                Ui.Wrap(Ui.Btn("0.5초 빠르게 (,)", () => P.SubDelayStep(-0.5)), Ui.Btn("0.5초 느리게 (.)", () => P.SubDelayStep(0.5)),
                    Ui.Btn("0.1초 빠르게", () => P.SubDelayStep(-0.1)), Ui.Btn("0.1초 느리게", () => P.SubDelayStep(0.1)), Ui.Btn("싱크 저장", P.SaveSubDelay))));
            sp.Children.Add(Ui.Text("글꼴, 색상, 윤곽선 같은 자막 모양은 환경 설정(F5) → 자막에서 바꿀 수 있습니다.", dim: true, wrap: true));
            return sp;
        }

        // ───────────────────────────── 구간 반복 ─────────────────────────────

        private UIElement BuildSection()
        {
            var sp = new StackPanel();
            var aBox = new TextBox { Width = 120 };
            var bBox = new TextBox { Width = 120 };
            _refreshers.Add(() =>
            {
                aBox.Text = P.AbA >= 0 ? Fmt.TimeMs(P.AbA) : "";
                bBox.Text = P.AbB >= 0 ? Fmt.TimeMs(P.AbB) : "";
            });
            void Apply()
            {
                if (Fmt.TryParseTime(aBox.Text, out var a) && Fmt.TryParseTime(bBox.Text, out var b) && b > a) P.SetLoop(a, b);
                else P.Osd("구간 시간이 올바르지 않습니다");
            }
            var rowA = new StackPanel { Orientation = Orientation.Horizontal };
            rowA.Children.Add(aBox); rowA.Children.Add(Ui.Btn("현재 위치 ([)", P.SetLoopA)); rowA.Children.Add(Ui.Btn("해제", P.ClearLoopA));
            var rowB = new StackPanel { Orientation = Orientation.Horizontal };
            rowB.Children.Add(bBox); rowB.Children.Add(Ui.Btn("현재 위치 (])", P.SetLoopB)); rowB.Children.Add(Ui.Btn("해제", P.ClearLoopB));
            var nudgeA = Ui.Wrap(
                Ui.Btn("A -1초", () => { if (P.AbA >= 0) P.Mpv.Set("ab-loop-a", Math.Max(0, P.AbA - 1)); }),
                Ui.Btn("A +1초", () => { if (P.AbA >= 0) P.Mpv.Set("ab-loop-a", P.AbA + 1); }),
                Ui.Btn("B -1초", () => { if (P.AbB >= 0) P.Mpv.Set("ab-loop-b", Math.Max(0, P.AbB - 1)); }),
                Ui.Btn("B +1초", () => { if (P.AbB >= 0) P.Mpv.Set("ab-loop-b", P.AbB + 1); }));
            sp.Children.Add(Ui.Group("구간 반복 (A-B)",
                Ui.Row("시작 위치 (A)", rowA, 110),
                Ui.Row("종료 위치 (B)", rowB, 110),
                nudgeA,
                Ui.Wrap(Ui.Btn("입력한 시간으로 적용", Apply), Ui.Btn("구간 반복 해제 (\\)", P.ClearLoop), Ui.Btn("A 위치로 이동", () => { if (P.AbA >= 0) P.SeekAbsolute(P.AbA); }))));

            // saved sections (다중 구간)
            var list = new ListBox { Height = 150, Background = Ui.Res("PanelAltBrush") };
            void Fill()
            {
                list.Items.Clear();
                var mem = Store.GetMemory(P.CurrentPath, false);
                if (mem == null) return;
                foreach (var b in mem.Bookmarks.Where(b => b.Title != null && b.Title.StartsWith("구간:")))
                    list.Items.Add(new ListBoxItem { Content = b.Title, Tag = b });
            }
            _refreshers.Add(Fill);
            sp.Children.Add(Ui.Group("저장된 구간 (다중 구간)",
                list,
                Ui.Wrap(
                    Ui.Btn("현재 A-B 구간 저장", () =>
                    {
                        if (P.AbA < 0 || P.AbB <= P.AbA) { P.Osd("먼저 A-B 구간을 지정하세요"); return; }
                        var mem = Store.GetMemory(P.CurrentPath, true);
                        mem.Bookmarks.Add(new Bookmark { Time = P.AbA, Title = $"구간: {Fmt.TimeMs(P.AbA)} ~ {Fmt.TimeMs(P.AbB)}" });
                        Store.Save(); Fill(); _main.RefreshBookmarks();
                    }),
                    Ui.Btn("선택 구간 반복", () =>
                    {
                        if (list.SelectedItem is not ListBoxItem { Tag: Bookmark b }) return;
                        var parts = b.Title[3..].Split('~');
                        if (parts.Length == 2 && Fmt.TryParseTime(parts[0].Trim(), out var a) && Fmt.TryParseTime(parts[1].Trim(), out var e)) { P.SetLoop(a, e); P.SeekAbsolute(a); }
                    }),
                    Ui.Btn("삭제", () =>
                    {
                        if (list.SelectedItem is not ListBoxItem { Tag: Bookmark b }) return;
                        Store.GetMemory(P.CurrentPath, false)?.Bookmarks.Remove(b);
                        Store.Save(); Fill(); _main.RefreshBookmarks();
                    }))));

            var skipStart = Ui.Number(S.SkipStartSeconds, 0, 3600, 1, v => S.SkipStartSeconds = v, "초");
            var skipEnd = Ui.Number(S.SkipEndSeconds, 0, 3600, 1, v => S.SkipEndSeconds = v, "초");
            sp.Children.Add(Ui.Group("구간 스킵 (오프닝/엔딩 건너뛰기)",
                Ck("구간 스킵 사용 (Shift+')", () => S.SectionSkipEnabled, P.ToggleSectionSkip),
                Ui.Row("앞부분 건너뛰기", skipStart, 130),
                Ui.Row("뒷부분 건너뛰기", skipEnd, 130),
                Ui.Text("뒷부분에 도달하면 다음 파일로 넘어갑니다.", dim: true, wrap: true)));

            var pos = Ui.Text("", dim: true);
            _timeRefresh = () => pos.Text = $"현재 위치: {Fmt.TimeMs(P.Position)} / {Fmt.TimeMs(P.Duration)}";
            sp.Children.Insert(0, pos);
            return sp;
        }
    }
}
