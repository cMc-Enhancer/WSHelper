using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class LoginEditor : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int property,ref int value,int size);
        internal Func<string,string,string,string> SaveProfile;
        internal Func<string> DeleteProfile;
        readonly TextBox[] fields=new TextBox[3];
        readonly string[] labels={"Profile 名称","游戏账号","密码"};
        readonly CheckBox reveal=new RevealCheck();
        readonly Button copy;
        readonly string heading;
        string message;
        bool success;

        internal LoginEditor(bool editing,Icon icon)
        {
            heading=editing?"编辑 Profile":"新增 Profile";
            Text="WSHelper · 快捷登录";
            Icon=icon;
            AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(428,420);
            DoubleBuffered=true;
            BackColor=Theme.Base;
            Font=new Font("Microsoft YaHei UI",15,FontStyle.Regular,GraphicsUnit.Pixel);
            for(int i=0;i<fields.Length;i++)
            {
                var box=FieldBox(i);
                var field=new TextBox {
                    AccessibleName=labels[i], TabIndex=i, MaxLength=i==0?32:128,
                    BorderStyle=BorderStyle.None, BackColor=Theme.Panel, ForeColor=Theme.Ink,
                    PasswordChar=i==2?'●':'\0', Width=box.Width-26,
                    Location=new Point(box.X+13,box.Y+11)
                };
                field.GotFocus+=delegate { Invalidate(); };
                field.LostFocus+=delegate { Invalidate(); };
                field.TextChanged+=delegate { Notice(null,false); };
                fields[i]=field;
                Controls.Add(field);
            }
            reveal.SetBounds(22,301,145,32);
            reveal.TabIndex=3;
            Controls.Add(reveal);
            copy=AddButton("复制密码",316,301,91,33,4,delegate { CopyPassword(); });
            copy.Enabled=false;
            reveal.CheckedChanged+=delegate {
                var password=fields[2];
                int start=password.SelectionStart,length=password.SelectionLength;
                password.PasswordChar=reveal.Checked?'\0':'●';
                password.Select(start,length);
                copy.Enabled=reveal.Checked && password.TextLength>0;
                Notice(null,false);
            };
            fields[2].TextChanged+=delegate { copy.Enabled=reveal.Checked && fields[2].TextLength>0; };
            fields[2].KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyData!=(Keys.Control|Keys.C) && e.KeyData!=(Keys.Control|Keys.Insert)) return;
                e.SuppressKeyPress=true;
                if(reveal.Checked) CopyPassword();
            };
            AcceptButton=AddButton("保存",295,357,112,42,5,delegate {
                Finish(SaveProfile(fields[0].Text.Trim(),fields[1].Text,fields[2].Text));
            });
            CancelButton=AddButton("取消",197,357,90,42,6,delegate { DialogResult=DialogResult.Cancel; });
            if(editing) AddButton("删除",21,357,82,42,7,delegate { Finish(DeleteProfile()); });
        }

        internal void LoadProfile(LoginProfile profile)
        {
            string[] data=profile.Open();
            try
            {
                fields[0].Text=profile.Name;
                fields[1].Text=data[0];
                fields[2].Text=data[1];
            }
            finally { Array.Clear(data,0,data.Length); }
        }

        void CopyPassword()
        {
            var password=fields[2];
            if(!reveal.Checked || password.TextLength==0) return;
            try
            {
                string value=password.Focused && password.SelectionLength>0?password.SelectedText:password.Text;
                LoginClipboard.CopyForUser(Handle,value);
                Notice("已复制",true);
            }
            catch { Notice("复制失败，剪贴板正忙",false); }
        }
        void Notice(string text,bool ok)
        {
            message=text;
            success=ok;
            Invalidate();
        }
        void Finish(string error)
        {
            if(error==null) DialogResult=DialogResult.OK;
            else Notice(error,false);
        }
        Button AddButton(string label,int x,int y,int w,int h,int order,EventHandler handler)
        {
            var button=new EditorButton {Text=label,AccessibleName=label,Bounds=new Rectangle(x,y,w,h),
                TabIndex=order,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=Theme.Base};
            button.Click+=handler;
            Controls.Add(button);
            return button;
        }
        static Rectangle FieldBox(int index) { return new Rectangle(22,88+index*80,384,43); }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark=1;
            DwmSetWindowAttribute(Handle,20,ref dark,4);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            for(int i=0;i<3;i++) if(FieldBox(i).Contains(e.Location)) fields[i].Focus();
            base.OnMouseDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Theme.Text(g,heading,22,14,384,35,22,Theme.Ink,true);
            for(int i=0;i<3;i++)
            {
                var box=FieldBox(i);
                Theme.Text(g,labels[i],22,box.Y-30,384,25,14,Theme.Ink,true);
                Theme.Box(g,box,Theme.Panel,fields[i].Focused?Theme.Mint:Theme.Border,9);
            }
            if(!String.IsNullOrEmpty(message))
            {
                if(success) Theme.Text(g,message,169,301,137,32,13,Theme.Mint,false,true);
                else Theme.Text(g,message,22,332,384,24,13,Theme.Amber);
            }
        }

        sealed class EditorButton : Button
        {
            bool over;
            internal EditorButton()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque,true);
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e);over=true;Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e);over=false;Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Theme.Base);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                bool hot=Enabled && (over || (Focused && ShowFocusCues));
                bool primary=Text=="保存",danger=Text=="删除";
                Color fill=primary?(hot?Color.FromArgb(117,239,204):Theme.Mint):
                    danger && hot?Color.FromArgb(72,39,47):hot?Theme.Border:Theme.Panel;
                Theme.Box(g,new Rectangle(1,1,Width-3,Height-3),fill,
                    primary?fill:hot?(danger?Theme.Red:Theme.Muted):Theme.Border,8);
                Theme.Text(g,Text,0,0,Width,Height,primary?15:14,
                    !Enabled?Theme.Muted:primary?Theme.Base:danger?Theme.Red:Theme.Ink,primary,true);
            }
        }
        sealed class RevealCheck : CheckBox
        {
            internal RevealCheck()
            {
                Text=AccessibleName="显示密码";
                Cursor=Cursors.Hand;
                FlatStyle=FlatStyle.Flat;
                AutoSize=false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque,true);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Theme.Base);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                Theme.Box(g,new Rectangle(1,7,17,17),Checked?Theme.Mint:Theme.Panel,
                    Checked || Focused?Theme.Mint:Theme.Muted,4);
                if(Checked) using(var pen=new Pen(Theme.Base,2))
                    g.DrawLines(pen,new[]{new Point(5,15),new Point(9,19),new Point(15,12)});
                Theme.Text(g,Text,27,0,112,32,14,Checked?Theme.Mint:Theme.Ink);
            }
        }
    }
}
