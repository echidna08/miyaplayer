using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiyaPlayer.Core
{
    public enum RepeatMode { None, All, One }
    public enum OnTopMode { Never, Always, WhilePlaying }
    public enum AfterPlayback { Nothing, ExitAfterFile, ExitAfterList, ShutdownAfterFile, ShutdownAfterList }
    public enum WheelAction { Volume, VolumeReverse, Seek, SeekReverse, Speed, None }
    public enum ClickAction { PlayPause, None }
    public enum DoubleClickAction { Fullscreen, FullWindow, PlayPause, None }
    public enum MiddleClickAction { PlayPause, Mute, Fullscreen, None }

    public class EqPreset
    {
        public string Name { get; set; }
        public double[] Gains { get; set; } = new double[10];
        public bool BuiltIn { get; set; }
    }

    public class Bookmark
    {
        public double Time { get; set; }
        public string Title { get; set; }
    }

    public class FileMemory
    {
        public double Position { get; set; }
        public double SubDelay { get; set; }
        public double AudioDelay { get; set; }
        public DateTime LastPlayed { get; set; }
        public List<Bookmark> Bookmarks { get; set; } = new();
    }

    public class AppSettings
    {
        // engine
        public string MpvPath { get; set; } = "";
        public bool HardwareDecoding { get; set; } = true;
        // "smart": zero-copy d3d11va (frames stay on the GPU: ~half the engine RAM of NVDEC copy-back),
        //          except H.264 Baseline streams (e.g. oCam recordings, ~35 slices per frame) where NVIDIA's
        //          d3d11va keeps returning the same picture -> those use NVDEC (copy).
        // "nvidia-first": always NVDEC (copy) first, then Windows DXVA.
        public string HwdecMode { get; set; } = "smart";
        public string VideoOutput { get; set; } = "gpu-next";
        public bool LightRendering { get; set; } = false;
        // measured: native frame + software UI rendering = ~5 ms per live-resize step vs ~13 ms (custom chrome + GPU)
        public bool UiSoftwareRendering { get; set; } = true;
        public bool NativeTitleBar { get; set; } = true;
        public string MpvExtraArgs { get; set; } = "";
        public string AudioDevice { get; set; } = "auto";
        public bool LimitVolume100 { get; set; } = false;
        public bool ExclusiveAudio { get; set; } = false;
        public bool SpdifPassthrough { get; set; } = false;

        // general / playback
        public bool SingleInstance { get; set; } = true;
        public bool ResumePlayback { get; set; } = true;
        public bool AutoAddFolderFiles { get; set; } = true;
        public bool KeepPlaylist { get; set; } = true;
        public bool FullscreenOnStart { get; set; } = false;
        public bool ResizeWindowToVideo { get; set; } = true;
        public bool PlayNextOnError { get; set; } = true;
        public bool PitchCorrection { get; set; } = true;
        public bool KeyframeSeek { get; set; } = false;
        public bool ShowTaskbarProgress { get; set; } = true;
        public bool PreventScreenSaver { get; set; } = true;
        public bool SeekPreview { get; set; } = true;
        public bool ShowOsd { get; set; } = true;
        public bool CloseOnStop { get; set; } = false;
        public RepeatMode Repeat { get; set; } = RepeatMode.All;
        public bool Shuffle { get; set; } = false;
        public OnTopMode OnTop { get; set; } = OnTopMode.Never;
        [JsonIgnore] public AfterPlayback After { get; set; } = AfterPlayback.Nothing;
        public double SeekSmall { get; set; } = 10;
        public double SeekMedium { get; set; } = 60;
        public double SeekLarge { get; set; } = 300;
        public double VolumeStep { get; set; } = 5;
        public double Volume { get; set; } = 80;
        public bool Muted { get; set; } = false;

        // section skip (구간 스킵)
        public bool SectionSkipEnabled { get; set; } = false;
        public double SkipStartSeconds { get; set; } = 0;
        public double SkipEndSeconds { get; set; } = 0;

        // mouse
        public WheelAction Wheel { get; set; } = WheelAction.Volume;
        public ClickAction Click { get; set; } = ClickAction.PlayPause;
        public DoubleClickAction DoubleClick { get; set; } = DoubleClickAction.Fullscreen;
        public MiddleClickAction MiddleClick { get; set; } = MiddleClickAction.Mute;
        public bool DragMovesWindow { get; set; } = true;

        // subtitles
        public bool SubAutoLoad { get; set; } = true;
        public string SubFont { get; set; } = "맑은 고딕";
        public double SubFontSize { get; set; } = 46;
        public bool SubBold { get; set; } = true;
        public string SubColor { get; set; } = "#FFFFFFFF";
        public string SubBorderColor { get; set; } = "#FF000000";
        public double SubBorderSize { get; set; } = 2.5;
        public double SubShadow { get; set; } = 1;
        public bool SubBackground { get; set; } = false;
        public string SubBackColor { get; set; } = "#80000000";
        public double SubPos { get; set; } = 100;
        public double SubMarginY { get; set; } = 30;
        // cp949: mpv still reads valid UTF-8 as UTF-8, and its "auto" mode garbles Korean SMI/SRT
        public string SubCodepage { get; set; } = "cp949";
        public int SettingsVersion { get; set; } = 0;
        public bool SubOverrideAss { get; set; } = false;
        public string SubLanguages { get; set; } = "ko,kor,en,eng";
        public double SecondarySubPos { get; set; } = 10;

        // audio processing
        public bool EqEnabled { get; set; } = false;
        public double[] EqGains { get; set; } = new double[10];
        public string EqPresetName { get; set; } = "기본(플랫)";
        public List<EqPreset> CustomEqPresets { get; set; } = new();
        public bool Normalizer { get; set; } = false;
        public int NormalizerLevel { get; set; } = 5;
        public bool Reverb { get; set; } = false;
        public bool Stereo { get; set; } = false;
        public int VoiceFilter { get; set; } = 0; // 0 none, 1 remove, 2 emphasize

        // capture
        public string CaptureFolder { get; set; } = "";
        public string CaptureFormat { get; set; } = "png";
        public int JpegQuality { get; set; } = 95;
        public bool CaptureWithSubtitles { get; set; } = true;
        public int SnapshotColumns { get; set; } = 4;
        public int SnapshotRows { get; set; } = 4;
        public int GifWidth { get; set; } = 480;
        public int GifFps { get; set; } = 12;

        // ui
        public int AccentIndex { get; set; } = 0;
        public bool PlaylistVisible { get; set; } = false;
        public double PlaylistWidth { get; set; } = 300;
        public double WindowLeft { get; set; } = double.NaN;
        public double WindowTop { get; set; } = double.NaN;
        public double WindowWidth { get; set; } = 960;
        public double WindowHeight { get; set; } = 600;
        public bool ShowSeekBookmarks { get; set; } = true;

        // keyboard overrides: actionId -> gestures ("Ctrl+O | Ctrl+I")
        public Dictionary<string, string> KeyOverrides { get; set; } = new();

        // lists
        public List<string> RecentFiles { get; set; } = new();
        public List<string> RecentUrls { get; set; } = new();
        public List<string> Favorites { get; set; } = new();
        public List<string> LastPlaylist { get; set; } = new();
        public int LastPlaylistIndex { get; set; } = -1;
        public string LastOpenFolder { get; set; } = "";
    }

    public static class Store
    {
        public static string Dir { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiyaPlayer");
        private static string SettingsPath => Path.Combine(Dir, "settings.json");
        private static string MemoryPath => Path.Combine(Dir, "filememory.json");
        public static void UseProfile(string dir) => Dir = dir;

        private static readonly JsonSerializerOptions Opts = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        public static AppSettings Settings { get; private set; } = new();
        public static Dictionary<string, FileMemory> Memory { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

        public static void Load()
        {
            Directory.CreateDirectory(Dir);
            try
            {
                if (File.Exists(SettingsPath))
                    Settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Opts) ?? new AppSettings();
            }
            catch { Settings = new AppSettings(); }
            if (Settings.EqGains == null || Settings.EqGains.Length != 10) Settings.EqGains = new double[10];
            if (Settings.SettingsVersion < 2)
            {
                if (Settings.SubCodepage == "auto") Settings.SubCodepage = "cp949";
                Settings.SettingsVersion = 2;
            }
            if (Settings.SettingsVersion < 3)
            {
                // v3: faster live resize (native frame + CPU-drawn UI) becomes the default
                Settings.UiSoftwareRendering = true;
                Settings.NativeTitleBar = true;
                Settings.SettingsVersion = 3;
            }
            if (Settings.SettingsVersion < 4)
            {
                // v4: memory-saving decoder choice becomes the default
                if (Settings.HwdecMode == "nvidia-first") Settings.HwdecMode = "smart";
                Settings.SettingsVersion = 4;
            }
            try
            {
                if (File.Exists(MemoryPath))
                    Memory = new Dictionary<string, FileMemory>(
                        JsonSerializer.Deserialize<Dictionary<string, FileMemory>>(File.ReadAllText(MemoryPath), Opts) ?? new(),
                        StringComparer.OrdinalIgnoreCase);
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(Settings, Opts));
                // keep the memory file bounded
                if (Memory.Count > 3000)
                {
                    var keep = new Dictionary<string, FileMemory>(StringComparer.OrdinalIgnoreCase);
                    foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(Memory, k => k.Value.LastPlayed), 2000))
                        keep[kv.Key] = kv.Value;
                    Memory = keep;
                }
                File.WriteAllText(MemoryPath, JsonSerializer.Serialize(Memory, Opts));
            }
            catch { }
        }

        public static string Snapshot() => JsonSerializer.Serialize(Settings, Opts);
        public static void Restore(string json)
        {
            var after = Settings.After;
            try { Settings = JsonSerializer.Deserialize<AppSettings>(json, Opts) ?? Settings; } catch { }
            Settings.After = after;
        }
        public static void ResetToDefaults()
        {
            var keep = Settings;
            Settings = new AppSettings
            {
                RecentFiles = keep.RecentFiles, RecentUrls = keep.RecentUrls, Favorites = keep.Favorites,
                LastPlaylist = keep.LastPlaylist, LastPlaylistIndex = keep.LastPlaylistIndex, CustomEqPresets = keep.CustomEqPresets,
                WindowLeft = keep.WindowLeft, WindowTop = keep.WindowTop, WindowWidth = keep.WindowWidth, WindowHeight = keep.WindowHeight,
                MpvPath = keep.MpvPath,
            };
        }

        public static FileMemory GetMemory(string path, bool create)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (Memory.TryGetValue(path, out var m)) return m;
            if (!create) return null;
            m = new FileMemory();
            Memory[path] = m;
            return m;
        }

        /// <summary>Capture folder path for display only (does not create it).</summary>
        public static string CaptureDirPath => string.IsNullOrWhiteSpace(Settings.CaptureFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MiyaPlayer")
            : Settings.CaptureFolder;

        public static string CaptureDir
        {
            get
            {
                var d = string.IsNullOrWhiteSpace(Settings.CaptureFolder)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MiyaPlayer")
                    : Settings.CaptureFolder;
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static void AddRecent(string path)
        {
            var l = Settings.RecentFiles;
            l.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            l.Insert(0, path);
            if (l.Count > 20) l.RemoveRange(20, l.Count - 20);
        }
    }
}
