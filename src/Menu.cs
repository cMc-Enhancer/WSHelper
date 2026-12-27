using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private enum Page { Home, Timer, Chat, Buffs, Player, Cooldowns, Network, Tomb, Login, History }
        private Page page;
        private static Rectangle FeatureTile(int index)
        {
            return new Rectangle(22+197*(index%2),78+74*(index/2),187,64);
        }
        private static readonly Rectangle TimerTile=FeatureTile(0);
        private static readonly Rectangle ChatTile=FeatureTile(1);
        private static readonly Rectangle BuffTile=FeatureTile(2);
        private static readonly Rectangle PlayerTile=FeatureTile(3);
        private static readonly Rectangle CooldownTile=FeatureTile(4);
        private static readonly Rectangle NetworkTile=FeatureTile(5);
        private static readonly Rectangle TombTile=FeatureTile(6);
        private static readonly Rectangle LoginTile=FeatureTile(7);
        private int PageControls {get {return StatusPage ? 368 : page==Page.Chat ? ChatHeight-OptionsY :
            page==Page.Login ? LoginHeight : page==Page.Tomb ? 336 : page==Page.Player ? 224 : 175;}}
        private bool StatusPage {get {return page==Page.Buffs || page==Page.Cooldowns;}}
        private static readonly Rectangle Back = new Rectangle(22, 22, 34, 34);
        private bool previewing;
        private Rectangle TimerPreview { get { return new Rectangle(130,OptionsY+110,76,43); } }
        private Rectangle TimerLock { get { return new Rectangle(300,OptionsY+110,106,43); } }
        private void DrawPreview(Graphics g,Rectangle button,int id)
        {
            Button(g,button,previewing?"结束预览":"预览",id,previewing);
        }

        private void FitPage()
        {
            int h = page == Page.History ? HistoryHeight : page == Page.Home ? UpdateButton.Bottom + 20 :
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
                buffTick=0;buffNote=null;
            }
            if(target!=page)
            {
                previewing=false;
                if(alert.IsPreview) alert.Dismiss();
            }
            CancelLoginDrag();
            recordingKey=false;
            page = target;
            hover = -1;
            Cursor = Cursors.Default;
            if (page == Page.Timer || page == Page.Chat || StatusPage || page==Page.Player || page==Page.Network || page==Page.Tomb || page==Page.Login) LoadGames();
            else FitPage();
            UpdateOverlay(time.ElapsedMilliseconds);
            Invalidate();
        }

        private void GoBack()
        {
            Navigate(Page.Home);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if(keyData==Keys.Escape && dragSource>=0) { CancelLoginDrag(); return true; }
            if(page==Page.History && HistoryKey(keyData)) return true;
            if(recordingKey && page==Page.Network) { RecordNetworkKey(keyData); return true; }
            if (keyData == Keys.Escape && page != Page.Home) { GoBack(); return true; }
            if (page == Page.Home)
            {
                if (keyData == Keys.F1) { StartupCheck.Run(this); return true; }
                if (keyData == Keys.D1 || keyData == Keys.NumPad1) { Navigate(Page.Timer); return true; }
                if (keyData == Keys.D2 || keyData == Keys.NumPad2) { Navigate(Page.Chat); return true; }
                if (keyData == Keys.D3 || keyData == Keys.NumPad3) { Navigate(Page.Buffs); return true; }
                if (keyData == Keys.D7 || keyData == Keys.NumPad7) { Navigate(Page.Tomb); return true; }
                if (keyData == Keys.D8 || keyData == Keys.NumPad8) { ShowLogin(); return true; }
                if (keyData == Keys.D6 || keyData == Keys.NumPad6) { Navigate(Page.Network); return true; }
                if (keyData == Keys.D5 || keyData == Keys.NumPad5) { Navigate(Page.Cooldowns); return true; }
                if (keyData == Keys.D4 || keyData == Keys.NumPad4) { Navigate(Page.Player); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void UpdateOverlay(long now)
        {
            if (monitor != null)
                hud.Display(monitor.Game, monitor.Timer, now, position, monitor.Failed, locked);
            else if (page==Page.Timer && previewing && selected!=null && WindowState!=FormWindowState.Minimized)
                hud.Display(selected,null,now,position,false,locked);
            else if (hud.Visible) hud.Hide();
            hudAt = now + (monitor != null && monitor.Timer.Left(now) > 0 ? 66 : 145);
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
            Tile(g,TimerTile,30,"吃经验计时器",Theme.Mint,monitor!=null);
            Tile(g,ChatTile,37,"异常状态预警",Theme.Amber,watch!=null);
            Tile(g,BuffTile,38,"Buff 提醒",Color.FromArgb(114,200,255),buffSessions.Exists(s=>s.Enabled));
            Tile(g,PlayerTile,39,"角色定位",Theme.Red,PlayerCount>0);
            Tile(g,CooldownTile,40,"冷却提示",Color.FromArgb(191,164,255),buffSessions.Exists(s=>s.CooldownEnabled));
            Tile(g,NetworkTile,41,"进程断网",Color.FromArgb(111,211,218),network.Active || network.Busy);
            Tile(g,TombTile,42,"墓碑自动下线",Theme.Amber,TombOn);
            Tile(g,LoginTile,44,"快捷登录",Theme.Mint,false);
            DrawUpdateButton(g);
        }

        private void Tile(Graphics g, Rectangle r, int id, string title, Color tint, bool active)
        {
            Theme.Box(g, r, hover == id ? Color.FromArgb(37,45,59) : Theme.Panel,
                      hover == id || active ? tint : Theme.Border, 12);
            int y = r.Top + r.Height / 2;
            var state=g.Save();
            g.TranslateTransform(r.X-28,0);
            var iconBg = id == 30 || id==44 ? Color.FromArgb(29,64,61) : id==37 || id==42 ? Color.FromArgb(70,51,31) :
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
                else if (id==44)
                {
                    g.DrawEllipse(pen,49,y-10,13,13);
                    g.DrawLine(pen,60,y+1,71,y+12);
                    g.DrawLine(pen,66,y+7,70,y+3);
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
            g.Restore(state);
            Theme.Text(g,title,r.X+65,r.Y,r.Width-69,r.Height,16,Theme.Ink,true);
            if(active) using(var brush=new SolidBrush(tint)) g.FillEllipse(brush,r.Right-14,r.Y+8,6,6);
        }

    }
}
