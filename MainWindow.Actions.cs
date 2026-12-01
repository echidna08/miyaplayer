using System;
using System.Windows;
using MiyaPlayer.Core;

namespace MiyaPlayer
{
    public partial class MainWindow
    {
        /// <summary>
        /// Every command of the player with its default shortcut. Shortcuts follow GOM Player's defaults
        /// (taken from its language/menu file) so muscle memory carries over.
        /// </summary>
        internal void RegisterActions()
        {
            A.Clear();
            bool Playing() => !P.Stopped;

            // ── 파일 ──
            const string F = "파일";
            A.Add(F, "open.file", "파일 열기...", "Ctrl+O|Ctrl+I", () => OpenFiles());
            A.Add(F, "open.folder", "폴더 열기...", "Ctrl+D", () => OpenFolder());
            A.Add(F, "open.url", "주소 열기...", "Ctrl+U", OpenUrlDialog);
            A.Add(F, "open.sub", "자막 파일 열기...", "Alt+O|Alt+I", () => OpenSubtitleDialog(false), null, Playing);
            A.Add(F, "open.sub2", "두 번째 자막 열기...", "", () => OpenSubtitleDialog(true), null, Playing);
            A.Add(F, "open.audio", "외부 오디오 파일 열기...", "", OpenAudioDialog, null, Playing);
            A.Add(F, "open.dvd", "DVD 폴더(VIDEO_TS) 열기...", "", OpenDvdDialog);
            A.Add(F, "close", "닫기", "F4", CloseMedia);
            A.Add(F, "fav.addfile", "즐겨찾기에 현재 파일 추가", "Alt+G", () => AddFavorite(false), null, Playing);
            A.Add(F, "fav.addfolder", "즐겨찾기에 현재 폴더 추가", "Alt+D", () => AddFavorite(true), null, Playing);
            A.Add(F, "fav.manage", "즐겨찾기 관리...", "Alt+F", ShowFavorites);
            A.Add(F, "menu.main", "메인 메뉴", "F2", () => ShowContextMenu());
            A.Add(F, "app.exit", "프로그램 종료", "Alt+F4", Close);

            // ── 재생 ──
            const string R = "재생";
            A.Add(R, "play.toggle", "재생/일시정지", "Space|MediaPlayPause", P.PlayPause);
            A.Add(R, "play.stop", "정지", "Ctrl+Space|MediaStop", () => { if (S.CloseOnStop) CloseMedia(); else P.Stop(); });
            A.Add(R, "frame.next", "다음 프레임으로 이동", "F|Ctrl+.", () => P.FrameStep(1), null, Playing);
            A.Add(R, "frame.prev", "이전 프레임으로 이동", "Ctrl+,", () => P.FrameStep(-1), null, Playing);
            A.Add(R, "speed.reset", "기본 재생 속도", "Z", () => P.SetSpeed(1));
            A.Add(R, "speed.down", "재생 속도 느리게 (-0.1)", "X", () => P.SpeedStep(-0.1));
            A.Add(R, "speed.up", "재생 속도 빠르게 (+0.1)", "C", () => P.SpeedStep(0.1));
            A.Add(R, "speed.pitchfix", "배속 재생 시 목소리 보정", "", P.TogglePitchCorrection, () => S.PitchCorrection);
            A.Add(R, "pitch.down", "Audio Pitch 낮게", "Shift+X", () => P.PitchStep(-1));
            A.Add(R, "pitch.up", "Audio Pitch 높게", "Shift+C", () => P.PitchStep(1));
            A.Add(R, "pitch.reset", "기본 Audio Pitch", "Shift+Z", () => P.PitchStep(0));
            A.Add(R, "seek.back", $"{S.SeekSmall:0.#}초 뒤로 이동", "Left", () => P.SeekRelative(-S.SeekSmall));
            A.Add(R, "seek.fwd", $"{S.SeekSmall:0.#}초 앞으로 이동", "Right", () => P.SeekRelative(S.SeekSmall));
            A.Add(R, "seek.back2", $"{S.SeekMedium:0.#}초 뒤로 이동", "Ctrl+Left", () => P.SeekRelative(-S.SeekMedium));
            A.Add(R, "seek.fwd2", $"{S.SeekMedium:0.#}초 앞으로 이동", "Ctrl+Right", () => P.SeekRelative(S.SeekMedium));
            A.Add(R, "seek.back3", $"{S.SeekLarge:0.#}초 뒤로 이동", "Shift+Left", () => P.SeekRelative(-S.SeekLarge));
            A.Add(R, "seek.fwd3", $"{S.SeekLarge:0.#}초 앞으로 이동", "Shift+Right", () => P.SeekRelative(S.SeekLarge));
            A.Add(R, "seek.start", "시작 지점으로 이동", "Backspace", () => P.SeekAbsolute(0), null, Playing);
            A.Add(R, "seek.goto", "이동할 위치 직접 입력...", "G", GotoDialog, null, Playing);
            A.Add(R, "seek.keyframe", "키프레임 단위로 이동하기", "", () =>
            {
                S.KeyframeSeek = !S.KeyframeSeek; P.ApplyEngineSettings();
                P.Osd("키프레임 단위 이동: " + (S.KeyframeSeek ? "켬" : "끔"));
            }, () => S.KeyframeSeek);
            A.Add(R, "sub.prevline", "이전 자막 위치로 이동", "Home", () => P.SubSeek(-1), null, Playing);
            A.Add(R, "sub.nextline", "다음 자막 위치로 이동", "End", () => P.SubSeek(1), null, Playing);
            A.Add(R, "ab.a", "구간 반복 시작 위치 설정", "[", P.SetLoopA, null, Playing);
            A.Add(R, "ab.b", "구간 반복 종료 위치 설정", "]", P.SetLoopB, null, Playing);
            A.Add(R, "ab.clearA", "구간 반복 시작 위치 해제", "Shift+[", P.ClearLoopA);
            A.Add(R, "ab.clearB", "구간 반복 종료 위치 해제", "Shift+]", P.ClearLoopB);
            A.Add(R, "ab.clear", "구간 반복 해제", "\\", P.ClearLoop);
            A.Add(R, "ab.edit", "구간 반복 편집...", "Shift+\\", () => ShowControlPanel("section"));
            A.Add(R, "skip.settings", "구간 스킵 설정...", "'", () => ShowPrefs("playback"));
            A.Add(R, "skip.toggle", "구간 스킵 사용", "Shift+'", () => { P.ToggleSectionSkip(); UpdateStatus(); }, () => S.SectionSkipEnabled);
            A.Add(R, "pl.prev", "이전 파일(챕터) 재생", "PageUp|MediaPrev", P.Prev);
            A.Add(R, "pl.next", "다음 파일(챕터) 재생", "PageDown|MediaNext", () => P.Next());
            A.Add(R, "ch.prev", "이전 챕터로 이동", "Alt+[", () => P.ChapterStep(-1), null, Playing);
            A.Add(R, "ch.next", "다음 챕터로 이동", "Alt+]", () => P.ChapterStep(1), null, Playing);
            A.Add(R, "repeat.none", "반복 안 함", "", () => P.SetRepeat(RepeatMode.None), () => S.Repeat == RepeatMode.None);
            A.Add(R, "repeat.all", "전체 영상 반복", "", () => P.SetRepeat(RepeatMode.All), () => S.Repeat == RepeatMode.All);
            A.Add(R, "repeat.one", "영상 한 개 반복", "", () => P.SetRepeat(RepeatMode.One), () => S.Repeat == RepeatMode.One);
            A.Add(R, "shuffle", "무작위 재생 사용하기", "Ctrl+Shift+Alt+F", P.ToggleShuffle, () => S.Shuffle);
            A.Add(R, "bm.add", "책갈피 추가", "N", AddBookmark, null, Playing);
            A.Add(R, "bm.prev", "이전 책갈피로 이동", "Shift+PageUp", () => JumpBookmark(-1), null, Playing);
            A.Add(R, "bm.next", "다음 책갈피로 이동", "Shift+PageDown", () => JumpBookmark(1), null, Playing);
            A.Add(R, "bm.edit", "책갈피 편집...", "B", ShowBookmarks, null, Playing);
            A.Add(R, "bm.showbar", "탐색바에 책갈피 표시하기", "", () => { S.ShowSeekBookmarks = !S.ShowSeekBookmarks; RefreshBookmarks(); }, () => S.ShowSeekBookmarks);
            A.Add(R, "resume", "파일 열 때 마지막 재생 위치부터 열기", "", () => S.ResumePlayback = !S.ResumePlayback, () => S.ResumePlayback);

            // ── 자막 ──
            const string T = "자막";
            A.Add(T, "sub.toggle", "자막 보이기", "Alt+H", P.ToggleSubs, () => P.SubVisible);
            A.Add(T, "sub.explorer", "자막 탐색기...", "Alt+E", ShowSubtitleExplorer, null, Playing);
            A.Add(T, "sub.cycle", "자막 언어 선택 (순환)", "S", () => P.CycleTrack("sub"), null, Playing);
            A.Add(T, "sub2.toggle", "두 번째 자막 보이기", "", P.ToggleSecondarySubs, () => P.SecondarySubVisible);
            A.Add(T, "sub.posreset", "기본 위치로 이동", "Alt+Home", P.ResetSubPosition);
            A.Add(T, "sub.up", "2% 위로 이동", "Alt+Up", () => P.SubPosStep(-2));
            A.Add(T, "sub.down", "2% 아래로 이동", "Alt+Down", () => P.SubPosStep(2));
            A.Add(T, "sub.left", "왼쪽으로 정렬", "Alt+Left", () => P.SubAlign(-1));
            A.Add(T, "sub.right", "오른쪽으로 정렬", "Alt+Right", () => P.SubAlign(1));
            A.Add(T, "sub.marginx+", "좌우 여백 증가", "Alt+Num6", () => P.SubMarginStep("x", 10));
            A.Add(T, "sub.marginx-", "좌우 여백 감소", "Alt+Num4", () => P.SubMarginStep("x", -10));
            A.Add(T, "sub.marginy+", "상하 여백 증가", "Alt+Num8", () => P.SubMarginStep("y", 5));
            A.Add(T, "sub.marginy-", "상하 여백 감소", "Alt+Num2", () => P.SubMarginStep("y", -5));
            A.Add(T, "sub.bold", "굵은 글씨", "Alt+B", P.ToggleSubBold, () => S.SubBold);
            A.Add(T, "sub.bigger", "글자 크게", "Alt+PageUp", () => P.SubScaleStep(0.1));
            A.Add(T, "sub.smaller", "글자 작게", "Alt+PageDown", () => P.SubScaleStep(-0.1));
            A.Add(T, "sub.sizereset", "글자 기본 크기", "", () => P.SubScaleStep(0));
            A.Add(T, "sub.delay-", "자막 0.5초 빠르게", ",", () => P.SubDelayStep(-0.5));
            A.Add(T, "sub.delay+", "자막 0.5초 느리게", ".", () => P.SubDelayStep(0.5));
            A.Add(T, "sub.delayreset", "기본 싱크", "/", () => P.SubDelayStep(0));
            A.Add(T, "sub.savesync", "싱크 저장 (이 파일에 기억)", "Alt+S", P.SaveSubDelay, null, Playing);

            // ── 영상 ──
            const string V = "영상";
            A.Add(V, "vid.flipv", "상하 반전", "Ctrl+Y|Ctrl+V", () => P.ToggleFlip(false), () => P.FlipV);
            A.Add(V, "vid.fliph", "좌우 반전", "Ctrl+H|Ctrl+J", () => P.ToggleFlip(true), () => P.FlipH);
            A.Add(V, "vid.rotcw", "시계 방향으로 90˚ 회전", "Ctrl+Shift+S", () => P.Rotate(90));
            A.Add(V, "vid.rotccw", "반시계 방향으로 90˚ 회전", "Ctrl+Shift+A", () => P.Rotate(-90));
            A.Add(V, "vid.rot0", "회전 사용 안 함", "", () => P.SetRotation(0), () => P.Rotation == 0);
            A.Add(V, "vid.rot90", "90˚", "", () => P.SetRotation(90), () => P.Rotation == 90);
            A.Add(V, "vid.rot180", "180˚", "", () => P.SetRotation(180), () => P.Rotation == 180);
            A.Add(V, "vid.rot270", "270˚", "", () => P.SetRotation(270), () => P.Rotation == 270);
            A.Add(V, "cap.copy", "현재 화면 복사", "Ctrl+C", CaptureCopy, null, Playing);
            A.Add(V, "cap.save", "현재 화면 저장", "Ctrl+E", CaptureSave, null, Playing);
            A.Add(V, "cap.region", "부분 화면 저장...", "Ctrl+Shift+E", CaptureRegion, null, Playing);
            A.Add(V, "cap.burst", "연속 화면 저장 (10장, 1초 간격)", "", () => CaptureBurst(10, 1.0), null, Playing);
            A.Add(V, "cap.settings", "화면 저장 설정...", "Ctrl+G", () => ShowPrefs("capture"));
            A.Add(V, "cap.folder", "저장 폴더 열기", "", OpenCaptureFolder);
            A.Add(V, "cap.snapshot", "스냅샷(미리보기 한 장) 만들기", "Ctrl+Q", MakeSnapshotSheet, null, Playing);
            A.Add(V, "cap.gif", "애니메이션 GIF 만들기 시작/중지", "Ctrl+Shift+C", ToggleGif, () => _gifStart >= 0, Playing);
            A.Add(V, "wall.center", "바탕 화면 배경으로: 가운데", "Ctrl+7", () => SetWallpaper(0), null, Playing);
            A.Add(V, "wall.tile", "바탕 화면 배경으로: 바둑판식 배열", "Ctrl+8", () => SetWallpaper(1), null, Playing);
            A.Add(V, "wall.stretch", "바탕 화면 배경으로: 늘리기", "Ctrl+9", () => SetWallpaper(2), null, Playing);
            A.Add(V, "wall.clear", "바탕 화면 배경 지우기", "Ctrl+0", () => SetWallpaper(-1));
            A.Add(V, "vf.smooth", "부드럽게", "Ctrl+L", () => P.ToggleFilter("smooth"), () => P.Smooth);
            A.Add(V, "vf.sharpen", "선명하게", "Ctrl+M", () => P.ToggleFilter("sharpen"), () => P.Sharpen);
            A.Add(V, "vf.denoise", "노이즈 제거", "Ctrl+N", () => P.ToggleFilter("denoise"), () => P.Denoise);
            A.Add(V, "vf.deint", "디인터레이스", "", () => P.ToggleFilter("deinterlace"), () => P.Deinterlace);
            A.Add(V, "vid.reset", "기본값으로 (밝기/대비/채도/색상)", "Q", P.ResetVideoAdjust);
            A.Add(V, "bright-", "밝기 1% 감소", "E", () => P.AdjustVideo("brightness", -1));
            A.Add(V, "bright+", "밝기 1% 증가", "R", () => P.AdjustVideo("brightness", 1));
            A.Add(V, "contrast-", "대비 1% 감소", "T", () => P.AdjustVideo("contrast", -1));
            A.Add(V, "contrast+", "대비 1% 증가", "Y", () => P.AdjustVideo("contrast", 1));
            A.Add(V, "sat-", "채도 1% 감소", "U", () => P.AdjustVideo("saturation", -1));
            A.Add(V, "sat+", "채도 1% 증가", "I", () => P.AdjustVideo("saturation", 1));
            A.Add(V, "hue-", "색상 1% 감소", "O", () => P.AdjustVideo("hue", -1));
            A.Add(V, "hue+", "색상 1% 증가", "P", () => P.AdjustVideo("hue", 1));
            A.Add(V, "vid.cycle", "영상 선택 (순환)", "V", () => P.CycleTrack("video"), null, Playing);
            A.Add(V, "vid.settings", "영상 설정...", "Shift+F", () => ShowControlPanel("video"));
            A.Add(V, "vr.toggle", "360도 영상 보기", "Shift+V", P.ToggleVr360, () => P.Vr360, Playing);
            A.Add(V, "crop.x+", "좌우 4 픽셀 잘라내기", "Ctrl+]", () => P.CropStep(4, 0), null, Playing);
            A.Add(V, "crop.x-", "좌우 4 픽셀 되돌리기", "Ctrl+[", () => P.CropStep(-4, 0), null, Playing);
            A.Add(V, "crop.y+", "상하 4 픽셀 잘라내기", "", () => P.CropStep(0, 4), null, Playing);
            A.Add(V, "crop.y-", "상하 4 픽셀 되돌리기", "", () => P.CropStep(0, -4), null, Playing);
            A.Add(V, "crop.reset", "잘라내기 해제", "", P.ResetCrop, null, Playing);

            // ── 소리 ──
            const string U = "소리";
            A.Add(U, "vol.down", "소리 작게", "Down", () => P.VolumeStep(-1));
            A.Add(U, "vol.up", "소리 크게", "Up", () => P.VolumeStep(1));
            A.Add(U, "mute", "음소거", "M", P.ToggleMute, () => P.Muted);
            A.Add(U, "eq.toggle", "이퀄라이저 사용", "Shift+E", P.ToggleEq, () => S.EqEnabled);
            A.Add(U, "eq.panel", "이퀄라이저 프리셋...", "L", () => ShowControlPanel("audio"));
            A.Add(U, "norm.toggle", "노멀라이저 사용", "Shift+N", P.ToggleNormalizer, () => S.Normalizer);
            A.Add(U, "norm.down", "평준화 수준 낮게", "Ctrl+Alt+Down", () => P.NormalizerStep(-1));
            A.Add(U, "norm.up", "평준화 수준 높게", "Ctrl+Alt+Up", () => P.NormalizerStep(1));
            A.Add(U, "audio.settings", "소리 설정...", "Shift+P", () => ShowControlPanel("audio"));
            A.Add(U, "voice.none", "음성 필터 사용 안 함", "", () => P.SetVoiceFilter(0), () => S.VoiceFilter == 0);
            A.Add(U, "voice.remove", "음성 제거 (노래방)", "", () => P.SetVoiceFilter(1), () => S.VoiceFilter == 1);
            A.Add(U, "voice.emph", "음성 강조", "", () => P.SetVoiceFilter(2), () => S.VoiceFilter == 2);
            A.Add(U, "reverb", "잔향 효과", "Shift+R", P.ToggleReverb, () => S.Reverb);
            A.Add(U, "stereo", "입체 효과", "Shift+S", P.ToggleStereo, () => S.Stereo);
            A.Add(U, "adelay+", "소리 0.1초 느리게", "Shift+.", () => P.AudioDelayStep(0.1));
            A.Add(U, "adelay-", "소리 0.1초 빠르게", "Shift+,", () => P.AudioDelayStep(-0.1));
            A.Add(U, "adelay0", "기본 오디오 싱크", "Shift+/", () => P.AudioDelayStep(0));
            A.Add(U, "audio.cycle", "소리 선택 (순환)", "A", () => P.CycleTrack("audio"), null, Playing);
            A.Add(U, "audio.capture", "소리 캡처 시작/중지 (MP3)", "Shift+G", ToggleAudioCapture, () => _audioCapStart >= 0, Playing);

            // ── 화면 비율 / 팬&스캔 / 화면 크기 ──
            const string W = "화면";
            A.Add(W, "fit.keep", "원본 영상 비율 유지", "Ctrl+F5", () => P.SetFit("keep"), () => P.FitMode == "keep");
            A.Add(W, "fit.fill", "비율 유지(꽉 찬 화면)", "", () => P.SetFit("fill"), () => P.FitMode == "fill");
            A.Add(W, "fit.stretch", "비율 유지 안 함", "", () => P.SetFit("stretch"), () => P.FitMode == "stretch");
            A.Add(W, "ar.orig", "원본 영상 비율", "Ctrl+F6", () => P.SetAspect("-1"), () => P.AspectMode == "-1");
            A.Add(W, "ar.43", "4:3 비율", "Ctrl+F7", () => P.SetAspect("4:3"), () => P.AspectMode == "4:3");
            A.Add(W, "ar.169", "16:9 비율", "Ctrl+F8", () => P.SetAspect("16:9"), () => P.AspectMode == "16:9");
            A.Add(W, "ar.185", "1.85:1 비율(Screen)", "Ctrl+F9", () => P.SetAspect("1.85:1"), () => P.AspectMode == "1.85:1");
            A.Add(W, "ar.235", "2.35:1 비율(Screen)", "Ctrl+F10", () => P.SetAspect("2.35:1"), () => P.AspectMode == "2.35:1");
            A.Add(W, "ar.custom", "사용자 정의 비율...", "Ctrl+F11", CustomAspectDialog);
            A.Add(W, "ps.reset", "팬&스캔 기본값으로", "Num5", P.ResetPanScan);
            A.Add(W, "ps.left", "영상을 왼쪽으로", "Num4", () => P.Pan(-0.01, 0));
            A.Add(W, "ps.right", "영상을 오른쪽으로", "Num6", () => P.Pan(0.01, 0));
            A.Add(W, "ps.up", "영상을 위쪽으로", "Num8", () => P.Pan(0, -0.01));
            A.Add(W, "ps.down", "영상을 아래쪽으로", "Num2", () => P.Pan(0, 0.01));
            A.Add(W, "ps.zoomin", "영상 크기 증가", "Num+", () => P.ZoomStep(0.05));
            A.Add(W, "ps.zoomout", "영상 크기 감소", "Num-", () => P.ZoomStep(-0.05));
            A.Add(W, "ps.wider", "영상 폭 증가", "Ctrl+Num6", () => P.ScaleStep(0.02, 0));
            A.Add(W, "ps.narrower", "영상 폭 감소", "Ctrl+Num4", () => P.ScaleStep(-0.02, 0));
            A.Add(W, "ps.taller", "영상 높이 증가", "Ctrl+Num8", () => P.ScaleStep(0, 0.02));
            A.Add(W, "ps.shorter", "영상 높이 감소", "Ctrl+Num2", () => P.ScaleStep(0, -0.02));
            A.Add(W, "ps.p110", "프리셋: 110% 확대", "Ctrl+Num5", () => P.PanScanPreset(1.1));
            A.Add(W, "win.left", "재생 창을 왼쪽으로", "Ctrl+Alt+Num4", () => MoveWindow(-20, 0));
            A.Add(W, "win.right", "재생 창을 오른쪽으로", "Ctrl+Alt+Num6", () => MoveWindow(20, 0));
            A.Add(W, "win.up", "재생 창을 위쪽으로", "Ctrl+Alt+Num8", () => MoveWindow(0, -20));
            A.Add(W, "win.down", "재생 창을 아래쪽으로", "Ctrl+Alt+Num2", () => MoveWindow(0, 20));
            A.Add(W, "win.bigger", "재생 창 크기 증가", "Ctrl+Alt+Num+", () => ScaleWindow(1.1));
            A.Add(W, "win.smaller", "재생 창 크기 감소", "Ctrl+Alt+Num-", () => ScaleWindow(1 / 1.1));
            A.Add(W, "win.center", "재생 창 가운데로", "Ctrl+Alt+Num5", () => SnapWindow(5));
            A.Add(W, "win.tl", "재생 창을 좌 상단으로", "Ctrl+Alt+Num7", () => SnapWindow(7));
            A.Add(W, "win.tr", "재생 창을 우 상단으로", "Ctrl+Alt+Num9", () => SnapWindow(9));
            A.Add(W, "win.br", "재생 창을 우 하단으로", "Ctrl+Alt+Num3", () => SnapWindow(3));
            A.Add(W, "win.bl", "재생 창을 좌 하단으로", "Ctrl+Alt+Num1", () => SnapWindow(1));
            A.Add(W, "size.05", "0.5배 크기", "1", () => SizeWindowToVideo(0.5));
            A.Add(W, "size.1", "1배 크기", "2", () => SizeWindowToVideo(1));
            A.Add(W, "size.15", "1.5배 크기", "3", () => SizeWindowToVideo(1.5));
            A.Add(W, "size.2", "2.0배 크기", "4", () => SizeWindowToVideo(2));
            A.Add(W, "size.desktop", "바탕 화면에 맞추기", "5", FitDesktop);
            A.Add(W, "size.max", "최대화/복원", "6", ToggleMaximize);
            A.Add(W, "size.fit", "재생 창을 영상 크기에 맞추기", "7|Del", FitWindowToVideoAspect);
            A.Add(W, "fullscreen", "전체 화면", "Enter", () => SetFullscreen(!IsFullscreen), () => _fullscreen);
            A.Add(W, "fullwindow", "꽉 찬 화면", "Ctrl+Enter", () => SetFullscreen(!IsFullscreen, true), () => _fullWindow);
            A.Add(W, "fullscreen.fill", "꽉 찬 화면(비율 유지)", "Ctrl+Alt+Enter", () =>
            {
                if (IsFullscreen) { SetFullscreen(false); return; }
                SetFullscreen(true); _fillFromFullscreen = P.FitMode != "fill"; P.SetFit("fill");
            });
            A.Add(W, "esc", "전체 화면 해제", "Esc", () => { if (IsFullscreen) SetFullscreen(false); });
            A.Add(W, "theme.prev", "이전 컬러 테마", "Alt+F11", () => { S.AccentIndex = (S.AccentIndex + Accents.Length - 1) % Accents.Length; ApplyAccent(); });
            A.Add(W, "theme.next", "다음 컬러 테마", "Alt+F12", () => { S.AccentIndex = (S.AccentIndex + 1) % Accents.Length; ApplyAccent(); });

            // ── 기타 ──
            const string E = "기타";
            A.Add(E, "ontop.always", "항상 위에", "Ctrl+A", () =>
            {
                S.OnTop = S.OnTop == OnTopMode.Always ? OnTopMode.Never : OnTopMode.Always;
                ApplyOnTop(); P.Osd(S.OnTop == OnTopMode.Always ? "항상 위에" : "항상 위에 해제");
            }, () => S.OnTop == OnTopMode.Always);
            A.Add(E, "ontop.playing", "재생 시에만 위에", "Ctrl+T", () =>
            {
                S.OnTop = S.OnTop == OnTopMode.WhilePlaying ? OnTopMode.Never : OnTopMode.WhilePlaying;
                ApplyOnTop(); P.Osd(S.OnTop == OnTopMode.WhilePlaying ? "재생 시에만 위에" : "재생 시에만 위에 해제");
            }, () => S.OnTop == OnTopMode.WhilePlaying);
            A.Add(E, "after.shutdown", "재생 완료 후 시스템 종료 (전환)", "Ctrl+Z", () => CycleAfter(true));
            A.Add(E, "after.exit", "재생 완료 후 프로그램 종료 (전환)", "Ctrl+X", () => CycleAfter(false));
            A.Add(E, "after.none", "재생 완료 후 아무것도 안 함", "", () => { S.After = AfterPlayback.Nothing; UpdateStatus(); }, () => S.After == AfterPlayback.Nothing);
            A.Add(E, "after.exitfile", "파일 재생 완료 후 프로그램 종료", "", () => { S.After = AfterPlayback.ExitAfterFile; UpdateStatus(); }, () => S.After == AfterPlayback.ExitAfterFile);
            A.Add(E, "after.exitlist", "목록 재생 완료 후 프로그램 종료", "", () => { S.After = AfterPlayback.ExitAfterList; UpdateStatus(); }, () => S.After == AfterPlayback.ExitAfterList);
            A.Add(E, "after.shutfile", "파일 재생 완료 후 시스템 종료", "", () => { S.After = AfterPlayback.ShutdownAfterFile; UpdateStatus(); }, () => S.After == AfterPlayback.ShutdownAfterFile);
            A.Add(E, "after.shutlist", "목록 재생 완료 후 시스템 종료", "", () => { S.After = AfterPlayback.ShutdownAfterList; UpdateStatus(); }, () => S.After == AfterPlayback.ShutdownAfterList);
            A.Add(E, "hwdec", "하드웨어 가속 사용", "", () =>
            {
                S.HardwareDecoding = !S.HardwareDecoding; P.ApplyEngineSettings();
                P.Osd("하드웨어 가속: " + (S.HardwareDecoding ? "사용" : "사용 안 함"));
            }, () => S.HardwareDecoding);
            A.Add(E, "prefs", "환경 설정...", "F5", () => ShowPrefs());
            A.Add(E, "panel", "제어창", "F7", () => ShowControlPanel());
            A.Add(E, "playlist", "재생 목록", "F8", TogglePlaylist, () => PlaylistPanel.Visibility == Visibility.Visible);
            A.Add(E, "playlist.find", "재생 목록에서 찾기", "Ctrl+F", FocusPlaylistSearch);
            A.Add(E, "info", "재생 정보...", "Ctrl+F1", ShowMediaInfo);
            A.Add(E, "about", "프로그램 정보 / 단축키...", "F1", ShowAbout);
        }
    }
}
