using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    internal static class Program
    {
        internal static string ConfigDirectory = Application.StartupPath;
        internal static string LauncherPath;
#if TEST_NO_OCR || TEST_NO_CAPTURE
        private const string InstanceName=@"Local\WSHelper.StartupTest";
#else
        private const string InstanceName=@"Local\WSHelper.MagicClaw";
#endif
        [STAThread]
        public static void Main(string[] args)
        {
            if(args.Length>0 && args[0]==LoginSession.Argument)
            {
                Native.EnableDpi();
                Environment.ExitCode=LoginSession.Worker(args);
                return;
            }
            if(args.Length>0 && args[0]==NetworkSession.Argument)
            {
                Environment.ExitCode=NetworkSession.Worker(args);
                return;
            }
            if(args.Length>=2 && args[0]=="--launcher")
            {
                LauncherPath=args[1];
                ConfigDirectory=Path.GetDirectoryName(args[1]);
                args=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Skip(args,2));
            }
            int waitPid = 0;
            if(args.Length==2 && args[0]=="--wait") int.TryParse(args[1], out waitPid);
            if(waitPid>0)
            {
                try
                {
                    using(var previous=Process.GetProcessById(waitPid)) previous.WaitForExit(20000);
                }
                catch(ArgumentException) { }
            }
            Native.EnableDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            using (var mutex = new System.Threading.Mutex(true, InstanceName, out first))
            {
                if (!first)
                {
                    try
                    {
                        using (var show = System.Threading.EventWaitHandle.OpenExisting(Dashboard.ShowMenuEvent)) show.Set();
                    }
                    catch (System.Threading.WaitHandleCannotBeOpenedException)
                    {
                        MessageBox.Show("WSHelper 已在运行，请从任务栏打开。", "WSHelper");
                    }
                    return;
                }
                try { ProfileStore.Migrate(); }
                catch(Exception ex)
                {
                    MessageBox.Show("无法整理配置，请检查程序目录的写入权限后重试。\n"+ex.Message,"WSHelper · 配置迁移");
                    return;
                }
                StartupCheck.Run(null);
                int pid = 0;
                if (args.Length == 2 && args[0] == "--pid") int.TryParse(args[1], out pid);
                var dashboard = new Dashboard(pid);
                if (pid > 0 && dashboard.Monitoring) dashboard.WindowState = FormWindowState.Minimized;
                Application.Run(dashboard);
            }
        }
    }

    internal sealed partial class Dashboard : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int property, ref int value, int size);

        private readonly Stopwatch time = Stopwatch.StartNew();
        private readonly Timer tick = new Timer { Interval = 16 };
        internal const string ShowMenuEvent = @"Local\WSHelper.ShowMenu";
        private readonly System.Threading.EventWaitHandle showMenu = new System.Threading.EventWaitHandle(
            false, System.Threading.EventResetMode.AutoReset, ShowMenuEvent);
        private readonly Overlay hud = new Overlay();
        private readonly string settings = ProfileStore.Settings;
        private List<Game> games = new List<Game>();
        private Game selected;
        private Monitor monitor;
        public bool Monitoring { get { return monitor != null; } }
        private int position, hover = -1, offset;
        private bool locked;
        private string message;
        private long refreshAt, paintAt, hudAt;
        private int rowLimit=5;
        private int Rows {get {return games.Count==0?2:Math.Min(rowLimit,games.Count);}}
        private int GameOffset {get {return page==Page.Login?loginOffset:page==Page.Tomb?tombOffset:page==Page.Network?networkOffset:page==Page.Player?playerOffset:StatusPage?StatusOffset:page==Page.Chat?chatOffset:offset;}}
        private static void DrawPageNotice(Graphics g,string message)
        {
            Theme.Box(g,new Rectangle(22,65,384,36),Color.FromArgb(65,47,27),Color.FromArgb(128,88,40),8);
            Theme.Text(g,message,22,65,384,36,15,Theme.Amber,true,true);
        }

        private int ListTop { get { return (page==Page.Chat || page==Page.Login)?140:99; } }
        private int OptionsY { get { return ListTop + 5 + Rows * 60; } }
        private Rectangle refresh { get { return new Rectangle(331,ListTop-36,75,30); } }
        private Rectangle Toggle { get { return new Rectangle(22, OptionsY + 110, monitor==null?100:142, 43); } }
        private Rectangle Minimize { get { return new Rectangle(monitor==null?214:174, OptionsY + 110, monitor==null?78:116, 43); } }
        private Rectangle Row(int i) { return new Rectangle(22, ListTop + i * 60, 384, 53); }

        public Dashboard(int pid)
        {
            AutoScaleMode = AutoScaleMode.None;
            AutoScaleDimensions = new SizeF(96, 96);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            BackColor = Theme.Base;
            Text = "WSHelper v" + Release.Number;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            LoadGames();
            long previous = 0;
            int previousPid = 0;
            try
            {
                if (File.Exists(settings))
                {
                    string[] lines = ProfileStore.Read(settings,"Timer");
                    if (lines.Length >= 4)
                    {
                        int.TryParse(lines[0], out previousPid);
                        long.TryParse(lines[1], out previous);
                        RestoreTimerLayout(lines);
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            var target = games.Find(g => pid > 0 ? g.Pid == pid : g.Pid == previousPid && g.Handle.ToInt64() == previous);
            if (target != null)
            {
                selected = target;
                offset = Math.Max(0, games.IndexOf(target) - Rows + 1);
                if (pid > 0) Start();
            }
            else if (games.Count > 0) selected = games[0];
            InitChat();
            InitNetwork();
            InitTomb();
            if(monitor!=null) buffs=buffSessions.Find(s=>s.Game.Same(selected));
            if(selected!=null && PlayerCount==0) player=players.Find(s=>s.Game.Same(selected));
            hud.ScaleChanged += delegate(bool save) { if (save) Save(); Invalidate(); };
            hud.PositionSaved += delegate { position = Overlay.Free; Save(); Invalidate(); };
            tick.Tick += Tick;
            tick.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }

        private void Save()
        {
            try
            {
                string key=selected==null?null:selected.Binding.Id;
                var lines=new[] {
                    selected == null || key!=null ? "0" : selected.Pid.ToString(),
                    selected == null || key!=null ? "0" : selected.Handle.ToInt64().ToString(),
                    position.ToString(), monitor==null?"0":"1", hud.Percent.ToString(), locked ? "1" : "0",
                    hud.CustomPosition.HasValue ? hud.CustomPosition.Value.X.ToString() : "",
                    hud.CustomPosition.HasValue ? hud.CustomPosition.Value.Y.ToString() : "", hud.OffsetX, hud.OffsetY,key??"" };
                ProfileStore.Write(settings,"Timer",lines);
                if(key!=null) ProfileStore.Write(selected.ProfileFile,"Timer",lines);
            }
            catch (IOException) { message="无法保存计时配置"; }
            catch (UnauthorizedAccessException) { message="配置目录不可写"; }
        }

        private void LoadGames()
        {
            var previousGames=games;
            games = Game.Find();
            foreach(var g in games)
            {
                var old=previousGames.Find(t=>t.Same(g));
                if(old!=null) g.Binding=old.Binding;
            }
            int height=Screen.FromControl(this).WorkingArea.Height;
            int controls=PageControls;
            rowLimit=Math.Max(1,Math.Min(5,(height-ListTop-5-controls-48)/60));
            RefreshPlayers();
            RefreshBuffs();
            RefreshChatSelection();
            RefreshNetworkSelection();
            RefreshTomb();
            RefreshLoginSelection();
            FitPage();
            offset = Math.Max(0, Math.Min(games.Count - Rows, offset));
            if (selected != null)
            {
                selected = games.Find(g => g.Same(selected));
                if (selected == null)
                {
                    if(page==Page.Timer) previewing=false;
                    Stop(false);
                    message = "原窗口已关闭，请重新选择。";
                }
            }
            if (selected == null && games.Count == 1) selected = games[0];
            refreshAt = time.ElapsedMilliseconds + 3000;
            Invalidate();
        }

        private void Start()
        {
            if (selected == null || !selected.Update()) { LoadGames(); return; }
            if (monitor != null) monitor.Dispose();
            message = null;
            if(page==Page.Timer) previewing=false;
            monitor = new Monitor(selected);
            hudAt = 0;
            Save();
            Invalidate();
        }

        private void Stop(bool persist=true)
        {
            if (monitor != null) monitor.Dispose();
            monitor = null;
            hud.Hide();
            if(persist) Save();
            Invalidate();
        }

        private void Tick(object sender, EventArgs e)
        {
            if (showMenu.WaitOne(0))
            {
                WindowState = FormWindowState.Normal;
                Navigate(Page.Home);
                Activate();
            }
            long now = time.ElapsedMilliseconds;
            UpdateTick(now);
            if(dragSource>=0) TickLoginDrag(now);
            if (now >= refreshAt) LoadGames();
#if !UI_TESTS && !TEST_NO_OCR && !TEST_NO_CAPTURE
            CheckCharacters(now);
#endif
            TickNetwork();
            TickTomb(now);
            TickChat(now);
            TickBuffs(now);
            bool locating=false;
            foreach(var s in players)
                if(s.Enabled) {s.Step(now);locating|=s.Feed!=null;}
            if (monitor != null)
            {
                if (!monitor.Game.Update())
                {
                    Stop(false);
                    message = "原窗口已关闭，请重新选择。";
                    LoadGames();
                    return;
                }
                monitor.Step(now);
            }
            if (now >= hudAt) UpdateOverlay(now);
            if (now >= paintAt && WindowState != FormWindowState.Minimized)
            {
                Invalidate();
                paintAt = now + 250;
            }
            tick.Interval = locating || tombFeed!=null ? 15 : monitor == null ? (alert.Visible || hud.Visible || watch != null || buffSessions.Exists(s=>s.Feed!=null) ? 55 : 200) : monitor.Timer.Active ? 15 : 40;
        }

        private int HitTest(Point p)
        {
            if (page == Page.Home)
            {
                if (TimerTile.Contains(p)) return 30;
                if (ChatTile.Contains(p)) return 37;
                if (BuffTile.Contains(p)) return 38;
                if (PlayerTile.Contains(p)) return 39;
                if (CooldownTile.Contains(p)) return 40;
                if (TombTile.Contains(p)) return 42;
                if (LoginTile.Contains(p)) return 44;
                if (NetworkTile.Contains(p)) return 41;
                if (HistoryButton.Contains(p)) return 45;
                if (UpdateButton.Contains(p)) return 43;
                return -1;
            }
            if (Back.Contains(p)) return 32;
            if (page == Page.History) return HitHistory(p);
            if (page == Page.Login) return HitLogin(p);
            if (page == Page.Tomb) return HitTomb(p);
            if (page == Page.Network) return HitNetwork(p);
            if (page == Page.Chat) return HitChat(p);
            if (StatusPage) return HitBuffs(p);
            if (page == Page.Player) return HitPlayer(p);
            if (monitor==null && TimerPreview.Contains(p)) return 31;
            if (TimerLock.Contains(p)) return 35;
            if (refresh.Contains(p)) return 10;
            if (Toggle.Contains(p) && selected != null) return 12;
            if (Minimize.Contains(p)) return 13;
            for (int i = 0; i < Rows && i + offset < games.Count; i++) if (Row(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            gripGesture=page==Page.Login && e.Button==MouseButtons.Left && BeginLoginDrag(e.Location);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(dragSource>=0) { EndLoginDrag(e.Location); return; }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(dragSource>=0 && !Capture) CancelLoginDrag();
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(dragSource>=0) { MoveLoginDrag(e.Location); return; }
            int next = HitTest(e.Location);
            if (next == hover) return;
            hover = next;
            Cursor = hover == -1 ? Cursors.Default : page==Page.Login && hover>=730 ? Cursors.SizeNS : Cursors.Hand;
            Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(page==Page.History) { ScrollHistory(-Math.Sign(e.Delta)*62); return; }
            if(StatusPage) {WheelBuffs(e);return;}
            if(page==Page.Login && e.Y>=OptionsY && loginProfiles!=null && loginProfiles.Count>LoginRows)
            {
                ScrollProfiles(-Math.Sign(e.Delta));
                if(dragSource>=0) MoveLoginDrag(e.Location);
                return;
            }
            if(page==Page.Tomb || page==Page.Network || page==Page.Login)
            {
                int next=Math.Max(0,Math.Min(games.Count-Rows,GameOffset-Math.Sign(e.Delta)));
                if(page==Page.Login) loginOffset=next;
                else if(page==Page.Tomb) tombOffset=next;
                else networkOffset=next;
                Invalidate();
                return;
            }
            if(page==Page.Player)
            {
                playerOffset=Math.Max(0,Math.Min(games.Count-Rows,playerOffset-Math.Sign(e.Delta)));
                Invalidate();
                return;
            }
            if (page==Page.Chat)
            {
                chatOffset=Math.Max(0,Math.Min(games.Count-Rows,chatOffset-Math.Sign(e.Delta)));
                Invalidate();
                return;
            }
            if (page != Page.Timer) return;
            offset = Math.Max(0, Math.Min(games.Count - Rows, offset - Math.Sign(e.Delta)));
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if(gripGesture || dragSource>=0) return;
            if(e.Button==MouseButtons.Right && (StatusPage || page==Page.Player || page==Page.Timer || page==Page.Chat))
            {
                for(int i=0;i<Rows && i+GameOffset<games.Count;i++)
                    if(Row(i).Contains(e.Location)) {ChooseProfile(games[i+GameOffset]);return;}
            }
            if (e.Button != MouseButtons.Left) return;
            int what = HitTest(e.Location);
            if (what == 30) { Navigate(Page.Timer); return; }
            if (what == 37) { Navigate(Page.Chat); return; }
            if (what == 38) { Navigate(Page.Buffs); return; }
            if (page==Page.Home && what==45) { ShowHistory();return; }
            if (what == 43) { ClickUpdate(); return; }
            if (page == Page.Home && what == 42) { Navigate(Page.Tomb); return; }
            if (page == Page.Home && what == 44) { ShowLogin(); return; }
            if (page == Page.Home && what == 41) { Navigate(Page.Network); return; }
            if (page == Page.Home && what == 40) { Navigate(Page.Cooldowns); return; }
            if (what == 39) { Navigate(Page.Player); return; }
            if (what == 32) { GoBack(); return; }
            if (page == Page.History) { ClickHistory(what);return; }
            if (page == Page.Login) { ClickLogin(what);return; }
            if (page == Page.Tomb) { ClickTomb(what);return; }
            if (page == Page.Network) { ClickNetwork(what);return; }
            if (page == Page.Chat) { ClickChat(what); return; }
            if (StatusPage) { ClickBuffs(what); return; }
            if (page == Page.Player) { ClickPlayer(what); return; }
            if (what==31)
            {
                if(selected==null) message="请先选择游戏窗口";
                else { previewing=!previewing; message=null; UpdateOverlay(time.ElapsedMilliseconds); }
            }
            if (what == 35) { locked = !locked; Save(); UpdateOverlay(time.ElapsedMilliseconds); }
            if (what >= 0 && what < Rows)
            {
                if(!games[offset+what].Same(selected)) { previewing=false; hudAt=0; }
                selected = games[offset + what];
                LoadTimerProfile(selected);
                message = null;
                if (monitor != null && !monitor.Game.Same(selected)) Start();
                else Save();
            }
            if (what == 10) LoadGames();
            if (what == 12) { if (monitor == null) Start(); else Stop(); }
            if (what == 13) WindowState = FormWindowState.Minimized;
            Invalidate();
        }

        private void Button(Graphics g, Rectangle r, string label, int id, bool active, bool primary = false)
        {
            var fill = active ? Color.FromArgb(27, 58, 56) : hover == id ? Theme.Border : Theme.Panel;
            if (primary) fill = hover == id ? Color.FromArgb(117, 239, 204) : Theme.Mint;
            Theme.Box(g, r, fill, primary || active ? Theme.Mint : hover == id ? Theme.Muted : Theme.Border, 8);
            Theme.Text(g, label, r.X, r.Y, r.Width, r.Height, primary ? 15 : 13,
                primary ? Theme.Base : active ? Theme.Mint : Theme.Ink, primary || active, true);
        }

        private void DrawGame(Graphics g, int i)
        {
            Game game = games[i + GameOffset];
            bool chosen = page==Page.Login ? game.Same(loginSelection) : page==Page.Tomb ? game.Same(tombGame) : page==Page.Network ? game.Same(networkSelection) : page==Page.Player ? player!=null && game.Same(player.Game) :
                StatusPage ? StatusSession!=null && game.Same(StatusSession.Game) : game.Same(page==Page.Chat?chatSelection:selected);
            Rectangle r = Row(i), b = game.Bounds;
            Color accent = chosen ? Theme.Mint : Theme.Muted;
            var fill = chosen ? Color.FromArgb(25, 51, 50) : Theme.Panel;
            Theme.Box(g, r, fill, chosen ? Theme.Mint : i == hover ? Theme.Muted : Theme.Border, 9);
            using (var pen = new Pen(accent, 1.6f))
            {
                g.DrawRectangle(pen, r.X + 15, r.Y + 17, 23, 16);
                g.DrawLine(pen, r.X + 15, r.Y + 21, r.X + 38, r.Y + 21);
                g.DrawEllipse(pen, r.Right - 32, r.Y + 20, 13, 13);
                if (chosen) using (var brush = new SolidBrush(accent)) g.FillEllipse(brush, r.Right - 29, r.Y + 23, 7, 7);
            }
            var screen = Screen.FromRectangle(b);
            string label = game.Minimized ? "已最小化" : (screen.Primary ? "主屏" : "副屏") + " · " +
                (b.Top + b.Height / 2 < screen.Bounds.Top + screen.Bounds.Height / 2 ? "上方" : "下方");
            Theme.Text(g, label, r.X + 53, r.Y + 4, 117, 23, 14, Theme.Ink, true);
            Theme.Text(g, "PID  " + game.Pid, r.X + 53, r.Y + 25, 120, 21, 13, Theme.Muted, false, false, "Segoe UI");
            if(page==Page.Player && players.Exists(s=>s.Game.Same(game) && s.Enabled) ||
               StatusPage && buffSessions.Exists(s=>s.Game.Same(game) && (page==Page.Buffs?s.Enabled:s.CooldownEnabled)))
                Theme.Text(g,"已开启",r.X+290,r.Y+4,64,23,12,Theme.Mint,true,true);
            if (!game.Minimized)
            {
                Theme.Text(g, b.Width + " × " + b.Height, r.X + 195, r.Y + 4, 140, 23, 14, Theme.Ink, false, false, "Segoe UI");
                Theme.Text(g, game.Binding.Label??"等待读取角色名", r.X + 195, r.Y + 25, 145, 21, 12, Theme.Muted);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (page == Page.Home) { PaintHome(g); return; }
            DrawBack(g);
            if (page == Page.Buffs) { PaintBuffs(g);return; }
            if (page == Page.Cooldowns) { PaintCooldowns(g);return; }
            if (page == Page.Player) { PaintPlayer(g);return; }
            if (page == Page.History) { PaintHistory(g);return; }
            if (page == Page.Login) { PaintLogin(g);return; }
            if (page == Page.Tomb) { PaintTomb(g);return; }
            if (page == Page.Network) { PaintNetwork(g);return; }
            if (page == Page.Chat) DrawChatHeader(g);
            else DrawTimerHeader(g);
            DrawGameList(g);
            if (page == Page.Chat) PaintChat(g);
            else DrawTimerControls(g);
        }

        private void DrawTimerHeader(Graphics g)
        {
            var timer = monitor == null ? null : monitor.Timer;
            Theme.Text(g, "吃经验计时器", 68, 21, 195, 35, 22, Theme.Ink, true);
            string state = timer == null ? "未启动" : monitor.Failed ? "画面异常" :
                timer.Active ? "前台监测" : "等待切入";
            Color color = timer == null ? Theme.Muted : monitor.Failed ? Theme.Amber : Theme.Mint;
            using (var dot = new SolidBrush(color)) g.FillEllipse(dot, 318, 32, 8, 8);
            Theme.Text(g, state, 337, 23, 78, 25, 14, color, true);
        }

        private int HitGameList(Point p)
        {
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && i+GameOffset<games.Count;i++) if(Row(i).Contains(p)) return i;
            return -1;
        }

        private void DrawGameList(Graphics g)
        {
            string title = "游戏窗口   " + games.Count + (games.Count > Rows ? "  ·  滚轮查看更多" :
                page==Page.Network || page==Page.Tomb || page==Page.Login ? "  ·  单选" : "  ·  右键管理角色配置");
            Theme.Text(g, title, 22, ListTop-35, 270, 29, 14, Theme.Ink, true);
            Theme.Text(g, "刷新列表", refresh.X, refresh.Y, refresh.Width, refresh.Height, 13,
                hover == 10 ? Theme.Ink : Theme.Mint, false, true);
            if (games.Count == 0)
            {
                Theme.Box(g, new Rectangle(22, ListTop, 384, 113), Theme.Panel, Theme.Border, 10);
                Theme.Text(g, "未找到 wms.bin 窗口", 22, ListTop+24, 384, 36, 16, Theme.Ink, true, true);
                Theme.Text(g, "启动游戏后会自动刷新", 22, ListTop+61, 384, 26, 13, Theme.Muted, false, true);
            }
            int start = GameOffset;
            for (int i = 0; i < Rows && i + start < games.Count; i++) DrawGame(g, i);
        }

        private void DrawTimerControls(Graphics g)
        {
            var timer = monitor == null ? null : monitor.Timer;
            int y = OptionsY;
            if(monitor==null) DrawPreview(g,TimerPreview,31);
            Button(g, TimerLock, locked ? "解除锁定" : "锁定并穿透", 35, locked);
            Theme.Text(g, "优先识别新血条", 22, y+17, 120, 36, 14, Theme.Ink, true);
            Theme.Text(g, "辅助判定需同时满足扣蓝和新伤害数字", 147, y+17, 259, 36, 12, Theme.Mint);
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 22, y + 59, 406, y + 59);
            string info = message ?? (selected == null ? "选择一个游戏窗口开始。" : "前台检测新血条，切走后继续倒数。");
            if (monitor != null)
            {
                info = monitor.Failed ? "采集失败，请检查窗口是否可见。" :
                    timer.LastHit >= 0 ? "上次命中  " + monitor.LastEvent + "     已计时 " + timer.Hits + " 次" :
                    timer.Active ? "等待新血条或扣蓝并出现伤害数字。" : "请切到选中的游戏窗口，切走后继续倒数。";
            }
            Theme.Text(g, info, 22, y + 65, 388, 37, 13, Theme.Muted);
            Button(g, Toggle, monitor == null ? "开始监测" : "停止监测", 12, false, monitor == null && selected != null);
            Button(g, Minimize, "最小化", 13, false, monitor != null);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            loginSession.Dispose();
            updateRequest++;
            tick.Dispose();
            StopNetwork();
            StopTomb();
            foreach(var session in players) session.Dispose();
            foreach(var session in buffSessions) session.Dispose();
            if (watch!=null) watch.Dispose();
            alert.Dispose();
            showMenu.Dispose();
            if (monitor != null) monitor.Dispose();
            hud.Dispose();
            base.OnFormClosed(e);
        }
    }
}
