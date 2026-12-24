using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace WSHelper
{
    internal sealed class BuffPanel : FloatingPanel
    {
        private const int Cell=64, Row=76;
        private List<BuffRule> entries=new List<BuffRule>();
        private int columns=1;
        private readonly bool cooldown;
        public BuffPanel(bool isCooldown=false) : base(Cell,Row)
        {
            cooldown=isCooldown;
        }

        protected override Point DefaultLocation(Rectangle screen,Rectangle anchor,int position)
        {
            return ClientPosition(screen,Size,new Point(screen.Width-Width-22,cooldown?215:122));
        }

        internal static Point ClientPosition(Rectangle client,Size size,Point? offset)
        {
            var p=offset??new Point(client.Width-size.Width-22,82);
            return KeepVisible(new Point(client.X+p.X,client.Y+p.Y),size,client);
        }

        public void Display(Game game,List<BuffRule> items,bool locked)
        {
            if(items.Count==0 || !Bind(game) || game.Bounds.Width<540 || game.Bounds.Height<200)
            {
                if(Visible) Hide();
                return;
            }
            if(Interacting) {Stack();return;}
            entries=items;
            columns=Math.Min(items.Count,Math.Max(1,ClientLimit.Width/(Cell*OverlaySize.Max/100)));
            Size basis=new Size(columns*Cell,Row*((items.Count+columns-1)/columns));
            int limit=Math.Min(ClientLimit.Width*100/basis.Width,ClientLimit.Height*100/basis.Height);
            if(limit<OverlaySize.Min) {Hide();return;}
            if(Percent>limit) ChangeSize(limit,false);
            ConfigureLayout(Offset.HasValue?Free:1,ClientLimit,locked);
            SetBasis(basis);
            Arrange();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Theme.Box(g,new Rectangle(0,0,Width-1,Height-1),Theme.Base,cooldown?Theme.Mint:Theme.Amber,Math.Min(14,S(14)));
            for(int i=0;i<entries.Count;i++)
            {
                var entry=entries[i];
                int x=S((i%columns)*Cell),y=S((i/columns)*Row);
                DrawRule(g,entry,new Rectangle(x+S(10),y+S(6),S(44),S(44)));
                string label=entry.Warning ? entry.State : "预览";
                Theme.Text(g,label,x+S(2),y+S(49),S(60),S(23),S(13),
                    entry.Missing?(cooldown?Theme.Mint:Theme.Red):Theme.Amber,true,true);
            }
        }

        internal static void DrawRule(Graphics g,BuffRule rule,Rectangle r)
        {
            DrawIcon(g,rule.Picture,r);
            if(rule.Current!=null || rule.Skill!=null) return;
            // Cover the obsolete number on a saved snapshot while the buff is absent.
            int w=r.Width;
            var badge=new Rectangle(r.X+(rule.Reference.Seconds>=0?7:1)*w/32,
                r.Y+(rule.Reference.Seconds>=0?9:18)*w/32,17*w/32,13*w/32);
            Theme.Box(g,badge,Theme.Base,Theme.Base,Math.Max(1,w/15));
            Theme.Text(g,"×",badge.X,badge.Y,badge.Width,badge.Height,Math.Max(10,w/3),
                rule.Missing?Theme.Red:Theme.Muted,true,true,"Segoe UI");
        }

        internal static void DrawIcon(Graphics g,Bitmap image,Rectangle r)
        {
            var state=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(image,r,new Rectangle(0,0,32,32),GraphicsUnit.Pixel);
            g.Restore(state);
        }
    }
}
