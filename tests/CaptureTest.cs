using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        [DllImport("user32.dll",SetLastError=true)]
        private static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Point to,
            ref Size size,IntPtr dc,ref Point from,int key,ref int blend,int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        private static void Present(Form host,Bitmap img)
        {
            // Layered window surfaces are complete even where the desktop
            // clips ordinary GDI painting outside the monitor.
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
            IntPtr pixel=img.GetHbitmap(),previous=SelectObject(dc,pixel);
            try
            {
                var from=Point.Empty;
                var origin=host.Location;
                var size=img.Size;
                int blend=255<<16;
                if(!UpdateLayeredWindow(host.Handle,IntPtr.Zero,ref origin,ref size,dc,ref from,0,ref blend,2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally {SelectObject(dc,previous);DeleteObject(pixel);DeleteDC(dc);}
        }
        // Windows Graphics Capture integration on two synthetic HWNDs only.
        // This test deliberately does not rely on any game being installed.
        private static void WaitForHud(string label,Func<bool> condition,BuffSession session)
        {
            var elapsed=Stopwatch.StartNew();
            while(!condition() && elapsed.ElapsedMilliseconds<7500)
            {
                foreach(var host in TestClients.Hosts)
                {
                    var img=(Bitmap)host.BackgroundImage;
                    img.SetPixel(100,100,Color.FromArgb((int)(elapsed.ElapsedMilliseconds%255),0,60));
                    Present(host,img);
                }
                Application.DoEvents();
                System.Threading.Thread.Sleep(45);
            }
            if(!condition())
                throw new Exception(label+" timed out: "+(session.Feed==null?"no feed":session.Feed.Status)+" / "+
                    String.Join(", ",session.Cooldowns.Select(r=>r.State)));
            Check(true,label);
        }

        private static void CaptureTests()
        {
            using(var first=StatusSamples.Window(1280,720))
            using(var second=StatusSamples.Window(1280,720))
            using(var d=new Dashboard(0))
            {
                var a=TestClients.Hosts[0];var b=TestClients.Hosts[1];
                StatusSamples.Add(first,"2321005",0,23,23,false,true,false);
                StatusSamples.Add(first,"2321006",0,62,10);
                StatusSamples.Add(first,"2321005",1,62,58);
                StatusSamples.Add(second,"2321009",0,68,17);
                a.BackgroundImageLayout=b.BackgroundImageLayout=ImageLayout.None;
                a.BackgroundImage=first;b.BackgroundImage=second;
                var s=d.buffSessions[0];var other=d.buffSessions[1];
                s.ToggleSkill(SkillCatalog.Get("2321005"));
                foreach(var item in s.Cooldowns) item.Enabled=true;
                other.Cooldowns[1].Enabled=true;
                WaitForHud("background capture identifies a buff and two cooldowns",()=>
                    s.Feed!=null && s.Feed.Valid && s.Rules[0].State=="23 秒" && s.Cooldowns[0].State=="10 秒" &&
                    s.Cooldowns[1].Missing && s.Cooldowns[2].State=="58 秒",s);
                Check(!s.Cooldowns[0].Warning && !s.Rules[0].Warning && s.CooldownPanel.Visible &&
                    s.CooldownPanel.Target==s.Game.Handle && !s.Panel.Visible,"initial background thresholds");
                WaitForHud("another client has its own cooldown state",()=>
                    other.Feed!=null && other.Feed.Valid && other.Cooldowns[1].State=="17 秒",other);
                Check(!other.CooldownPanel.Visible,"one client's ready icon never appears on the other");
                StatusSamples.Add(first,"2321005",0,23,10,false,true,false);
                StatusSamples.Add(first,"2321006",0,62,9);
                WaitForHud("real feed crosses 10 seconds with two independent rules",()=>
                    s.Cooldowns[0].State=="9 秒" && s.Rules[0].State=="10 秒" && s.Cooldowns[0].Warning &&
                    s.Panel.Visible && s.CooldownPanel.Visible && s.CooldownPanel.Width==128,s);
                d.Hit(CooldownTile);
                Render(d,"cooldown-monitoring");
                Render(s.CooldownPanel,"cooldown-live");
                d.Hit(Back);
                using(var g=Graphics.FromImage(first)) g.FillRectangle(Brushes.Indigo,BuffVision.Area(first.Size));
                WaitForHud("disappearing cooldowns become ready on three valid scans",()=>
                    s.Rules[0].Missing && s.Cooldowns.All(r=>r.Missing) && s.CooldownPanel.Width==192,s);
                using(var g=Graphics.FromImage(first)) g.Clear(Color.Black);
                WaitForHud("loading screen clears warnings without disabling monitoring",()=>
                    !s.Feed.Valid && !s.Panel.Visible && !s.CooldownPanel.Visible && s.Cooldowns.All(r=>!r.Warning),s);
                Check(other.Cooldowns[1].State=="17 秒","other window keeps updating after first becomes unavailable");
                d.Hit(ChatTile);
                d.Hit(d.Row(0));
                foreach(var option in d.debuffs) option.Enabled=true;
                d.chatEnabled=true;
                d.ApplyChat();
                using(var g=Graphics.FromImage(first))
                using(var f=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
                {
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                    var phrases=new[]{"你处于昏迷状态，不能移动。","你处于中毒状态，HP不断减少。",
                        "宠物还无法使用治愈的药水。","你处于混乱状态，方向反转。","因受到诱惑，而使行动受限。"};
                    for(int i=0;i<phrases.Length;i++)
                        TextRenderer.DrawText(g,phrases[i],f,new Point(3,first.Height-ChatFrame.BottomOffset+i*13),
                            i==4?Color.FromArgb(102,204,255):Color.Silver,Color.Black,
                            TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
                }
                WaitForHud("WGC recognizes three gray debuffs and ignores blue and pet notices",()=>
                    d.alert.Count==3 && d.alert.Visible && d.alert.Target==s.Game.Handle &&
                    Enumerable.Range(0,3).Select(i=>d.alert.Item(i).DebuffId).SequenceEqual(new[]{123,125,132}),s);
                d.Hit(d.DebuffRow(4));
                Check(d.alert.Count==2 && d.alert.Item(0).DebuffId==125,"unchecking an active alert drops only its icon");
                d.Hit(d.ChatToggle);
                Check(!d.alert.Visible && d.watch==null,"stopping alerts releases capture and the overlay");
                a.BackgroundImage=b.BackgroundImage=null;
                d.Close();
            }
        }
    }
}
