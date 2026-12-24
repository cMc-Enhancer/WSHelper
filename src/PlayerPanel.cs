using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class PlayerPanel : WindowLayer
    {
        private bool estimated;
        private Rectangle outline;
        public PlayerPanel()
        {
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            BackColor=TransparencyKey=Color.Fuchsia;
            DoubleBuffered=true;
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp=base.CreateParams;
                // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
                cp.ExStyle|=0x080800a0;
                return cp;
            }
        }

        internal static void Draw(Graphics g,Rectangle box,bool approximate)
        {
            if(box.Width<9 || box.Height<9) return;
            g.SmoothingMode=SmoothingMode.None;
            var r=new Rectangle(box.X+2,box.Y+2,box.Width-5,box.Height-5);
            using(var outer=new Pen(Color.FromArgb(60,4,8),5))
            using(var red=new Pen(Color.FromArgb(255,28,42),3))
            {
                if(approximate)
                {
                    outer.DashPattern=new float[]{2.4f,1.2f};
                    red.DashPattern=new float[]{4,2};
                }
                g.DrawRectangle(outer,r);
                g.DrawRectangle(red,r);
            }
        }

        public bool Display(Game game,PlayerMark mark,int scale)
        {
            if(mark==null || !mark.Visible || !Available(game)) {Dismiss();return false;}
            var box=mark.Box(scale);
            box.Offset(game.Bounds.Location);
            var visible=Rectangle.Intersect(game.Bounds,box);
            if(visible.Width<10 || visible.Height<10)
            {
                Dismiss();return false;
            }
            box.Offset(-visible.X,-visible.Y);
            bool changed=outline!=box || estimated!=mark.Estimated;
            outline=box;
            estimated=mark.Estimated;
            Target=game.Handle;
            if(Bounds!=visible) Bounds=visible;
            if(changed) Invalidate();
            if(!Visible) Show();
            Stack();
            return true;
        }

        public void Dismiss() {if(Visible) Hide();}

        protected override void OnPaint(PaintEventArgs e)
        {
            Draw(e.Graphics,outline,estimated);
        }
    }
}
