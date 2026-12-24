using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace WSHelper
{
    internal sealed class BuffRule : IDisposable
    {
        public readonly BuffIcon Reference;
        public readonly SkillInfo Skill;
        public readonly bool Cooldown;
        private readonly Bitmap savedPicture;
        private Bitmap currentPicture;
        public Bitmap Picture {get {return currentPicture??savedPicture;}}
        public bool Enabled;
        public int Threshold;
        public BuffIcon Current {get; private set;}
        private int missed;
        public bool Missing {get {return missed>=3;}}
        public bool Warning {get {return Enabled && (Missing || (Current!=null && Current.Seconds>=0 &&
            (Cooldown ? Current.Seconds<Threshold : Current.Seconds<=Threshold)));}}
        public string State
        {
            get
            {
                if(!Enabled) return "已停用";
                if(Missing) return Cooldown?"已就绪":"缺失";
                if(Current==null) return "核对中";
                if(Cooldown && Current.Seconds<0 && Current.Minutes<1) return "冷却中";
                return Current.Remaining;
            }
        }

        public BuffRule(SkillInfo skill,bool cooldown=false,int threshold=10,bool enabled=true)
        {
            Skill=skill;Cooldown=cooldown;
            Reference=skill.Reference;
            savedPicture=new Bitmap(skill.Picture);
            Threshold=Math.Max(1,Math.Min(60,threshold));
            Enabled=enabled;
        }

        public BuffRule(BuffIcon icon,int threshold=10,bool enabled=true)
        {
            Reference=icon;
            savedPicture=icon.Image();
            Threshold=Math.Max(1,Math.Min(60,threshold));
            Enabled=enabled;
        }
        public void Observe(BuffIcon icon)
        {
            if(icon==null)
            {
                if(missed<3) missed++;
                if(Missing) ClearCurrent();
            }
            else
            {
                missed=0;
                if(Skill==null && (Current==null || Current.Seconds!=icon.Seconds || Current.Minutes!=icon.Minutes))
                {
                    ClearCurrent();
                    currentPicture=icon.Image();
                }
                Current=icon;
            }
        }
        private void ClearCurrent()
        {
            if(currentPicture!=null) currentPicture.Dispose();
            currentPicture=null;
            Current=null;
        }
        public void Reset() { ClearCurrent();missed=0; }
        public void Dispose() { ClearCurrent();savedPicture.Dispose(); }

        public string Encode()
        {
            if(Skill!=null) return Threshold+" "+(Enabled?"1":"0")+" "+(Cooldown?"cd:":"id:")+Skill.Id;
            using(var stream=new MemoryStream())
            {
                savedPicture.Save(stream,ImageFormat.Png);
                return Threshold+" "+(Enabled?"1":"0")+" "+Convert.ToBase64String(stream.ToArray());
            }
        }
        public static BuffRule Decode(string line)
        {
            string[] parts=line.Split(' ');
            int threshold;
            if(parts.Length!=3 || !int.TryParse(parts[0],out threshold) || parts[2].Length>18000) return null;
            bool cooldown=parts[2].StartsWith("cd:",StringComparison.Ordinal);
            if(cooldown || parts[2].StartsWith("id:",StringComparison.Ordinal))
            {
                var s=SkillCatalog.Get(parts[2].Substring(3));
                if(s==null || !(cooldown?s.AsCooldown:s.AsBuff)) return null;
                return new BuffRule(s,cooldown,threshold,parts[1]=="1");
            }
            try
            {
                using(var stream=new MemoryStream(Convert.FromBase64String(parts[2])))
                using(var image=new Bitmap(stream))
                {
                    if(image.Width!=32 || image.Height!=32) return null;
                    int[] p=new int[1024];
                    for(int i=0;i<p.Length;i++)p[i]=image.GetPixel(i%32,i/32).ToArgb();
                    return new BuffRule(new BuffIcon(p),threshold,parts[1]=="1");
                }
            }
            catch(FormatException){return null;}
            catch(ArgumentException){return null;}
        }
    }

    internal sealed class BuffFeed : IDisposable
    {
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        private readonly Game game;
        private BackgroundChat capture;
        private Task<StatusFrame> pending;
        private long nextScan;
        private DateTime retry;
        private long lastGood=-1;
        public string Status {get;private set;}
        public bool Valid {get;private set;}
        public BuffFeed(Game game)
        {
            this.game=game.ForChat();
            Status="正在读取右上角图标";
        }

        private bool Visible(Rectangle r)
        {
            // WindowFromPoint can still return an HWND outside the monitor.
            // Such pixels are absent from the desktop DC. Use window capture.
            if(!System.Windows.Forms.Screen.FromRectangle(r).Bounds.Contains(r)) return false;
            for(int x=r.Left+4;x<r.Right;x+=16)
                for(int y=r.Top+4;y<r.Bottom;y+=16)
                    if(WindowFromPoint(new Point(x,y))!=game.Handle) return false;
            return true;
        }

        private void Release()
        {
            var old=capture;
            capture=null;
            if(old!=null) old.Dispose();
        }

        private StatusFrame Scan(bool cooldowns)
        {
            try
            {
                if(!game.Update() || game.Minimized || game.Bounds.Width<540 || game.Bounds.Height<268)
                {
                    Release();
                    return null;
                }
                var area=BuffVision.Area(game.Bounds.Size);
                var desktop=area;
                desktop.Offset(game.Bounds.Location);
                var client=game.Bounds;
                var bottom=new Rectangle(client.Left,client.Bottom-32,336,32);
                if(Visible(desktop) && Visible(bottom))
                {
                    Release();
                    using(var img=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb))
                    using(var hud=new Bitmap(bottom.Width,bottom.Height,PixelFormat.Format32bppRgb))
                    {
                        using(var g=Graphics.FromImage(hud))
                            g.CopyFromScreen(bottom.Location,Point.Empty,hud.Size,CopyPixelOperation.SourceCopy);
                        if(!BuffVision.InGame(hud)) return null;
                        using(var g=Graphics.FromImage(img))
                            g.CopyFromScreen(desktop.Location,Point.Empty,img.Size,CopyPixelOperation.SourceCopy);
                        if(!game.Update() || game.Minimized || client!=game.Bounds || !Visible(desktop) || !Visible(bottom)) return null;
                        return BuffVision.Read(img,new Rectangle(Point.Empty,img.Size),cooldowns);
                    }
                }
                if(DateTime.UtcNow<retry) return null;
                if(capture==null)
                {
                    capture=new BackgroundChat();
                    capture.Start(game.Handle);
                }
                return capture.ReadArea(game,new Rectangle(Point.Empty,client.Size),b=>BuffVision.Capture(b,cooldowns),true);
            }
            catch(Exception)
            {
                Release();
                retry=DateTime.UtcNow.AddSeconds(5);
                return null;
            }
        }

        public StatusFrame Poll(long now,bool cooldowns)
        {
            StatusFrame result=null;
            if(pending!=null && pending.IsCompleted)
            {
                result=pending.Result;
                pending=null;
                if(result!=null) lastGood=now;
                Status=result!=null?(capture==null?"监测中":"后台监测")+" · "+result.Buffs.Count+" 个 Buff":
                    "暂时没有可用画面";
            }
            Valid=lastGood>=0 && now-lastGood<1500;
            if(!Valid && lastGood>=0) Status="等待有效游戏画面";
            if(pending==null && now>=nextScan)
            {
                nextScan=now+350;
                pending=Task.Run(()=>Scan(cooldowns));
            }
            return result;
        }
        public void Dispose()
        {
            if(pending==null||pending.IsCompleted) Release();
            else pending.ContinueWith(t=>Release(),TaskScheduler.Default);
        }
    }

    internal sealed class BuffSession : IDisposable
    {
        public readonly Game Game;
        public readonly List<BuffRule> Rules=new List<BuffRule>();
        public readonly BuffPanel Panel=new BuffPanel();
        public readonly BuffRule[] Cooldowns=SkillCatalog.Cooldowns.Select(s=>new BuffRule(s,true,10,false)).ToArray();
        public readonly BuffPanel CooldownPanel=new BuffPanel(true);
        public readonly List<Bitmap> Tiles=new List<Bitmap>();
        public List<BuffIcon> Icons=new List<BuffIcon>();
        public BuffFeed Feed;
        public int Offset,IconOffset;
        public bool Preview,Locked,CooldownPreview,CooldownLocked;
        public bool Enabled {get {return Rules.Any(r=>r.Enabled);}}
        public bool CooldownEnabled {get {return Cooldowns.Any(r=>r.Enabled);}}
        public bool Disposed {get;private set;}
        public BuffSession(Game game){Game=game.ForChat();}

        public BuffRule FindSkill(SkillInfo skill)
        {
            return Rules.Find(r=>r.Skill==skill || r.Skill==null && r.Reference.Skill==skill);
        }

        public BuffRule ToggleSkill(SkillInfo skill)
        {
            if(skill==null || !skill.AsBuff) throw new ArgumentException("请选择可监测的 Buff");
            var rule=FindSkill(skill);
            if(rule==null)
            {
                if(Rules.Count>=BuffVision.Slots) return null;
                rule=new BuffRule(skill);
                Rules.Add(rule);
            }
            else rule.Enabled=!rule.Enabled;
            if(rule.Enabled)
            {
                rule.Reset();
                var live=Icons.Find(icon=>icon.Skill==skill);
                if(live!=null) rule.Observe(live);
            }
            if(!Enabled) Preview=false;
            Offset=Math.Max(0,Math.Min(Rules.Count-3,Rules.IndexOf(rule)));
            return rule;
        }

        public BuffRule Find(BuffIcon icon)
        {
            if(icon.Skill!=null)
            {
                var known=FindSkill(icon.Skill);
                if(known!=null) return known;
            }
            double best=.62;
            BuffRule chosen=null;
            foreach(var rule in Rules)
            {
                if(rule.Skill!=null) continue;
                double value=rule.Reference.Similarity(icon);
                if(value<=best) continue;
                best=value;
                chosen=rule;
            }
            return chosen;
        }

        public void Read(StatusFrame frame)
        {
            Read(frame.Buffs);
            if(!frame.CheckedCooldowns) return;
            foreach(var r in Cooldowns)
            {
                if(!r.Enabled) continue;
                r.Observe(frame.Cooldowns.Find(t=>t.Skill==r.Skill));
            }
        }

        public void Read(List<BuffIcon> icons)
        {
            ClearTiles();
            Icons=new List<BuffIcon>(icons);
            if(IconOffset>=Icons.Count) IconOffset=0;
            foreach(var icon in icons) Tiles.Add(icon.Image());
            var current=new Dictionary<BuffRule,BuffIcon>();
            foreach(var icon in icons)
            {
                var rule=Find(icon);
                if(rule!=null) current[rule]=icon;
            }
            foreach(var rule in Rules)
            {
                BuffIcon match;
                current.TryGetValue(rule,out match);
                rule.Observe(match);
            }
        }

        private void ClearTiles()
        {
            foreach(var image in Tiles) image.Dispose();
            Tiles.Clear();
            Icons.Clear();
        }

        public void Pause()
        {
            if(Feed!=null)
            {
                Feed.Dispose();Feed=null;
            }
            ResetReadings();
            if(Panel.Visible) Panel.Hide();
            if(CooldownPanel.Visible) CooldownPanel.Hide();
        }

        public void ResetReadings()
        {
            ClearTiles();
            foreach(var rule in Rules) rule.Reset();
            foreach(var rule in Cooldowns) rule.Reset();
        }

        public void Dispose()
        {
            Disposed=true;
            Pause();
            ClearTiles();
            Panel.Dispose();
            CooldownPanel.Dispose();
            foreach(var rule in Rules) rule.Dispose();
            foreach(var rule in Cooldowns) rule.Dispose();
        }
    }
}
