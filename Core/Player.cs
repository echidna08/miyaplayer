using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiyaPlayer.Engine;

namespace MiyaPlayer.Core
{
    public sealed class Track
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public string Title { get; set; }
        public string Lang { get; set; }
        public string Codec { get; set; }
        public bool Selected { get; set; }
        public bool External { get; set; }
        public string ExternalFile { get; set; }
        public int Channels { get; set; }
        public int W { get; set; }
        public int H { get; set; }

        public string Display
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(Title)) parts.Add(Title);
                if (!string.IsNullOrEmpty(Lang)) parts.Add($"[{Lang}]");
                if (!string.IsNullOrEmpty(Codec)) parts.Add(Codec);
                if (Type == "audio" && Channels > 0) parts.Add(Channels + "ch");
                if (Type == "video" && W > 0) parts.Add($"{W}x{H}");
                if (External) parts.Add("(외부)");
                return $"#{Id}  " + (parts.Count > 0 ? string.Join(" ", parts) : "트랙");
            }
        }
    }

    public sealed class Chapter
    {
        public double Time { get; set; }
        public string Title { get; set; }
    }

    public sealed class PlaylistItem : INotifyPropertyChanged
    {
        private bool _current;
        private string _duration = "";
        public string Path { get; init; }
        public string Title { get; set; }
        public bool IsCurrent { get => _current; set { _current = value; Raise(nameof(IsCurrent)); } }
        public string DurationText { get => _duration; set { _duration = value; Raise(nameof(DurationText)); } }
        public bool Missing => !MediaFiles.IsUrl(Path) && !Path.StartsWith("dvd://") && !File.Exists(Path);
        public event PropertyChangedEventHandler PropertyChanged;
        private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        public static PlaylistItem From(string p) => new PlaylistItem
        {
            Path = p,
            Title = MediaFiles.IsUrl(p) || p.StartsWith("dvd://") ? p : System.IO.Path.GetFileName(p)
        };
    }

    /// <summary>
    /// Player model: owns the mpv engine, the playlist and every playback feature.
    /// The UI only calls methods here and listens to <see cref="Changed"/>.
    /// </summary>
    public sealed class Player
    {
        public static readonly int[] EqFrequencies = { 60, 170, 310, 600, 1000, 3000, 6000, 12000, 14000, 16000 };
        public static readonly string[] EqLabels = { "60", "170", "310", "600", "1K", "3K", "6K", "12K", "14K", "16K" };

        public static readonly List<EqPreset> BuiltInEq = new()
        {
            new EqPreset { Name = "기본(플랫)", BuiltIn = true, Gains = new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 } },
            new EqPreset { Name = "클래식", BuiltIn = true, Gains = new double[] { 0, 0, 0, 0, 0, 0, -4, -4, -4, -5 } },
            new EqPreset { Name = "클럽", BuiltIn = true, Gains = new double[] { 0, 0, 4, 3, 3, 3, 2, 0, 0, 0 } },
            new EqPreset { Name = "댄스", BuiltIn = true, Gains = new double[] { 6, 4, 1, 0, 0, -3, -4, -4, 0, 0 } },
            new EqPreset { Name = "저음 강조", BuiltIn = true, Gains = new double[] { 6, 6, 6, 3, 1, -2, -4, -5, -5, -5 } },
            new EqPreset { Name = "고음 강조", BuiltIn = true, Gains = new double[] { -6, -6, -6, -2, 1, 6, 9, 9, 9, 10 } },
            new EqPreset { Name = "저음+고음 강조", BuiltIn = true, Gains = new double[] { 4, 3, 0, -4, -3, 1, 5, 7, 7, 7 } },
            new EqPreset { Name = "헤드폰", BuiltIn = true, Gains = new double[] { 3, 7, 3, -2, -1, 1, 3, 6, 8, 9 } },
            new EqPreset { Name = "큰 홀", BuiltIn = true, Gains = new double[] { 6, 6, 3, 3, 0, -3, -3, -3, 0, 0 } },
            new EqPreset { Name = "라이브", BuiltIn = true, Gains = new double[] { -3, 0, 2, 3, 3, 3, 2, 1, 1, 1 } },
            new EqPreset { Name = "파티", BuiltIn = true, Gains = new double[] { 4, 4, 0, 0, 0, 0, 0, 0, 4, 4 } },
            new EqPreset { Name = "팝", BuiltIn = true, Gains = new double[] { -1, 3, 4, 5, 3, 0, -1, -1, -1, -1 } },
            new EqPreset { Name = "레게", BuiltIn = true, Gains = new double[] { 0, 0, 0, -3, 0, 4, 4, 0, 0, 0 } },
            new EqPreset { Name = "록", BuiltIn = true, Gains = new double[] { 5, 3, -3, -5, -2, 2, 5, 7, 7, 7 } },
            new EqPreset { Name = "스카", BuiltIn = true, Gains = new double[] { -1, -3, -2, 0, 2, 3, 5, 6, 6, 6 } },
            new EqPreset { Name = "소프트", BuiltIn = true, Gains = new double[] { 3, 1, 0, -1, 0, 2, 5, 6, 7, 8 } },
            new EqPreset { Name = "소프트 록", BuiltIn = true, Gains = new double[] { 2, 2, 1, 0, -2, -3, -2, 0, 1, 5 } },
            new EqPreset { Name = "테크노", BuiltIn = true, Gains = new double[] { 5, 3, 0, -3, -3, 0, 5, 6, 6, 5 } },
            new EqPreset { Name = "음성(대화) 강조", BuiltIn = true, Gains = new double[] { -4, -2, 0, 2, 4, 5, 3, 0, -2, -3 } },
        };

        public MpvClient Mpv { get; private set; }
        private AppSettings S => Store.Settings;

        public ObservableCollection<PlaylistItem> Playlist { get; } = new();
        public int CurrentIndex { get; private set; } = -1;
        private readonly Random _rng = new();
        private readonly List<int> _shuffleHistory = new();

        // live state
        public string Path { get; private set; }
        public string MediaTitle { get; private set; }
        public double Duration { get; private set; }
        public double Position { get; private set; }
        public bool Paused { get; private set; } = true;
        public bool Idle { get; private set; } = true;
        public bool Stopped => Idle || string.IsNullOrEmpty(Path);
        public double Volume { get; private set; }
        public bool Muted { get; private set; }
        public double Speed { get; private set; } = 1;
        public int VideoW { get; private set; }
        public int VideoH { get; private set; }
        public double AbA { get; private set; } = -1;
        public double AbB { get; private set; } = -1;
        public double CacheEnd { get; private set; } = -1;
        public double SubDelay { get; private set; }
        public double AudioDelay { get; private set; }
        public bool SubVisible { get; private set; } = true;
        public bool SecondarySubVisible { get; private set; } = true;
        public int ChapterIndex { get; private set; } = -1;
        public List<Track> Tracks { get; private set; } = new();
        public List<Chapter> Chapters { get; private set; } = new();
        public bool HasVideo => Tracks.Any(t => t.Type == "video" && t.Selected);
        public double SubScale { get; private set; } = 1;
        public double SubPos { get; private set; } = 100;

        // video adjustments
        public int Brightness { get; private set; }
        public int Contrast { get; private set; }
        public int Saturation { get; private set; }
        public int Hue { get; private set; }
        public int Gamma { get; private set; }
        public int Rotation { get; private set; }
        public bool FlipH { get; private set; }
        public bool FlipV { get; private set; }
        public bool Sharpen { get; private set; }
        public bool Smooth { get; private set; }
        public bool Denoise { get; private set; }
        public bool Deinterlace { get; private set; }
        public string AspectMode { get; private set; } = "-1"; // -1 original, 4:3 ...
        public string FitMode { get; private set; } = "keep";   // keep, fill(panscan), stretch
        public double PanX { get; private set; }
        public double PanY { get; private set; }
        public double Zoom { get; private set; }
        public double ScaleX { get; private set; } = 1;
        public double ScaleY { get; private set; } = 1;
        public int CropX { get; private set; }
        public int CropY { get; private set; }
        public bool Vr360 { get; private set; }
        public double VrYaw { get; private set; }
        public double VrPitch { get; private set; }
        public double VrFov { get; private set; } = 100;
        public int PitchSemitones { get; private set; }
        public bool PitchCorrection => S.PitchCorrection;

        private double _lastTimeRaised = -1;
        private bool _buffering;
        private int _bufferPct;
        private bool _endHandled;
        private bool _skipEndFired;
        private double _pendingStart = -1;

        /// <summary>Raised with the name of the logical property that changed.</summary>
        public event Action<string> Changed;
        public event Action FileLoaded;
        public event Action PlaylistEnded;
        public event Action FileEnded;
        public event Action<string> Message;

        private void Raise(string what) => Changed?.Invoke(what);
        public void Osd(string text, int ms = 1500)
        {
            if (S.ShowOsd) Mpv?.ShowText(text, ms);
            Message?.Invoke(text);
        }

        // ───────────────────────────── startup ─────────────────────────────

        public async Task StartAsync(IntPtr wid)
        {
            var mpvPath = MpvClient.FindMpv(S.MpvPath);
            if (mpvPath == null) throw new FileNotFoundException("mpv.exe를 찾을 수 없습니다. 환경 설정에서 mpv 경로를 지정하세요.");
            Mpv = new MpvClient();
            Mpv.PropertyChanged += OnProperty;
            Mpv.EventReceived += OnEvent;

            var args = new List<string>
            {
                $"--vo={S.VideoOutput}",
                $"--hwdec={HwdecValue(false)}",
                $"--volume={Fmt.N(S.Volume)}",
                $"--volume-max={(S.LimitVolume100 ? 100 : 150)}",
                $"--mute={(S.Muted ? "yes" : "no")}",
                $"--audio-device={S.AudioDevice}",
                $"--audio-exclusive={(S.ExclusiveAudio ? "yes" : "no")}",
                $"--audio-pitch-correction={(S.PitchCorrection ? "yes" : "no")}",
                $"--hr-seek={(S.KeyframeSeek ? "no" : "yes")}",
                $"--stop-screensaver={(S.PreventScreenSaver ? "yes" : "no")}",
                $"--sub-auto={(S.SubAutoLoad ? "fuzzy" : "no")}",
                $"--slang={S.SubLanguages}",
                "--alang=ko,kor,ja,jpn,en,eng",
                $"--sub-codepage={S.SubCodepage}",
                "--audio-file-auto=fuzzy",
                "--osd-font=Malgun Gothic",
                "--osd-font-size=36",
                "--osd-border-size=2",
                "--osd-duration=1500",
                "--osd-bar=yes",
                "--osd-bar-h=2.5",
                "--osd-level=1",
                "--screenshot-template=%F_%wH.%wM.%wS.%wT",
                $"--screenshot-format={S.CaptureFormat}",
                $"--screenshot-jpeg-quality={S.JpegQuality}",
                "--screenshot-high-bit-depth=no",
                "--demuxer-max-bytes=64MiB",
                "--demuxer-max-back-bytes=20MiB",
                "--cache=auto",
                "--ytdl=yes",
                "--sub-fix-timing=yes",
                "--image-display-duration=inf",
                "--video-sync=audio",
            };
            if (S.SpdifPassthrough) args.Add("--audio-spdif=ac3,dts,eac3,truehd,dts-hd");
            if (S.LightRendering) args.Add("--profile=fast");
            if (!string.IsNullOrWhiteSpace(S.MpvExtraArgs))
                args.AddRange(S.MpvExtraArgs.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            args.AddRange(SubtitleStyleArgs());
            // a --hwdec in the user's extra args wins: then the per-file switch stays off
            var script = (S.MpvExtraArgs ?? "").Contains("--hwdec") ? null : WriteHwdecScript();
            if (script != null) args.Add($"--script={script}");

            // mpv's bundled scripts we never use (stats, console, menus...): each is a Lua state, ~5 MB together.
            // Older mpv builds reject unknown --load-* options and exit at once, so retry without them.
            var lean = new[] { "--load-stats-overlay=no", "--load-console=no", "--load-auto-profiles=no", "--load-select=no",
                               "--load-positioning=no", "--load-commands=no", "--load-context-menu=no" };
            try { await Mpv.StartAsync(mpvPath, wid, args.Concat(lean)); }
            catch (InvalidOperationException)
            {
                Mpv.Dispose();
                Mpv = new MpvClient();
                Mpv.PropertyChanged += OnProperty;
                Mpv.EventReceived += OnEvent;
                await Mpv.StartAsync(mpvPath, wid, args);
            }

            foreach (var p in new[]
            {
                "time-pos", "duration", "pause", "volume", "mute", "speed", "idle-active", "eof-reached", "path", "media-title",
                "dwidth", "dheight", "track-list", "chapter-list", "ab-loop-a", "ab-loop-b", "demuxer-cache-time", "sub-delay",
                "audio-delay", "sub-visibility", "secondary-sub-visibility", "chapter", "loop-file", "sub-scale", "sub-pos",
                "brightness", "contrast", "saturation", "hue", "gamma", "video-rotate", "paused-for-cache", "cache-buffering-state"
            })
                Mpv.Observe(p);

            Mpv.Observe("user-data/miya/risky");
            PushHwdecChoices();

            ApplyAudioFilters();
            ApplyLoopMode();
        }

        public IEnumerable<string> SubtitleStyleArgs()
        {
            yield return $"--sub-font={S.SubFont}";
            yield return $"--sub-font-size={Fmt.N(S.SubFontSize)}";
            yield return $"--sub-bold={(S.SubBold ? "yes" : "no")}";
            yield return $"--sub-color={S.SubColor}";
            yield return $"--sub-border-color={S.SubBorderColor}";
            yield return $"--sub-border-size={Fmt.N(S.SubBorderSize)}";
            yield return $"--sub-shadow-offset={Fmt.N(S.SubShadow)}";
            yield return $"--sub-back-color={(S.SubBackground ? S.SubBackColor : "#00000000")}";
            yield return $"--sub-border-style={(S.SubBackground ? "background-box" : "outline-and-shadow")}";
            yield return $"--sub-margin-y={Fmt.N(S.SubMarginY)}";
            yield return $"--sub-pos={Fmt.N(S.SubPos)}";
            yield return $"--secondary-sub-pos={Fmt.N(S.SecondarySubPos)}";
            yield return $"--sub-ass-override={(S.SubOverrideAss ? "force" : "scale")}";
        }

        /// <summary>Re-applies subtitle style settings at runtime (after preferences change).</summary>
        public void ApplySubtitleStyle()
        {
            if (Mpv == null) return;
            foreach (var a in SubtitleStyleArgs())
            {
                var kv = a[2..].Split('=', 2);
                Mpv.Set(kv[0], kv[1]);
            }
        }

        public void ApplyEngineSettings()
        {
            if (Mpv == null) return;
            UpdateHwdec();
            Mpv.Set("volume-max", S.LimitVolume100 ? 100 : 150);
            Mpv.Set("audio-pitch-correction", S.PitchCorrection);
            Mpv.Set("hr-seek", S.KeyframeSeek ? "no" : "yes");
            Mpv.Set("stop-screensaver", S.PreventScreenSaver ? "yes" : "no");
            Mpv.Set("sub-auto", S.SubAutoLoad ? "fuzzy" : "no");
            Mpv.Set("sub-codepage", S.SubCodepage);
            Mpv.Set("slang", S.SubLanguages);
            Mpv.Set("audio-device", S.AudioDevice);
            Mpv.Set("audio-exclusive", S.ExclusiveAudio);
            Mpv.Set("audio-spdif", S.SpdifPassthrough ? "ac3,dts,eac3,truehd,dts-hd" : "");
            Mpv.Set("screenshot-format", S.CaptureFormat);
            Mpv.Set("screenshot-jpeg-quality", S.JpegQuality);
            ApplySubtitleStyle();
            ApplyAudioFilters();
            ApplyLoopMode();
        }

        // ───────────────────────────── mpv events ─────────────────────────────

        private static double D(JsonElement e, double def = 0) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : def;
        private static bool B(JsonElement e) => e.ValueKind == JsonValueKind.True;
        private static string Str(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : null;

        private void OnProperty(string name, JsonElement v)
        {
            switch (name)
            {
                case "time-pos":
                    Position = D(v, 0);
                    CheckSkipEnd();
                    // mpv reports every frame; the UI only needs ~10 updates per second
                    if (Math.Abs(Position - _lastTimeRaised) >= 0.1 || Position < _lastTimeRaised)
                    {
                        _lastTimeRaised = Position;
                        Raise("time");
                    }
                    break;
                case "duration": Duration = D(v, 0); Raise("duration"); break;
                case "pause": Paused = B(v); Raise("pause"); break;
                case "volume": Volume = D(v, Volume); S.Volume = Volume; Raise("volume"); break;
                case "mute": Muted = B(v); S.Muted = Muted; Raise("volume"); break;
                case "speed": Speed = D(v, 1); Raise("speed"); break;
                case "idle-active": Idle = B(v); Raise("idle"); break;
                case "eof-reached":
                    if (B(v) && !_endHandled) { _endHandled = true; OnEndOfFile(); }
                    break;
                case "path": Path = Str(v) ?? Path; Raise("path"); break;
                case "media-title": MediaTitle = Str(v); Raise("title"); break;
                case "dwidth": VideoW = (int)D(v); Raise("size"); break;
                case "dheight": VideoH = (int)D(v); Raise("size"); break;
                case "ab-loop-a": AbA = v.ValueKind == JsonValueKind.Number ? v.GetDouble() : -1; Raise("ab"); break;
                case "ab-loop-b": AbB = v.ValueKind == JsonValueKind.Number ? v.GetDouble() : -1; Raise("ab"); break;
                case "demuxer-cache-time": CacheEnd = D(v, -1); break;
                case "sub-delay": SubDelay = D(v); Raise("subdelay"); break;
                case "audio-delay": AudioDelay = D(v); Raise("audiodelay"); break;
                case "sub-visibility": SubVisible = B(v); Raise("sub"); break;
                case "secondary-sub-visibility": SecondarySubVisible = B(v); Raise("sub"); break;
                case "sub-scale": SubScale = D(v, 1); Raise("sub"); break;
                case "sub-pos": SubPos = D(v, 100); Raise("sub"); break;
                case "chapter": ChapterIndex = (int)D(v, -1); Raise("chapter"); break;
                case "user-data/miya/risky": _riskyStream = B(v); break;
                case "paused-for-cache":
                    _buffering = B(v);
                    if (_buffering) Mpv?.ShowText($"버퍼링 중… {_bufferPct}%", 60000);
                    else Mpv?.ShowText("", 1);
                    break;
                case "cache-buffering-state":
                    _bufferPct = (int)D(v, 0);
                    if (_buffering) Mpv?.ShowText($"버퍼링 중… {_bufferPct}%", 60000);
                    break;
                case "brightness": Brightness = (int)D(v); Raise("video"); break;
                case "contrast": Contrast = (int)D(v); Raise("video"); break;
                case "saturation": Saturation = (int)D(v); Raise("video"); break;
                case "hue": Hue = (int)D(v); Raise("video"); break;
                case "gamma": Gamma = (int)D(v); Raise("video"); break;
                case "video-rotate": Rotation = (int)D(v); Raise("video"); break;
                case "track-list": ParseTracks(v); Raise("tracks"); break;
                case "chapter-list": ParseChapters(v); Raise("chapters"); break;
            }
        }

        private void ParseTracks(JsonElement v)
        {
            var list = new List<Track>();
            if (v.ValueKind == JsonValueKind.Array)
                foreach (var t in v.EnumerateArray())
                {
                    var tr = new Track
                    {
                        Id = t.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                        Type = t.TryGetProperty("type", out var ty) ? ty.GetString() : "",
                        Title = t.TryGetProperty("title", out var ti) ? ti.GetString() : null,
                        Lang = t.TryGetProperty("lang", out var la) ? la.GetString() : null,
                        Codec = t.TryGetProperty("codec", out var co) ? co.GetString() : null,
                        Selected = t.TryGetProperty("selected", out var se) && se.ValueKind == JsonValueKind.True,
                        External = t.TryGetProperty("external", out var ex) && ex.ValueKind == JsonValueKind.True,
                        ExternalFile = t.TryGetProperty("external-filename", out var ef) ? ef.GetString() : null,
                        Channels = t.TryGetProperty("demux-channel-count", out var ch) && ch.ValueKind == JsonValueKind.Number ? ch.GetInt32() : 0,
                        W = t.TryGetProperty("demux-w", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetInt32() : 0,
                        H = t.TryGetProperty("demux-h", out var h) && h.ValueKind == JsonValueKind.Number ? h.GetInt32() : 0,
                    };
                    if (tr.Type == "video" && t.TryGetProperty("albumart", out var aa) && aa.ValueKind == JsonValueKind.True) tr.Title = (tr.Title ?? "") + " 앨범 아트";
                    list.Add(tr);
                }
            Tracks = list;
        }

        private void ParseChapters(JsonElement v)
        {
            var list = new List<Chapter>();
            if (v.ValueKind == JsonValueKind.Array)
                foreach (var c in v.EnumerateArray())
                    list.Add(new Chapter
                    {
                        Time = c.TryGetProperty("time", out var t) ? t.GetDouble() : 0,
                        Title = c.TryGetProperty("title", out var ti) ? ti.GetString() : null
                    });
            Chapters = list;
        }

        private void OnEvent(string name, JsonElement root)
        {
            switch (name)
            {
                case "start-file":
                    _endHandled = false; _skipEndFired = false;
                    // network streams can take a while: say so (local files load too fast to need it)
                    if (MediaFiles.IsUrl(CurrentPath ?? "")) Mpv.ShowText("불러오는 중…", 60000);
                    break;
                case "file-loaded":
                    _endHandled = false; _skipEndFired = false;
                    OnFileLoaded();
                    break;
                case "end-file":
                    var reason = root.TryGetProperty("reason", out var r) ? r.GetString() : "";
                    if (reason == "error")
                    {
                        var err = root.TryGetProperty("file_error", out var fe) ? fe.GetString() : "알 수 없는 오류";
                        Message?.Invoke($"재생할 수 없는 파일입니다: {err}");
                        if (S.PlayNextOnError && Playlist.Count > 1 && CurrentIndex < Playlist.Count - 1)
                            Next(false);
                    }
                    break;
            }
        }

        private void OnFileLoaded()
        {
            if (MediaFiles.IsUrl(CurrentPath ?? "")) Mpv.ShowText("", 1);
            var mem = Store.GetMemory(CurrentPath, false);
            if (mem != null)
            {
                if (Math.Abs(mem.SubDelay) > 0.0001) Mpv.Set("sub-delay", mem.SubDelay);
                if (Math.Abs(mem.AudioDelay) > 0.0001) Mpv.Set("audio-delay", mem.AudioDelay);
            }
            // per-file transforms reset like GOM does on new file
            CropX = CropY = 0;
            Mpv.Set("video-crop", "");
            Mpv.Set("ab-loop-a", "no");
            Mpv.Set("ab-loop-b", "no");
            FileLoaded?.Invoke();
            Raise("loaded");
        }

        public string CurrentPath => CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex].Path : Path;

        private void CheckSkipEnd()
        {
            if (!S.SectionSkipEnabled || S.SkipEndSeconds <= 0 || Duration <= 0 || _skipEndFired) return;
            if (Position >= Duration - S.SkipEndSeconds && Position > S.SkipStartSeconds + 1)
            {
                _skipEndFired = true;
                OnEndOfFile();
            }
        }

        private void OnEndOfFile()
        {
            SavePosition(finished: true);
            FileEnded?.Invoke();
            if (S.Repeat == RepeatMode.One) { SeekAbsolute(S.SectionSkipEnabled ? S.SkipStartSeconds : 0); Mpv.Set("pause", false); return; }
            var next = NextIndex(true);
            if (next >= 0) PlayIndex(next);
            else PlaylistEnded?.Invoke();
        }

        // ───────────────────────────── playlist ─────────────────────────────

        public void Open(IEnumerable<string> inputs, bool append = false, bool play = true)
        {
            var paths = new List<string>();
            foreach (var raw in inputs)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var p = raw.Trim().Trim('"');
                if (MediaFiles.IsUrl(p) || p.StartsWith("dvd://")) { paths.Add(p); continue; }
                if (Directory.Exists(p)) { paths.AddRange(MediaFiles.MediaInFolder(p, true)); continue; }
                if (MediaFiles.Playlist.Contains(System.IO.Path.GetExtension(p))) { paths.AddRange(MediaFiles.ReadPlaylistFile(p)); continue; }
                if (MediaFiles.Subtitle.Contains(System.IO.Path.GetExtension(p)) && !Stopped) { AddSubtitle(p); continue; }
                paths.Add(p);
            }
            if (paths.Count == 0) return;

            int startIndex;
            if (!append && paths.Count == 1 && File.Exists(paths[0]) && S.AutoAddFolderFiles)
            {
                // GOM behaviour: opening one file loads its folder siblings into the playlist
                var dir = System.IO.Path.GetDirectoryName(paths[0]);
                var siblings = MediaFiles.MediaInFolder(dir);
                if (siblings.Count > 1)
                {
                    Playlist.Clear();
                    foreach (var s in siblings) Playlist.Add(PlaylistItem.From(s));
                    startIndex = siblings.FindIndex(s => string.Equals(s, paths[0], StringComparison.OrdinalIgnoreCase));
                    if (startIndex < 0) { Playlist.Insert(0, PlaylistItem.From(paths[0])); startIndex = 0; }
                    _shuffleHistory.Clear();
                    Raise("playlist");
                    if (play) PlayIndex(startIndex);
                    return;
                }
            }

            if (!append) { Playlist.Clear(); _shuffleHistory.Clear(); }
            startIndex = Playlist.Count;
            foreach (var p in paths) Playlist.Add(PlaylistItem.From(p));
            Raise("playlist");
            if (play && (!append || Stopped)) PlayIndex(startIndex);
        }

        /// <summary>Marks an item as current without playing it (restored playlist).</summary>
        public void MarkCurrent(int index)
        {
            if (index < 0 || index >= Playlist.Count) return;
            if (CurrentIndex >= 0 && CurrentIndex < Playlist.Count) Playlist[CurrentIndex].IsCurrent = false;
            CurrentIndex = index;
            Playlist[index].IsCurrent = true;
        }

        public void PlayIndex(int index)
        {
            if (index < 0 || index >= Playlist.Count) return;
            SavePosition(false);
            if (CurrentIndex >= 0 && CurrentIndex < Playlist.Count) Playlist[CurrentIndex].IsCurrent = false;
            CurrentIndex = index;
            var item = Playlist[index];
            item.IsCurrent = true;
            if (S.Shuffle && !_shuffleHistory.Contains(index)) _shuffleHistory.Add(index);

            double start = 0;
            if (S.SectionSkipEnabled && S.SkipStartSeconds > 0) start = S.SkipStartSeconds;
            var mem = Store.GetMemory(item.Path, false);
            if (S.ResumePlayback && mem != null && mem.Position > 5) start = Math.Max(start, mem.Position);
            _pendingStart = start;

            var opts = start > 0 ? $"start={Fmt.N(start)}" : "";
            if (item.Path.StartsWith("dvd://"))
                Mpv.Command("loadfile", "dvd://", "replace", -1, $"dvd-device={item.Path[6..]}");
            else
                Mpv.Command("loadfile", item.Path, "replace", -1, opts);
            Mpv.Set("pause", false);
            if (!MediaFiles.IsUrl(item.Path)) Store.AddRecent(item.Path);
            Path = item.Path;
            _endHandled = false;
            Raise("playlist");
            Raise("path");
            if (start > 1 && mem != null && mem.Position > 5) Osd($"마지막 재생 위치부터 재생: {Fmt.Time(start)}", 2500);
        }

        public int NextIndex(bool auto)
        {
            if (Playlist.Count == 0) return -1;
            if (S.Shuffle)
            {
                var remaining = Enumerable.Range(0, Playlist.Count).Where(i => !_shuffleHistory.Contains(i)).ToList();
                if (remaining.Count == 0)
                {
                    if (auto && S.Repeat != RepeatMode.All) return -1;
                    _shuffleHistory.Clear();
                    remaining = Enumerable.Range(0, Playlist.Count).Where(i => i != CurrentIndex).ToList();
                    if (remaining.Count == 0) remaining.Add(CurrentIndex);
                }
                return remaining[_rng.Next(remaining.Count)];
            }
            if (CurrentIndex + 1 < Playlist.Count) return CurrentIndex + 1;
            if (!auto || S.Repeat == RepeatMode.All) return 0;
            return -1;
        }

        public void Next(bool wrapMessage = true)
        {
            if (Playlist.Count <= 1 && Chapters.Count > 1) { ChapterStep(1); return; }
            var n = NextIndex(false);
            if (n >= 0) PlayIndex(n);
        }

        public void Prev()
        {
            if (Playlist.Count <= 1 && Chapters.Count > 1) { ChapterStep(-1); return; }
            if (Playlist.Count == 0) return;
            if (S.Shuffle && _shuffleHistory.Count > 1)
            {
                _shuffleHistory.RemoveAt(_shuffleHistory.Count - 1);
                var prev = _shuffleHistory[^1];
                _shuffleHistory.RemoveAt(_shuffleHistory.Count - 1);
                PlayIndex(prev);
                return;
            }
            PlayIndex(CurrentIndex > 0 ? CurrentIndex - 1 : Playlist.Count - 1);
        }

        public void RemoveFromPlaylist(IEnumerable<PlaylistItem> items)
        {
            var cur = CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex] : null;
            foreach (var it in items.ToList()) Playlist.Remove(it);
            CurrentIndex = cur != null ? Playlist.IndexOf(cur) : -1;
            _shuffleHistory.Clear();
            Raise("playlist");
        }

        public void SortPlaylist(bool descending, bool byFolder)
        {
            var cur = CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex] : null;
            var cmp = Comparer<string>.Create(MediaFiles.NaturalCompare);
            IEnumerable<PlaylistItem> sorted = byFolder
                ? Playlist.OrderBy(i => System.IO.Path.GetDirectoryName(i.Path) ?? "", cmp).ThenBy(i => i.Title, cmp)
                : (descending ? Playlist.OrderByDescending(i => i.Title, cmp) : Playlist.OrderBy(i => i.Title, cmp));
            var list = sorted.ToList();
            Playlist.Clear();
            foreach (var i in list) Playlist.Add(i);
            CurrentIndex = cur != null ? Playlist.IndexOf(cur) : -1;
            Raise("playlist");
        }

        public void MovePlaylistItem(int from, int to)
        {
            if (from < 0 || to < 0 || from >= Playlist.Count || to >= Playlist.Count || from == to) return;
            var cur = CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex] : null;
            Playlist.Move(from, to);
            CurrentIndex = cur != null ? Playlist.IndexOf(cur) : -1;
            Raise("playlist");
        }

        public void SavePlaylistFile(string file)
        {
            var lines = new List<string> { "#EXTM3U" };
            foreach (var i in Playlist) { lines.Add($"#EXTINF:-1,{i.Title}"); lines.Add(i.Path); }
            File.WriteAllLines(file, lines, new System.Text.UTF8Encoding(false));
        }

        // ───────────────────────────── transport ─────────────────────────────

        public void PlayPause()
        {
            if (Stopped)
            {
                if (Playlist.Count > 0) PlayIndex(Math.Max(0, CurrentIndex));
                return;
            }
            if (_endHandled && Position >= Duration - 0.5 && S.Repeat == RepeatMode.None)
            {
                SeekAbsolute(0); Mpv.Set("pause", false); _endHandled = false; return;
            }
            Mpv.Command("cycle", "pause");
        }

        public void Play() { if (Stopped) PlayPause(); else Mpv.Set("pause", false); }
        public void Pause() => Mpv.Set("pause", true);

        public void Stop()
        {
            SavePosition(false);
            Mpv.Command("stop");
            Position = 0; Duration = 0;
            Path = null;
            Raise("time"); Raise("idle");
        }

        public void SavePosition(bool finished)
        {
            var path = CurrentPath;
            if (string.IsNullOrEmpty(path) || Stopped) return;
            var mem = Store.GetMemory(path, true);
            mem.LastPlayed = DateTime.Now;
            mem.Position = (!finished && Duration > 0 && Position > 5 && Position < Duration - 10) ? Position : 0;
        }

        public void SeekRelative(double sec)
        {
            if (Stopped) return;
            Mpv.Command("seek", sec, S.KeyframeSeek ? "relative+keyframes" : "relative+exact");
            _endHandled = false;
            Osd($"{(sec >= 0 ? "▶▶" : "◀◀")} {Math.Abs(sec):0.#}초  ({Fmt.Time(Math.Clamp(Position + sec, 0, Duration))} / {Fmt.Time(Duration)})", 1000);
        }

        public void SeekAbsolute(double sec, bool fast = false)
        {
            if (Stopped) return;
            Mpv.Command("seek", Math.Max(0, sec), fast ? "absolute+keyframes" : "absolute+exact");
            _endHandled = false;
        }

        public void FrameStep(int dir)
        {
            if (Stopped) return;
            Mpv.Command(dir > 0 ? "frame-step" : "frame-back-step");
            Osd(dir > 0 ? "다음 프레임" : "이전 프레임", 700);
        }

        public void ChapterStep(int dir)
        {
            if (Stopped || Chapters.Count == 0) { Osd("챕터 정보가 없습니다"); return; }
            Mpv.Command("add", "chapter", dir);
        }

        public void GoChapter(int i) { if (i >= 0 && i < Chapters.Count) Mpv.Set("chapter", i); }

        public void SubSeek(int dir)
        {
            if (Stopped) return;
            Mpv.Command("sub-seek", dir);
            Osd(dir > 0 ? "다음 자막 위치로 이동" : "이전 자막 위치로 이동", 800);
        }

        // ───────────────────────────── speed / pitch ─────────────────────────────

        public void SetSpeed(double s)
        {
            s = Math.Round(Math.Clamp(s, 0.1, 4.0), 2);
            Mpv.Set("speed", s);
            Osd($"재생 속도: {s:0.0#}x");
        }
        public void SpeedStep(double d) => SetSpeed(Speed + d);

        public void TogglePitchCorrection()
        {
            S.PitchCorrection = !S.PitchCorrection;
            Mpv.Set("audio-pitch-correction", S.PitchCorrection);
            Osd("배속 재생 시 목소리 보정: " + (S.PitchCorrection ? "켬" : "끔"));
            Raise("speed");
        }

        public void PitchStep(int d)
        {
            PitchSemitones = d == 0 ? 0 : Math.Clamp(PitchSemitones + d, -12, 12);
            ApplyAudioFilters();
            Osd(PitchSemitones == 0 ? "기본 Audio Pitch" : $"Audio Pitch: {(PitchSemitones > 0 ? "+" : "")}{PitchSemitones} 키");
            Raise("audio");
        }

        // ───────────────────────────── volume ─────────────────────────────

        public void SetVolume(double v)
        {
            var max = S.LimitVolume100 ? 100 : 150;
            v = Math.Clamp(Math.Round(v), 0, max);
            Mpv.Set("volume", v);
            if (Muted && v > 0) Mpv.Set("mute", false);
            Osd($"소리: {v:0}%", 900);
        }
        public void VolumeStep(int dir) => SetVolume(Volume + dir * S.VolumeStep);
        public void ToggleMute()
        {
            Mpv.Command("cycle", "mute");
            Osd(Muted ? "음소거 해제" : "음소거", 900);
        }

        // ───────────────────────────── A-B repeat ─────────────────────────────

        public void SetLoopA() { if (Stopped) return; Mpv.Set("ab-loop-a", Position); Osd($"구간 반복 시작 위치: {Fmt.TimeMs(Position)}"); }
        public void SetLoopB()
        {
            if (Stopped) return;
            if (AbA < 0) Mpv.Set("ab-loop-a", 0);
            Mpv.Set("ab-loop-b", Position);
            Osd($"구간 반복 종료 위치: {Fmt.TimeMs(Position)}");
        }
        public void ClearLoopA() { Mpv.Set("ab-loop-a", "no"); Osd("구간 반복 시작 위치 해제"); }
        public void ClearLoopB() { Mpv.Set("ab-loop-b", "no"); Osd("구간 반복 종료 위치 해제"); }
        public void ClearLoop() { Mpv.Set("ab-loop-a", "no"); Mpv.Set("ab-loop-b", "no"); Osd("구간 반복 해제"); }
        public void SetLoop(double a, double b) { Mpv.Set("ab-loop-a", a); Mpv.Set("ab-loop-b", b); }

        // ───────────────────────────── repeat / shuffle ─────────────────────────────

        public void SetRepeat(RepeatMode m)
        {
            S.Repeat = m;
            ApplyLoopMode();
            Osd(m switch { RepeatMode.None => "반복 안 함", RepeatMode.All => "전체 영상 반복", _ => "영상 한 개 반복" });
            Raise("repeat");
        }

        public void CycleRepeat() => SetRepeat(S.Repeat switch { RepeatMode.None => RepeatMode.All, RepeatMode.All => RepeatMode.One, _ => RepeatMode.None });

        private void ApplyLoopMode() => Mpv?.Set("loop-file", S.Repeat == RepeatMode.One && !S.SectionSkipEnabled ? "inf" : "no");

        public void ToggleShuffle()
        {
            S.Shuffle = !S.Shuffle;
            _shuffleHistory.Clear();
            if (S.Shuffle && CurrentIndex >= 0) _shuffleHistory.Add(CurrentIndex);
            Osd("무작위 재생: " + (S.Shuffle ? "켬" : "끔"));
            Raise("repeat");
        }

        public void ToggleSectionSkip()
        {
            S.SectionSkipEnabled = !S.SectionSkipEnabled;
            ApplyLoopMode();
            Osd(S.SectionSkipEnabled ? $"구간 스킵 사용 (앞 {S.SkipStartSeconds:0}초 / 뒤 {S.SkipEndSeconds:0}초)" : "구간 스킵 사용 안 함");
        }

        // ───────────────────────────── tracks ─────────────────────────────

        public void SelectTrack(string type, int id)
        {
            var prop = type switch { "audio" => "aid", "video" => "vid", "sub2" => "secondary-sid", _ => "sid" };
            Mpv.Set(prop, id <= 0 ? (object)"no" : id);
        }

        public void CycleTrack(string type)
        {
            if (Stopped) return;
            var list = Tracks.Where(t => t.Type == type).ToList();
            if (list.Count == 0) { Osd(type == "sub" ? "자막이 없습니다" : "선택할 트랙이 없습니다"); return; }
            var cur = list.FindIndex(t => t.Selected);
            Track next;
            if (type == "sub") // cycle through "off" as well
                next = cur + 1 < list.Count ? list[cur + 1] : null;
            else
                next = list[(cur + 1) % list.Count];
            SelectTrack(type, next?.Id ?? 0);
            var label = type switch { "audio" => "소리", "video" => "영상", _ => "자막" };
            Osd($"{label} 선택: {(next == null ? "끄기" : next.Display)}");
        }

        public void AddSubtitle(string file, bool secondary = false)
        {
            Mpv.Command("sub-add", file, secondary ? "auto" : "select");
            if (secondary)
            {
                _ = Task.Delay(400).ContinueWith(_ => System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    var t = Tracks.LastOrDefault(x => x.Type == "sub" && x.External);
                    if (t != null) SelectTrack("sub2", t.Id);
                }));
            }
            Osd("자막 열기: " + System.IO.Path.GetFileName(file));
        }

        public void AddAudioFile(string file) => Mpv.Command("audio-add", file, "select");

        // ───────────────────────────── subtitles ─────────────────────────────

        public void ToggleSubs() { Mpv.Command("cycle", "sub-visibility"); Osd(SubVisible ? "자막 숨기기" : "자막 보이기"); }
        public void ToggleSecondarySubs() { Mpv.Command("cycle", "secondary-sub-visibility"); Osd(SecondarySubVisible ? "두 번째 자막 숨기기" : "두 번째 자막 보이기"); }

        public void SubDelayStep(double d)
        {
            var v = d == 0 ? 0 : Math.Round(SubDelay + d, 3);
            Mpv.Set("sub-delay", v);
            Osd(v == 0 ? "기본 자막 싱크" : $"자막 싱크: {(v > 0 ? "+" : "")}{v:0.0#}초 ({(v > 0 ? "느리게" : "빠르게")})");
        }

        public void SaveSubDelay()
        {
            var m = Store.GetMemory(CurrentPath, true);
            if (m == null) return;
            m.SubDelay = SubDelay;
            m.AudioDelay = AudioDelay;
            Store.Save();
            Osd($"싱크 저장: 자막 {SubDelay:+0.0#;-0.0#;0}초, 소리 {AudioDelay:+0.0#;-0.0#;0}초 (이 파일을 다시 열면 적용)", 2500);
        }

        public void SubPosStep(double d)
        {
            var v = d == 0 ? S.SubPos : Math.Clamp(SubPos + d, 0, 150);
            Mpv.Set("sub-pos", v);
            Osd($"자막 세로 위치: {v:0}%");
        }

        public void SubScaleStep(double d)
        {
            var v = d == 0 ? 1 : Math.Clamp(Math.Round(SubScale + d, 2), 0.3, 4);
            Mpv.Set("sub-scale", v);
            Osd($"자막 크기: {v * 100:0}%");
        }

        public void SubMarginStep(string axis, double d)
        {
            if (axis == "x") { Mpv.Command("add", "sub-margin-x", d); Osd("자막 좌우 여백 " + (d > 0 ? "증가" : "감소")); }
            else { S.SubMarginY = Math.Clamp(S.SubMarginY + d, 0, 300); Mpv.Set("sub-margin-y", S.SubMarginY); Osd($"자막 상하 여백: {S.SubMarginY:0}"); }
        }

        private int _subAlign; // -1 left, 0 center, 1 right
        public void SubAlign(int dir)
        {
            _subAlign = dir == 0 ? 0 : Math.Clamp(_subAlign + dir, -1, 1);
            Mpv.Set("sub-align-x", _subAlign switch { -1 => "left", 1 => "right", _ => "center" });
            Mpv.Set("sub-justify", "auto");
            Osd(_subAlign switch { -1 => "자막 왼쪽 정렬", 1 => "자막 오른쪽 정렬", _ => "자막 가운데 정렬" });
        }

        public void ResetSubPosition()
        {
            _subAlign = 0;
            Mpv.Set("sub-align-x", "center");
            Mpv.Set("sub-pos", S.SubPos);
            Mpv.Set("sub-scale", 1);
            Osd("자막 기본 위치");
        }

        public void ToggleSubBold()
        {
            S.SubBold = !S.SubBold;
            Mpv.Set("sub-bold", S.SubBold);
            Osd("자막 굵은 글씨: " + (S.SubBold ? "켬" : "끔"));
        }

        // ───────────────────────────── audio ─────────────────────────────

        public void AudioDelayStep(double d)
        {
            var v = d == 0 ? 0 : Math.Round(AudioDelay + d, 3);
            Mpv.Set("audio-delay", v);
            Osd(v == 0 ? "기본 오디오 싱크" : $"오디오 싱크: {(v > 0 ? "+" : "")}{v:0.0#}초");
        }

        public void SetEq(double[] gains, string presetName = null)
        {
            for (int i = 0; i < 10; i++) S.EqGains[i] = Math.Clamp(gains[i], -12, 12);
            if (presetName != null) S.EqPresetName = presetName;
            ApplyAudioFilters();
            Raise("audio");
        }

        public void ToggleEq() { S.EqEnabled = !S.EqEnabled; ApplyAudioFilters(); Osd("이퀄라이저: " + (S.EqEnabled ? "켬" : "끔")); Raise("audio"); }
        public void ToggleNormalizer() { S.Normalizer = !S.Normalizer; ApplyAudioFilters(); Osd("노멀라이저: " + (S.Normalizer ? "켬" : "끔")); Raise("audio"); }
        public void NormalizerStep(int d)
        {
            S.NormalizerLevel = Math.Clamp(S.NormalizerLevel + d, 1, 10);
            if (!S.Normalizer) S.Normalizer = true;
            ApplyAudioFilters();
            Osd($"평준화 수준: {S.NormalizerLevel}");
            Raise("audio");
        }
        public void ToggleReverb() { S.Reverb = !S.Reverb; ApplyAudioFilters(); Osd("잔향 효과: " + (S.Reverb ? "켬" : "끔")); Raise("audio"); }
        public void ToggleStereo() { S.Stereo = !S.Stereo; ApplyAudioFilters(); Osd("입체 효과: " + (S.Stereo ? "켬" : "끔")); Raise("audio"); }
        public void SetVoiceFilter(int mode)
        {
            S.VoiceFilter = mode;
            ApplyAudioFilters();
            Osd(mode switch { 1 => "음성 제거", 2 => "음성 강조", _ => "음성 필터 사용 안 함" });
            Raise("audio");
        }

        public void SetBalance(double b) { Mpv.Set("af", BuildAf(b)); _balance = b; Raise("audio"); }
        private double _balance;
        public double Balance => _balance;

        public void ApplyAudioFilters() { if (Mpv != null) Mpv.Set("af", BuildAf(_balance)); }

        private string BuildAf(double balance)
        {
            var af = new List<string>();
            if (S.EqEnabled && S.EqGains.Any(g => Math.Abs(g) > 0.01))
            {
                var bands = EqFrequencies.Select((f, i) => $"equalizer=f={f}:t=o:w={(f >= 12000 ? "0.5" : "1")}:g={Fmt.N(S.EqGains[i])}");
                af.Add("@eq:lavfi=[" + string.Join(",", bands) + "]");
            }
            if (S.VoiceFilter == 1) af.Add("@voice:lavfi=[pan=stereo|c0=c0-c1|c1=c1-c0]");
            else if (S.VoiceFilter == 2) af.Add("@voice:lavfi=[equalizer=f=200:t=o:w=1:g=-4,equalizer=f=1500:t=o:w=2:g=6,equalizer=f=9000:t=o:w=1:g=-3]");
            if (S.Reverb) af.Add("@reverb:lavfi=[aecho=0.8:0.85:45|80:0.3|0.2]");
            if (S.Stereo) af.Add("@stereo:lavfi=[extrastereo=m=1.8]");
            if (Math.Abs(balance) > 0.01)
            {
                var l = Fmt.N(balance > 0 ? 1 - balance : 1);
                var r = Fmt.N(balance < 0 ? 1 + balance : 1);
                af.Add($"@balance:lavfi=[pan=stereo|c0={l}*c0|c1={r}*c1]");
            }
            if (S.Normalizer) af.Add($"@norm:lavfi=[dynaudnorm=f=200:g=11:m={2 + S.NormalizerLevel * 2}]");
            if (PitchSemitones != 0) af.Add($"@pitch:rubberband=pitch-scale={Fmt.N(Math.Pow(2, PitchSemitones / 12.0))}");
            return string.Join(",", af);
        }

        // ───────────────────────────── video ─────────────────────────────

        public void AdjustVideo(string prop, int delta)
        {
            int cur = prop switch { "brightness" => Brightness, "contrast" => Contrast, "saturation" => Saturation, "hue" => Hue, _ => Gamma };
            var v = Math.Clamp(cur + delta, -100, 100);
            SetVideoProp(prop, v);
            var label = prop switch { "brightness" => "밝기", "contrast" => "대비", "saturation" => "채도", "hue" => "색상", _ => "감마" };
            Osd($"{label}: {v}%", 900);
        }

        public void SetVideoProp(string prop, int value) => Mpv.Set(prop, Math.Clamp(value, -100, 100));

        public void ResetVideoAdjust()
        {
            foreach (var p in new[] { "brightness", "contrast", "saturation", "hue", "gamma" }) Mpv.Set(p, 0);
            Osd("영상 밝기/대비/채도/색상 기본값");
        }

        public void Rotate(int delta)
        {
            var v = ((Rotation + delta) % 360 + 360) % 360;
            Mpv.Set("video-rotate", v);
            Osd(v == 0 ? "영상 회전 사용 안 함" : $"영상 회전: {v}˚");
        }
        public void SetRotation(int deg) { Mpv.Set("video-rotate", deg); Osd(deg == 0 ? "영상 회전 사용 안 함" : $"영상 회전: {deg}˚"); }

        public void ToggleFlip(bool horizontal)
        {
            if (horizontal) FlipH = !FlipH; else FlipV = !FlipV;
            ApplyVideoFilters();
            Osd(horizontal ? ("좌우 반전: " + (FlipH ? "켬" : "끔")) : ("상하 반전: " + (FlipV ? "켬" : "끔")));
        }

        public void ToggleFilter(string which)
        {
            switch (which)
            {
                case "sharpen": Sharpen = !Sharpen; Osd("선명하게: " + (Sharpen ? "켬" : "끔")); break;
                case "smooth": Smooth = !Smooth; Osd("부드럽게: " + (Smooth ? "켬" : "끔")); break;
                case "denoise": Denoise = !Denoise; Osd("노이즈 제거: " + (Denoise ? "켬" : "끔")); break;
                case "deinterlace":
                    Deinterlace = !Deinterlace;
                    Mpv.Set("deinterlace", Deinterlace ? "yes" : "no");
                    Osd("디인터레이스: " + (Deinterlace ? "켬" : "끔"));
                    Raise("video");
                    return;
            }
            ApplyVideoFilters();
        }

        public void ResetVideoFilters()
        {
            FlipH = FlipV = Sharpen = Smooth = Denoise = false;
            ApplyVideoFilters();
        }

        public void ToggleVr360()
        {
            Vr360 = !Vr360;
            VrYaw = VrPitch = 0; VrFov = 100;
            ApplyVideoFilters();
            Osd(Vr360 ? "360도 영상 보기 (드래그로 시점 이동, 휠로 시야각)" : "360도 영상 보기 끔", 2500);
        }

        public void VrLook(double dYaw, double dPitch)
        {
            if (!Vr360) return;
            VrYaw = ((VrYaw + dYaw + 180) % 360 + 360) % 360 - 180;
            VrPitch = Math.Clamp(VrPitch + dPitch, -90, 90);
            Mpv.Command("vf-command", "v360", "yaw", Fmt.N(VrYaw));
            Mpv.Command("vf-command", "v360", "pitch", Fmt.N(VrPitch));
        }

        public void VrZoom(double d)
        {
            if (!Vr360) return;
            VrFov = Math.Clamp(VrFov + d, 30, 150);
            Mpv.Command("vf-command", "v360", "h_fov", Fmt.N(VrFov));
            Mpv.Command("vf-command", "v360", "v_fov", Fmt.N(VrFov * 9 / 16));
        }

        private bool AnySoftwareFilter => FlipH || FlipV || Sharpen || Smooth || Denoise || Vr360;

        public void ApplyVideoFilters()
        {
            if (Mpv == null) return;
            var vf = new List<string>();
            if (FlipH) vf.Add("@hflip:lavfi=[hflip]");
            if (FlipV) vf.Add("@vflip:lavfi=[vflip]");
            if (Denoise) vf.Add("@denoise:lavfi=[hqdn3d=3:3:4:4]");
            if (Smooth) vf.Add("@smooth:lavfi=[gblur=sigma=0.8]");
            if (Sharpen) vf.Add("@sharpen:lavfi=[unsharp=5:5:0.9:5:5:0.0]");
            if (Vr360) vf.Add($"@v360:lavfi=[v360=input=e:output=flat:h_fov={Fmt.N(VrFov)}:v_fov={Fmt.N(VrFov * 9 / 16)}:yaw={Fmt.N(VrYaw)}:pitch={Fmt.N(VrPitch)}:w=1920:h=1080]");
            UpdateHwdec();
            Mpv.Set("vf", string.Join(",", vf));
            Raise("video");
        }

        private void UpdateHwdec()
        {
            PushHwdecChoices();
            Mpv.Set("hwdec", HwdecValue(AnySoftwareFilter));
        }

        /// <summary>The current file is a stream NVIDIA's d3d11va decodes wrongly (frozen picture). Set by miya-hwdec.lua.</summary>
        private bool _riskyStream;

        // mpv's JSON IPC cannot register hooks or watch decoder details, so a tiny script does it. Every file starts on the
        // "normal" hwdec (zero-copy d3d11va); as soon as the decoder reports its profile (it is not known earlier), an
        // H.264 Baseline stream is switched to the "risky" value (NVDEC copy-back) once. Values come from user-data.
        private const string HwdecScript = @"-- MiyaPlayer: per-file decoder choice (written by MiyaPlayer, safe to delete)
local function choices()
    local n = mp.get_property_native('user-data/miya/hwdec-normal')
    local r = mp.get_property_native('user-data/miya/hwdec-risky')
    if type(n) ~= 'string' or type(r) ~= 'string' then return nil end
    return n, r
end
mp.add_hook('on_preloaded', 50, function()
    local n = choices()
    if not n then return end
    mp.set_property_native('user-data/miya/risky', false)
    if mp.get_property('hwdec') ~= n then mp.set_property('hwdec', n) end
end)
local function check()
    local n, r = choices()
    if not n or mp.get_property_native('user-data/miya/risky') then return end
    local v = mp.get_property_native('current-tracks/video')
    if not v or v.codec ~= 'h264' or not (v['codec-profile'] or ''):find('Baseline') then return end
    mp.set_property_native('user-data/miya/risky', true)
    if n ~= r then mp.set_property('hwdec', r) end
end
mp.observe_property('current-tracks/video/codec-profile', 'native', check)
mp.register_event('video-reconfig', check)
";

        private static string WriteHwdecScript()
        {
            try
            {
                var path = System.IO.Path.Combine(Store.Dir, "miya-hwdec.lua");
                if (!File.Exists(path) || File.ReadAllText(path) != HwdecScript) File.WriteAllText(path, HwdecScript);
                return path;
            }
            catch { return null; }
        }

        /// <summary>Tell the script which hwdec values to use for normal and for risky streams.</summary>
        private void PushHwdecChoices()
        {
            var copy = AnySoftwareFilter;
            Mpv.Set("user-data/miya/hwdec-normal", HwdecFor(copy, false));
            Mpv.Set("user-data/miya/hwdec-risky", HwdecFor(copy, true));
        }

        /// <summary>mpv --hwdec value for the current settings (copy-back when software video filters are active).</summary>
        private string HwdecValue(bool needCopy) => HwdecFor(needCopy, _riskyStream);

        private string HwdecFor(bool needCopy, bool risky)
        {
            if (!S.HardwareDecoding || S.HwdecMode == "off") return "no";
            var windows = needCopy ? "auto-copy-safe" : "auto-safe";
            if (S.HwdecMode == "windows") return windows;
            if (S.HwdecMode == "smart" && !risky) return windows;
            return "nvdec-copy," + windows;
        }

        public void SetAspect(string mode)
        {
            AspectMode = mode;
            Mpv.Set("video-aspect-override", mode);
            Osd(mode == "-1" ? "원본 영상 비율" : $"화면 비율: {mode}");
            Raise("aspect");
        }

        public void SetFit(string mode)
        {
            FitMode = mode;
            Mpv.Set("keepaspect", mode != "stretch");
            Mpv.Set("panscan", mode == "fill" ? 1.0 : 0.0);
            Osd(mode switch { "fill" => "비율 유지(꽉 찬 화면)", "stretch" => "비율 유지 안 함", _ => "원본 영상 비율 유지" });
            Raise("aspect");
        }

        public void Pan(double dx, double dy)
        {
            PanX = Math.Clamp(PanX + dx, -3, 3); PanY = Math.Clamp(PanY + dy, -3, 3);
            Mpv.Set("video-pan-x", PanX); Mpv.Set("video-pan-y", PanY);
        }

        public void ZoomStep(double d)
        {
            Zoom = Math.Clamp(Zoom + d, -3, 3);
            Mpv.Set("video-zoom", Zoom);
            Osd($"영상 크기: {Math.Pow(2, Zoom) * 100:0}%", 800);
        }

        public void ScaleStep(double dx, double dy)
        {
            ScaleX = Math.Clamp(ScaleX + dx, 0.1, 5); ScaleY = Math.Clamp(ScaleY + dy, 0.1, 5);
            Mpv.Set("video-scale-x", ScaleX); Mpv.Set("video-scale-y", ScaleY);
            Osd($"영상 폭 {ScaleX * 100:0}% / 높이 {ScaleY * 100:0}%", 800);
        }

        public void ResetPanScan()
        {
            PanX = PanY = Zoom = 0; ScaleX = ScaleY = 1;
            Mpv.Set("video-pan-x", 0); Mpv.Set("video-pan-y", 0); Mpv.Set("video-zoom", 0);
            Mpv.Set("video-scale-x", 1); Mpv.Set("video-scale-y", 1);
            Osd("팬&스캔 기본값");
        }

        public void PanScanPreset(double zoom)
        {
            ResetPanScan();
            Zoom = Math.Log2(zoom);
            Mpv.Set("video-zoom", Zoom);
        }

        public async void CropStep(int dx, int dy)
        {
            if (Stopped) return;
            var w = (int)((await Mpv.GetDoubleAsync("width")) ?? 0);
            var h = (int)((await Mpv.GetDoubleAsync("height")) ?? 0);
            if (w <= 0 || h <= 0) return;
            CropX = Math.Clamp(CropX + dx, 0, w / 2 - 16);
            CropY = Math.Clamp(CropY + dy, 0, h / 2 - 16);
            Mpv.Set("video-crop", CropX == 0 && CropY == 0 ? "" : $"{w - 2 * CropX}x{h - 2 * CropY}+{CropX}+{CropY}");
            Osd($"잘라내기: 좌우 {CropX}px, 상하 {CropY}px", 900);
        }

        public void ResetCrop() { CropX = CropY = 0; Mpv.Set("video-crop", ""); Osd("잘라내기 해제"); }

        // ───────────────────────────── capture ─────────────────────────────

        private string CaptureName(string ext)
        {
            var baseName = string.IsNullOrEmpty(CurrentPath) || MediaFiles.IsUrl(CurrentPath) ? "capture" : System.IO.Path.GetFileNameWithoutExtension(CurrentPath);
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            return System.IO.Path.Combine(Store.CaptureDir, $"{baseName}_{Fmt.FileTime(Position)}.{ext}");
        }

        public async Task<string> ScreenshotAsync(string file = null, bool? withSubs = null)
        {
            if (Stopped) return null;
            file ??= CaptureName(S.CaptureFormat == "jpg" ? "jpg" : S.CaptureFormat);
            var mode = (withSubs ?? S.CaptureWithSubtitles) ? "subtitles" : "video";
            var r = await Mpv.CommandAsync("screenshot-to-file", file, mode);
            return r.HasValue && File.Exists(file) ? file : null;
        }

        public string TempShot() => System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"miyaplayer_{Guid.NewGuid():N}.png");
    }
}
