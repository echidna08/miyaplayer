using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace MiyaPlayer.Interop
{
    /// <summary>
    /// Win32 child window that mpv renders into (--wid). mpv's own window is disabled so that
    /// every mouse message lands here and we decide what it means (GOM-style mouse behaviour).
    /// </summary>
    public sealed class VideoHost : HwndHost
    {
        private const string ClassName = "MiyaPlayerVideoHost";
        private static Native.WndProcDelegate _classProc; // keep alive
        private static bool _registered;

        public IntPtr VideoHandle { get; private set; }

        public event Action<Point> LeftDown;            // client px
        public event Action<Point> LeftUp;
        public event Action<Point> LeftDoubleClick;
        public event Action<Point> RightClick;
        public event Action MiddleClick;
        public event Action<int> XButton;               // 1 = back, 2 = forward
        public event Action<int> Wheel;                 // delta
        public event Action<Point, bool> MouseMoved;    // client px, left button held

        public bool HideCursor { get; set; }
        private IntPtr _child;

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            if (!_registered)
            {
                _classProc = (h, m, w, l) => Native.DefWindowProc(h, m, w, l);
                var wc = new Native.WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<Native.WNDCLASSEX>(),
                    style = Native.CS_DBLCLKS,
                    lpfnWndProc = _classProc,
                    hInstance = Native.GetModuleHandle(null),
                    hCursor = Native.LoadCursor(IntPtr.Zero, (IntPtr)32512 /*IDC_ARROW*/),
                    hbrBackground = Native.GetStockObject(4 /*BLACK_BRUSH*/),
                    lpszClassName = ClassName,
                };
                Native.RegisterClassEx(ref wc);
                _registered = true;
            }

            VideoHandle = Native.CreateWindowEx(0, ClassName, "", Native.WS_CHILD | Native.WS_VISIBLE | Native.WS_CLIPCHILDREN | Native.WS_CLIPSIBLINGS,
                0, 0, 100, 100, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, VideoHandle);
        }

        protected override void DestroyWindowCore(HandleRef hwnd) => Native.DestroyWindow(hwnd.Handle);

        /// <summary>Disable mpv's render window so mouse input falls through to this host window.</summary>
        public void DisableChildInput()
        {
            if (VideoHandle == IntPtr.Zero) return;
            Native.EnumChildWindows(VideoHandle, (h, _) =>
            {
                _child = h;
                if (Native.IsWindowEnabled(h)) Native.EnableWindow(h, false);
                return true;
            }, IntPtr.Zero);
        }

        /// <summary>Resize mpv's render window right away instead of waiting for mpv to notice the parent changed.</summary>
        private void ResizeChild(int w, int h)
        {
            if (_child == IntPtr.Zero) return;
            Native.SetWindowPos(_child, IntPtr.Zero, 0, 0, w, h,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_ASYNCWINDOWPOS | Native.SWP_NOOWNERZORDER);
        }

        private static Point PtFrom(IntPtr lParam) => new Point(Native.LoWord(lParam), Native.HiWord(lParam));

        protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (msg)
            {
                case Native.WM_NCHITTEST:
                    handled = true; return (IntPtr)Native.HTCLIENT;
                case Native.WM_ERASEBKGND:
                    handled = true; return (IntPtr)1; // mpv paints the whole area; skip GDI erase (less flicker)
                case Native.WM_SIZE:
                    ResizeChild(Native.LoWord(lParam) & 0xFFFF, Native.HiWord(lParam) & 0xFFFF);
                    break;
                case Native.WM_SETCURSOR:
                    if (HideCursor && Native.LoWord(lParam) == Native.HTCLIENT)
                    {
                        Native.SetCursor(IntPtr.Zero); handled = true; return (IntPtr)1;
                    }
                    break;
                case Native.WM_LBUTTONDOWN: LeftDown?.Invoke(PtFrom(lParam)); handled = true; return IntPtr.Zero;
                case Native.WM_LBUTTONUP: LeftUp?.Invoke(PtFrom(lParam)); handled = true; return IntPtr.Zero;
                case Native.WM_LBUTTONDBLCLK: LeftDoubleClick?.Invoke(PtFrom(lParam)); handled = true; return IntPtr.Zero;
                case Native.WM_RBUTTONUP: RightClick?.Invoke(PtFrom(lParam)); handled = true; return IntPtr.Zero;
                case Native.WM_MBUTTONUP: MiddleClick?.Invoke(); handled = true; return IntPtr.Zero;
                case Native.WM_XBUTTONUP: XButton?.Invoke(Native.HiWord(wParam)); handled = true; return (IntPtr)1;
                case Native.WM_MOUSEWHEEL: Wheel?.Invoke(Native.HiWord(wParam)); handled = true; return IntPtr.Zero;
                case Native.WM_MOUSEMOVE:
                    MouseMoved?.Invoke(PtFrom(lParam), ((long)wParam & Native.MK_LBUTTON) != 0);
                    break;
            }
            return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
        }
    }
}
