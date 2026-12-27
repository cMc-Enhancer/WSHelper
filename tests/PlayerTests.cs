using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WSHelper;

internal static partial class Tests
{
    private static Bitmap Terrain()
    {
        var b=new Bitmap(910,710,PixelFormat.Format32bppRgb);
        var bits=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
        var pixels=new int[bits.Stride/4*b.Height];
        var random=new Random(721);
        for(int i=0;i<pixels.Length;i++) pixels[i]=random.Next(36,161)*0x10101;
        Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);
        b.UnlockBits(bits);
        return b;
    }

    private static void Word(Graphics g,string name,int x,int y,Color color)
    {
        using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            TextRenderer.DrawText(g,name,font,new Point(x,y),color,
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        }
    }

    private static void Status(Graphics g,string name)
    {
        g.FillRectangle(Brushes.DarkSlateGray,0,532,800,68);
        g.FillRectangle(Brushes.White,10,577,5,10);
        g.FillRectangle(Brushes.White,219,570,4,6);
        g.FillRectangle(Brushes.White,328,570,4,6);
        g.DrawLine(Pens.Silver,210,578,210,599);
        Word(g,name,86,583,Color.White);
    }

    private static void Tag(Graphics g,Point center,string name,Color ink,Color fill)
    {
        using(var brush=new SolidBrush(fill))
            g.FillRectangle(brush,center.X-31,center.Y-9,62,19);
        g.DrawRectangle(Pens.Black,center.X-32,center.Y-10,64,20);
        Word(g,name,center.X-24,center.Y-7,ink);
    }

    private static void Dot(Graphics g,int x,int y)
    {
        g.FillRectangle(Brushes.White,3,70,138,90);
        g.FillRectangle(Brushes.MidnightBlue,6,72,132,84);
        g.FillEllipse(Brushes.Yellow,x-3,y-3,6,6);
        using(var core=new SolidBrush(Color.FromArgb(255,255,136)))
            g.FillRectangle(core,x-1,y-1,2,2);
    }

    private static void PlayerTracking()
    {
        var v=new PlayerVision();
        const string self="远征祭司";
        var first=new Point(296,333);
        using(var bg=Terrain())
        using(var bitmap=new Bitmap(800,600,PixelFormat.Format32bppRgb))
        {
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Dot(g,66,91);
                Tag(g,first,self,Color.White,Color.Black);
            }
            Check(v.Read(bitmap,0).Signal==PlayerSignal.NoHud,"no player on login screen without status bar");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,self);
                Dot(g,66,91);
                Word(g,self,249,25,Color.Black);
                g.FillRectangle(Brushes.Black,313,27,66,9);
                g.DrawRectangle(Pens.White,313,27,65,8);
                g.FillRectangle(Brushes.LightGray,521,58,238,90);
                g.FillRectangle(Brushes.LightSteelBlue,537,92,192,15);
                Word(g,self,547,92,Color.Black);
                g.FillRectangle(Brushes.DarkSlateGray,0,433,560,86);
                Word(g,self,12,451,Color.White);
                Tag(g,new Point(423,315),"同行战士",Color.White,Color.Black);
                Tag(g,new Point(272,305),"远征祭典",Color.White,Color.Black);
                Tag(g,new Point(457,224),"远征祭司王",Color.White,Color.Black);
            }
            Check(!v.Read(bitmap,33).Visible,"reject dot alone, duplicate UI names, teammates and longer names sharing a prefix");
            using(var g=Graphics.FromImage(bitmap)) Tag(g,first,self,Color.Cyan,Color.DarkViolet);
            var m=v.Read(bitmap,215);
            Check(m.Signal==PlayerSignal.Name && Math.Abs(m.Position.X-first.X)<=1 && m.Position.Y==first.Y,"locate native cyan name by HUD");
            Check(m.Dot==new Point(66,91),"locate mini map sprite");
            Check(m.Box(100).Contains(first.X,first.Y-45) && m.Box(100).Bottom==first.Y-9 &&
                m.Box(150).Width==129,"frame around body above the name and adjustable size");
            var start=m.Position;
            var tombTracker=new PlayerVision(TombVision.DefaultOcclusionMs);
            Check(tombTracker.Read(bitmap,215).Signal==PlayerSignal.Name,"tomb anchors on a verified name");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-56,-46);
                Status(g,self);
                Dot(g,68,90);
            }
            m=v.Read(bitmap,250);
            var projected=tombTracker.Read(bitmap,250);
            Check(projected.Signal==PlayerSignal.Map && projected.Position==m.Position && projected.EstimateAge==35,
                "tomb uses camera and dot without refreshing name timestamp");
            Check(m.Signal==PlayerSignal.Map && m.Position==new Point(start.X+26,start.Y-12),
                "occlusion combines dot movement and camera translation");
            using(var g=Graphics.FromImage(bitmap)) g.FillRectangle(Brushes.Black,0,60,151,111);
            Check(v.Read(bitmap,290).Signal==PlayerSignal.Brief,"bridge a single missing frame");
            Check(!v.Read(bitmap,400).Visible,"no stale frame after both signals disappear");
            for(int t=315;t<=2215;t+=100) projected=tombTracker.Read(bitmap,t);
            Check(projected.Signal==PlayerSignal.Brief && projected.EstimateAge==2000 &&
                projected.Position==m.Position,"tomb holds last estimate for two seconds without a dot");
            Check(!tombTracker.Read(bitmap,2216).Visible,"tomb position expires after two seconds");
            using(var g=Graphics.FromImage(bitmap))
            {
                Tag(g,new Point(598,390),self,Color.Black,Color.White);
                Tag(g,new Point(301,334),"同队玩家",Color.Cyan,Color.DarkViolet);
            }
            m=v.Read(bitmap,625);
            Check(m.Signal==PlayerSignal.Name && Math.Abs(m.Position.X-598)<=1 && m.Position.Y==390,
                "reacquire white decorated tag with dark lettering far away");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,"新建角色");
                Dot(g,66,91);
                Tag(g,new Point(598,390),self,Color.Black,Color.White);
            }
            Check(!v.Read(bitmap,663).Visible,"changing HUD name invalidates former player");
            using(var g=Graphics.FromImage(bitmap)) Tag(g,new Point(340,306),"新建角色",Color.White,Color.Black);
            Check(v.Read(bitmap,900).Signal==PlayerSignal.Name,"acquire new identity");
            using(var g=Graphics.FromImage(bitmap)) g.FillRectangle(Brushes.Black,300,270,95,75);
            for(int i=1;i<=25;i++) m=v.Read(bitmap,900+i*210);
            Check(!m.Visible,"bounded map estimation without a new name");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,self);
                Tag(g,first,self,Color.Red,Color.Black);
                Dot(g,66,91);
            }
            Check(v.Read(bitmap,6400).Signal==PlayerSignal.Name,"red tag accepted");
            using(var g=Graphics.FromImage(bitmap)) g.FillRectangle(Brushes.Black,260,300,90,70);
            Check(!v.Read(bitmap,6970).Visible,"no stale position after a gap in captures");
            using(var g=Graphics.FromImage(bitmap)) g.Clear(Color.Black);
            Check(!v.Read(bitmap,6980).Visible,"no player marker on map transition");

            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,self);
                Tag(g,first,self,Color.White,Color.Black);
                Tag(g,new Point(472,286),self,Color.White,Color.Black);
            }
            Check(!v.Read(bitmap,7050).Visible,"wait on two equally plausible player names");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,self);
                Tag(g,first,self,Color.White,Color.Black);
                Dot(g,66,91);
            }
            m=v.Read(bitmap,7250);
            Check(m.Signal==PlayerSignal.Name,"acquire after ambiguous plate disappears");
            start=m.Position;
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-60,-50);
                Status(g,self);
            }
            Check(v.Read(bitmap,7290).Signal==PlayerSignal.Brief,"one missing map dot while camera pans");
            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-70,-50);
                Status(g,self);
                Dot(g,68,91);
            }
            m=v.Read(bitmap,7330);
            Check(m.Signal==PlayerSignal.Map && m.Position==new Point(start.X+12,start.Y),
                "pan still counted during first missing dot");
            using(var g=Graphics.FromImage(bitmap)) Dot(g,70,91);
            var walking=v.Read(bitmap,7363);
            Check(walking.Signal==PlayerSignal.Map && walking.Position.X>m.Position.X+16 &&
                walking.Position.X<m.Position.X+32 && walking.Position.Y==m.Position.Y,
                "smooth horizontal map steps without changing height");
            Check(v.Read(bitmap,7396).Position.X>walking.Position.X,"continue toward the held dot between map updates");
            using(var g=Graphics.FromImage(bitmap)) Dot(g,103,116);
            Check(!v.Read(bitmap,7430).Visible,"reject abrupt map change without keeping the old box");
            using(var g=Graphics.FromImage(bitmap)) Tag(g,new Point(645,242),self,Color.White,Color.Black);
            m=v.Read(bitmap,7460);
            Check(m.Signal==PlayerSignal.Name && Math.Abs(m.Position.X-645)<=1,
                "reacquire immediately after map discontinuity");

            using(var g=Graphics.FromImage(bitmap))
            {
                g.DrawImageUnscaled(bg,-50,-50);
                Status(g,"水蓝名牌");
                Tag(g,first,"水蓝名牌",Color.Blue,Color.Black);
            }
            m=v.Read(bitmap,7500);
            for(int attempt=1;attempt<=2 && !m.Visible;attempt++) m=v.Read(bitmap,7500+attempt*180);
            Check(m.Signal==PlayerSignal.Name && Math.Abs(m.Position.X-first.X)<=1,
                "retry a blue-only tag with no red or green contrast");
        }
    }
}
