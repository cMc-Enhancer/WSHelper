using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace WSHelper
{
    internal static class Native
    {
        internal delegate bool WindowCallback(IntPtr hwnd, IntPtr param);
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] internal static extern bool EnumWindows(WindowCallback callback, IntPtr param);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] internal static extern bool ClientToScreen(IntPtr hwnd, ref Point origin);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        internal static void EnableDpi()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }

    }

    internal sealed class Game
    {
        internal const string ProcessName="wms.bin";
        public readonly IntPtr Handle;
        public readonly int Pid;
        public Rectangle Bounds;
        public CharacterBinding Binding=new CharacterBinding();
        public string ProfileFile {get{return Binding.File??ProfileStore.Pending(Pid,Handle.ToInt64());}}

        private Game(IntPtr handle, int pid) { Handle = handle; Pid = pid; }
        public Game ForChat() { return new Game(Handle, Pid) { Bounds = this.Bounds, Binding=this.Binding }; }
        public bool Same(Game other) { return other != null && Handle == other.Handle && Pid == other.Pid; }
        public bool Foreground { get { return Native.GetForegroundWindow() == Handle && !Native.IsIconic(Handle); } }
        public bool Minimized { get { return Native.IsIconic(Handle); } }

        public bool Update()
        {
            int pid;
            Native.GetWindowThreadProcessId(Handle, out pid);
            if (pid != Pid || !Native.IsWindowVisible(Handle)) return false;
            if (Minimized) return true;
            Native.Rect rect;
            Point pos = Point.Empty;
            if (!Native.GetClientRect(Handle, out rect) || !Native.ClientToScreen(Handle, ref pos)) return false;
            Bounds = new Rectangle(pos, new Size(rect.Right, rect.Bottom));
            return true;
        }

        public static List<Game> Find()
        {
#if UI_TESTS
            // Tests run entirely on two synthetic host windows. They must not
            // enumerate real clients or start capture on a user's session.
            var copy=new List<Game>();
            foreach(var host in TestClients.Hosts)
            {
                int pid;
                Native.GetWindowThreadProcessId(host.Handle,out pid);
                var g=new Game(host.Handle,pid);
                if(g.Update()) copy.Add(g);
            }
            return copy;
#else
            var ids = new HashSet<int>();
            foreach (var proc in Process.GetProcessesByName(ProcessName))
                using (proc) ids.Add(proc.Id);
            var list = new List<Game>();
            Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
                int pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (!ids.Contains(pid) || !Native.IsWindowVisible(hwnd)) return true;
                var cls = new StringBuilder(128);
                Native.GetClassName(hwnd, cls, cls.Capacity);
                if (cls.ToString() != "MapleStoryClass") return true;
                var game = new Game(hwnd, pid);
                if (game.Update()) list.Add(game);
                return true;
            }, IntPtr.Zero);
            list.Sort(delegate(Game a, Game b) {
                int y = a.Bounds.Y.CompareTo(b.Bounds.Y);
                return y != 0 ? y : a.Bounds.X.CompareTo(b.Bounds.X);
            });
            return list;
#endif
        }
    }

    // A single capture keeps combat and MP in sync. The bottom panel is
    // excluded from combat detection and only the MP field is decoded there.
    internal sealed class Playfield : IDisposable
    {
        public Bitmap Pixels { get; private set; }
        public bool Capture(Game game)
        {
            if (!game.Foreground || !game.Update()) return false;
            Rectangle bounds = game.Bounds;
            int width = bounds.Width, height = bounds.Height;
            if (width < 640 || height < 268 || width > 8192 || height > 4320) return false;
            if (Pixels == null || Pixels.Width != width || Pixels.Height != height)
            {
                if (Pixels != null) Pixels.Dispose();
                Pixels = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            }
            using (Graphics g = Graphics.FromImage(Pixels))
                g.CopyFromScreen(bounds.Location, Point.Empty, Pixels.Size, CopyPixelOperation.SourceCopy);
            return game.Foreground && game.Update() && bounds == game.Bounds;
        }

        public void Dispose()
        {
            if (Pixels != null) Pixels.Dispose();
            Pixels = null;
        }
    }
}
