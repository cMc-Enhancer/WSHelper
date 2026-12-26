using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows.Forms;

namespace WSHelper
{
    // Follow the foreground client without activating the overlay. Background
    // clients keep their normal stacking order relative to covering windows.
    // Only WSHelper windows are moved. Never change the game's owner or Z.
    internal abstract class WindowLayer : Form
    {
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd,uint relation);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,
            int x,int y,int w,int h,uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
        private const int Previous=3,NoActivate=16,NoZOrder=4,NoOwnerZOrder=512;
        // Out-of-context foreground notifications run on the registering UI
        // thread. Keep one callback alive for all panels and their resize grips.
        private const uint ForegroundEvent=3;
        private delegate void WinEventProc(IntPtr hook,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,
            WinEventProc callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        private static readonly WinEventProc foregroundCallback=ForegroundChanged;
        private static readonly List<WindowLayer> layers=new List<WindowLayer>();
        private static IntPtr foregroundHook;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            layers.Add(this);
            if(foregroundHook==IntPtr.Zero)
                foregroundHook=SetWinEventHook(ForegroundEvent,ForegroundEvent,IntPtr.Zero,foregroundCallback,0,0,0);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            layers.Remove(this);
            if(layers.Count==0 && foregroundHook!=IntPtr.Zero)
            {
                UnhookWinEvent(foregroundHook);
                foregroundHook=IntPtr.Zero;
            }
            base.OnHandleDestroyed(e);
        }

        private static void ForegroundChanged(IntPtr hook,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time)
        {
            if(hook!=foregroundHook || hook==IntPtr.Zero) return;
            // Rapid switches can queue stale HWNDs. Prioritize the current
            // foreground group before lowering other clients' panels.
            var current=CurrentForeground;
            var snapshot=layers.ToArray();
            foreach(var layer in snapshot) if(layer.Target==current) layer.Stack(current);
            foreach(var layer in snapshot) if(layer.Target!=current) layer.Stack(current);
        }

#if UI_TESTS
        private static IntPtr testForeground;
        internal static IntPtr TestForeground
        {
            set
            {
                testForeground=value;
                foregroundCallback(foregroundHook,ForegroundEvent,value,0,0,0,0);
            }
        }
        private static IntPtr CurrentForeground { get {return testForeground;} }
#else
        private static IntPtr CurrentForeground { get {return Native.GetForegroundWindow();} }
#endif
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
                if((GetWindowLong(above,-20)&8)==0 || (GetWindowLong(Target,-20)&8)!=0) after=above;
                return true;
            }
            return false;
        }

        private const uint StackFlags=1|2|NoActivate|NoOwnerZOrder;
        private const uint NoSendChanging=0x400;
        private static readonly IntPtr Topmost=new IntPtr(-1), NotTopmost=new IntPtr(-2);

        internal void Stack() { Stack(CurrentForeground); }

        private void Stack(IntPtr current)
        {
            if(!Visible || !IsHandleCreated || Target==IntPtr.Zero) return;
            bool foreground=Target==current;
            bool raised=(GetWindowLong(Handle,-20)&8)!=0;
            bool targetRaised=(GetWindowLong(Target,-20)&8)!=0;
            IntPtr after;
            // A normal HWND_TOP request can be kept behind the newly activated
            // game. Change bands explicitly, bypassing our normal insertion filter.
            if(foreground || targetRaised)
            {
                if(!raised)
                    SetWindowPos(Handle,Topmost,0,0,0,0,StackFlags|NoSendChanging);
                if(targetRaised && NeedsMove(out after))
                    SetWindowPos(Handle,after,0,0,0,0,StackFlags|NoSendChanging);
                return;
            }
            if(raised) SetWindowPos(Handle,NotTopmost,0,0,0,0,StackFlags|NoSendChanging);
            if(NeedsMove(out after))
                SetWindowPos(Handle,after,0,0,0,0,StackFlags);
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
