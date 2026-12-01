using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MiyaPlayer.Core;

namespace MiyaPlayer.Windows
{
    public sealed class SubLine
    {
        public double Start { get; set; }
        public double End { get; set; }
        public string Text { get; set; }
    }

    /// <summary>Parses SRT / VTT / SMI(SAMI) / ASS / SSA text subtitles.</summary>
    public static class SubtitleParser
    {
        static SubtitleParser() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }

        public static string ReadText(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch { return Encoding.GetEncoding(949).GetString(bytes); }
        }

        public static List<SubLine> Parse(string text, string ext)
        {
            ext = (ext ?? "").ToLowerInvariant();
            if (ext is ".smi" or ".sami" || text.Contains("<SAMI", StringComparison.OrdinalIgnoreCase)) return ParseSmi(text);
            if (ext is ".ass" or ".ssa" || text.Contains("[Events]")) return ParseAss(text);
            return ParseSrt(text);
        }

        private static readonly Regex SrtTime = new(@"(\d+):(\d{1,2}):(\d{1,2})[,.](\d{1,3})\s*-->\s*(\d+):(\d{1,2}):(\d{1,2})[,.](\d{1,3})");
        private static readonly Regex VttShort = new(@"(\d{1,2}):(\d{2})[.](\d{3})\s*-->\s*(\d{1,2}):(\d{2})[.](\d{3})");
        private static readonly Regex Tags = new(@"<[^>]+>|\{[^}]*\}");

        private static double T(string h, string m, string s, string ms) =>
            int.Parse(h) * 3600 + int.Parse(m) * 60 + int.Parse(s) + int.Parse(ms.PadRight(3, '0')) / 1000.0;

        private static List<SubLine> ParseSrt(string text)
        {
            var result = new List<SubLine>();
            var lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                double st, en;
                var m = SrtTime.Match(lines[i]);
                if (m.Success)
                {
                    st = T(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
                    en = T(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value);
                }
                else
                {
                    var v = VttShort.Match(lines[i]);
                    if (!v.Success) continue;
                    st = T("0", v.Groups[1].Value, v.Groups[2].Value, v.Groups[3].Value);
                    en = T("0", v.Groups[4].Value, v.Groups[5].Value, v.Groups[6].Value);
                }
                var sb = new StringBuilder();
                int j = i + 1;
                for (; j < lines.Length && lines[j].Trim().Length > 0; j++)
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(Tags.Replace(lines[j].Trim(), ""));
                }
                i = j;
                var t = WebUtility.HtmlDecode(sb.ToString()).Trim();
                if (t.Length > 0) result.Add(new SubLine { Start = st, End = en, Text = t });
            }
            return result;
        }

        private static readonly Regex SmiSync = new(@"<SYNC\s+Start\s*=\s*""?(\d+)""?[^>]*>(.*?)(?=<SYNC|</BODY|\z)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex SmiP = new(@"<P\s+Class\s*=\s*""?([A-Za-z0-9_-]+)""?[^>]*>", RegexOptions.IgnoreCase);
        private static readonly Regex Br = new(@"<br\s*/?>", RegexOptions.IgnoreCase);

        private static List<SubLine> ParseSmi(string text)
        {
            var entries = new List<(double t, string cls, string text)>();
            foreach (Match m in SmiSync.Matches(text))
            {
                var t = int.Parse(m.Groups[1].Value) / 1000.0;
                var body = m.Groups[2].Value;
                var pm = SmiP.Match(body);
                var cls = pm.Success ? pm.Groups[1].Value.ToUpperInvariant() : "";
                var content = Br.Replace(body, " ");
                content = Tags.Replace(content, "");
                content = WebUtility.HtmlDecode(content).Replace(" ", " ");
                content = Regex.Replace(content, @"\s+", " ").Trim();
                entries.Add((t, cls, content));
            }
            if (entries.Count == 0) return new List<SubLine>();
            var classes = entries.Select(e => e.cls).Distinct().ToList();
            var pick = classes.FirstOrDefault(c => c.StartsWith("KR")) ?? classes.First();
            var mine = entries.Where(e => e.cls == pick).OrderBy(e => e.t).ToList();
            var result = new List<SubLine>();
            for (int i = 0; i < mine.Count; i++)
            {
                if (mine[i].text.Length == 0) continue;
                var end = i + 1 < mine.Count ? mine[i + 1].t : mine[i].t + 4;
                result.Add(new SubLine { Start = mine[i].t, End = end, Text = mine[i].text });
            }
            return result;
        }

        private static List<SubLine> ParseAss(string text)
        {
            var result = new List<SubLine>();
            int textIndex = 9, startIndex = 1, endIndex = 2;
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("Format:", StringComparison.OrdinalIgnoreCase) && line.Contains("Text"))
                {
                    var cols = line[7..].Split(',').Select(c => c.Trim()).ToList();
                    textIndex = cols.IndexOf("Text"); startIndex = cols.IndexOf("Start"); endIndex = cols.IndexOf("End");
                    continue;
                }
                if (!line.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = line[9..].Split(',', textIndex + 1);
                if (parts.Length <= textIndex) continue;
                if (!TryAssTime(parts[startIndex].Trim(), out var st) || !TryAssTime(parts[endIndex].Trim(), out var en)) continue;
                var t = Tags.Replace(parts[textIndex], "").Replace("\\N", " ").Replace("\\n", " ").Replace("\\h", " ").Trim();
                if (t.Length > 0) result.Add(new SubLine { Start = st, End = en, Text = t });
            }
            return result.OrderBy(r => r.Start).ToList();
        }

        private static bool TryAssTime(string s, out double t)
        {
            t = 0;
            var p = s.Split(':');
            if (p.Length != 3) return false;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var sec)) return false;
            t = int.Parse(p[0]) * 3600 + int.Parse(p[1]) * 60 + sec;
            return true;
        }
    }

    /// <summary>자막 탐색기 (Alt+E): browse every subtitle line, jump, and re-sync.</summary>
    public class SubtitleExplorerWindow : Window, IPlayerAware
    {
        private static SubtitleExplorerWindow _instance;
        private readonly MainWindow _main;
        private readonly ListBox _list = new() { Margin = new Thickness(8, 4, 8, 4) };
        private readonly TextBlock _status;
        private readonly TextBox _search = new() { Margin = new Thickness(0, 0, 6, 0) };
        private readonly CheckBox _follow;
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private List<SubLine> _lines = new();
        private double _fontSize = 13;

        public static void ShowFor(MainWindow main)
        {
            if (_instance == null) { _instance = new SubtitleExplorerWindow(main); _instance.Show(); }
            else { _instance.Activate(); _instance.Load(); }
        }

        private SubtitleExplorerWindow(MainWindow main)
        {
            _main = main;
            Owner = main;
            Ui.StyleWindow(this, "자막 탐색기", 560, 640, true);
            _status = Ui.Text("", dim: true);
            _status.Margin = new Thickness(10, 6, 10, 2);
            _follow = new CheckBox { Content = "현재 싱크로 자동 이동", IsChecked = true, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var P = main.P;

            var top = new DockPanel { Margin = new Thickness(8, 6, 8, 2) };
            var findLabel = Ui.Text("찾기:", dim: true); findLabel.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(findLabel, Dock.Left); top.Children.Add(findLabel);
            DockPanel.SetDock(_follow, Dock.Right); top.Children.Add(_follow);
            top.Children.Add(_search);
            _search.TextChanged += (_, __) => Fill();

            var sync = new WrapPanel { Margin = new Thickness(8, 2, 8, 2) };
            sync.Children.Add(Ui.Btn("0.5초 빠르게", () => P.SubDelayStep(-0.5)));
            sync.Children.Add(Ui.Btn("0.5초 느리게", () => P.SubDelayStep(0.5)));
            sync.Children.Add(Ui.Btn("기본 싱크", () => P.SubDelayStep(0)));
            sync.Children.Add(Ui.Btn("선택한 줄을 현재 위치에 맞추기", () =>
            {
                if (_list.SelectedItem is ListBoxItem { Tag: SubLine l })
                {
                    var delay = Math.Round(P.Position - l.Start, 3);
                    P.Mpv.Set("sub-delay", delay);
                    P.Osd($"전체 싱크 조절: {(delay > 0 ? "+" : "")}{delay:0.000}초");
                }
            }));
            sync.Children.Add(Ui.Btn("싱크 저장", P.SaveSubDelay));

            var bottom = new WrapPanel { Margin = new Thickness(8, 2, 8, 8) };
            bottom.Children.Add(Ui.Btn("현재 싱크 찾기", () => SelectCurrent(true)));
            bottom.Children.Add(Ui.Btn("글자 크게", () => { _fontSize = Math.Min(28, _fontSize + 1); _list.FontSize = _fontSize; }));
            bottom.Children.Add(Ui.Btn("글자 작게", () => { _fontSize = Math.Max(9, _fontSize - 1); _list.FontSize = _fontSize; }));
            bottom.Children.Add(Ui.Btn("텍스트 문서로 저장", ExportText));
            bottom.Children.Add(Ui.Btn("다시 읽기", Load));
            bottom.Children.Add(Ui.Btn("닫기", Close));

            _list.FontSize = _fontSize;
            _list.MouseDoubleClick += (_, __) =>
            {
                if (_list.SelectedItem is ListBoxItem { Tag: SubLine l }) P.SeekAbsolute(Math.Max(0, l.Start + P.SubDelay));
            };

            var dp = new DockPanel();
            DockPanel.SetDock(_status, Dock.Top); dp.Children.Add(_status);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            DockPanel.SetDock(sync, Dock.Top); dp.Children.Add(sync);
            DockPanel.SetDock(bottom, Dock.Bottom); dp.Children.Add(bottom);
            dp.Children.Add(_list);
            Content = dp;

            _timer.Tick += (_, __) => { if (_follow.IsChecked == true) SelectCurrent(false); };
            Loaded += (_, __) => { Load(); _timer.Start(); };
            Closed += (_, __) => { _timer.Stop(); _instance = null; };
        }

        public void OnFileChanged() => Dispatcher.BeginInvoke(new Action(Load), DispatcherPriority.Background);

        private async void Load()
        {
            var P = _main.P;
            _lines = new List<SubLine>();
            var sub = P.Tracks.FirstOrDefault(t => t.Type == "sub" && t.Selected);
            if (sub == null) { _status.Text = "선택된 자막이 없습니다. 자막을 먼저 선택하거나 여세요."; Fill(); return; }
            try
            {
                if (sub.External && File.Exists(sub.ExternalFile))
                {
                    _lines = SubtitleParser.Parse(SubtitleParser.ReadText(sub.ExternalFile), Path.GetExtension(sub.ExternalFile));
                    _status.Text = $"{Path.GetFileName(sub.ExternalFile)}  ·  {_lines.Count}줄";
                }
                else if (!sub.External && File.Exists(P.CurrentPath) && FFmpeg.Available && sub.Codec is "subrip" or "ass" or "ssa" or "webvtt" or "mov_text" or "text")
                {
                    _status.Text = "내장 자막을 읽는 중...";
                    var subIndex = P.Tracks.Where(t => t.Type == "sub" && !t.External).ToList().IndexOf(sub);
                    var r = await FFmpeg.RunAsync(new[] { "-hide_banner", "-loglevel", "error", "-i", P.CurrentPath, "-map", $"0:s:{subIndex}", "-f", "srt", "-" });
                    _lines = SubtitleParser.Parse(Encoding.UTF8.GetString(r.stdout), ".srt");
                    _status.Text = $"내장 자막 #{sub.Id} {sub.Lang}  ·  {_lines.Count}줄";
                }
                else _status.Text = $"이 자막 형식({sub.Codec})은 목록으로 볼 수 없습니다. (그림 자막 등)";
            }
            catch (Exception ex) { _status.Text = "자막을 읽지 못했습니다: " + ex.Message; }
            Fill();
        }

        private void Fill()
        {
            _list.Items.Clear();
            var q = _search.Text.Trim();
            foreach (var l in _lines)
            {
                if (q.Length > 0 && !l.Text.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = Fmt.Time(l.Start, true), Foreground = Ui.Res("AccentBrush"), Width = 70, FontFamily = new FontFamily("Consolas") });
                sp.Children.Add(new TextBlock { Text = l.Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
                _list.Items.Add(new ListBoxItem { Content = sp, Tag = l });
            }
        }

        private void SelectCurrent(bool force)
        {
            if (_lines.Count == 0 || (!force && _list.IsMouseOver)) return;
            var t = _main.P.Position - _main.P.SubDelay;
            ListBoxItem best = null;
            foreach (ListBoxItem it in _list.Items)
            {
                var l = (SubLine)it.Tag;
                if (l.Start <= t + 0.05) best = it; else break;
            }
            if (best != null && _list.SelectedItem != best)
            {
                _list.SelectedItem = best;
                _list.ScrollIntoView(best);
            }
        }

        private void ExportText()
        {
            if (_lines.Count == 0) return;
            var d = new SaveFileDialog { Filter = "텍스트 문서|*.txt", FileName = Path.GetFileNameWithoutExtension(_main.P.CurrentPath ?? "subtitle") + ".txt" };
            if (d.ShowDialog(this) != true) return;
            File.WriteAllLines(d.FileName, _lines.Select(l => $"[{Fmt.Time(l.Start, true)}] {l.Text}"), new UTF8Encoding(true));
        }
    }
}
