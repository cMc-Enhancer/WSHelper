using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace WSHelper
{
    internal static class SkillIcons
    {
        private static readonly Dictionary<int,Bitmap> images = new Dictionary<int,Bitmap>();

        public static void Draw(Graphics g, int id, Rectangle target)
        {
            Bitmap image;
            if (!images.TryGetValue(id,out image))
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WSHelper."+id+".png"))
                using (var bitmap = new Bitmap(stream))
                    images[id] = image = new Bitmap(bitmap);
            }
            var old = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            double scale=Math.Min((double)target.Width/image.Width,(double)target.Height/image.Height);
            int w=(int)Math.Round(image.Width*scale), h=(int)Math.Round(image.Height*scale);
            var fit=new Rectangle(target.X+(target.Width-w)/2,target.Y+(target.Height-h)/2,w,h);
            g.DrawImage(image,fit,new Rectangle(Point.Empty,image.Size),GraphicsUnit.Pixel);
            g.Restore(old);
        }
    }

    internal sealed class ChatAlert : FloatingPanel
    {
        private sealed class Notice
        {
            public ChatRule Rule;
            public long Expires;
        }
        private readonly List<Notice> active=new List<Notice>();
        private int source, columns;
        private Game client;
        private long current;
        internal int Count { get {return active.Count;} }
        internal ChatRule Item(int i) { return active[i].Rule; }
        private Rectangle gameArea, avoid;
        public bool IsPreview { get; private set; }
        public bool Locked { get; set; }

        public ChatAlert() : base(344,84)
        {
            Opacity = .97;
        }

        protected override Point DefaultLocation(Rectangle work, Rectangle anchor, int position)
        {
            Point origin = new Point(work.Right - Width - 22,work.Top + Math.Min(310,work.Height/2));
            if (new Rectangle(origin,Size).IntersectsWith(avoid)) origin.Y=avoid.Bottom+12;
            return origin;
        }

        public void ApplyLayout()
        {
            if(client!=null)
            {
                if(!Bind(client)) return;
                gameArea=client.Bounds;
            }
            ConfigureLayout(CustomPosition.HasValue ? Free : 1, gameArea, Locked);
            LayoutNotices();
            if (Count>0 && client!=null) Arrange();
            Invalidate();
        }

        public void Dismiss()
        {
            active.Clear();
            client=null;
            IsPreview=false;
            if(Visible) Hide();
        }

        public void UpdateIcons(ChatRule[] rules)
        {
            foreach(var notice in active)
            {
                var replacement=Array.Find(rules,notice.Rule.SameKey);
                if(replacement!=null)
                {
                    notice.Expires+=replacement.Duration-notice.Rule.Duration;
                    notice.Rule=replacement;
                }
            }
            active.RemoveAll(n=>!Array.Exists(rules,n.Rule.SameKey));
            if(Count==0) Dismiss();
            else LayoutNotices();
            Invalidate();
        }

        public void ShowAlert(long now,Game game,ChatRule[] matches,Rectangle hud,bool preview=false)
        {
            if(game==null) {Dismiss();return;}
            if(client==null || !client.Same(game)) Dismiss();
            client=game.ForChat();
            Queue(now,game.Pid,game.Bounds,matches,hud,preview);
        }
        internal void Replay(long now,Rectangle game,ChatRule[] matches)
        {
            // The offline renderer uses DrawToBitmap and never shows a desktop window.
            Queue(now,0,game,matches,Rectangle.Empty,false);
        }
        private void Queue(long now, int pid, Rectangle game, ChatRule[] matches, Rectangle hud, bool preview)
        {
            if(matches.Length==0) return;
            if (IsPreview || preview || source!=pid) active.Clear();
            else active.RemoveAll(n=>n.Expires<=now);
            source=pid;
            IsPreview=preview;
            current=now;
            foreach(var rule in matches)
            {
                var notice=active.Find(n=>n.Rule.SameKey(rule));
                if(notice==null) {notice=new Notice();active.Add(notice);}
                notice.Rule=rule;
                notice.Expires=now+rule.Duration;
            }
            gameArea=game;
            avoid=hud;
            ApplyLayout();
        }

        private void LayoutNotices()
        {
            if(Interacting || Count==0) return;
            // Prefer a single row. If many notices would overflow vertically,
            // reduce the zoom and try more columns before committing the size.
            var work=gameArea;
            int zoom=Percent;
            Size basis;
            while(true)
            {
                columns=Math.Min(Count,Math.Max(2,Math.Max(0,work.Width-24)*100/(zoom*144)));
                basis=new Size(Math.Max(344,columns*144),84*((Count+columns-1)/columns));
                if(zoom<=OverlaySize.Min || basis.Height*zoom<=work.Height*100 && basis.Width*zoom<=work.Width*100)
                    break;
                zoom--;
            }
            SetBasis(basis);
            if(zoom<Percent) ChangeSize(zoom,false);
        }

        public void Step(long now)
        {
            if (Count==0) return;
            current=now;
            if (!IsPreview && !Interacting) active.RemoveAll(n=>n.Expires<=now);
            if (Count==0) {Dismiss();return;}
            ApplyLayout();
        }

        private long Remaining(Notice n)
        {
            return IsPreview ? n.Rule.Duration : Math.Max(0,n.Expires-current);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Theme.Box(g,new Rectangle(0,0,Width-1,Height-1),Theme.Base,Theme.Amber,Math.Min(14,S(14)));
            if(Count==0) return;
            if(Count==1)
            {
                var notice=active[0];
                long left=Remaining(notice);
                string headline=IsPreview ? "预警预览   ·   "+(Locked?"已锁定":"拖动调整") :
                    source==0 ? "异常状态预警   ·   视频回放" : "异常状态预警   ·   PID "+source;
                SkillIcons.Draw(g,notice.Rule.DebuffId,new Rectangle(S(15),S(16),S(48),S(48)));
                Theme.Text(g,headline,S(76),S(9),S(202),S(23),S(13),Theme.Amber,true);
                Theme.Text(g,notice.Rule.Word,S(76),S(32),S(256),S(31),S(18),Theme.Ink,true);
                string label=IsPreview ? Percent+"%" : ((left+999)/1000)+" s";
                Theme.Text(g,label,S(277),S(9),S(56),S(23),S(13),Theme.Muted,true,true,"Segoe UI");
                Progress(g,S(77),S(70),S(247),left,notice.Rule.Duration);
                return;
            }
            for(int i=0;i<Count;i++)
            {
                var notice=active[i];
                int col=i%columns, y=S(84*(i/columns)), x=Width*col/columns, w=Width*(col+1)/columns-x;
                long left=Remaining(notice);
                if(col>0) using(var pen=new Pen(Theme.Border))
                    g.DrawLine(pen,x,y+S(10),x,y+S(72));
                SkillIcons.Draw(g,notice.Rule.DebuffId,new Rectangle(x+(w-S(36))/2,y+S(7),S(36),S(36)));
                if(!IsPreview) Theme.Text(g,((left+999)/1000)+"s",x+w-S(34),y+S(8),S(31),S(17),
                    S(11),Theme.Amber,true,true,"Segoe UI");
                Theme.Text(g,notice.Rule.Word,x+S(6),y+S(44),w-S(12),S(23),S(13),Theme.Ink,true,true);
                Progress(g,x+S(18),y+S(71),w-S(36),left,notice.Rule.Duration);
            }
        }

        private void Progress(Graphics g,int x,int y,int w,long left,long duration)
        {
            using(var pen=new Pen(Theme.Border,S(3))) g.DrawLine(pen,x,y,x+w,y);
            using(var pen=new Pen(Theme.Amber,S(3))) g.DrawLine(pen,x,y,x+w*(float)left/duration,y);
        }
    }
}
