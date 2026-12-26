using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WSHelper
{
    internal interface ILoginFields
    {
        void SelectField(Point field);
        void ClearField(Point field);
        int Ink(Point field);
        void Paste(string value);
        void Click(Point p);
    }

    internal sealed class LoginInput : ILoginFields
    {
        // INPUT is 40 bytes on the x64 build. KEYBDINPUT and MOUSEINPUT share the union.
        [StructLayout(LayoutKind.Explicit,Size=40)]
        struct Input
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public int dx;
            [FieldOffset(12)] public int dy;
            [FieldOffset(8)] public ushort key;
            [FieldOffset(10)] public ushort scan;
            [FieldOffset(12)] public uint keyFlags;
            [FieldOffset(20)] public uint mouseFlags;
        }
        [DllImport("user32.dll")] static extern uint SendInput(uint n,Input[] inputs,int size);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code,uint mapType);

        readonly Game game;
        readonly Rectangle bounds;
        readonly Bitmap panel=new Bitmap(LoginVision.Panel.Width,LoginVision.Panel.Height,
            System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        readonly LoginClipboard clipboard;
        Point cursor;
        Point selectedField;
        int[] emptyPassword,filledAccount;
        bool passwordWasBlank;
        int accountInk;
        static readonly Point account=LoginVision.Account,password=LoginVision.Password;

        public LoginInput(Game target,IntPtr owner)
        {
            game=target;
            bounds=target.Bounds;
            clipboard=new LoginClipboard(owner);
        }
        static void Require(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }
        Point At(Point p) { return new Point(bounds.X+p.X,bounds.Y+p.Y); }
        void Guard(bool holdingCtrl=false)
        {
            Require(game.Foreground && game.Update() && game.Bounds==bounds &&
                WindowFromPoint(At(account))==game.Handle && WindowFromPoint(At(password))==game.Handle &&
                WindowFromPoint(At(LoginVision.Connect))==game.Handle,"游戏窗口失焦、被遮挡或位置改变，已停止。");
            Require(Cursor.Position==cursor,"检测到鼠标移动，已停止登录。");
            foreach(int vk in new[]{1,2,16,18,27,91,92})
                Require(GetAsyncKeyState(vk)>=0,"检测到按键或鼠标操作，已停止。");
            Require((GetAsyncKeyState(17)<0)==holdingCtrl,
                holdingCtrl?"未检测到 Ctrl 按下，已停止。":"Ctrl 尚未松开，已停止。");
        }
        void Read()
        {
            Require(CapturePanel(),
                "未识别到登录页。请使用 1280 × 720 游戏画面并露出登录框。");
        }
        bool CapturePanel()
        {
            Guard();
            if(bounds.Size!=new Size(1280,720)) return false;
            using(var g=Graphics.FromImage(panel))
                g.CopyFromScreen(At(LoginVision.Panel.Location),Point.Empty,panel.Size,CopyPixelOperation.SourceCopy);
            Guard();
            return LoginVision.Matches(panel);
        }
        public int Ink(Point field)
        {
            if(field==password && emptyPassword!=null)
                return LoginVision.ChangedColumns(emptyPassword,LoginVision.Sample(panel,password));
            if(field==account && filledAccount!=null)
            {
                return LoginVision.SameAccount(filledAccount,LoginVision.Sample(panel,account)) ? accountInk : 0;
            }
            return LoginVision.Ink(panel,field);
        }
        void Send(params Input[] inputs)
        {
            Guard();
            Emit(inputs);
        }
        static void Emit(params Input[] inputs)
        {
            Require(SendInput((uint)inputs.Length,inputs,40)==inputs.Length,
                "Windows 未能发送输入，请检查游戏与助手的运行权限。");
        }
        // Some clients sample key state once per frame. Keep Ctrl held while V
        // is pressed, and always release our keys even if focus changes.
        internal static void PasteChord(Action<Keys,bool> sendKey,Action<int> delay)
        {
            sendKey(Keys.ControlKey,false);
            try
            {
                delay(60);
                sendKey(Keys.V,false);
                try { delay(60); }
                finally { sendKey(Keys.V,true); }
                delay(40);
            }
            finally { sendKey(Keys.ControlKey,true); }
        }
        void PasteKey(Keys key,bool up)
        {
            if(!up)
            {
                clipboard.Check();
                Guard(key==Keys.V);
                Require(GetAsyncKeyState((int)Keys.V)>=0,"V 键尚未松开，已停止。");
            }
            Emit(Key(key,up));
        }
        static Input Key(Keys k,bool up)
        {
            return new Input{type=1,key=(ushort)k,scan=(ushort)MapVirtualKey((uint)k,0),
                keyFlags=(up?2u:0u) | (k==Keys.Delete || k==Keys.End?1u:0u)};
        }
        internal static Point Absolute(Point p,Rectangle desktop)
        {
            Require(desktop.Contains(p),"目标位置不在可见桌面内。");
            return new Point((int)(((long)(p.X-desktop.Left)*65536+32768)/desktop.Width),
                             (int)(((long)(p.Y-desktop.Top)*65536+32768)/desktop.Height));
        }
        void Move(Point p)
        {
            Point dest=At(p);
            Point pos=Absolute(dest,SystemInformation.VirtualScreen);
            // MOVE | VIRTUALDESK | ABSOLUTE. The virtual origin may be negative.
            Send(new Input{dx=pos.X,dy=pos.Y,mouseFlags=0xC001});
            cursor=dest;
            Thread.Sleep(35);
            for(int i=0;i<8 && Cursor.Position!=dest;i++) Thread.Sleep(10);
            Require(Cursor.Position==dest,"鼠标未到达目标，请检查屏幕缩放或鼠标锁定。");
            Guard();
        }
        public void Click(Point p)
        {
            if(p==LoginVision.Connect) stage="点击连接";
            Read();
            Move(p);
            Send(new Input{mouseFlags=2});
            try { Thread.Sleep(60); }
            finally { Emit(new Input{mouseFlags=4}); }
        }
        void Tap(Keys key)
        {
            Send(Key(key,false));
            try { Thread.Sleep(55); }
            finally { Emit(Key(key,true)); }
            Thread.Sleep(45);
        }
        public void SelectField(Point p)
        {
            selectedField=p;
            stage=p==account?"选中账号框":"选中密码框";
            if(p==account)
            {
                Click(p);
                Move(new Point(610,310)); // Keep the game cursor out of the pixel checks.
                Read();
            }
            else
            {
                passwordWasBlank=LoginVision.BlankPassword(panel);
                Tap(Keys.Tab);
                Read();
                // Focus changes can hide the caret and scroll the account text.
                // Establish the unfocused reference before sending any erase key.
                accountInk=Ink(account);
                filledAccount=LoginVision.Sample(panel,account);
            }
        }
        public void ClearField(Point p)
        {
            stage=p==account?"清空账号":"清空密码";
            if(p==password && passwordWasBlank && Ink(password)<=2)
            {
                // A missed Tab would leave the caret after the account. A single
                // Backspace makes that failure visible before exposing the password.
                Tap(Keys.Back);
                Read();
                Require(Ink(account)>2,"Tab 切换失败，未输入密码。");
                Require(Ink(password)<=2,"密码框仍有内容，已停止。");
            }
            else Erase(()=>Ink(p),(key,up)=>{
                if(up) Emit(Key(key,true));
                else Send(Key(key,false));
            },()=>{
                Thread.Sleep(50);
                Read();
            },p==password);
            if(p==password) emptyPassword=LoginVision.Sample(panel,password);
        }
        internal static void Erase(Func<int> ink,Action<Keys,bool> send,Action refresh,bool masked=false)
        {
            if(!masked && ink()<=2)
            {
                refresh();
                if(ink()<=2) return;
            }
            // A click can land in the middle of a saved account.
            send(Keys.End,false);
            try { refresh(); }
            finally { send(Keys.End,true); }
            refresh();
            foreach(Keys key in new[]{Keys.Back,Keys.Delete})
            {
                bool holdMinimum=masked && key==Keys.Back;
                if(!holdMinimum && ink()<=2) break;
                send(key,false);
                try
                {
                    // Keep the key down. Supply repeat events for clients that
                    // only consume WM_KEYDOWN, without an intervening key-up.
                    for(int frame=0;frame<32;frame++)
                    {
                        refresh();
                        if((!holdMinimum || frame>=8) && ink()<=2) break;
                        if(frame>=5 && frame<31) send(key,false);
                    }
                }
                finally { send(key,true); }
                refresh();
            }
            if(masked)
            {
                // A single remaining mask can be as narrow as the caret.
                // Start from the end even when the field initially looks empty.
                for(int i=0;i<2;i++)
                {
                    send(Keys.Back,false);
                    try { refresh(); }
                    finally { send(Keys.Back,true); }
                    refresh();
                }
            }
            refresh();
            Require(ink()<=2,"未能清空，已停止。");
        }
        public void Paste(string value)
        {
            stage=selectedField==account?"粘贴账号":"粘贴密码";
            Read();
            if(selectedField==password) Require(Ink(account)>2,"账号发生变化，未输入密码。");
            clipboard.Copy(value);
            try
            {
                PasteChord(PasteKey,Thread.Sleep);
                // Wait for the client to paint the pasted value. Never paste twice.
                int previous=0;
                for(int i=0;i<30;i++)
                {
                    Thread.Sleep(35);
                    Read();
                    int current=Ink(selectedField);
                    if(previous>2 && current>2 && Math.Abs(previous-current)<=2) break;
                    previous=current;
                }
                clipboard.Check();
            }
            finally { clipboard.Clear(); }
            Read();
        }
        public void Run(LoginProfile profile)
        {
            using(panel)
            using(clipboard)
            {
                Require(Game.Find().Exists(g=>g.Same(game)) && !game.Minimized,"请先还原游戏窗口并重新选择。");
                SetForegroundWindow(game.Handle);
                for(int i=0;i<50 && !game.Foreground;i++) Thread.Sleep(20);
                Require(game.Foreground,"无法激活所选窗口，请还原游戏后重试。");
                cursor=Cursor.Position;
                Guard();
                try
                {
                    if(LoginVision.Panel.Contains(cursor.X-bounds.X,cursor.Y-bounds.Y)) Move(new Point(610,310));
                    for(int i=0;i<15 && !CapturePanel();i++) Thread.Sleep(25);
                    Fill(this,profile);
                }
                catch(InvalidOperationException error)
                {
                    throw new InvalidOperationException(stage+" · "+error.Message,error);
                }
            }
        }

        string stage="定位登录页";
        internal static void Fill(ILoginFields fields,LoginProfile profile)
        {
            fields.SelectField(account);
            fields.ClearField(account);
            var values=profile.Open();
            try
            {
                fields.Paste(values[0]);
                Require(fields.Ink(account)>2,"Ctrl+V 后账号框仍为空，未输入密码。");
                fields.SelectField(password);
                int before=fields.Ink(account);
                Require(before>2,"切换后未检测到账号，已停止。");
                fields.ClearField(password);
                Require(Math.Abs(fields.Ink(account)-before)<=2,"清空密码时账号变化，已停止。");
                fields.Paste(values[1]);
                int width=fields.Ink(password);
                Require(width>2 && Math.Abs(fields.Ink(account)-before)<=2,"输入框内容异常，未连接。");
                // Conservative visual lower bound, capped for horizontally scrolling fields.
                Require(width>=2*Math.Min(values[1].Length,12),"密码遮罩过短，未连接。");
                fields.Click(LoginVision.Connect);
            }
            finally { Array.Clear(values,0,values.Length); }
        }
    }
}
