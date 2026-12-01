using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace MiyaPlayer.Core
{
    public sealed class ActionDef
    {
        public string Id { get; init; }
        public string Label { get; init; }
        public string Category { get; init; }
        public string DefaultKeys { get; init; } = "";
        public Action Run { get; init; }
        public Func<bool> IsChecked { get; init; }
        public Func<bool> IsEnabled { get; init; }

        public string Keys
        {
            get
            {
                if (Store.Settings.KeyOverrides.TryGetValue(Id, out var k)) return k ?? "";
                return DefaultKeys ?? "";
            }
        }

        public string FirstKey => Keys.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).FirstOrDefault() ?? "";
    }

    /// <summary>Central list of every player action, shared by the keyboard map, menus and preferences.</summary>
    public sealed class ActionRegistry
    {
        private readonly List<ActionDef> _list = new();
        private readonly Dictionary<string, ActionDef> _byId = new();
        private Dictionary<string, ActionDef> _byKey;

        public IReadOnlyList<ActionDef> All => _list;

        public void Add(string category, string id, string label, string keys, Action run, Func<bool> isChecked = null, Func<bool> isEnabled = null)
        {
            var a = new ActionDef { Category = category, Id = id, Label = label, DefaultKeys = keys, Run = run, IsChecked = isChecked, IsEnabled = isEnabled };
            _list.Add(a);
            _byId[id] = a;
            _byKey = null;
        }

        public ActionDef this[string id] => _byId.TryGetValue(id, out var a) ? a : null;

        public void Invalidate() => _byKey = null;

        public void Clear() { _list.Clear(); _byId.Clear(); _byKey = null; }

        private void BuildKeyMap()
        {
            _byKey = new Dictionary<string, ActionDef>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in _list)
                foreach (var k in a.Keys.Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    var key = Normalize(k.Trim());
                    if (key.Length > 0 && !_byKey.ContainsKey(key)) _byKey[key] = a;
                }
        }

        public ActionDef FindByGesture(string gesture)
        {
            if (_byKey == null) BuildKeyMap();
            return _byKey.TryGetValue(Normalize(gesture), out var a) ? a : null;
        }

        public bool Run(string id)
        {
            var a = this[id];
            if (a == null) return false;
            if (a.IsEnabled != null && !a.IsEnabled()) return false;
            a.Run?.Invoke();
            return true;
        }

        /// <summary>Normalizes "ctrl+shift+s" style text into canonical order.</summary>
        public static string Normalize(string g)
        {
            if (string.IsNullOrWhiteSpace(g)) return "";
            var parts = g.Split('+').Select(p => p.Trim()).ToList();
            // "Num+" / "Ctrl+Num+" : the trailing '+' belongs to the key name
            if (g.EndsWith("++") || (g.EndsWith("+") && parts.Count >= 2 && parts[^1] == ""))
            {
                parts.RemoveAt(parts.Count - 1);
                parts[^1] = parts[^1] + "+";
            }
            bool ctrl = false, alt = false, shift = false, win = false;
            string key = "";
            foreach (var p in parts)
            {
                switch (p.ToLowerInvariant())
                {
                    case "ctrl": case "control": ctrl = true; break;
                    case "alt": alt = true; break;
                    case "shift": shift = true; break;
                    case "win": win = true; break;
                    default: key = p; break;
                }
            }
            var s = "";
            if (ctrl) s += "Ctrl+";
            if (alt) s += "Alt+";
            if (shift) s += "Shift+";
            if (win) s += "Win+";
            return s + key.ToUpperInvariant();
        }

        public static string GestureFromKey(Key key, ModifierKeys mods)
        {
            var name = KeyName(key);
            if (name == null) return null;
            var s = "";
            if (mods.HasFlag(ModifierKeys.Control)) s += "Ctrl+";
            if (mods.HasFlag(ModifierKeys.Alt)) s += "Alt+";
            if (mods.HasFlag(ModifierKeys.Shift)) s += "Shift+";
            return s + name;
        }

        public static string KeyName(Key k)
        {
            switch (k)
            {
                case Key.LeftCtrl: case Key.RightCtrl: case Key.LeftAlt: case Key.RightAlt:
                case Key.LeftShift: case Key.RightShift: case Key.LWin: case Key.RWin:
                case Key.System: case Key.None: case Key.ImeProcessed: case Key.DeadCharProcessed:
                    return null;
                case Key.Space: return "Space";
                case Key.Enter: return "Enter";
                case Key.Back: return "Backspace";
                case Key.Escape: return "Esc";
                case Key.Tab: return "Tab";
                case Key.PageUp: return "PageUp";
                case Key.PageDown: return "PageDown";
                case Key.Home: return "Home";
                case Key.End: return "End";
                case Key.Insert: return "Insert";
                case Key.Delete: return "Del";
                case Key.Left: return "Left";
                case Key.Right: return "Right";
                case Key.Up: return "Up";
                case Key.Down: return "Down";
                case Key.OemOpenBrackets: return "[";
                case Key.OemCloseBrackets: return "]";
                case Key.Oem5: return "\\";
                case Key.OemQuestion: return "/";
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.OemQuotes: return "'";
                case Key.OemSemicolon: return ";";
                case Key.OemMinus: return "-";
                case Key.OemPlus: return "=";
                case Key.Oem3: return "`";
                case Key.Add: return "Num+";
                case Key.Subtract: return "Num-";
                case Key.Multiply: return "Num*";
                case Key.Divide: return "Num/";
                case Key.Decimal: return "Num.";
                case Key.MediaPlayPause: return "MediaPlayPause";
                case Key.MediaStop: return "MediaStop";
                case Key.MediaNextTrack: return "MediaNext";
                case Key.MediaPreviousTrack: return "MediaPrev";
                case Key.VolumeMute: return null; // let Windows handle hardware volume keys
                case Key.VolumeUp: return null;
                case Key.VolumeDown: return null;
            }
            if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Num" + (int)(k - Key.NumPad0);
            if (k >= Key.F1 && k <= Key.F24) return "F" + (int)(k - Key.F1 + 1);
            if (k >= Key.A && k <= Key.Z) return k.ToString();
            return k.ToString();
        }
    }
}
