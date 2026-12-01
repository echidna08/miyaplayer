using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MiyaPlayer.Controls
{
    /// <summary>
    /// Timeline bar: played range, cache range, A-B loop region, chapter and bookmark ticks, hover position.
    /// </summary>
    public class SeekBar : FrameworkElement
    {
        private double _duration, _position, _cacheEnd = -1, _abA = -1, _abB = -1;
        private double _hoverX = -1;
        private bool _dragging;
        private IReadOnlyList<double> _chapters = Array.Empty<double>();
        private IReadOnlyList<double> _bookmarks = Array.Empty<double>();

        public event Action<double> SeekRequested;        // seconds, on release / click
        public event Action<double> SeekDragging;         // seconds, while dragging
        public event Action<double, Point> HoverChanged;  // seconds (-1 = left), point relative to this
        public bool IsDragging => _dragging;

        public Brush TrackBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0x5C, 0xFF, 0xFF, 0xFF)); // 3.3:1 on panel (WCAG 1.4.11)
        public Brush CacheBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        public Brush AccentBrush { get; set; } = Brushes.DeepSkyBlue;
        public Brush LoopBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xC1, 0x07));
        public Brush BookmarkBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52));
        public Brush ChapterBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));

        public SeekBar()
        {
            Height = 24; // WCAG 2.5.8 minimum target; the drawn track stays thin
            Cursor = Cursors.Hand;
            Focusable = false;
            SnapsToDevicePixels = true;
        }

        public double Duration { get => _duration; set { _duration = value; InvalidateVisual(); } }
        public double Position { get => _position; set { if (!_dragging) { _position = value; InvalidateVisual(); } } }
        public double CacheEnd { get => _cacheEnd; set { _cacheEnd = value; InvalidateVisual(); } }
        public void SetLoop(double a, double b) { _abA = a; _abB = b; InvalidateVisual(); }
        public void SetChapters(IReadOnlyList<double> c) { _chapters = c ?? Array.Empty<double>(); InvalidateVisual(); }
        public void SetBookmarks(IReadOnlyList<double> b) { _bookmarks = b ?? Array.Empty<double>(); InvalidateVisual(); }

        private double XToTime(double x) => _duration <= 0 ? 0 : Math.Clamp(x / Math.Max(1, ActualWidth), 0, 1) * _duration;
        private double TimeToX(double t) => _duration <= 0 ? 0 : Math.Clamp(t / _duration, 0, 1) * ActualWidth;

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            bool hot = IsMouseOver || _dragging;
            double th = hot ? 6 : 4;
            double y = (h - th) / 2;
            dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, y, w, th), th / 2, th / 2);
            if (_duration > 0)
            {
                if (_cacheEnd > _position)
                {
                    var x0 = TimeToX(_position); var x1 = TimeToX(_cacheEnd);
                    dc.DrawRectangle(CacheBrush, null, new Rect(x0, y, Math.Max(0, x1 - x0), th));
                }
                if (_abA >= 0)
                {
                    var xa = TimeToX(_abA);
                    var xb = _abB >= 0 ? TimeToX(_abB) : xa + 2;
                    dc.DrawRectangle(LoopBrush, null, new Rect(xa, 0, Math.Max(2, xb - xa), h));
                }
                var px = TimeToX(_position);
                dc.DrawRoundedRectangle(AccentBrush, null, new Rect(0, y, px, th), th / 2, th / 2);

                foreach (var c in _chapters)
                {
                    var cx = TimeToX(c);
                    if (cx > 1) dc.DrawRectangle(ChapterBrush, null, new Rect(cx - 0.5, y - 1, 1.5, th + 2));
                }
                foreach (var b in _bookmarks)
                {
                    var bx = TimeToX(b);
                    var geo = new StreamGeometry();
                    using (var g = geo.Open())
                    {
                        g.BeginFigure(new Point(bx - 4, 0), true, true);
                        g.LineTo(new Point(bx + 4, 0), true, false);
                        g.LineTo(new Point(bx, 6), true, false);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(BookmarkBrush, null, geo);
                }
                if (hot)
                {
                    var r = 7.0;
                    dc.DrawEllipse(Brushes.White, null, new Point(px, h / 2), r, r);
                    dc.DrawEllipse(AccentBrush, null, new Point(px, h / 2), r - 2.5, r - 2.5);
                }
                if (_hoverX >= 0 && !_dragging)
                    dc.DrawRectangle(Brushes.White, null, new Rect(_hoverX - 0.5, y - 2, 1, th + 4));
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (_duration <= 0) return;
            _dragging = true;
            CaptureMouse();
            _position = XToTime(e.GetPosition(this).X);
            SeekDragging?.Invoke(_position);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_dragging)
            {
                _position = XToTime(p.X);
                SeekDragging?.Invoke(_position);
            }
            _hoverX = Math.Clamp(p.X, 0, ActualWidth);
            if (_duration > 0) HoverChanged?.Invoke(XToTime(p.X), p);
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            ReleaseMouseCapture();
            _position = XToTime(e.GetPosition(this).X);
            SeekRequested?.Invoke(_position);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hoverX = -1;
            HoverChanged?.Invoke(-1, default);
            InvalidateVisual();
        }

        protected override void OnMouseEnter(MouseEventArgs e) => InvalidateVisual();
    }

    /// <summary>Small horizontal value bar (volume etc.).</summary>
    public class ValueBar : FrameworkElement
    {
        private double _value, _max = 100;
        private bool _drag;
        public event Action<double> ValueChanged;
        public Brush TrackBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0x5C, 0xFF, 0xFF, 0xFF)); // 3.3:1 on panel (WCAG 1.4.11)
        public Brush AccentBrush { get; set; } = Brushes.DeepSkyBlue;

        public ValueBar() { Height = 24; Width = 96; Cursor = Cursors.Hand; Focusable = false; }

        public double Value { get => _value; set { _value = Math.Clamp(value, 0, _max); InvalidateVisual(); } }
        public double Maximum { get => _max; set { _max = Math.Max(1, value); InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            double th = 4, y = (h - th) / 2;
            dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, y, w, th), 2, 2);
            var x = w * _value / _max;
            dc.DrawRoundedRectangle(AccentBrush, null, new Rect(0, y, x, th), 2, 2);
            if (_max > 100)
            {
                var x100 = w * 100 / _max;
                dc.DrawRectangle(Brushes.Gray, null, new Rect(x100 - 0.5, y - 2, 1, th + 4));
            }
            dc.DrawEllipse(Brushes.White, null, new Point(x, h / 2), 5, 5);
        }

        private void Update(MouseEventArgs e)
        {
            var v = Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1) * _max;
            _value = Math.Round(v);
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _drag = true; CaptureMouse(); Update(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Update(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { _drag = false; ReleaseMouseCapture(); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            Value = _value + (e.Delta > 0 ? 5 : -5);
            ValueChanged?.Invoke(_value);
            e.Handled = true;
        }
    }
}
