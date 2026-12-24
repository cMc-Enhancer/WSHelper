using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private readonly string chatFile = ProfileStore.Chat;
        private readonly string layoutFile = ProfileStore.Chat;
        private readonly ChatDebuff[] debuffs=ChatDebuff.Create();
        private readonly ChatAlert alert = new ChatAlert();
        private Game chatSelection;
        private ChatWatch watch;
        private int chatOffset;
        private string lastAlert, chatNote;
        private bool chatEnabled, editingAlert;

        private int ChatFooter { get {return OptionsY+37+((debuffs.Length+1)/2)*37;} }
        private int ChatHeight { get {return ChatFooter+127;} }
        private Rectangle SelectDebuffs { get {return new Rectangle(318,OptionsY,88,28);} }
        private Rectangle DebuffRow(int i) {return new Rectangle(22+(i%2)*196,OptionsY+33+(i/2)*37,188,33);}
        private Rectangle DebuffMinus(int i) {var row=DebuffRow(i);return new Rectangle(row.X+99,row.Y+3,25,27);}
        private Rectangle DebuffPlus(int i) {var row=DebuffRow(i);return new Rectangle(row.X+159,row.Y+3,25,27);}
        private Rectangle AlertReset { get { return new Rectangle(196,ChatFooter,89,31); } }
        private Rectangle AlertLock { get { return new Rectangle(292,ChatFooter,114,31); } }
        private Rectangle ChatToggle { get { return new Rectangle(22,ChatFooter+69,210,41); } }
        private Rectangle Preview { get { return new Rectangle(243,ChatFooter+69,163,41); } }
        private const int RowAction=100,MinusAction=200,PlusAction=300;

        private ChatRule[] AllRules()
        {
            return debuffs.Where(d=>d.Enabled).Select(d=>new ChatRule(d)).ToArray();
        }

        private void InitChat()
        {
            LoadAlertLayout();
            alert.PositionSaved += SaveAlertLayout;
            alert.ScaleChanged += delegate(bool save) { if(save) SaveAlertLayout(); else Invalidate(); };
            int pid=0;
            long handle=0;
            try
            {
                if(File.Exists(chatFile))
                {
                    var lines=ProfileStore.Read(chatFile,"Chat");
                    if(lines.Length>=4)
                    {
                        int.TryParse(lines[0],out pid);
                        long.TryParse(lines[1],out handle);
                        // Ignore legacy blue rules, including their master switch
                        // when there is no selected gray status.
                        ChatDebuff.Restore(debuffs,lines.Skip(4));
                        chatEnabled=lines[3]=="1" && debuffs.Any(d=>d.Enabled);
                    }
                }
            }
            catch(IOException) { chatNote="无法读取预警配置"; }
            catch(UnauthorizedAccessException) { chatNote="无法读取预警配置"; }
            chatSelection=games.Find(g=>g.Pid==pid && g.Handle.ToInt64()==handle);
            if (chatSelection==null)
            {
                chatEnabled=false;
                if(pid==0) chatSelection=selected;
                else chatNote="原聊天窗口已关闭，请重新选择";
            }
            chatOffset=Math.Max(0,games.IndexOf(chatSelection)-Rows+1);
            if(chatEnabled) watch=new ChatWatch(chatSelection);
        }

        private void LoadAlertLayout(string source=null)
        {
            try
            {
                var lines=ProfileStore.Read(source??layoutFile,"Alert");
                if(lines.Length==0) return;
                alert.CustomPosition=null;
                int percent,x,y;
                if (lines.Length>0 && int.TryParse(lines[0],out percent) && percent>0)
                    alert.ChangeSize(percent,false);
                alert.Locked=lines.Length>1 && lines[1]=="1";
                if (lines.Length>=4 && int.TryParse(lines[2],out x) && int.TryParse(lines[3],out y)
                    && Math.Abs((long)x)<1000000 && Math.Abs((long)y)<1000000)
                    alert.CustomPosition=new Point(x,y);
                alert.RestoreOffset(lines,4);
            }
            catch(IOException) { chatNote="无法读取预警浮窗设置"; }
            catch(UnauthorizedAccessException) { chatNote="无法读取预警浮窗设置"; }
        }

        private void SaveAlertLayout()
        {
            try
            {
                var location=alert.CustomPosition;
                var lines=new[]{alert.Percent.ToString(), alert.Locked?"1":"0",
                    location.HasValue?location.Value.X.ToString():"",
                    location.HasValue?location.Value.Y.ToString():"",alert.OffsetX,alert.OffsetY};
                ProfileStore.Write(layoutFile,"Alert",lines);
                if(chatSelection!=null && chatSelection.Binding.Id!=null) ProfileStore.Write(chatSelection.ProfileFile,"Alert",lines);
            }
            catch(IOException) { chatNote="无法保存预警浮窗设置"; }
            catch(UnauthorizedAccessException) { chatNote="无法保存预警浮窗设置"; }
            Invalidate();
        }

        private void UpdateAlertPreview()
        {
            if (!editingAlert || page!=Page.Chat || WindowState==FormWindowState.Minimized)
            {
                if (alert.IsPreview) alert.Dismiss();
                return;
            }
            if (alert.Count>0 && !alert.IsPreview) return;
            var preview=AllRules();
            if(preview.Length==0) preview=new[]{new ChatRule(debuffs.First(d=>d.Id==128))};
            alert.ShowAlert(time.ElapsedMilliseconds,chatSelection,
                preview,hud.Visible?hud.Bounds:Rectangle.Empty,true);
        }

        private void SyncChatPreview()
        {
            if (page!=Page.Chat && editingAlert)
            {
                editingAlert=false;
                UpdateAlertPreview();
            }
        }

        private void RefreshChatSelection()
        {
            chatOffset=Math.Max(0,Math.Min(games.Count-Rows,chatOffset));
            if (chatSelection==null) return;
            chatSelection=games.Find(g=>g.Same(chatSelection));
            if (chatSelection==null)
            {
                chatEnabled=false;
                if(watch!=null) watch.Dispose();
                watch=null;
                chatNote="聊天窗口已关闭，请重新选择";
                alert.Dismiss();
            }
        }

        private void SaveChat()
        {
            try
            {
                string key=chatSelection==null?null:chatSelection.Binding.Id;
                var lines=new[]{
                    chatSelection==null || key!=null?"0":chatSelection.Pid.ToString(),
                    chatSelection==null || key!=null?"0":chatSelection.Handle.ToInt64().ToString(),
                    key??"0",chatEnabled?"1":"0"}.Concat(debuffs.Select(d=>d.Encode())).ToArray();
                ProfileStore.Write(chatFile,"Chat",lines);
                if(key!=null) ProfileStore.Write(chatSelection.ProfileFile,"Chat",lines);
            }
            catch(IOException) {chatNote="保存失败，请检查文件夹权限";}
            catch(UnauthorizedAccessException) {chatNote="保存失败，请检查文件夹权限";}
        }

        private void ApplyChat()
        {
            chatNote=null;
            if (chatSelection==null || !debuffs.Any(d=>d.Enabled))
            {
                chatNote=chatSelection==null ? "请选择一个游戏窗口" : "请至少勾选一项灰字状态";
                chatEnabled=false;
            }
            // Keep the previous chat frame while editing this same window.
            if(watch!=null && (!chatEnabled || !watch.IsFor(chatSelection)))
            {
                watch.Dispose();
                watch=null;
            }
            if(chatEnabled)
            {
                if(watch==null) watch=new ChatWatch(chatSelection);
                if(alert.Count>0 && !alert.IsPreview) alert.UpdateIcons(AllRules());
            }
            else if(!alert.IsPreview) alert.Dismiss();
            if(editingAlert) UpdateAlertPreview();
            SaveChat();
            Invalidate();
        }

        private int HitChat(Point p)
        {
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && chatOffset+i<games.Count;i++)
                if (Row(i).Contains(p)) return i;
            for(int i=0;i<debuffs.Length;i++)
            {
                if(DebuffMinus(i).Contains(p)) return MinusAction+i;
                if(DebuffPlus(i).Contains(p)) return PlusAction+i;
                if(DebuffRow(i).Contains(p)) return RowAction+i;
            }
            if (ChatToggle.Contains(p)) return 50;
            if (Preview.Contains(p)) return 51;
            if (AlertReset.Contains(p)) return 52;
            if (AlertLock.Contains(p)) return 53;
            if (SelectDebuffs.Contains(p)) return 54;
            return -1;
        }

        private void ClickChat(int id)
        {
            if(id==10) LoadGames();
            else if (id>=0 && id<Rows)
            {
                Game pick=games[chatOffset+id];
                if (!pick.Same(chatSelection))
                {
                    chatSelection=pick;
                    LoadChatProfile(pick);
                    lastAlert=null;
                    alert.Dismiss();
                    ApplyChat();
                }
            }
            else if(id>=RowAction && id<PlusAction+debuffs.Length && id%100<debuffs.Length)
            {
                var d=debuffs[id%100];
                if(id<MinusAction) d.Enabled=!d.Enabled;
                else
                {
                    int change=((ModifierKeys&Keys.Shift)==0?1:5)*(id<PlusAction?-1:1);
                    d.Seconds=Math.Max(1,Math.Min(300,d.Seconds+change));
                }
                ApplyChat();
            }
            else if (id==50)
            {
                chatEnabled=!chatEnabled;
                ApplyChat();
            }
            else if(id==51)
            {
                if(chatSelection==null) {chatNote="请先选择游戏窗口";Invalidate();return;}
                editingAlert=!editingAlert;
                UpdateAlertPreview();
            }
            else if(id==54)
            {
                bool enable=debuffs.Any(d=>!d.Enabled);
                foreach(var d in debuffs) d.Enabled=enable;
                ApplyChat();
            }
            else if(id==52 || id==53)
            {
                if(id==52)
                {
                    alert.CustomPosition=null;
                    alert.ChangeSize(100,false);
                }
                else alert.Locked=!alert.Locked;
                if(alert.Visible) alert.ApplyLayout();
                SaveAlertLayout();
                if(editingAlert) UpdateAlertPreview();
            }
            Invalidate();
        }

        private void TickChat(long now)
        {
            alert.Step(now);
            if(editingAlert && (!alert.Visible || WindowState==FormWindowState.Minimized)) UpdateAlertPreview();
            if (watch==null) return;
            var result=watch.Poll(now);
            if(result==null || result.Debuffs==null || result.Debuffs.Length==0) return;
            var matches=AllRules().Where(r=>result.Debuffs.Contains(r.DebuffId)).ToArray();
            if(matches.Length==0) return;
            lastAlert=DateTime.Now.ToString("HH:mm:ss")+"  "+string.Join("、",matches.Select(r=>r.Word));
            alert.ShowAlert(now,chatSelection,matches,hud.Visible?hud.Bounds:Rectangle.Empty,false);
            Invalidate();
        }

        private void DrawChatHeader(Graphics g)
        {
            Theme.Text(g,"聊天预警",68,13,190,35,22,Theme.Ink,true);
            Theme.Text(g,"独立选窗，识别怪物施加的灰字状态",69,46,270,20,13,Theme.Muted);
            Theme.Text(g,watch==null?"未启动":"已开启",319,23,87,25,14,watch==null?Theme.Muted:Theme.Mint,true,true);
        }

        private void PaintDebuffs(Graphics g)
        {
            int count=debuffs.Count(d=>d.Enabled);
            Theme.Text(g,"灰字状态",22,OptionsY,75,28,15,Theme.Ink,true);
            Theme.Text(g,count+" / "+debuffs.Length,100,OptionsY,70,28,14,Theme.Mint,true,false,"Segoe UI");
            Theme.Text(g,"提醒时长（秒）",184,OptionsY,123,28,13,Theme.Muted,false,true);
            Button(g,SelectDebuffs,count==debuffs.Length?"取消全选":"全选",54,false);
            for(int i=0;i<debuffs.Length;i++)
            {
                var d=debuffs[i];
                var r=DebuffRow(i);
                bool over=hover==RowAction+i;
                Theme.Box(g,r,d.Enabled?Color.FromArgb(26,56,54):Theme.Panel,
                    d.Enabled?Theme.Mint:over?Theme.Muted:Theme.Border,7);
                SkillIcons.Draw(g,d.Id,new Rectangle(r.X+5,r.Y+4,25,25));
                if(d.Enabled)
                {
                    using(var brush=new SolidBrush(Theme.Mint)) g.FillEllipse(brush,r.X+19,r.Y+18,13,13);
                    using(var pen=new Pen(Theme.Base,1.6f)) g.DrawLines(pen,
                        new[]{new Point(r.X+22,r.Y+24),new Point(r.X+25,r.Y+27),new Point(r.X+29,r.Y+22)});
                }
                Theme.Text(g,d.Name,r.X+34,r.Y,65,33,12,d.Enabled?Theme.Mint:Theme.Ink,true);
                Button(g,DebuffMinus(i),"−",MinusAction+i,false);
                Button(g,DebuffPlus(i),"＋",PlusAction+i,false);
                Theme.Text(g,d.Seconds.ToString(),r.X+125,r.Y,34,33,13,
                    d.Seconds==d.DefaultSeconds?Theme.Ink:Theme.Amber,true,true,"Segoe UI");
            }
            if(debuffs.Length%2!=0)
            {
                var r=DebuffRow(debuffs.Length);
                Theme.Text(g,"按住 Shift 每次调 5 秒",r.X,r.Y,r.Width,r.Height,12,Theme.Muted,false,true);
            }
        }

        private void PaintChat(Graphics g)
        {
            PaintDebuffs(g);
            int y=ChatFooter;
            Theme.Text(g,"预警浮窗   "+alert.Percent+"%",22,y,165,31,14,Theme.Ink,true);
            Button(g,AlertReset,"还原布局",52,false);
            Button(g,AlertLock,alert.Locked?"解除锁定":"锁定并穿透",53,alert.Locked);
            string info=chatNote??(watch==null?"请保持聊天框展开，监测最近 "+ChatFrame.Lines+" 行。":watch.Status);
            if(chatNote==null && watch!=null && lastAlert!=null && watch.Status.Contains("最近"))
                info="上次预警   "+lastAlert;
            if(editingAlert) info=alert.Locked?"已锁定，解除锁定后可以拖动和缩放。":
                "拖动图标移动，拖动绿色斜线缩放，双击斜线还原大小。";
            if(hover>=RowAction && hover%100<debuffs.Length)
            {
                var d=debuffs[hover%100];
                info=d.Name+"  ·  "+d.Hint+"  ·  默认 "+d.DefaultSeconds+" 秒";
            }
            Theme.Text(g,info,22,y+34,385,29,12,chatNote==null?Theme.Muted:Theme.Amber);
            Button(g,ChatToggle,watch==null?"开启预警":"停止预警",50,false,watch==null);
            Button(g,Preview,editingAlert?"完成调整":"预览与调整",51,true);
        }
    }
}
