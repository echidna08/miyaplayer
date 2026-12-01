using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MiyaPlayer.Windows
{
    public interface IPlayerAware { void OnFileChanged(); }

    /// <summary>Small helpers to build dialogs in code with the app's dark look.</summary>
    public static class Ui
    {
        public static Brush Res(string key) => (Brush)Application.Current.Resources[key];

        public static void StyleWindow(Window w, string title, double width, double height, bool resizable = true)
        {
            w.Title = title;
            w.Width = width; w.Height = height;
            w.Background = Res("PanelBrush");
            w.Foreground = Res("FgBrush");
            w.FontFamily = (FontFamily)Application.Current.Resources["UiFont"];
            w.FontSize = 12.5;
            w.ShowInTaskbar = false;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.ResizeMode = resizable ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
            w.SourceInitialized += (_, __) => UseDarkTitleBar(w);
            // non-modal tool windows close with Esc too (modal dialogs already do via IsCancel)
            w.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape && !(e.OriginalSource is ComboBox) && !System.Windows.Interop.ComponentDispatcher.IsThreadModal) { w.Close(); e.Handled = true; }
            };
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        public static void UseDarkTitleBar(Window w, int captionColorBgr = -1)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = 1;
                DwmSetWindowAttribute(h, 20, ref on, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
                if (captionColorBgr >= 0) DwmSetWindowAttribute(h, 35, ref captionColorBgr, 4); // DWMWA_CAPTION_COLOR (Win11)
            }
            catch { }
        }

        public static TextBlock Text(string s, double size = 12.5, bool dim = false, bool bold = false, bool wrap = false)
        {
            var t = new TextBlock { Text = s, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            t.Foreground = dim ? Res("FgDimBrush") : Res("FgBrush");
            if (bold) t.FontWeight = FontWeights.SemiBold;
            if (wrap) t.TextWrapping = TextWrapping.Wrap;
            return t;
        }

        public static FontFamily PathFont => (FontFamily)Application.Current.Resources["PathFont"];

        /// <summary>Dim text that shows a file path (backslashes stay backslashes, see PathFont).</summary>
        public static TextBlock PathText(string s)
        {
            var t = Text(s, dim: true, wrap: true);
            t.FontFamily = PathFont;
            return t;
        }

        /// <summary>Dark confirm dialog (replaces the light system MessageBox). Returns true on the primary button.</summary>
        public static bool Confirm(Window owner, string message, string title, string okText = "확인", string cancelText = "취소")
            => new MessageWindow(owner, message, title, okText, cancelText).ShowDialog() == true;

        /// <summary>Dark message dialog with a single button.</summary>
        public static void Alert(Window owner, string message, string title, bool hasPaths = false)
            => new MessageWindow(owner, message, title, "확인", null, hasPaths).ShowDialog();

        public static FrameworkElement Row(string label, UIElement control, double labelWidth = 150)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var t = Text(label); t.TextWrapping = TextWrapping.Wrap;
            g.Children.Add(t);
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        /// <summary>
        /// Checkbox/option label. A trailing " (…)" is split off so the name stays short:
        /// a shortcut ("Ctrl+L") goes right-aligned in the dim color (like menus), anything else becomes a dim hint line below.
        /// </summary>
        public static object LabelContent(string label)
        {
            var i = label.LastIndexOf(" (", StringComparison.Ordinal);
            if (i <= 0 || !label.EndsWith(")")) return label;
            var name = label[..i];
            var parts = label[(i + 2)..^1].Split(", ").ToList();
            string shortcut = null;
            if (IsShortcut(parts[^1])) { shortcut = parts[^1]; parts.RemoveAt(parts.Count - 1); }
            var hint = string.Join(", ", parts);

            var main = new DockPanel { LastChildFill = true };
            if (shortcut != null)
            {
                var k = new TextBlock { Text = shortcut, Foreground = Res("FgDimBrush"), FontSize = 12, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(k, Dock.Right); main.Children.Add(k);
            }
            main.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap });
            if (hint.Length == 0) return main;
            var sp = new StackPanel();
            sp.Children.Add(main);
            sp.Children.Add(new TextBlock { Text = hint, Foreground = Res("FgDimBrush"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            return sp;
        }

        private static bool IsShortcut(string s) =>
            System.Text.RegularExpressions.Regex.IsMatch(s, @"^((Ctrl|Shift|Alt)\+\S+|F\d{1,2})$");

        public static CheckBox Check(string label, bool value, Action<bool> changed)
        {
            var c = new CheckBox { Content = LabelContent(label), IsChecked = value };
            System.Windows.Automation.AutomationProperties.SetName(c, label);
            c.Checked += (_, __) => changed(true);
            c.Unchecked += (_, __) => changed(false);
            return c;
        }

        public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed, double width = double.NaN)
        {
            var c = new ComboBox { MinWidth = 160, HorizontalAlignment = HorizontalAlignment.Left };
            if (!double.IsNaN(width)) c.Width = width;
            foreach (var i in items) c.Items.Add(i);
            c.SelectedIndex = selected;
            c.SelectionChanged += (_, __) => { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); };
            return c;
        }

        public static Button Btn(string text, Action click, double minWidth = 64)
        {
            var b = new Button { Content = text, MinWidth = minWidth, Margin = new Thickness(0, 0, 8, 0), Focusable = true };
            b.Click += (_, __) => click();
            return b;
        }

        public static TextBox Box(string text, Action<string> changed = null, double width = double.NaN)
        {
            var t = new TextBox { Text = text ?? "" };
            if (!double.IsNaN(width)) { t.Width = width; t.HorizontalAlignment = HorizontalAlignment.Left; }
            if (changed != null) t.TextChanged += (_, __) => changed(t.Text);
            return t;
        }

        public static FrameworkElement Number(double value, double min, double max, double step, Action<double> changed, string unit = "", double width = 90)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var box = new TextBox { Text = value.ToString("0.##", Core.Fmt.Inv), Width = width };
            void Commit()
            {
                if (double.TryParse(box.Text, System.Globalization.NumberStyles.Float, Core.Fmt.Inv, out var v))
                {
                    v = Math.Clamp(v, min, max); changed(v);
                }
            }
            box.LostFocus += (_, __) => Commit();
            box.TextChanged += (_, __) => Commit();
            box.PreviewMouseWheel += (_, e) =>
            {
                if (!double.TryParse(box.Text, System.Globalization.NumberStyles.Float, Core.Fmt.Inv, out var v)) v = value;
                v = Math.Clamp(v + (e.Delta > 0 ? step : -step), min, max);
                box.Text = v.ToString("0.##", Core.Fmt.Inv);
                e.Handled = true;
            };
            sp.Children.Add(box);
            if (!string.IsNullOrEmpty(unit)) sp.Children.Add(new TextBlock { Text = " " + unit, VerticalAlignment = VerticalAlignment.Center, Foreground = Res("FgDimBrush") });
            return sp;
        }

        public static (FrameworkElement panel, Slider slider) LabeledSlider(string label, double min, double max, double value, Action<double> changed,
            Func<double, string> fmt = null, double tick = 1, Action reset = null, double labelWidth = 80)
        {
            fmt ??= v => v.ToString("0");
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = Text(label);
            var s = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = tick, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            if (min < 0 && Math.Abs(min + max) < 1e-9) s.Style = (Style)Application.Current.Resources["CenterSlider"]; // zero sits in the middle
            if (reset != null) { s.ToolTip = "더블클릭: 초기화"; s.MouseDoubleClick += (_, __) => reset(); }
            var v = Text(fmt(value), dim: true); v.HorizontalAlignment = HorizontalAlignment.Right; v.Margin = new Thickness(0, 0, 6, 0);
            s.ValueChanged += (_, e) => { v.Text = fmt(e.NewValue); changed(e.NewValue); };
            g.Children.Add(t);
            Grid.SetColumn(s, 1); g.Children.Add(s);
            Grid.SetColumn(v, 2); g.Children.Add(v);
            if (reset != null)
            {
                var b = new Button { Content = "\uE7A7", Style = (Style)Application.Current.Resources["IconButton"], Width = 28, Height = 28, FontSize = 12, ToolTip = "초기화" };
                System.Windows.Automation.AutomationProperties.SetName(b, label + " 초기화");
                b.Click += (_, __) => reset();
                Grid.SetColumn(b, 3); g.Children.Add(b);
            }
            return (g, s);
        }

        public static GroupBox Group(string header, params UIElement[] children)
        {
            var sp = new StackPanel();
            foreach (var c in children) if (c != null) sp.Children.Add(c);
            return new GroupBox { Header = header, Content = sp };
        }

        public static StackPanel Stack(params UIElement[] children)
        {
            var sp = new StackPanel();
            foreach (var c in children) if (c != null) sp.Children.Add(c);
            return sp;
        }

        public static WrapPanel Wrap(params UIElement[] children)
        {
            var wp = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            foreach (var c in children) if (c != null) wp.Children.Add(c);
            return wp;
        }

        public static ScrollViewer Scroll(UIElement content) =>
            new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(14, 10, 14, 10) };

        public static DockPanel ButtonBar(params Button[] buttons)
        {
            var dp = new DockPanel { LastChildFill = false, Margin = new Thickness(16, 8, 8, 12) };
            foreach (var b in buttons) { DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b); }
            return dp;
        }
    }

    /// <summary>Small dark message / confirm dialog in the app's look.</summary>
    public class MessageWindow : Window
    {
        public MessageWindow(Window owner, string message, string title, string okText, string cancelText, bool hasPaths = false)
        {
            Ui.StyleWindow(this, title, 420, 180, false);
            SizeToContent = SizeToContent.Height;
            if (owner != null && owner.IsLoaded) Owner = owner; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 16) };
            var text = Ui.Text(message, 13, wrap: true);
            text.MaxHeight = 420;
            if (hasPaths) text.FontFamily = Ui.PathFont;
            sp.Children.Add(text);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, -8, 0) };
            var ok = Ui.Btn(okText, () => DialogResult = true);
            ok.IsDefault = true; ok.Style = (Style)Application.Current.Resources["AccentButton"];
            bar.Children.Add(ok);
            if (cancelText != null)
            {
                var cancel = Ui.Btn(cancelText, () => DialogResult = false); cancel.IsCancel = true;
                bar.Children.Add(cancel);
            }
            else ok.IsCancel = true;
            sp.Children.Add(bar);
            Content = sp;
            Loaded += (_, __) => ok.Focus();
        }
    }

    /// <summary>Simple modal text input.</summary>
    public class InputBox : Window
    {
        private readonly ComboBox _combo;
        private readonly TextBox _box;
        public string Value => _combo != null ? _combo.Text : _box.Text;

        private InputBox(Window owner, string title, string prompt, string value, IEnumerable<string> history)
        {
            Ui.StyleWindow(this, title, 480, 200, false);
            SizeToContent = SizeToContent.Height;
            Owner = owner;
            var sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(Ui.Text(prompt, wrap: true));
            if (history != null && history.Any())
            {
                _combo = new ComboBox { IsEditable = true, Margin = new Thickness(0, 10, 0, 0), Text = value };
                foreach (var h in history) _combo.Items.Add(h);
                _combo.Text = value;
                sp.Children.Add(_combo);
            }
            else
            {
                _box = new TextBox { Text = value, Margin = new Thickness(0, 10, 0, 0) };
                sp.Children.Add(_box);
            }
            var ok = Ui.Btn("확인", () => { DialogResult = true; });
            ok.IsDefault = true; ok.Style = (Style)Application.Current.Resources["AccentButton"];
            var cancel = Ui.Btn("취소", () => { DialogResult = false; });
            cancel.IsCancel = true;
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            bar.Children.Add(ok); bar.Children.Add(cancel);
            sp.Children.Add(bar);
            Content = sp;
            Loaded += (_, __) =>
            {
                if (_box != null) { _box.Focus(); _box.SelectAll(); }
                else _combo.Focus();
            };
        }

        public static string Show(Window owner, string title, string prompt, string value, IEnumerable<string> history = null)
        {
            var w = new InputBox(owner, title, prompt, value, history);
            return w.ShowDialog() == true ? w.Value : null;
        }
    }

    /// <summary>Floating control bar shown at the bottom in full screen (sits over the video window).</summary>
    public class ControlsOverlay : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
        private readonly Border _border;

        public ControlsOverlay(Window owner)
        {
            Owner = owner;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Foreground = Ui.Res("FgBrush");
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            _border = new Border { Background = new SolidColorBrush(Color.FromArgb(0xEC, 0x1D, 0x1F, 0x25)), Padding = new Thickness(0, 2, 0, 2) };
            Content = _border;
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 /*WS_EX_NOACTIVATE*/ | 0x80 /*WS_EX_TOOLWINDOW*/);
            };
            PreviewKeyDown += (_, e) => { owner.Activate(); };
        }

        public void SetBar(UIElement bar) => _border.Child = bar;

        public void ShowAt(Rect ownerRect)
        {
            Width = ownerRect.Width;
            Left = ownerRect.Left;
            if (!IsVisible) Show();
            UpdateLayout();
            Top = ownerRect.Bottom - ActualHeight;
        }
    }

    /// <summary>Shutdown countdown (cancelable).</summary>
    public class CountdownWindow : Window
    {
        public CountdownWindow(int seconds)
        {
            Ui.StyleWindow(this, "시스템 종료", 380, 170, false);
            Topmost = true;
            var left = seconds;
            var msg = Ui.Text($"{left}초 후 시스템을 종료합니다.", 15, wrap: true);
            var sp = new StackPanel { Margin = new Thickness(18) };
            sp.Children.Add(msg);
            sp.Children.Add(Ui.Text("재생 완료 후 시스템 종료가 설정되어 있습니다.", dim: true, wrap: true));
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var now = Ui.Btn("지금 종료", () => DialogResult = true);
            var cancel = Ui.Btn("취소", () => DialogResult = false); cancel.IsCancel = true; cancel.IsDefault = true;
            bar.Children.Add(now); bar.Children.Add(cancel);
            sp.Children.Add(bar);
            Content = sp;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            t.Tick += (_, __) =>
            {
                left--;
                msg.Text = $"{left}초 후 시스템을 종료합니다.";
                if (left <= 0) { t.Stop(); DialogResult = true; }
            };
            Loaded += (_, __) => t.Start();
            Closed += (_, __) => t.Stop();
        }
    }

    /// <summary>Drag a rectangle on a frozen frame to save part of the picture.</summary>
    public class RegionCaptureWindow : Window
    {
        public BitmapSource Result { get; private set; }

        public RegionCaptureWindow(BitmapSource image)
        {
            Ui.StyleWindow(this, "부분 화면 저장 - 저장할 영역을 드래그하세요", 900, 620, true);
            WindowState = WindowState.Normal;
            var canvasHost = new Grid { Background = Brushes.Black };
            var img = new Image { Source = image, Stretch = Stretch.Uniform };
            var canvas = new Canvas { Background = Brushes.Transparent, Cursor = Cursors.Cross };
            var rect = new System.Windows.Shapes.Rectangle { Stroke = Ui.Res("AccentBrush"), StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), Visibility = Visibility.Collapsed };
            canvas.Children.Add(rect);
            canvasHost.Children.Add(img);
            canvasHost.Children.Add(canvas);
            var info = Ui.Text("영역을 드래그한 뒤 [저장]을 누르세요.", dim: true);
            Point start = default; Rect sel = Rect.Empty;
            canvas.MouseLeftButtonDown += (_, e) => { start = e.GetPosition(canvas); canvas.CaptureMouse(); rect.Visibility = Visibility.Visible; };
            canvas.MouseMove += (_, e) =>
            {
                if (!canvas.IsMouseCaptured) return;
                var p = e.GetPosition(canvas);
                sel = new Rect(start, p);
                Canvas.SetLeft(rect, sel.X); Canvas.SetTop(rect, sel.Y); rect.Width = sel.Width; rect.Height = sel.Height;
            };
            canvas.MouseLeftButtonUp += (_, __) =>
            {
                canvas.ReleaseMouseCapture();
                var px = ToPixels(sel, img, image);
                info.Text = px.IsEmpty ? "영역을 드래그한 뒤 [저장]을 누르세요." : $"선택 영역: {px.Width:0} x {px.Height:0} 픽셀";
            };
            var save = Ui.Btn("저장", () =>
            {
                var px = ToPixels(sel, img, image);
                if (px.IsEmpty || px.Width < 2 || px.Height < 2) { Result = image; }
                else Result = new CroppedBitmap(image, new Int32Rect((int)px.X, (int)px.Y, (int)px.Width, (int)px.Height));
                DialogResult = true;
            });
            save.IsDefault = true;
            var whole = Ui.Btn("전체 저장", () => { Result = image; DialogResult = true; });
            var cancel = Ui.Btn("취소", () => DialogResult = false); cancel.IsCancel = true;
            var dp = new DockPanel();
            var bar = new DockPanel { Margin = new Thickness(12, 8, 6, 10) };
            DockPanel.SetDock(info, Dock.Left); bar.Children.Add(info);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(save); right.Children.Add(whole); right.Children.Add(cancel);
            bar.Children.Add(right);
            DockPanel.SetDock(bar, Dock.Bottom);
            dp.Children.Add(bar);
            dp.Children.Add(canvasHost);
            Content = dp;
        }

        private static Rect ToPixels(Rect sel, Image img, BitmapSource bmp)
        {
            if (sel.IsEmpty || img.ActualWidth <= 0) return Rect.Empty;
            var offset = img.TranslatePoint(new Point(0, 0), (UIElement)img.Parent);
            var kx = bmp.PixelWidth / img.ActualWidth; var ky = bmp.PixelHeight / img.ActualHeight;
            var r = new Rect((sel.X - offset.X) * kx, (sel.Y - offset.Y) * ky, sel.Width * kx, sel.Height * ky);
            r.Intersect(new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight));
            return r;
        }
    }
}
