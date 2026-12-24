using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private readonly List<BuffSession> buffSessions=new List<BuffSession>();
        private BuffSession buffs;
        private string buffNote;
        private int buffOffset,cooldownOffset;
        private int StatusOffset {get {return page==Page.Cooldowns?cooldownOffset:buffOffset;}}
        private long buffTick;
        private Rectangle BuffSlot(int i) {return new Rectangle(22+i%8*49,OptionsY+59,42,42);}
        private Rectangle BuffRow(int i) {return new Rectangle(22,OptionsY+161+i*47,384,43);}
        private Rectangle BuffMinus(int i){return new Rectangle(239,BuffRow(i).Y+6,30,31);}
        private Rectangle BuffPlus(int i){return new Rectangle(326,BuffRow(i).Y+6,30,31);}
        private Rectangle BuffRemove(int i){return new Rectangle(367,BuffRow(i).Y+5,34,33);}
        private Rectangle PrevRule {get {return new Rectangle(333,OptionsY+124,33,29);}}
        private Rectangle NextRule {get {return new Rectangle(373,OptionsY+124,33,29);}}
        private Rectangle BuffPreview {get {return new Rectangle(22,OptionsY+345,146,42);}}
        private Rectangle BuffReset {get {return new Rectangle(178,OptionsY+345,99,42);}}
        private Rectangle BuffLock {get {return new Rectangle(287,OptionsY+345,119,42);}}

        private BuffSession cooldownSelection;
        private BuffSession StatusSession {get {return page==Page.Cooldowns?cooldownSelection:buffs;}}
        private Rectangle OpenCatalog {get {return new Rectangle(22,OptionsY+4,143,39);}}
        private Rectangle SwitchIcons {get {return new Rectangle(356,OptionsY+6,50,35);}}
        private static string BuffPath(BuffSession session,bool cooldown=false)
        {
            return session.Game.ProfileFile;
        }
        private void SaveBuffs(BuffSession s) {SaveStatus(s,false);}
        private void SaveStatus(BuffSession s,bool cooldown)
        {
            if(s.Disposed) return;
            try
            {
                var panel=cooldown?s.CooldownPanel:s.Panel;
                var p=panel.Offset;
                bool isLocked=cooldown?s.CooldownLocked:s.Locked;
                var header=new[]{panel.Percent.ToString(),isLocked?"1":"0",
                    p.HasValue?p.Value.X.ToString():"",p.HasValue?p.Value.Y.ToString():""};
                var rules=cooldown?s.Cooldowns.AsEnumerable():s.Rules.AsEnumerable();
                ProfileStore.Write(BuffPath(s,cooldown),cooldown?"cooldown":"buff",header.Concat(rules.Select(r=>r.Encode())));
                buffNote=null;
            }
            catch(IOException) {buffNote="提醒配置保存失败";}
            catch(UnauthorizedAccessException) {buffNote="无法保存，请检查文件夹权限";}
            buffTick=0;
            Invalidate();
        }

        private void LoadBuffs(BuffSession s,bool cooldown=false)
        {
            try
            {
                if(!File.Exists(BuffPath(s,cooldown))) return;
                var lines=ProfileStore.Read(BuffPath(s,cooldown),cooldown?"cooldown":"buff");
                if(lines.Length<4) return;
                var panel=cooldown?s.CooldownPanel:s.Panel;
                int p,x,y;
                if(int.TryParse(lines[0],out p)) panel.ChangeSize(p,false);
                if(cooldown) s.CooldownLocked=lines[1]=="1";
                else s.Locked=lines[1]=="1";
                if(int.TryParse(lines[2],out x)&&int.TryParse(lines[3],out y) &&
                    x>=0 && x<16384 && y>=0 && y<16384) panel.Offset=new Point(x,y);
                foreach(var line in lines.Skip(4))
                {
                    var rule=BuffRule.Decode(line);
                    if(rule==null) continue;
                    if(rule.Cooldown!=cooldown) {rule.Dispose();continue;}
                    if(cooldown)
                    {
                        var original=Array.Find(s.Cooldowns,r=>r.Skill==rule.Skill);
                        if(original!=null) {original.Enabled=rule.Enabled;original.Threshold=rule.Threshold;}
                        rule.Dispose();
                    }
                    else if(rule.Skill==null || s.FindSkill(rule.Skill)==null) s.Rules.Add(rule);
                    else rule.Dispose();
                    if(s.Rules.Count==BuffVision.Slots && !cooldown) break;
                }
            }
            catch(IOException){buffNote="无法读取提醒配置";}
            catch(UnauthorizedAccessException){buffNote="无法读取提醒配置";}
        }

        private void RefreshBuffs()
        {
            buffOffset=Math.Max(0,Math.Min(games.Count-Rows,buffOffset));
            cooldownOffset=Math.Max(0,Math.Min(games.Count-Rows,cooldownOffset));
            for(int i=buffSessions.Count-1;i>=0;i--)
            {
                var s=buffSessions[i];
                if(games.Exists(g=>g.Same(s.Game))) continue;
                if(s==buffs) buffs=null;
                if(s==cooldownSelection) cooldownSelection=null;
                s.Dispose();
                buffSessions.RemoveAt(i);
            }
            foreach(var game in games)
            {
                if(buffSessions.Exists(t=>t.Game.Same(game))) continue;
                var s=new BuffSession(game);
                LoadBuffs(s);
                LoadBuffs(s,true);
                s.CooldownPanel.PositionSaved+=delegate{SaveStatus(s,true);};
                s.CooldownPanel.ScaleChanged+=delegate(bool save){if(save) SaveStatus(s,true);};
                s.Panel.PositionSaved+=delegate {SaveBuffs(s);};
                s.Panel.ScaleChanged+=delegate(bool save){if(save) SaveBuffs(s);};
                buffSessions.Add(s);
            }
            if(buffs==null) buffs=buffSessions.FirstOrDefault();
            if(cooldownSelection==null) cooldownSelection=buffSessions.FirstOrDefault();
        }

        private void TickBuffs(long now)
        {
            if(now<buffTick) return;
            buffTick=now+90;
            foreach(var s in buffSessions)
            {
                bool editing=StatusPage && s==StatusSession && WindowState!=FormWindowState.Minimized;
                if((!editing && !s.Enabled && !s.CooldownEnabled) || !s.Game.Update() || s.Game.Minimized)
                {
                    s.Pause();
                    continue;
                }
                if(s.Feed==null) s.Feed=new BuffFeed(s.Game);
                var frame=s.Feed.Poll(now,s.CooldownEnabled);
                if(frame!=null) s.Read(frame);
                else if(!s.Feed.Valid) s.ResetReadings();
                bool preview=editing && page==Page.Buffs && s.Preview;
                var items=s.Rules.Where(r=>r.Enabled && (preview || r.Warning && s.Feed.Valid)).ToList();
                if(items.Count!=0 || s.Panel.Visible) s.Panel.Display(s.Game,items,s.Locked);
                bool test=editing && page==Page.Cooldowns && s.CooldownPreview;
                var cd=s.Cooldowns.Where(r=>r.Enabled && (test || r.Warning && s.Feed.Valid)).ToList();
                if(cd.Count!=0 || s.CooldownPanel.Visible) s.CooldownPanel.Display(s.Game,cd,s.CooldownLocked);
            }
        }

        private int HitBuffs(Point p)
        {
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && StatusOffset+i<games.Count;i++) if(Row(i).Contains(p)) return i;
            if(StatusSession==null) return -1;
            if(page==Page.Cooldowns) return HitCooldowns(p);
            if(OpenCatalog.Contains(p)) return 165;
            if(buffs.Icons.Count>8 && SwitchIcons.Contains(p)) return 166;
            for(int i=0;i<8 && i+buffs.IconOffset<buffs.Icons.Count;i++) if(BuffSlot(i).Contains(p)) return 100+i+buffs.IconOffset;
            for(int i=0;i<3 && i+buffs.Offset<buffs.Rules.Count;i++)
            {
                if(BuffMinus(i).Contains(p)) return 130+i;
                if(BuffPlus(i).Contains(p)) return 140+i;
                if(BuffRemove(i).Contains(p)) return 150+i;
                if(BuffRow(i).Contains(p)) return 120+i;
            }
            if(PrevRule.Contains(p)) return 160;
            if(NextRule.Contains(p)) return 161;
            if(BuffPreview.Contains(p)) return 162;
            if(BuffReset.Contains(p)) return 163;
            if(BuffLock.Contains(p)) return 164;
            return -1;
        }

        private void WheelBuffs(MouseEventArgs e)
        {
            int step=Math.Sign(e.Delta);
            if(e.Y<OptionsY)
            {
                int next=Math.Max(0,Math.Min(games.Count-Rows,StatusOffset-step));
                if(page==Page.Cooldowns) cooldownOffset=next;
                else buffOffset=next;
            }
            else if(page==Page.Cooldowns) WheelCooldowns(e,step);
            else if(buffs!=null)
            {
                for(int i=0;i<3 && buffs.Offset+i<buffs.Rules.Count;i++)
                    if(e.X>=231 && e.X<360 && BuffRow(i).Contains(e.Location))
                    {
                        AdjustRule(buffs.Rules[buffs.Offset+i],step);
                        SaveBuffs(buffs);
                        return;
                    }
                ScrollRules(-step);
            }
            Invalidate();
        }

        private void ScrollRules(int count)
        {
            buffs.Offset=Math.Max(0,Math.Min(buffs.Rules.Count-3,buffs.Offset+count));
            Invalidate();
        }

        private static void AdjustRule(BuffRule r,int change)
        {
            r.Threshold=Math.Max(1,Math.Min(60,r.Threshold+change*((ModifierKeys&Keys.Shift)!=0?5:1)));
        }

        private void ClickBuffs(int id)
        {
            if(id<0) return;
            if(id==10){LoadGames();return;}
            if(id<Rows)
            {
                if(StatusSession!=null) StatusSession.Preview=StatusSession.CooldownPreview=false;
                var config=buffSessions.Find(s=>s.Game.Same(games[StatusOffset+id]));
                if(page==Page.Cooldowns) cooldownSelection=config;
                else buffs=config;
                buffNote=null;
                buffTick=0;
                Invalidate();
                return;
            }
            if(page==Page.Cooldowns) {ClickCooldowns(id);return;}
            if(buffs==null) return;
            if(id==165)
            {
                using(var picker=new SkillPicker(buffs,SaveBuffs)) picker.ShowDialog(this);
                Invalidate();
                return;
            }
            if(id==166){buffs.IconOffset=buffs.IconOffset==0?8:0;Invalidate();return;}
            if(id>=100 && id<116)
            {
                var icon=buffs.Icons[id-100];
                var r=buffs.Find(icon);
                if(r==null)
                {
                    if(buffs.Rules.Count>=BuffVision.Slots) {buffNote="请先删除不再需要的提醒";Invalidate();return;}
                    r=icon.Skill!=null && icon.Skill.AsBuff?new BuffRule(icon.Skill):new BuffRule(icon);
                    r.Observe(icon);
                    buffs.Rules.Add(r);
                }
                else r.Enabled=!r.Enabled;
                buffs.Offset=Math.Max(0,Math.Min(buffs.Rules.Count-3,buffs.Rules.IndexOf(r)));
            }
            else if(id>=120 && id<160)
            {
                var r=buffs.Rules[buffs.Offset+id%10];
                if(id<130) r.Enabled=!r.Enabled;
                else if(id<150) AdjustRule(r,id<140?-1:1);
                else
                {
                    buffs.Panel.Hide();
                    buffs.Rules.Remove(r);
                    r.Dispose();
                    ScrollRules(0);
                }
            }
            else if(id==160 || id==161){ScrollRules(id==160?-3:3);return;}
            else if(id==162)
            {
                if(!buffs.Enabled) {buffNote="请先从技能库或当前图标添加 Buff";Invalidate();return;}
                buffs.Preview=!buffs.Preview;
            }
            else if(id==163){buffs.Panel.CustomPosition=null;buffs.Panel.ChangeSize(100,false);}
            else if(id==164) buffs.Locked=!buffs.Locked;
            if(!buffs.Enabled) buffs.Preview=false;
            SaveBuffs(buffs);
        }

        private void PaintBuffs(Graphics g)
        {
            Theme.Text(g,"Buff 提醒",68,13,188,35,22,Theme.Ink,true);
            Theme.Text(g,"每个窗口独立设置，切走后继续监测",69,46,280,20,13,Theme.Muted);
            int count=buffSessions.Count(s=>s.Enabled);
            Theme.Text(g,count+" 个已开启",296,17,110,30,13,count==0?Theme.Muted:Theme.Mint,true,true);
            DrawGameList(g);
            if(buffs==null) return;
            int y=OptionsY;
            Button(g,OpenCatalog,"＋  从技能库添加",165,false,true);
            string state=buffs.Game.Minimized?"已最小化，暂停监测":buffs.Feed==null?"正在读取":buffs.Feed.Status;
            Theme.Text(g,state,171,y+5,buffs.Tiles.Count>8?181:235,37,13,Theme.Muted,false,true);
            if(buffs.Tiles.Count>8) Button(g,SwitchIcons,buffs.IconOffset==0?"后 8 个":"前 8 个",166,false);
            if(buffs.Tiles.Count==0)
            {
                Theme.Box(g,new Rectangle(22,y+55,384,52),Theme.Panel,Theme.Border,8);
                Theme.Text(g,"可直接搜索技能，也可点击当前图标添加",25,y+59,378,43,13,Theme.Muted,false,true);
            }
            for(int i=buffs.IconOffset;i<buffs.Tiles.Count && i<buffs.IconOffset+8;i++)
            {
                var slot=BuffSlot(i);
                var rule=buffs.Find(buffs.Icons[i]);
                bool on=rule!=null && rule.Enabled;
                Theme.Box(g,slot,Theme.Panel,on?Theme.Mint:hover==100+i?Theme.Muted:Theme.Border,7);
                BuffPanel.DrawIcon(g,buffs.Tiles[i],new Rectangle(slot.X+5,slot.Y+5,32,32));
                if(on) CheckMark(g,slot.Right-13,slot.Bottom-13);
            }
            Theme.Text(g,"已添加  "+buffs.Rules.Count,22,y+123,110,30,14,Theme.Ink,true);
            Theme.Text(g,"提前提醒  ·  1 至 60 秒",145,y+123,173,30,13,Theme.Muted);
            Button(g,PrevRule,"‹",160,false);
            Button(g,NextRule,"›",161,false);
            if(buffs.Rules.Count==0)
            {
                Theme.Box(g,new Rectangle(22,y+161,384,137),Theme.Panel,Theme.Border,9);
                Theme.Text(g,"从技能库选中后立即开始监测",30,y+189,368,40,15,Theme.Ink,true,true);
                Theme.Text(g,"默认剩 10 秒提醒，缺失时持续显示到补上",30,y+224,368,35,13,Theme.Muted,false,true);
            }
            for(int i=0;i<3 && i+buffs.Offset<buffs.Rules.Count;i++)
            {
                var r=buffs.Rules[i+buffs.Offset];
                var row=BuffRow(i);
                Theme.Box(g,row,Theme.Panel,hover==120+i?Theme.Mint:Theme.Border,8);
                if(r.Enabled) CheckMark(g,33,row.Y+13);
                else Theme.Box(g,new Rectangle(33,row.Y+13,16,16),Theme.Base,Theme.Muted,4);
                BuffPanel.DrawRule(g,r,new Rectangle(62,row.Y+5,32,32));
                string label=buffs.Feed==null || !buffs.Feed.Valid ? (r.Enabled?"等待画面":"已停用") : r.State;
                Theme.Text(g,r.Skill==null?"自选图标":r.Skill.Name,105,row.Y+1,131,21,13,Theme.Ink,true);
                Theme.Text(g,label,105,row.Y+22,131,19,12,r.Warning?Theme.Amber:r.Enabled?Theme.Mint:Theme.Muted);
                Button(g,BuffMinus(i),"−",130+i,false);
                Button(g,BuffPlus(i),"＋",140+i,false);
                Theme.Text(g,r.Threshold+" 秒",270,row.Y+3,55,36,13,Theme.Ink,true,true);
                Theme.Text(g,"×",368,row.Y+2,32,36,18,hover==150+i?Theme.Red:Theme.Muted,true,true);
            }
            string tip=buffs.Preview ? (buffs.Locked?"先解除锁定，再拖动图标或绿色斜线。":"在游戏窗口内拖动，拖动绿色斜线缩放。") :
                "滚轮调秒数，按住 Shift 每次调 5 秒。位置与大小自动保存。";
            Theme.Text(g,buffNote??tip,22,y+303,386,34,12,Theme.Muted);
            Button(g,BuffPreview,buffs.Preview?"完成调整":"预览与调整",162,buffs.Preview);
            Button(g,BuffReset,"还原布局",163,false);
            Button(g,BuffLock,buffs.Locked?"解除锁定":"锁定并穿透",164,buffs.Locked);
        }

        private static void CheckMark(Graphics g,int x,int y)
        {
            Theme.Box(g,new Rectangle(x,y,16,16),Theme.Mint,Theme.Mint,4);
            using(var pen=new Pen(Theme.Base,2))g.DrawLines(pen,new[]{new Point(x+3,y+8),new Point(x+7,y+12),new Point(x+13,y+4)});
        }
    }
}
