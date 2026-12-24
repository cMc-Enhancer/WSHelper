using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WSHelper
{
    // A family is just a row. Each focusable button is an individual job.
    internal sealed class JobButton : Button
    {
        private readonly Bitmap portrait;
        private bool over, chosen;
        internal bool Chosen
        {
            get {return chosen;}
            set {chosen=value; AccessibleDescription=value?"已选择，再次点击取消筛选":"按此职业筛选";Invalidate();}
        }

        internal JobButton(string job,Bitmap sheet,int index)
        {
            Text=AccessibleName=job;
            BackColor=Theme.Base;
            Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            portrait=sheet.Clone(new Rectangle(0,index*40,40,40),sheet.PixelFormat);
            Chosen=false;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int labelWidth=Text.Length*14+8;
            int x=(Width-48-labelWidth)/2, y=(Height-40)/2;
            Theme.Box(g,new Rectangle(1,1,Width-3,Height-3),
                chosen?Color.FromArgb(28,63,60):over?Color.FromArgb(41,50,65):Theme.Panel,
                chosen?Theme.Mint:over || (Focused && ShowFocusCues)?Theme.Muted:Theme.Border,9);
            using(var clip=Theme.Rounded(new Rectangle(x,y,40,40),7))
            {
                var state=g.Save();
                g.SetClip(clip);
                g.DrawImageUnscaled(portrait,x,y);
                g.Restore(state);
            }
            Theme.Text(g,Text,x+48,0,labelWidth,Height,14,chosen?Theme.Mint:Theme.Ink,true,true);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) portrait.Dispose();
            base.Dispose(disposing);
        }

        internal static void Populate(Control host,Rectangle bounds,Action<JobButton> select)
        {
            using(var stream=typeof(JobButton).Assembly.GetManifestResourceStream("WSHelper.Jobs.png"))
            using(var sheet=new Bitmap(stream))
            {
                if(sheet.Width!=40 || sheet.Height!=SkillCatalog.Classes.Length*40)
                    throw new InvalidOperationException("职业图集与职业列表不一致");
                int tile=0,y=bounds.Y;
                var rows=SkillCatalog.JobRows;
                const int gap=6;
                int line=(bounds.Height+gap)/rows.Length;
                foreach(var row in rows)
                {
                    int height=line-gap;
                    int slot=bounds.Width+gap;
                    for(int i=0;i<row.Length;i++)
                    {
                        var b=new JobButton(row[i],sheet,tile);
                        int left=slot*i/row.Length;
                        b.SetBounds(bounds.X+left,y,slot*(i+1)/row.Length-left-gap,height);
                        b.TabIndex=tile+1;
                        b.Click+=delegate{select(b);};
                        host.Controls.Add(b);
                        tile++;
                    }
                    y+=line;
                }
            }
        }
    }
}
