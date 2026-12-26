using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace WSHelper
{
    // Eager Win32 formats; no delayed rendering, clipboard history or cloud sync.
    internal sealed class LoginClipboard : IDisposable
    {
        [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
        [DllImport("user32.dll")] static extern bool CloseClipboard();
        [DllImport("user32.dll")] static extern bool EmptyClipboard();
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] static extern int CountClipboardFormats();
        [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr data);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);
        readonly IntPtr owner;
        string expected;
        bool cleared;

        public LoginClipboard(IntPtr form)
        {
            owner=form;
        }
        void Lock()
        {
            for(int i=0;i<30;i++)
            {
                if(OpenClipboard(owner)) return;
                Thread.Sleep(15);
            }
            throw new InvalidOperationException(expected!=null?"无法检查或清理剪贴板，请手动清空。":"剪贴板正忙，请稍后再试。");
        }
        static void Put(uint format,string value)
        {
            var h=GlobalAlloc(0x42,(UIntPtr)((value.Length+1)*2));
            if(h==IntPtr.Zero) throw new OutOfMemoryException();
            try
            {
                IntPtr p=GlobalLock(h);
                if(p==IntPtr.Zero) throw new InvalidOperationException("无法写入剪贴板。");
                try { for(int i=0;i<value.Length;i++) Marshal.WriteInt16(p,i*2,(short)value[i]); }
                finally { GlobalUnlock(h); }
                if(SetClipboardData(format,h)==IntPtr.Zero) throw new InvalidOperationException("无法写入剪贴板。");
                h=IntPtr.Zero;
            }
            finally { if(h!=IntPtr.Zero) GlobalFree(h); }
        }
        // Sequence numbers can change as Windows makes additional formats available.
        // Compare CF_UNICODETEXT while the clipboard is locked, without copying it to a string.
        internal static bool Matches(IntPtr text,ulong size,string value)
        {
            if(text==IntPtr.Zero || value==null || size<2UL*(ulong)(value.Length+1)) return false;
            for(int i=0;i<value.Length;i++)
                if(Marshal.ReadInt16(text,2*i)!=(short)value[i]) return false;
            return Marshal.ReadInt16(text,2*value.Length)==0;
        }
        bool OwnsText()
        {
            if(expected==null || GetClipboardOwner()!=owner) return false;
            var h=GetClipboardData(13);
            if(h==IntPtr.Zero) throw new InvalidOperationException("无法读取刚写入的剪贴板文本。");
            var p=GlobalLock(h);
            if(p==IntPtr.Zero) throw new InvalidOperationException("无法检查剪贴板文本。");
            try { return Matches(p,GlobalSize(h).ToUInt64(),expected); }
            finally { GlobalUnlock(h); }
        }
        public void Check()
        {
            Lock();
            try
            {
                if(!OwnsText()) throw new InvalidOperationException("剪贴板被其他程序接管或文本已变化。");
            }
            finally { CloseClipboard(); }
        }
        public void Copy(string value)
        {
            Write(value,true);
        }
        // Explicit copies remain available to the user after closing the editor.
        public static void CopyForUser(IntPtr form,string value)
        {
            using(var clipboard=new LoginClipboard(form)) clipboard.Write(value,false);
        }
        void Write(string value,bool temporary)
        {
            uint exclude=RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
            if(exclude==0) throw new InvalidOperationException("无法禁止剪贴板历史记录。");
            Lock();
            try
            {
                if(cleared && CountClipboardFormats()!=0)
                    throw new InvalidOperationException("检测到新复制内容，已保留并停止。");
                if(!EmptyClipboard()) throw new InvalidOperationException("无法清空剪贴板。");
                try { Put(exclude,"1"); Put(13,value); }
                catch { EmptyClipboard(); throw; }
                if(temporary) expected=value;
            }
            finally { CloseClipboard(); }
        }
        public void Clear()
        {
            if(expected==null) return;
            Lock();
            try
            {
                if(OwnsText())
                {
                    if(!EmptyClipboard()) throw new InvalidOperationException("请手动清空剪贴板。");
                    cleared=true;
                }
                else
                {
                    expected=null;
                    throw new InvalidOperationException("剪贴板内容已变化，已保留并停止。");
                }
                expected=null;
            }
            finally { CloseClipboard(); }
        }
        public void Dispose() { Clear(); }
    }
}
