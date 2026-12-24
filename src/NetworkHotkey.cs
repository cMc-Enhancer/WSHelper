using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    // WM_HOTKEY is delivered by Windows. No keyboard hook or polling.
    internal sealed class NetworkHotkey : IDisposable
    {
        internal const int MessageId=0x0312;
        private const uint NoRepeat=0x4000;
        private const int IdBase=0x4120;
        private IntPtr window;
        private int id=IdBase;
#if UI_TESTS
        internal int TestId {get{return id;}}
#endif
        internal Keys Combo { get; private set; }
        public bool Registered {get{return window!=IntPtr.Zero;}}

        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool UnregisterHotKey(IntPtr window,int id);

        internal static uint Modifiers(Keys combo)
        {
            return ((combo&Keys.Control)!=0?2u:0u) | ((combo&Keys.Shift)!=0?4u:0u) |
                ((combo&Keys.Alt)!=0?1u:0u);
        }
        internal static bool OnlyModifier(Keys code)
        {
            return code==Keys.ControlKey || code==Keys.ShiftKey || code==Keys.Menu ||
                code==Keys.LControlKey || code==Keys.RControlKey || code==Keys.LShiftKey ||
                code==Keys.RShiftKey || code==Keys.LMenu || code==Keys.RMenu;
        }
        internal static string Validation(Keys combo)
        {
            var key=combo&Keys.KeyCode;
            if(combo==Keys.None) return "请先录入快捷键";
            if((combo&~(Keys.KeyCode | Keys.Control | Keys.Shift | Keys.Alt))!=0 ||
               key<Keys.Back || (int)key>=0xff || !Enum.IsDefined(typeof(Keys),key) ||
               OnlyModifier(key) || key==Keys.LWin || key==Keys.RWin || key==Keys.Escape)
                return "请换用普通按键或组合键";
            if(key==Keys.F12) return "Windows 保留 F12，请换一个按键";
            if(combo==(Keys.Alt|Keys.F4) || combo==(Keys.Alt|Keys.Tab) ||
               combo==(Keys.Alt|Keys.Control|Keys.Delete))
                return "这是系统快捷键，请换一组";
            return null;
        }
        internal static string Label(Keys combo)
        {
            if(combo==Keys.None) return "点击录入快捷键";
            var key=combo&Keys.KeyCode;
            string name=key>=Keys.D0 && key<=Keys.D9?((int)(key-Keys.D0)).ToString():
                key==Keys.Space?"空格":key==Keys.Return?"回车":key.ToString();
            return ((combo&Keys.Control)==0?"":"Ctrl + ")+((combo&Keys.Alt)==0?"":"Alt + ")+
                ((combo&Keys.Shift)==0?"":"Shift + ")+name;
        }
        public string Register(IntPtr hwnd,Keys combo)
        {
            var error=Validation(combo);
            if(error!=null) return error;
            if(Registered) return "请先停用原快捷键";
            id=IdBase+((id-IdBase+1)&1023);
            if(!RegisterHotKey(hwnd,id,Modifiers(combo)|NoRepeat,(uint)(combo&Keys.KeyCode)))
            {
                int code=Marshal.GetLastWin32Error();
                return code==1409?"快捷键已被占用，请重新录入":"注册快捷键失败，Windows 错误 "+code;
            }
            window=hwnd;
            Combo=combo;
            return null;
        }
        internal bool Matches(Message m)
        {
            if(!Registered || m.Msg!=MessageId || m.HWnd!=window || m.WParam.ToInt64()!=id) return false;
            long value=m.LParam.ToInt64();
            return (value&0xffff)==Modifiers(Combo) && ((value>>16)&0xffff)==(int)(Combo&Keys.KeyCode);
        }
        public void Dispose()
        {
            if(Registered) UnregisterHotKey(window,id);
            window=IntPtr.Zero;
            Combo=Keys.None;
        }
    }
}
