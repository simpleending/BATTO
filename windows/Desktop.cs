using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NativeUI;

namespace Batto {
    static class Win {
        [DllImport("wtsapi32.dll")] internal static extern bool WTSRegisterSessionNotification(IntPtr h, int flags);
        [DllImport("wtsapi32.dll")] internal static extern bool WTSUnRegisterSessionNotification(IntPtr h);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr h, uint relation);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h, out Rect rect);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr h, IntPtr order, int x, int y, int w, int height, uint flags);
        internal delegate void WindowEvent(IntPtr hook, uint kind, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint start, uint end, IntPtr dll, WindowEvent cb, int pid, int thread, uint options);
        [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect {
            internal int Left, Top, Right, Bottom;
            internal Rectangle Bounds { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }
    }

    interface IWindowScope {
        IntPtr Hwnd { get; }
        int Pid { get; }
        string App { get; }
        bool Active { get; }
        bool Self { get; }
        bool Browser { get; }
        bool Focused(IUIAutomationElement document, IUIAutomationElement editor);
    }

    sealed class Owner : IWindowScope {
        public IntPtr Hwnd { get; private set; }
        public int Pid { get; private set; }
        public string App { get; private set; }
        readonly DateTime started;
        public bool Browser { get { return App == "chrome" || App == "msedge"; } }
        public bool Self { get { using (var p = Process.GetCurrentProcess()) return Pid == p.Id; } }

        Owner(IntPtr handle, Process process) {
            Hwnd = handle; Pid = process.Id; started = process.StartTime; App = process.ProcessName.ToLowerInvariant();
        }
        internal static Owner Current() {
            try {
                IntPtr h = Win.GetForegroundWindow();
                int id;
                if (h == IntPtr.Zero || Win.GetWindowThreadProcessId(h, out id) == 0) return null;
                using (var process = Process.GetProcessById(id)) return new Owner(h, process);
            } catch (Exception) { return null; }
        }

        internal bool Alive {
            get {
                int id;
                if (Win.GetWindowThreadProcessId(Hwnd, out id) == 0 || id != Pid || !Win.IsWindowVisible(Hwnd)) return false;
                try {
                    using (var process = Process.GetProcessById(id)) return process.StartTime == started;
                } catch (Exception) { return false; }
            }
        }
        public bool Focused(IUIAutomationElement document, IUIAutomationElement editor) {
            var client = Page.Client;
            return Active && editor.CurrentHasKeyboardFocus != 0 &&
                client.CompareElements(editor, client.GetFocusedElement()) != 0;
        }
        public bool Active { get { return Win.GetForegroundWindow() == Hwnd && Alive; } }
    }

    sealed class WindowMoves {
        Owner moved;
        Rectangle original;
        internal string Apply(Owner target, Kind action) {
            Win.Rect before;
            if (target == null || target.Self || !target.Alive ||
                Win.IsIconic(target.Hwnd) || Win.IsZoomed(target.Hwnd) ||
                (Win.GetWindowLong(target.Hwnd, -16) & 0x40000) == 0 || !Win.GetWindowRect(target.Hwnd, out before))
                return "Open BATTO over a non-maximized, resizable window first.";
            Rectangle area = Screen.FromHandle(target.Hwnd).WorkingArea;
            var next = new Rectangle(area.Left + (action == Kind.Right ? area.Width / 2 : 0), area.Top, area.Width / 2, area.Height);
            if (action == Kind.Restore) {
                if (moved == null || moved.Hwnd != target.Hwnd || !moved.Alive) return "No move to undo for this window.";
                next = original;
            }
            if (!Win.SetWindowPos(target.Hwnd, IntPtr.Zero, next.X, next.Y, next.Width, next.Height, 0x0014))
                return "Windows couldn’t move that window.";
            original = before.Bounds;
            moved = action == Kind.Restore ? null : target;
            return action == Kind.Restore ? "Position restored." : "Window moved. Choose Restore window to undo.";
        }
    }
}
