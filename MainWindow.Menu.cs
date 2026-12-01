using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MiyaPlayer.Core;

namespace MiyaPlayer
{
    public partial class MainWindow
    {
        private ContextMenu _openMenu;

        private MenuItem Mi(string actionId)
        {
            var a = A[actionId];
            if (a == null) return new MenuItem { Header = actionId, IsEnabled = false };
            var mi = new MenuItem
            {
                Header = a.Label,
                InputGestureText = a.FirstKey,
                IsChecked = a.IsChecked?.Invoke() ?? false,
                IsEnabled = a.IsEnabled?.Invoke() ?? true,
            };
            mi.Click += (_, __) => A.Run(actionId);
            return mi;
        }

        private static MenuItem Sub(string header, params object[] items)
        {
            var m = new MenuItem { Header = header };
            foreach (var i in items)
            {
                if (i == null) continue;
                m.Items.Add(i is string s && s == "-" ? new Separator() : i);
            }
            return m;
        }

        private static MenuItem Custom(string header, Action click, bool isChecked = false, bool enabled = true, string gesture = "")
        {
            var mi = new MenuItem { Header = header, IsChecked = isChecked, IsEnabled = enabled, InputGestureText = gesture };
            mi.Click += (_, __) => click();
            return mi;
        }

        private object[] BuildMenuItems()
        {
            bool playing = !P.Stopped;

            // tracks
            MenuItem TrackMenu(string header, string type, string selectType, bool allowOff)
            {
                var m = new MenuItem { Header = header };
                var list = P.Tracks.Where(t => t.Type == type).ToList();
                if (allowOff)
                {
                    bool noneSel = selectType == "sub2" ? true : !list.Any(t => t.Selected);
                    m.Items.Add(Custom("사용 안 함", () => P.SelectTrack(selectType, 0), selectType != "sub2" && noneSel));
                }
                foreach (var t in list)
                {
                    var tt = t;
                    m.Items.Add(Custom(t.Display.Replace("_", "__"), () => P.SelectTrack(selectType, tt.Id), selectType != "sub2" && t.Selected));
                }
                if (list.Count == 0) m.Items.Add(new MenuItem { Header = "(없음)", IsEnabled = false });
                return m;
            }

            var recent = new MenuItem { Header = "최근 재생 파일" };
            foreach (var r in S.RecentFiles.Take(15))
            {
                var rr = r;
                recent.Items.Add(Custom(Path.GetFileName(r).Replace("_", "__"), () => P.Open(new[] { rr })));
            }
            if (S.RecentFiles.Count == 0) recent.Items.Add(new MenuItem { Header = "(없음)", IsEnabled = false });
            else { recent.Items.Add(new Separator()); recent.Items.Add(Custom("목록 지우기", () => S.RecentFiles.Clear())); }

            var favs = Sub("즐겨찾기", Mi("fav.addfile"), Mi("fav.addfolder"), Mi("fav.manage"), S.Favorites.Count > 0 ? "-" : null);
            foreach (var f in S.Favorites.Take(30))
            {
                var ff = f;
                favs.Items.Add(Custom(Path.GetFileName(f.TrimEnd('\\')).Replace("_", "__") is { Length: > 0 } n ? n : f, () => P.Open(new[] { ff })));
            }

            var chapters = new MenuItem { Header = "챕터", IsEnabled = playing };
            chapters.Items.Add(Mi("ch.prev")); chapters.Items.Add(Mi("ch.next"));
            if (P.Chapters.Count > 0) chapters.Items.Add(new Separator());
            for (int i = 0; i < P.Chapters.Count; i++)
            {
                var idx = i; var c = P.Chapters[i];
                chapters.Items.Add(Custom($"{i + 1}. {(string.IsNullOrEmpty(c.Title) ? "챕터" : c.Title.Replace("_", "__"))}  [{Fmt.Time(c.Time)}]", () => P.GoChapter(idx), P.ChapterIndex == i));
            }

            var bookmarks = Sub("책갈피", Mi("bm.add"), Mi("bm.prev"), Mi("bm.next"), Mi("bm.showbar"), Mi("bm.edit"));
            var mem = Store.GetMemory(P.CurrentPath, false);
            if (mem != null && mem.Bookmarks.Count > 0)
            {
                bookmarks.Items.Add(new Separator());
                foreach (var b in mem.Bookmarks.OrderBy(b => b.Time))
                {
                    var bt = b.Time;
                    bookmarks.Items.Add(Custom($"[{Fmt.Time(b.Time)}] {b.Title?.Replace("_", "__")}", () => P.SeekAbsolute(bt)));
                }
            }

            var speedMenu = Sub("재생 속도", Mi("speed.reset"), Mi("speed.down"), Mi("speed.up"), "-");
            foreach (var sp in new[] { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0 })
            {
                var v = sp;
                speedMenu.Items.Add(Custom($"{sp:0.0#}x", () => P.SetSpeed(v), Math.Abs(P.Speed - sp) < 0.001));
            }
            speedMenu.Items.Add(new Separator());
            speedMenu.Items.Add(Mi("speed.pitchfix"));
            speedMenu.Items.Add(Mi("pitch.down")); speedMenu.Items.Add(Mi("pitch.up")); speedMenu.Items.Add(Mi("pitch.reset"));

            var eqPresets = new MenuItem { Header = "이퀄라이저 프리셋" };
            foreach (var pr in Player.BuiltInEq.Concat(S.CustomEqPresets))
            {
                var p = pr;
                eqPresets.Items.Add(Custom(p.Name, () => { S.EqEnabled = true; P.SetEq(p.Gains, p.Name); P.Osd("이퀄라이저 프리셋: " + p.Name); }, S.EqEnabled && S.EqPresetName == p.Name));
            }

            var audioDev = new MenuItem { Header = "출력 장치" };
            audioDev.SubmenuOpened += async (_, __) =>
            {
                if (audioDev.Tag != null) return;
                audioDev.Tag = 1;
                audioDev.Items.Clear();
                var list = await P.Mpv.GetAsync("audio-device-list");
                if (list.HasValue && list.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var d in list.Value.EnumerateArray())
                    {
                        var name = d.GetProperty("name").GetString();
                        var desc = d.TryGetProperty("description", out var de) ? de.GetString() : name;
                        audioDev.Items.Add(Custom(desc.Replace("_", "__"), () => { S.AudioDevice = name; P.Mpv.Set("audio-device", name); P.Osd("출력 장치: " + desc); }, S.AudioDevice == name));
                    }
            };
            audioDev.Items.Add(new MenuItem { Header = "불러오는 중...", IsEnabled = false });

            var afterMenu = Sub("재생 완료 후", Mi("after.none"), Mi("after.exitfile"), Mi("after.exitlist"), Mi("after.shutfile"), Mi("after.shutlist"));

            return new object[]
            {
                Sub("열기", Mi("open.file"), Mi("open.folder"), Mi("open.url"), "-", Mi("open.sub"), Mi("open.sub2"), Mi("open.audio"), "-", Mi("open.dvd")),
                recent,
                Mi("close"),
                favs,
                "-",
                Sub("재생",
                    Mi("play.toggle"), Mi("play.stop"), Mi("frame.next"), Mi("frame.prev"), "-",
                    speedMenu, "-",
                    Mi("seek.back"), Mi("seek.fwd"), Mi("seek.back2"), Mi("seek.fwd2"), Mi("seek.back3"), Mi("seek.fwd3"),
                    Mi("seek.start"), Mi("seek.goto"), Mi("seek.keyframe"), Mi("sub.prevline"), Mi("sub.nextline"), "-",
                    Sub("구간 반복", Mi("ab.a"), Mi("ab.b"), Mi("ab.clearA"), Mi("ab.clearB"), Mi("ab.clear"), Mi("ab.edit")),
                    Sub("구간 스킵", Mi("skip.settings"), Mi("skip.toggle")),
                    "-",
                    Mi("pl.prev"), Mi("pl.next"), chapters, "-",
                    Mi("repeat.none"), Mi("repeat.all"), Mi("repeat.one"), Mi("shuffle"), "-",
                    bookmarks, Mi("resume")),
                Sub("자막",
                    Mi("sub.toggle"), Mi("sub.explorer"),
                    TrackMenu("자막 언어 선택", "sub", "sub", true),
                    Sub("두 번째 자막", Mi("open.sub2"), Mi("sub2.toggle"), TrackMenu("두 번째 자막 언어", "sub", "sub2", true)),
                    "-",
                    Sub("자막 위치", Mi("sub.posreset"), Mi("sub.up"), Mi("sub.down"), Mi("sub.left"), Mi("sub.right"),
                        "-", Mi("sub.marginx+"), Mi("sub.marginx-"), Mi("sub.marginy+"), Mi("sub.marginy-")),
                    Mi("sub.bold"), Mi("sub.bigger"), Mi("sub.smaller"), Mi("sub.sizereset"), "-",
                    Mi("sub.delay-"), Mi("sub.delay+"), Mi("sub.delayreset"), Mi("sub.savesync")),
                Sub("영상",
                    Mi("vid.flipv"), Mi("vid.fliph"),
                    Sub("영상 회전", Mi("vid.rot0"), Mi("vid.rot90"), Mi("vid.rot180"), Mi("vid.rot270"), "-", Mi("vid.rotcw"), Mi("vid.rotccw")),
                    Sub("잘라내기", Mi("crop.x+"), Mi("crop.x-"), Mi("crop.y+"), Mi("crop.y-"), Mi("crop.reset")),
                    Mi("vr.toggle"),
                    "-",
                    Sub("화면 캡처", Mi("cap.copy"), Mi("cap.save"), Mi("cap.region"), Mi("cap.burst"), Mi("cap.snapshot"), "-", Mi("cap.settings"), Mi("cap.folder")),
                    Sub("바탕 화면의 배경으로 설정", Mi("wall.center"), Mi("wall.tile"), Mi("wall.stretch"), Mi("wall.clear")),
                    Mi("cap.gif"),
                    "-",
                    Mi("vid.settings"), Mi("vf.smooth"), Mi("vf.sharpen"), Mi("vf.denoise"), Mi("vf.deint"), "-",
                    Mi("vid.reset"), Mi("bright-"), Mi("bright+"), Mi("contrast-"), Mi("contrast+"), Mi("sat-"), Mi("sat+"), Mi("hue-"), Mi("hue+"), "-",
                    TrackMenu("영상 선택", "video", "video", false)),
                Sub("소리",
                    Mi("vol.down"), Mi("vol.up"), Mi("mute"), Mi("audio.capture"), "-",
                    Mi("eq.toggle"), eqPresets, Mi("norm.toggle"), Mi("norm.down"), Mi("norm.up"), Mi("audio.settings"), "-",
                    Sub("음성 필터", Mi("voice.none"), Mi("voice.remove"), Mi("voice.emph")),
                    Mi("reverb"), Mi("stereo"), "-",
                    Mi("adelay-"), Mi("adelay+"), Mi("adelay0"), "-",
                    TrackMenu("소리 선택", "audio", "audio", false), audioDev),
                "-",
                Sub("화면 비율",
                    Mi("fit.keep"), Mi("fit.fill"), Mi("fit.stretch"), "-",
                    Mi("ar.orig"), Mi("ar.43"), Mi("ar.169"), Mi("ar.185"), Mi("ar.235"), Mi("ar.custom")),
                Sub("팬&스캔",
                    Mi("ps.reset"), Mi("ps.p110"), "-", Mi("ps.left"), Mi("ps.right"), Mi("ps.up"), Mi("ps.down"), "-",
                    Mi("ps.zoomin"), Mi("ps.zoomout"), Mi("ps.wider"), Mi("ps.narrower"), Mi("ps.taller"), Mi("ps.shorter"), "-",
                    Mi("win.left"), Mi("win.right"), Mi("win.up"), Mi("win.down"), Mi("win.bigger"), Mi("win.smaller"),
                    Mi("win.center"), Mi("win.tl"), Mi("win.tr"), Mi("win.br"), Mi("win.bl")),
                Sub("화면 크기",
                    Mi("size.05"), Mi("size.1"), Mi("size.15"), Mi("size.2"), Mi("size.desktop"), Mi("size.max"), Mi("size.fit"), "-",
                    Mi("fullscreen"), Mi("fullwindow"), Mi("fullscreen.fill")),
                Sub("기타 설정",
                    Mi("ontop.always"), Mi("ontop.playing"), "-", afterMenu, Mi("after.shutdown"), Mi("after.exit"), "-",
                    Mi("hwdec"), Mi("resume"), "-", Mi("theme.prev"), Mi("theme.next")),
                "-",
                Mi("prefs"), Mi("panel"), Mi("playlist"), Mi("info"), Mi("about"),
                "-",
                Mi("app.exit"),
            };
        }

        private ContextMenu NewMenu()
        {
            var cm = new ContextMenu();
            foreach (var i in BuildMenuItems()) cm.Items.Add(i is string s && s == "-" ? new Separator() : i);
            _openMenu = cm;
            cm.Closed += (_, __) => { if (_openMenu == cm) _openMenu = null; };
            return cm;
        }

        internal void ShowContextMenu()
        {
            var cm = NewMenu();
            cm.Placement = PlacementMode.MousePoint;
            cm.IsOpen = true;
        }

        private void ShowMainMenu(FrameworkElement anchor)
        {
            var cm = NewMenu();
            cm.PlacementTarget = anchor;
            cm.Placement = PlacementMode.Bottom;
            cm.IsOpen = true;
        }

        private void ShowMenuAt(FrameworkElement anchor, params object[] items)
        {
            var cm = new ContextMenu();
            foreach (var i in items) cm.Items.Add(i is string s && s == "-" ? new Separator() : i);
            cm.PlacementTarget = anchor;
            cm.Placement = PlacementMode.Top;
            _openMenu = cm;
            cm.IsOpen = true;
        }

        private void ShowOpenMenu(FrameworkElement anchor) =>
            ShowMenuAt(anchor, Mi("open.file"), Mi("open.folder"), Mi("open.url"), "-", Mi("open.sub"), Mi("open.audio"), Mi("open.dvd"));

        private void ShowSubtitleMenu(FrameworkElement anchor)
        {
            var items = BuildMenuItems();
            var subMenu = items.OfType<MenuItem>().First(m => (string)m.Header == "자막");
            var list = subMenu.Items.Cast<object>().ToList();
            subMenu.Items.Clear();
            list.Insert(0, Mi("open.sub"));
            ShowMenuAt(anchor, list.ToArray());
        }

        /// <summary>Opens a nested submenu of the main menu (e.g. 영상 → 화면 캡처) at a button.</summary>
        private void ShowSubMenuOf(string top, FrameworkElement anchor, string child)
        {
            var items = BuildMenuItems();
            var topMenu = items.OfType<MenuItem>().FirstOrDefault(m => (string)m.Header == top);
            var sub = topMenu?.Items.OfType<MenuItem>().FirstOrDefault(m => (string)m.Header == child);
            if (sub == null) return;
            var list = sub.Items.Cast<object>().ToList();
            sub.Items.Clear();
            ShowMenuAt(anchor, list.ToArray());
        }
    }
}
