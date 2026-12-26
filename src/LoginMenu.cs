using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        readonly string loginPath=Path.Combine(ProfileStore.Root,"Login.dat");
        readonly LoginSession loginSession=new LoginSession();
        Game loginSelection;
        int loginOffset,profileOffset;
        string loginNote;
        List<LoginProfile> loginProfiles;
        const int LoginRows=5;
        int dragSource=-1,dragTarget=-1;
        bool gripGesture;
        long dragScrollAt;
        Point dragPoint;
        int VisibleProfiles {get{return loginProfiles==null?0:Math.Min(LoginRows,loginProfiles.Count);}}
        int LoginHeight
        {
            get
            {
                return 116+46*VisibleProfiles;
            }
        }

        void ShowLogin()
        {
            loginNote=null;
            try { loginProfiles=LoginProfile.Load(loginPath); }
            catch { loginProfiles=null; loginNote="无法解密 Login.dat，请检查 Windows 用户或恢复备份。"; }
            ScrollProfiles(0);
            Navigate(Page.Login);
        }
        void RefreshLoginSelection()
        {
            loginOffset=Math.Max(0,Math.Min(games.Count-Rows,loginOffset));
            if(loginSelection==null) return;
            loginSelection=games.Find(g=>g.Same(loginSelection));
            if(loginSelection==null && loginProfiles!=null) loginNote="原窗口已关闭，请重新选择。";
        }
        void ScrollProfiles(int step)
        {
            int count=loginProfiles==null?0:loginProfiles.Count;
            profileOffset=Math.Max(0,Math.Min(count-LoginRows,profileOffset+step));
            Invalidate();
        }
        Rectangle LoginButton(int id)
        {
            if(id==700) return new Rectangle(22,OptionsY+6+VisibleProfiles*46,384,36);
            bool edit=(id-710)%2!=0;
            return new Rectangle(edit?330:232,OptionsY+4+(id-710)/2*46,edit?76:90,34);
        }
        Rectangle Grip(int row) { return new Rectangle(22,OptionsY+4+row*46,32,34); }
        bool BeginLoginDrag(Point p)
        {
            int id=HitLogin(p);
            if(id<730 || id>=730+VisibleProfiles) return false;
            dragSource=dragTarget=profileOffset+id-730;
            dragPoint=p;
            dragScrollAt=time.ElapsedMilliseconds+350;
            Capture=true;
            Cursor=Cursors.SizeNS;
            Invalidate();
            return true;
        }
        void MoveLoginDrag(Point p)
        {
            dragPoint=p;
            int row=Math.Max(0,Math.Min(VisibleProfiles-1,(p.Y-OptionsY+2)/46));
            dragTarget=profileOffset+row;
            Invalidate();
        }
        void TickLoginDrag(long now)
        {
            if(now<dragScrollAt) return;
            int step=dragPoint.Y<OptionsY+8?-1:dragPoint.Y>OptionsY+VisibleProfiles*46-10?1:0;
            if(step==0) return;
            dragScrollAt=now+240;
            ScrollProfiles(step);
            MoveLoginDrag(dragPoint);
        }
        void CancelLoginDrag()
        {
            if(dragSource<0) return;
            dragSource=dragTarget=-1;
            Capture=false;
            Cursor=Cursors.Default;
            hover=-1;
            Invalidate();
        }
        void EndLoginDrag(Point p)
        {
            MoveLoginDrag(p);
            int from=dragSource,to=dragTarget;
            CancelLoginDrag();
            if(from==to || !ClientRectangle.Contains(p)) return;
            var next=new List<LoginProfile>(loginProfiles);
            var moved=next[from];
            next.RemoveAt(from);
            next.Insert(to,moved);
            if(CommitLogin(next)) loginNote=null;
        }
        int ProfileAt(int i)
        {
            if(dragSource<0) return i;
            if(i==dragTarget) return dragSource;
            if(i>=dragSource && i<dragTarget) return i+1;
            if(i<=dragSource && i>dragTarget) return i-1;
            return i;
        }
        int HitLogin(Point p)
        {
            int game=HitGameList(p);
            if(game>=0 || loginProfiles==null) return game;
            if(LoginButton(700).Contains(p)) return 700;
            for(int i=0;i<VisibleProfiles;i++)
            {
                if(Grip(i).Contains(p)) return 730+i;
                for(int id=710+i*2;id<712+i*2;id++)
                    if(LoginButton(id).Contains(p)) return id;
            }
            return -1;
        }
        void PaintLogin(Graphics g)
        {
            Theme.Text(g,"快捷登录",68,21,202,35,22,Theme.Ink,true);
            DrawPageNotice(g,"自动登录涉及自动操作游戏，有封号风险，酌情使用");
            DrawGameList(g);
            int y=OptionsY,count=loginProfiles==null?0:loginProfiles.Count;
            for(int i=0;i<VisibleProfiles;i++)
            {
                int id=710+2*i,index=profileOffset+i;
                var grip=Grip(i);
                if(index==dragTarget) Theme.Box(g,new Rectangle(20,grip.Y-4,388,42),Color.FromArgb(25,51,50),Theme.Mint,9);
                using(var dots=new SolidBrush(index==dragTarget || hover==730+i ? Theme.Mint:Theme.Muted))
                    for(int dx=0;dx<2;dx++) for(int dy=0;dy<3;dy++)
                        g.FillEllipse(dots,grip.X+8+dx*7,grip.Y+8+dy*7,3,3);
                Theme.Text(g,loginProfiles[ProfileAt(index)].Name,56,grip.Y,166,34,15,Theme.Ink,true);
                Button(g,LoginButton(id),"登录",id,false,loginSelection!=null && !loginSelection.Minimized);
                Button(g,LoginButton(id+1),"编辑",id+1,false);
            }
            if(count>LoginRows)
            {
                int height=LoginRows*46-8;
                int thumb=Math.Max(16,height*LoginRows/count);
                using(var brush=new SolidBrush(Theme.Border)) g.FillRectangle(brush,414,y+2,3,height);
                using(var brush=new SolidBrush(Theme.Muted)) g.FillRectangle(brush,414,y+2+(height-thumb)*profileOffset/(count-LoginRows),3,thumb);
            }
            if(loginProfiles!=null) Button(g,LoginButton(700),"＋ 新增 Profile",700,false);
            string hint=loginSession.Active?"已授权 · 登录后自动点击「连接」。":"登录后自动点击「连接」，高权限游戏首次需授权。";
            Theme.Text(g,loginNote??hint,22,y+LoginHeight-62,384,23,13,loginNote==null?Theme.Muted:Theme.Amber);
            Theme.Text(g,"登录会覆盖剪贴板，操作期间请勿切换窗口或移动鼠标。",22,y+LoginHeight-40,384,22,13,Theme.Muted);
        }
        void ClickLogin(int id)
        {
            if(id<0) return;
            if(id==10) { LoadGames();return; }
            if(loginProfiles!=null) loginNote=null;
            Invalidate();
            if(id<Rows && id+loginOffset<games.Count)
            {
                loginSelection=games[id+loginOffset];
                return;
            }
            if(loginProfiles==null) return;
            if(id==700) { EditLogin(null);return; }
            if(id<710 || id>=710+VisibleProfiles*2) return;
            var profile=loginProfiles[profileOffset+(id-710)/2];
            if((id-710)%2==0) Login(profile);
            else EditLogin(profile);
        }

        void LoginFailed(string text) { loginNote=text; Invalidate(); }
        bool CommitLogin(List<LoginProfile> next)
        {
            try { LoginProfile.Save(loginPath,next); }
            catch { LoginFailed("无法保存 Login.dat，请检查 Config 目录写入权限。"); return false; }
            loginProfiles=next;
            LoadGames();
            ScrollProfiles(0);
            return true;
        }
        void EditLogin(LoginProfile old)
        {
            using(var form=new LoginEditor(old!=null,Icon))
            {
                if(old!=null)
                {
                    try { form.LoadProfile(old); }
                    catch { LoginFailed("无法解密该 Profile。"); return; }
                }
                form.SaveProfile=delegate(string name,string account,string password)
                {
                    if(loginProfiles.Exists(p=>p!=old && String.Equals(name,p.Name,StringComparison.OrdinalIgnoreCase)))
                        return "Profile 名称已存在。";
                    try
                    {
                        if(old!=null && password.Length==0) password=old.Open()[1];
                        if(!LoginProfile.Valid(name)||!LoginProfile.Valid(account)||!LoginProfile.Valid(password))
                            return "请填写名称、账号和密码，不能包含控制字符。";
                        var profile=LoginProfile.Create(name,account,password);
                        var next=new List<LoginProfile>(loginProfiles);
                        if(old==null) next.Add(profile); else next[next.IndexOf(old)]=profile;
                        if(!CommitLogin(next)) return loginNote;
                        if(old==null) ScrollProfiles(next.Count);
                        return null;
                    }
                    catch { return "加密失败，未保存。"; }
                };
                if(old!=null) form.DeleteProfile=delegate {
                    if(MessageBox.Show(form,"删除「"+old.Name+"」的本地登录配置？","快捷登录",
                        MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                        return "";
                    var next=new List<LoginProfile>(loginProfiles);
                    next.Remove(old);
                    return CommitLogin(next)?null:loginNote;
                };
                form.ShowDialog(this);
            }
        }
        void Login(LoginProfile p)
        {
            var game=loginSelection;
            if(game==null || !game.Update() || game.Minimized) { LoginFailed("请先还原游戏窗口，刷新并选择目标。"); return; }
            try
            {
                if(LoginSession.NeedsElevation(game.Pid)) loginSession.Run(game,p);
                else new LoginInput(game,Handle).Run(p);
                Navigate(Page.Home);
            }
            catch(InvalidOperationException ex) { LoginFailed(ex.Message); Activate(); }
            catch { LoginFailed("登录中止，请检查游戏画面和剪贴板。"); Activate(); }
        }
    }
}
