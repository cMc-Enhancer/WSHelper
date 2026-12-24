using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class SkillPicker : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd,int property,ref int value,int size);
        private readonly BuffSession session;
        private readonly Action<BuffSession> save;
        private JobButton selectedJob;
        private readonly TextBox search=new TextBox();
        private readonly ListBox list=new ListBox();
        private readonly Font inputFont=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
        private string note;
        private readonly Rectangle done=new Rectangle(734,542,100,37);
        private readonly Rectangle clear=new Rectangle(798,22,34,35);

        internal SkillPicker(BuffSession s,Action<BuffSession> persist)
        {
            session=s;save=persist;
            Text="选择 Buff  ·  PID "+s.Game.Pid;
            BackColor=Theme.Base;DoubleBuffered=true;
            StartPosition=FormStartPosition.CenterParent;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=ShowInTaskbar=false;
            ClientSize=new Size(856,596);
            JobButton.Populate(this,new Rectangle(20,74,371,450),ChooseJob);
            search.AccessibleName="搜索技能名或职业";
            search.TabIndex=0;
            list.AccessibleName="Buff 列表";
            list.TabIndex=SkillCatalog.Classes.Length+1;
            search.BorderStyle=BorderStyle.None;search.Font=inputFont;
            search.ForeColor=Theme.Ink;search.BackColor=Theme.Panel;
            search.SetBounds(539,29,256,24);search.MaxLength=64;
            list.BorderStyle=BorderStyle.None;list.BackColor=Theme.Base;
            list.IntegralHeight=false;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=50;
            list.SetBounds(414,124,421,400);
            list.DrawItem+=DrawItem;
            list.MouseClick+=delegate(object sender,MouseEventArgs e){
                if(e.Button==MouseButtons.Left) Toggle(list.IndexFromPoint(e.Location));
            };
            Controls.AddRange(new Control[]{search,list});
            search.TextChanged+=delegate{Filter();};
            Shown+=delegate{search.Focus();};
            Filter();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,4);
        }

        private void ChooseJob(JobButton button)
        {
            if(selectedJob!=null) selectedJob.Chosen=false;
            selectedJob=button==selectedJob?null:button;
            if(selectedJob!=null) selectedJob.Chosen=true;
            Filter();
        }

        private void Filter()
        {
            note=null;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                list.Items.AddRange(SkillCatalog.Search(selectedJob==null?null:selectedJob.Text,search.Text));
                if(list.Items.Count>0) list.SelectedIndex=0;
                list.Visible=list.Items.Count!=0;
            }
            finally {list.EndUpdate();}
            Invalidate();
        }

        private BuffRule Existing(SkillInfo skill)
        {
            return session.FindSkill(skill);
        }

        private void Toggle(int index)
        {
            if(index<0 || index>=list.Items.Count) return;
            var skill=(SkillInfo)list.Items[index];
            if(!session.Game.Update() || session.Disposed) {Close();return;}
            var rule=Existing(skill);
            if(rule==null && session.Rules.Count>=BuffVision.Slots)
            {
                note="列表已满，请先在提醒页删除一项";
            }
            else
            {
                rule=session.ToggleSkill(skill);
                note=skill.Name+(rule.Enabled?"  已开启":"  已停用");
                save(session);
            }
            list.Invalidate();Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData==Keys.Escape){Close();return true;}
            if((search.Focused || list.Focused) && (keyData==Keys.Enter || keyData==Keys.Space && list.Focused))
            {
                Toggle(list.SelectedIndex);return true;
            }
            if(search.Focused && (keyData==Keys.Down||keyData==Keys.Up) && list.Items.Count>0)
            {
                list.SelectedIndex=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+(keyData==Keys.Down?1:-1)));
                return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor=done.Contains(e.Location)||clear.Contains(e.Location)?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if(e.Button!=MouseButtons.Left) return;
            if(done.Contains(e.Location)) Close();
            else if(clear.Contains(e.Location)) {search.Clear();search.Focus();}
        }

        private void DrawItem(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=list.Items.Count) return;
            var skill=(SkillInfo)list.Items[e.Index];
            var r=Existing(skill);
            bool enabled=r!=null && r.Enabled;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int y=e.Bounds.Top;
            e.DrawBackground();
            using(var b=new SolidBrush(Theme.Base)) g.FillRectangle(b,e.Bounds);
            Theme.Box(g,new Rectangle(1,y+1,e.Bounds.Width-4,46),Theme.Panel,
                enabled?Theme.Mint:(e.State&DrawItemState.Selected)!=0?Theme.Muted:Theme.Border,7);
            BuffPanel.DrawIcon(g,skill.Picture,new Rectangle(12,y+8,32,32));
            Theme.Text(g,skill.Name,56,y+3,e.Bounds.Width-136,22,14,Theme.Ink,true);
            Theme.Text(g,skill.Description,56,y+25,e.Bounds.Width-136,19,12,Theme.Muted);
            int x=e.Bounds.Right-76;
            Theme.Text(g,enabled?"✓  已开启":r==null?"＋  添加":"已停用",x,y+4,69,40,13,
                enabled?Theme.Mint:Theme.Muted,true,true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Theme.Text(g,"选择职业",21,10,200,32,21,Theme.Ink,true);
            Theme.Text(g,"再点一次取消筛选，可直接搜索技能",22,42,355,22,13,Theme.Muted);
            Theme.Text(g,"技能名或职业",415,21,110,36,14,Theme.Ink,true);
            Theme.Box(g,new Rectangle(526,21,307,36),Theme.Panel,search.Focused?Theme.Mint:Theme.Border,7);
            if(search.TextLength>0) Theme.Text(g,"×",clear.X,clear.Y,clear.Width,clear.Height,19,Theme.Muted,false,true);
            string scope=selectedJob==null?"技能库":selectedJob.Text;
            Theme.Text(g,scope+"  ·  "+list.Items.Count+" 项",416,67,236,31,17,Theme.Ink,true);
            Theme.Text(g,"已开启 "+session.Rules.Count(t=>t.Enabled)+" 项",697,67,135,31,13,Theme.Mint,true,true);
            Theme.Text(g,"点击添加，再点停用。召唤和特殊技能需显示状态图标。",416,95,416,23,12,Theme.Muted);
            if(list.Items.Count==0)
                Theme.Text(g,selectedJob==null?"没有匹配的技能，请修改搜索词":"没有匹配的技能，可点选中头像取消筛选",414,283,421,50,14,Theme.Muted,false,true);
            using(var pen=new Pen(Theme.Border)) g.DrawLine(pen,21,533,833,533);
            Theme.Text(g,note??"勾选后立即监测，默认提前 10 秒提醒。返回后可逐项调整。",22,542,680,37,13,note==null?Theme.Muted:Theme.Mint);
            Theme.Box(g,done,Theme.Mint,Theme.Mint,8);
            Theme.Text(g,"完成",done.X,done.Y,done.Width,done.Height,14,Theme.Base,true,true);
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing) inputFont.Dispose();
        }
    }
}
