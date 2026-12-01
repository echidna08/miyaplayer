using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiyaPlayer.Core
{
    public static class Fmt
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Time(double sec, bool forceHours = false)
        {
            if (double.IsNaN(sec) || sec < 0) sec = 0;
            var t = TimeSpan.FromSeconds(Math.Floor(sec));
            return (t.TotalHours >= 1 || forceHours) ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
        }

        public static string TimeMs(double sec)
        {
            if (double.IsNaN(sec) || sec < 0) sec = 0;
            var t = TimeSpan.FromSeconds(sec);
            return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}.{t.Milliseconds:000}";
        }

        public static string FileTime(double sec)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, sec));
            return $"{(int)t.TotalHours:00}.{t.Minutes:00}.{t.Seconds:00}.{t.Milliseconds:000}";
        }

        public static string N(double v) => v.ToString("0.###", Inv);

        /// <summary>Parses "1:02:03", "62:03", "3723", "1:02:03.5".</summary>
        public static bool TryParseTime(string s, out double sec)
        {
            sec = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            var parts = s.Trim().Split(':');
            double total = 0;
            foreach (var p in parts)
            {
                if (!double.TryParse(p, NumberStyles.Float, Inv, out var v)) return false;
                total = total * 60 + v;
            }
            sec = total;
            return true;
        }

        public static string Size(long bytes)
        {
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            double b = bytes; int i = 0;
            while (b >= 1024 && i < u.Length - 1) { b /= 1024; i++; }
            return $"{b:0.##} {u[i]}";
        }
    }

    public static class MediaFiles
    {
        public static readonly HashSet<string> Video = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mkv",".mp4",".m4v",".avi",".wmv",".mov",".flv",".webm",".ts",".m2ts",".mts",".tp",".trp",".mpg",".mpeg",".m1v",".m2v",
            ".vob",".3gp",".3g2",".ogv",".rm",".rmvb",".asf",".divx",".f4v",".mxf",".dv",".y4m",".h264",".h265",".hevc",".264",".265",".avc",".ivf",".nut"
        };
        public static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3",".flac",".wav",".m4a",".aac",".ogg",".oga",".opus",".wma",".ac3",".dts",".ape",".wv",".tta",".mka",".alac",".aiff",".aif",".mid",".midi",".mpc",".dsf",".dff",".amr"
        };
        public static readonly HashSet<string> Subtitle = new(StringComparer.OrdinalIgnoreCase)
        {
            ".smi",".sami",".srt",".ass",".ssa",".vtt",".sub",".idx",".sup",".lrc",".txt",".psb",".usf"
        };
        public static readonly HashSet<string> Playlist = new(StringComparer.OrdinalIgnoreCase) { ".m3u", ".m3u8", ".pls", ".asx", ".wpl", ".xspf" };

        public static bool IsMedia(string path)
        {
            var e = Path.GetExtension(path);
            return Video.Contains(e) || Audio.Contains(e);
        }

        public static bool IsUrl(string s) => s.Contains("://", StringComparison.Ordinal) && !s.StartsWith("file://", StringComparison.OrdinalIgnoreCase);

        public static string FileFilter =>
            "미디어 파일|" + string.Join(";", Video.Concat(Audio).Select(e => "*" + e)) +
            "|동영상|" + string.Join(";", Video.Select(e => "*" + e)) +
            "|음악|" + string.Join(";", Audio.Select(e => "*" + e)) +
            "|재생 목록|" + string.Join(";", Playlist.Select(e => "*" + e)) +
            "|모든 파일|*.*";

        public static string SubFilter => "자막 파일|" + string.Join(";", Subtitle.Select(e => "*" + e)) + "|모든 파일|*.*";

        /// <summary>Natural ("1, 2, 10") file-name comparison like Explorer.</summary>
        [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string a, string b);
        public static int NaturalCompare(string a, string b) => StrCmpLogicalW(a ?? "", b ?? "");

        public static List<string> MediaInFolder(string dir, bool recursive = false)
        {
            try
            {
                return Directory.EnumerateFiles(dir, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                    .Where(IsMedia)
                    .OrderBy(p => p, Comparer<string>.Create(NaturalCompare))
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        public static List<string> ReadPlaylistFile(string path)
        {
            var result = new List<string>();
            var baseDir = Path.GetDirectoryName(path) ?? "";
            var ext = Path.GetExtension(path).ToLowerInvariant();
            string text;
            try { text = File.ReadAllText(path); } catch { return result; }
            IEnumerable<string> entries;
            if (ext == ".pls")
                entries = text.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("File", StringComparison.OrdinalIgnoreCase) && l.Contains('='))
                    .Select(l => l[(l.IndexOf('=') + 1)..]);
            else if (ext == ".asx" || ext == ".wpl" || ext == ".xspf")
                entries = System.Text.RegularExpressions.Regex.Matches(text, "(?:href|src)\\s*=\\s*\"([^\"]+)\"|<location>([^<]+)</location>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value));
            else
                entries = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#"));
            foreach (var e in entries)
            {
                var s = e.Trim();
                if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) s = Uri.UnescapeDataString(s[8..]).Replace('/', '\\');
                if (!IsUrl(s) && !Path.IsPathRooted(s)) s = Path.GetFullPath(Path.Combine(baseDir, s));
                result.Add(s);
            }
            return result;
        }
    }

    /// <summary>ffmpeg helper used for seek-bar thumbnails, GIF/audio capture and snapshot sheets.</summary>
    public static class FFmpeg
    {
        private static string _path;
        private static bool _searched;

        public static string Path_
        {
            get
            {
                if (_searched) return _path;
                _searched = true;
                var cands = new List<string> { Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe") };
                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                    if (!string.IsNullOrWhiteSpace(dir)) { try { cands.Add(Path.Combine(dir.Trim(), "ffmpeg.exe")); } catch { } }
                try
                {
                    var wg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
                    if (Directory.Exists(wg))
                        cands.AddRange(Directory.EnumerateFiles(wg, "ffmpeg.exe", SearchOption.AllDirectories));
                    var links = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "ffmpeg.exe");
                    cands.Add(links);
                }
                catch { }
                _path = cands.FirstOrDefault(File.Exists);
                return _path;
            }
        }

        public static bool Available => Path_ != null;

        public static async Task<(int code, byte[] stdout, string stderr)> RunAsync(IEnumerable<string> args, CancellationToken ct = default)
        {
            var psi = new ProcessStartInfo(Path_)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            using var reg = ct.Register(() => { try { if (!p.HasExited) p.Kill(); } catch { } });
            var ms = new MemoryStream();
            var outTask = p.StandardOutput.BaseStream.CopyToAsync(ms);
            var errTask = p.StandardError.ReadToEndAsync();
            await Task.WhenAll(outTask, errTask, p.WaitForExitAsync());
            return (p.ExitCode, ms.ToArray(), errTask.Result);
        }

        public static async Task<byte[]> FrameAsync(string file, double sec, int width, CancellationToken ct)
        {
            if (!Available) return null;
            var r = await RunAsync(new[]
            {
                "-hide_banner", "-loglevel", "error", "-ss", Fmt.N(Math.Max(0, sec)), "-i", file,
                "-frames:v", "1", "-vf", $"scale={width}:-2", "-f", "image2pipe", "-vcodec", "bmp", "-"
            }, ct);
            return r.code == 0 && r.stdout.Length > 0 ? r.stdout : null;
        }
    }
}
