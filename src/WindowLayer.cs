using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    // Share the game's normal z-order band. Windows itself clips every
    // overlapping part, including the grip, against windows above the game.
    // Only WSHelper windows are moved. Never change the game's owner or Z.
    internal abstract class WindowLayer : Form
    {
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd,uint relation);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,
            int x,int y,int w,int h,uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
        private const int Previous=3,NoActivate=16,NoZOrder=4,NoOwnerZOrder=512;
        public IntPtr Target {get;protected set;}
        protected override bool ShowWithoutActivation {get{return true;}}

        internal static bool Available(Game game)
        {
            if(game==null || !game.Update() || game.Minimized || game.Bounds.Width<32 || game.Bounds.Height<32)
                return false;
            int cloaked;
            return DwmGetWindowAttribute(game.Handle,14,out cloaked,4)!=0 || cloaked==0;
        }

        private bool NeedsMove(out IntPtr after)
        {
            after=IntPtr.Zero;
            if(Target==IntPtr.Zero || !IsHandleCreated || !Native.IsWindowVisible(Target)) return false;
            // Leave our own contiguous group alone. Reordering every overlay
            // on every frame would race with the other panels on this client.
            IntPtr above=Target;
            for(int n=0;n<256;n++)
            {
                above=GetWindow(above,Previous);
                if(above==Handle) return false;
                if(above==IntPtr.Zero) return true;
                if(!Native.IsWindowVisible(above)) continue;
                var other=Form.FromHandle(above) as WindowLayer;
                if(other!=null && other.Target==Target) continue;
                // HWND_TOP keeps a normal window below the topmost band.
                if((GetWindowLong(above,-20)&8)==0) after=above;
                return true;
            }
            return false;
        }

        internal void Stack()
        {
            if(!Visible || !IsHandleCreated) return;
            IntPtr after;
            if(NeedsMove(out after))
                SetWindowPos(Handle,after,0,0,0,0,1|2|NoActivate|NoOwnerZOrder);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPos
        {
            public IntPtr Window,After;
            public int X,Y,Width,Height,Flags;
        }
        protected override void WndProc(ref Message m)
        {
            // Prevent even the first Show() or a mouse press from raising a
            // panel above an application that is covering the game.
            if(m.Msg==0x21) { m.Result=new IntPtr(3);return; } // WM_MOUSEACTIVATE
            if(m.Msg==0x46 && Target!=IntPtr.Zero && m.LParam!=IntPtr.Zero)
            {
                var pos=(WindowPos)Marshal.PtrToStructure(m.LParam,typeof(WindowPos));
                if((pos.Flags&NoZOrder)==0)
                {
                    IntPtr after;
                    if(NeedsMove(out after)) pos.After=after;
                    else pos.Flags|=NoZOrder;
                    pos.Flags|=NoActivate|NoOwnerZOrder;
                    Marshal.StructureToPtr(pos,m.LParam,false);
                }
            }
            base.WndProc(ref m);
        }
    }
}
