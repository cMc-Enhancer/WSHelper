using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private enum Page { Home, Timer, TimerOverlay, Chat, Buffs, Player, Cooldowns, Network, Tomb }
        private Page page;
        private bool sliding;
        private static readonly Rectangle TimerTile = new Rectangle(22, 79, 384, 66);
        private static readonly Rectangle ChatTile = new Rectangle(22, TimerTile.Bottom + 10, 384, 66);
        private static readonly Rectangle BuffTile = new Rectangle(22, ChatTile.Bottom + 10, 384, 66);
        private static readonly Rectangle PlayerTile = new Rectangle(22, BuffTile.Bottom + 10, 384, 66);
        private static readonly Rectangle CooldownTile = new Rectangle(22, PlayerTile.Bottom + 10, 384, 66);
        private static readonly Rectangle NetworkTile = new Rectangle(22, CooldownTile.Bottom + 10, 384, 66);
        private static readonly Rectangle TombTile = new Rectangle(22, NetworkTile.Bottom + 10, 384, 66);
        private int PageControls {get {return StatusPage ? 409 : page==Page.Chat ? ChatHeight-OptionsY :
            page==Page.Tomb ? 267 : page==Page.Player ? 224 : 237;}}
        private bool StatusPage {get {return page==Page.Buffs || page==Page.Cooldowns;}}
        private static readonly Rectangle Back = new Rectangle(22, 22, 34, 34);
        private static readonly Rectangle SizeTrack = new Rectangle(22, 189, 384, 34);
        private static readonly Rectangle RestoreSize = new Rectangle(314, 153, 93, 34);
        private static readonly Rectangle LockToggle = new Rectangle(22, 254, 384, 43);
        private static readonly Rectangle Done = new Rectangle(22, 312, 384, 42);
        private Rectangle TimerOverlayButton { get { return new Rectangle(22, OptionsY + 9, 384, 55); } }

        private void FitPage()
        {
            int h = page == Page.Home ? UpdateButton.Bottom + 20 : page == Page.TimerOverlay ? 376 :
                page == Page.Network ? NetworkHeight : OptionsY+PageControls;
            if (WindowState == FormWindowState.Minimized || ClientSize == new Size(428,h)) return;
            ClientSize = new Size(428,h);
            if (!Visible) return;
            var work = Screen.FromControl(this).WorkingArea;
            if (Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height - 12);
        }

        private void Navigate(Page target)
        {
            if(StatusPage && target!=page && StatusSession!=null)
            {
                StatusSession.Preview=StatusSession.CooldownPreview=false;
                buffTick=0;buffNote=null;
            }
            recordingKey=false;
            page = target;
            hover = -1;
            Cursor = Cursors.Default;
            if (page == Page.Timer || page == Page.Chat || StatusPage || page==Page.Player || page==Page.Network || page==Page.Tomb) LoadGames();
            else FitPage();
            SyncChatPreview();
            UpdateOverlay(time.ElapsedMilliseconds);
            Invalidate();
        }

        private void GoBack()
        {
            Navigate(page == Page.TimerOverlay ? Page.Timer : Page.Home);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if(recordingKey && page==Page.Network) { RecordNetworkKey(keyData); return true; }
            if (keyData == Keys.Escape && page != Page.Home) { GoBack(); return true; }
            if (page == Page.Home)
            {
                if (keyData == Keys.F1) { StartupCheck.Run(this); return true; }
                if (keyData == Keys.D1 || keyData == Keys.NumPad1) { Navigate(Page.Timer); return true; }
                if (keyData == Keys.D2 || keyData == Keys.NumPad2) { Navigate(Page.Chat); return true; }
                if (keyData == Keys.D3 || keyData == Keys.NumPad3) { Navigate(Page.Buffs); return true; }
                if (keyData == Keys.D7 || keyData == Keys.NumPad7) { Navigate(Page.Tomb); return true; }
                if (keyData == Keys.D6 || keyData == Keys.NumPad6) { Navigate(Page.Network); return true; }
                if (keyData == Keys.D5 || keyData == Keys.NumPad5) { Navigate(Page.Cooldowns); return true; }
                if (keyData == Keys.D4 || keyData == Keys.NumPad4) { Navigate(Page.Player); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void UpdateOverlay(long now)
        {
            bool showPreview = page == Page.TimerOverlay && WindowState != FormWindowState.Minimized;
            if (monitor != null)
                hud.Display(monitor.Game, monitor.Timer, now, position, monitor.Failed, locked);
            else if (showPreview)
                hud.Display(selected, null, now, position, false, locked);
            else if (hud.Visible) hud.Hide();
            hudAt = now + (monitor != null && monitor.Timer.Left(now) > 0 ? 66 : 145);
        }

        private void SetSlider(int x, bool save)
        {
            double ratio = (x - SizeTrack.X - 9.0) / (SizeTrack.Width - 18);
            int percent = OverlaySize.Min + (int)Math.Round(ratio * (OverlaySize.Max - OverlaySize.Min));
            hud.ChangeSize(percent, save);
        }

        private static void Arrow(Graphics g, int x, int y, bool back, Color color)
        {
            int d = back ? -1 : 1;
            using (var pen = new Pen(color, 2))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new Point(x - d * 3,y - 6), new Point(x + d * 3,y),
                                        new Point(x - d * 3,y + 6) });
            }
        }

        private void DrawBack(Graphics g)
        {
            Theme.Box(g, Back, hover == 32 ? Theme.Border : Theme.Panel, Theme.Border, 9);
            Arrow(g, 38, 39, true, Theme.Ink);
        }

        private void PaintHome(Graphics g)
        {
            using (var ring = new Pen(Theme.Mint, 4))
            using (var slash = new Pen(Theme.Ink, 3))
            {
                ring.StartCap = ring.EndCap = slash.StartCap = slash.EndCap = LineCap.Round;
                g.DrawArc(ring, 25, 23, 34, 34, -90, 306);
                g.DrawLine(slash, 35, 46, 41, 34);
                g.DrawLine(slash, 43, 46, 49, 34);
            }
            Theme.Text(g, "WSHelper", 76, 12, 164, 32, 23, Theme.Ink, true, false, "Segoe UI");
            Theme.Text(g, "冒险岛辅助工具   ·   F1 环境检测", 77, 44, 216, 20, 13, Theme.Muted);
            Color dot = games.Count > 0 ? Theme.Mint : Theme.Muted;
            using (var brush = new SolidBrush(dot)) g.FillEllipse(brush, 298, 36, 7, 7);
            Theme.Text(g, games.Count + " 个游戏窗口", 315, 27, 97, 24, 13, Theme.Muted);
            string caption = "新血条优先，扣蓝和伤害数字辅助判定";
            if (monitor != null)
            {
                long left = monitor.Timer.Left(time.ElapsedMilliseconds);
                string state = left > 0 ? "剩余 " + ((left + 999) / 1000) + " 秒" :
                    monitor.Timer.LastHit >= 0 ? "×   时间已到" : "等待命中";
                caption = "PID " + monitor.Game.Pid + "    ·    " + state;
            }
            Tile(g, TimerTile, 30, "伤害倒计时", caption, Theme.Mint);
            Tile(g, ChatTile, 37, "聊天预警", watch==null ? "识别灰字减益，分项显示图标和倒计时" :
                "PID " + watch.Pid + "    ·    " + watch.Status,Theme.Amber);
            int enabled=buffSessions.FindAll(s=>s.Enabled).Count;
            Tile(g, BuffTile, 38, "Buff 提醒", enabled==0?"按职业或技能名添加临期和缺失提醒":enabled+" 个窗口正在监测",Color.FromArgb(114,200,255));
            int marked=PlayerCount;
            Tile(g,PlayerTile,39,"角色定位",marked==0?"用红框跟随主控角色":marked+" 个窗口已开启标注",Theme.Red);
            int cooling=buffSessions.FindAll(s=>s.CooldownEnabled).Count;
            Tile(g,CooldownTile,40,"冷却提示",cooling==0?"复活术、勇士的意志、圣灵之盾":cooling+" 个窗口正在监测",Color.FromArgb(191,164,255));
            Tile(g,TombTile,42,"墓碑自动下线",TombCaption,Theme.Amber);
            Tile(g,NetworkTile,41,"进程断网",NetworkCaption,Color.FromArgb(111,211,218));
            DrawUpdateButton(g);
        }

        private void Tile(Graphics g, Rectangle r, int id, string title, string caption, Color tint)
        {
            Theme.Box(g, r, hover == id ? Color.FromArgb(37,45,59) : Theme.Panel,
                      hover == id ? tint : Theme.Border, 13);
            int y = r.Top + r.Height / 2;
            var iconBg = id == 30 ? Color.FromArgb(29,64,61) : id==37 || id==42 ? Color.FromArgb(70,51,31) :
                id==40 ? Color.FromArgb(54,44,80) : id==39 ? Color.FromArgb(72,39,47) :
                id==41 ? Color.FromArgb(24,58,65) : Color.FromArgb(29,55,76);
            Theme.Box(g, new Rectangle(39, y - 22, 44, 44), iconBg, iconBg, 11);
            using (var pen = new Pen(tint, 2))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (id == 30)
                {
                    g.DrawEllipse(pen, 51, y - 8, 20, 20);
                    g.DrawLine(pen, 58, y - 12, 64, y - 12);
                    g.DrawLine(pen, 61, y + 2, 65, y - 3);
                    g.DrawLine(pen, 69, y - 6, 71, y - 8);
                }
                else if (id==42)
                {
                    g.DrawArc(pen,53,y-11,16,16,180,180);
                    g.DrawLine(pen,53,y-3,53,y+10);
                    g.DrawLine(pen,69,y-3,69,y+10);
                    g.DrawLine(pen,49,y+10,73,y+10);
                    g.DrawLine(pen,61,y-5,61,y+4);
                    g.DrawLine(pen,57,y-2,65,y-2);
                }
                else if (id==41)
                {
                    g.DrawArc(pen,47,y-9,28,23,215,110);
                    g.DrawArc(pen,52,y-4,18,14,215,110);
                    g.DrawEllipse(pen,59,y+5,4,4);
                    g.DrawLine(pen,50,y+11,72,y-11);
                }
                else if (id==40)
                {
                    g.DrawArc(pen,50,y-11,22,22,-70,301);
                    g.DrawLines(pen,new[]{new Point(48,y-10),new Point(54,y-8),new Point(53,y-15)});
                    g.DrawLines(pen,new[]{new Point(61,y-5),new Point(61,y+1),new Point(65,y+4)});
                }
                else if (id==39)
                {
                    for(int dx=-1;dx<=1;dx+=2)
                        for(int dy=-1;dy<=1;dy+=2)
                            g.DrawLines(pen,new[]{new Point(61+dx*5,y+dy*11),
                                new Point(61+dx*11,y+dy*11),new Point(61+dx*11,y+dy*5)});
                    g.DrawEllipse(pen,58,y-6,6,6);
                    g.DrawArc(pen,55,y+2,12,10,190,160);
                }
                else if (id==38)
                {
                    g.DrawPolygon(pen,new[]{new Point(61,y-12),new Point(72,y-8),new Point(70,y+5),
                        new Point(61,y+12),new Point(52,y+5),new Point(50,y-8)});
                    g.DrawLine(pen,57,y,65,y);
                    g.DrawLine(pen,61,y-4,61,y+4);
                }
                else if (id==37)
                {
                    using(var path=Theme.Rounded(new Rectangle(50,y-10,22,17),5)) g.DrawPath(pen,path);
                    g.DrawLines(pen,new[]{new Point(55,y+7),new Point(55,y+12),new Point(61,y+7)});
                    g.DrawLine(pen,61,y-6,61,y-2);
                    g.DrawLine(pen,61,y+2,61,y+3);
                }
            }
            Theme.Text(g, title, 100, y - 26, 232, 29, 17, Theme.Ink, true);
            Theme.Text(g, caption, 100, y + 3, 258, 24, 13, Theme.Muted);
            if (monitor != null && id == 30)
                Theme.Text(g, "监测中", 193, y - 24, 76, 26, 12, Theme.Mint, true);
            if (watch != null && id == 37)
                Theme.Text(g, "已开启", 179, y - 24, 76, 26, 12, Theme.Amber, true);
            if (id==41 && network.Active)
                Theme.Text(g,"已启用",179,y-24,76,26,12,tint,true);
            Arrow(g, 380, y, false, hover == id ? tint : Theme.Muted);
        }

        private void DrawTimerOverlayButton(Graphics g)
        {
            var r = TimerOverlayButton;
            Theme.Box(g, r, Theme.Panel, hover == 31 ? Theme.Mint : Theme.Border, 9);
            Theme.Text(g, "浮层设置", 37, r.Y, 116, r.Height, 14, Theme.Ink, true);
            string summary = positions[position] + "  ·  " + hud.Percent + "%  ·  " + (locked ? "已锁定" : "可移动缩放");
            Theme.Text(g, summary, 141, r.Y, 229, r.Height, 13,
                       Theme.Muted, false, true);
            Arrow(g, 382, r.Y + 27, false, Theme.Muted);
        }

        private void PaintTimerOverlay(Graphics g)
        {
            Theme.Text(g, "倒计时浮层设置", 68, 13, 260, 35, 22, Theme.Ink, true);
            string preview=monitor!=null?"调整即时生效，计时继续":
                selected==null?"请先在上一页选择游戏窗口":
                selected.Minimized?"恢复游戏窗口即可预览":"正在预览，调整后自动保存";
            Theme.Text(g, preview, 69, 46, 295, 20, 13, Theme.Muted);
            Theme.Text(g, "显示位置", 22, 72, 160, 28, 14, Theme.Ink, true);
            for (int i = 0; i < positions.Length; i++) Button(g, Place(i), positions[i], 20 + i, position == i);
            Theme.Text(g, "缩放", 22, 153, 42, 34, 14, Theme.Ink, true);
            Theme.Text(g, hud.Percent + "%", 65, 153, 65, 34, 18, Theme.Mint, true, false, "Segoe UI");
            Theme.Text(g, hud.Width + " × " + hud.Height + " px", 132, 153, 151, 34, 13, Theme.Muted);
            Theme.Text(g, "还原 100%", 319, 153, 89, 34, 13, hover == 34 ? Theme.Ink : Theme.Mint, false, true);
            int x = 31 + (int)Math.Round(366.0 * (hud.Percent - OverlaySize.Min) / (OverlaySize.Max - OverlaySize.Min));
            using (var line = new Pen(Theme.Border, 5))
            {
                line.StartCap = line.EndCap = LineCap.Round;
                g.DrawLine(line,31,206,397,206);
                line.Color = Theme.Mint;
                if (x > 31) g.DrawLine(line,31,206,x,206);
            }
            using (var brush = new SolidBrush(hover == 33 || sliding ? Theme.Ink : Theme.Mint))
                g.FillEllipse(brush, x - 8,198,16,16);
            string corner = hud.LeftGrip ? "左下角" : "右下角";
            string help = locked ? "鼠标点击会穿透浮层，关闭锁定后即可拖动。" :
                "拖动浮层移动位置，拖动" + corner + "的绿色斜线缩放。";
            Theme.Text(g, help, 23, 221, 390, 26, 13, Theme.Muted);
            Theme.Text(g, "锁定浮层并穿透鼠标点击", 22, 254, 270, 43, 14, Theme.Ink, true);
            Color rail = locked ? Theme.Mint : hover == 35 ? Theme.Muted : Theme.Border;
            Theme.Box(g, new Rectangle(368,266,36,18), rail, rail, 9);
            using (var brush = new SolidBrush(locked ? Theme.Base : Theme.Ink))
                g.FillEllipse(brush, locked ? 388 : 371,269,12,12);
            Button(g, Done, "完成", 36, false, true);
        }
    }
}
