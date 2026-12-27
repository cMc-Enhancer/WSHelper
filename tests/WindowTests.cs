using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class TestClients : IDisposable
    {
        public static bool Layered;
        internal static readonly List<Form> Hosts=new List<Form>();
        internal sealed class Host : Form
        {
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp=base.CreateParams;
                    if(Layered) cp.ExStyle|=0x08080020;
                    return cp;
                }
            }
            protected override bool ShowWithoutActivation {get {return true;}}
            internal Host(int x,int y)
            {
                ShowInTaskbar=false;
                FormBorderStyle=FormBorderStyle.None;
                StartPosition=FormStartPosition.Manual;
                AutoScaleMode=AutoScaleMode.None;
                Bounds=new Rectangle(x,y,1280,720);
                Show();
            }
        }
        public TestClients()
        {
            Hosts.Add(new Host(-19300,-19000));
            Hosts.Add(new Host(-18700,-18650));
            foreach(var f in Hosts)
                if(SystemInformation.VirtualScreen.IntersectsWith(f.Bounds)) throw new Exception("Test windows must be offscreen");
        }
        public void Dispose()
        {
            foreach(var f in Hosts) f.Dispose();
            Hosts.Clear();
        }
    }

    internal sealed partial class Dashboard
    {
        private static int Z(IntPtr hwnd)
        {
            int i=0;bool found=false;
            Native.EnumWindows(delegate(IntPtr h,IntPtr param)
            {
                if(h==hwnd) {found=true;return false;}
                if(Native.IsWindowVisible(h)) i++;
                return true;
            },IntPtr.Zero);
            if(!found) throw new Exception("Missing HWND: "+hwnd);
            return i;
        }
        // Separate process, real HWND, no game access or desktop input.
        private static int RunCover()
        {
            using(var host=new TestClients.Host(-18664,-19000))
            using(var clock=new Timer{Interval=50})
            {
                host.Size=new Size(644,720);
                if(SystemInformation.VirtualScreen.IntersectsWith(host.Bounds)) return 2;
                var stop=Task.Run(()=>Console.ReadLine());
                var limit=Stopwatch.StartNew();
                clock.Tick+=delegate{if(stop.IsCompleted || limit.Elapsed.TotalSeconds>25) host.Close();};
                clock.Start();
                Console.WriteLine(host.Handle.ToInt64());
                Console.Out.Flush();
                Application.Run(host);
            }
            return 0;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowPos")]
        private static extern bool PositionTestClient(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);

        private static void ForeignCover(Game game,WindowLayer[] shown,Action show)
        {
            var start=new ProcessStartInfo(Application.ExecutablePath,"--test-cover"){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true
            };
            using(var child=Process.Start(start))
            {
                try
                {
                    var read=Task.Run(()=>child.StandardOutput.ReadLine());
                    Check(read.Wait(8000) && read.Result!=null,"another process has created the covering window");
                    var hwnd=new IntPtr(long.Parse(read.Result));
                    int pid;
                    Native.GetWindowThreadProcessId(hwnd,out pid);
                    Check(pid==child.Id && pid!=game.Pid && Native.IsWindowVisible(hwnd),"independent blocker process");
                    var old=Native.GetForegroundWindow();
                    foreach(var panel in shown) panel.Hide();
                    // The OS may put a new background process below the previous foreground test host.
                    // Place only our offscreen mock client below the child, without activating either.
                    Check(TestClients.Hosts.Any(f=>f.Handle==game.Handle) &&
                        PositionTestClient(game.Handle,hwnd,0,0,0,0,1|2|16|512) && Z(hwnd)<Z(game.Handle),
                        "foreign cover is above the mock client before showing overlays");
                    show();
                    foreach(var panel in shown) CheckLayer(panel,game,hwnd);
                    Check(old==Native.GetForegroundWindow(),"cross-process occlusion does not steal focus");
                }
                finally
                {
                    child.StandardInput.Close();
                    Check(child.WaitForExit(8000) && child.ExitCode==0,"cover process closed cleanly");
                }
            }
            show();
            Check(shown.All(p=>Z(p.Handle)<Z(game.Handle)),"uncovering leaves the panels above the game");
        }
        private static void CheckLayer(WindowLayer panel,Game game,IntPtr blocker)
        {
            string name=panel.GetType().Name;
            Check(panel.Visible && (Style(panel.Handle,-20)&8)==0 && game.Bounds.Contains(panel.Bounds),
                name+" non-topmost, inside the client");
            int top=Z(blocker),next=Z(panel.Handle),bottom=Z(game.Handle);
            Check(top<next && next<bottom,name+" between cover and game. Z = "+top+"/"+next+"/"+bottom);
            foreach(var form in panel.OwnedForms)
            {
                var grip=form as ResizeGrip;
                if(grip==null || !grip.Visible) continue;
                Check(Z(blocker)<Z(grip.Handle) && Z(grip.Handle)<Z(panel.Handle)
                    && (Style(grip.Handle,-20)&8)==0,name+" grip follows z-order");
            }
        }

        private static void WindowTests(Dashboard d)
        {
            d.Hit(BuffTile);
            d.Hit(d.Row(0));
            var session=d.buffs;
            var game=session.Game;
            var first=TestClients.Hosts[0];
            var second=TestClients.Hosts[1];
            var bounds=first.Bounds;
            var empty=new StatusFrame();
            d.tick.Stop();
            session.Read(empty);
            using(var picker=new SkillPicker(session,d.SaveBuffs))
            {
                picker.StartPosition=FormStartPosition.Manual;
                picker.Location=new Point(-22000,-22000);
                picker.Show();
                var jobs=picker.Controls.OfType<JobButton>().OrderBy(b=>b.TabIndex).ToArray();
                var search=picker.Controls.OfType<TextBox>().Single();
                var list=picker.Controls.OfType<ListBox>().Single();
                Check(list.Items.Count==91,"catalogue without live icons");
                Check(!picker.Controls.OfType<ComboBox>().Any() && jobs.Length==13 &&
                    jobs.Select(b=>b.Text).SequenceEqual("英雄 圣骑士 黑骑士 火毒 冰雷 主教 神射手 箭神 隐士 侠盗 冲锋队长 船长 龙神".Split(' ')),
                    "only supported job portrait buttons");
                Check(jobs.GroupBy(b=>b.Top).Select(r=>r.Count()).SequenceEqual(new[]{3,3,2,2,2,1}),"job family layout");
                Check(jobs.Last().Bottom==524 && jobs.Select(b=>b.Height).Distinct().Count()==1,"no empty portrait row");
                Render(picker,"skill-all");
                foreach(var button in jobs)
                {
                    button.PerformClick();
                    Check(jobs.Count(b=>b.Chosen)==1 && button.Chosen &&
                        list.Items.Cast<SkillInfo>().Select(s=>s.Id).SequenceEqual(
                            SkillCatalog.Search(button.Text,"").Select(s=>s.Id)),button.Text+" filters buffs");
                }
                Render(picker,"skill-evan");
                jobs.Last().PerformClick();
                Check(jobs.All(b=>!b.Chosen) && list.Items.Count==91,"cancel job without a placeholder option");
                search.Text="战神";
                Check(list.Items.Count==0 && !list.Visible,"no retired search results");
                search.Clear();
                jobs.Single(b=>b.Text=="主教").PerformClick();
                Render(picker,"skill-picker");
                search.Text="神圣祈祷";
                Check(list.Items.Count==1,"filter by job plus name");
                Render(picker,"skill-search");
                Event(list,"Click",18,22,1);
                Check(session.Enabled && session.Rules.Count==1 && session.Rules[0].Skill.Id=="2311003","select before cast");
                search.Text="圣灵之盾";
                Event(list,"Click",18,22,1);
                Check(session.Rules.Count==2,"multi select via picker");
                Event(list,"Click",18,22,1);
                Check(session.Rules.Count==2 && !session.Rules[1].Enabled,"toggle without duplicate");
                Event(list,"Click",18,22,1);
                search.Clear();
                Render(picker,"skill-selected");
                search.Text="不存在的技能";
                Check(!list.Visible,"picker empty state");
                picker.Close();
            }
            Render(d,"buff-menu");
            d.Hit(Back);
            d.Hit(CooldownTile);
            d.Hit(d.Row(0));
            Check(d.page==Page.Cooldowns && !session.CooldownEnabled,"cooldowns opt in");
            for(int i=0;i<3;i++) d.Hit(d.CooldownRow(i));
            d.Hit(d.CooldownPlus(1));
            Check(session.Cooldowns.All(r=>r.Enabled) && session.Cooldowns[1].Threshold==11 &&
                session.Cooldowns[0].Threshold==10 && session.Rules[1].Threshold==10,"independent threshold");
            d.Hit(d.BuffLock);
            Check(session.CooldownLocked && !session.Locked,"independent locks");
            d.Hit(d.BuffLock);
            Render(d,"cooldowns");
            d.Hit(d.BuffPreview);Check(d.previewing,"cooldown preview");
            d.Hit(d.Row(1));Check(!d.previewing,"switch ends cooldown preview");
            Check(d.cooldownSelection!=session && session.CooldownEnabled &&
                !d.cooldownSelection.CooldownEnabled && d.buffs==session,"switch client without affecting buff page");
            d.Hit(d.Row(0));
            d.Hit(Back);
            session.Read(empty);session.Read(empty);
            Check(!session.Cooldowns.Any(r=>r.Warning),"initial evidence pending");
            session.Read(empty);
            Check(session.Rules.All(r=>r.Missing) && session.Cooldowns.All(r=>r.Missing),"ready and missing on empty rows");
            var simultaneous=new StatusFrame();
            simultaneous.Buffs.Add(SkillCatalog.Get("2321005").Reference);
            simultaneous.Cooldowns.Add(SkillCatalog.Get("2321009").Reference);
            session.Read(simultaneous);
            Check(!session.Rules[1].Missing && session.Cooldowns[2].Missing && !session.Cooldowns[1].Missing,
                "shield remains ready when active from a teammate");
            using(var example=StatusSamples.Window(1280,720))
            {
                StatusSamples.Add(example,"2321005",0,23,10,false,true,false);
                StatusSamples.Add(example,"2321006",0,59,10);
                StatusSamples.Add(example,"2321009",1,59,9);
                var picture=BuffVision.Capture(example);
                var before=BuffVision.Capture(example,false);
                for(int tries=0;tries<3;tries++) session.Read(before);
                Check(!session.Cooldowns[1].Missing,"an unchecked row cannot count as ready");
                session.Read(picture);
                session.Read(picture);
                session.Read(picture);
                Check(session.Rules[1].Warning && session.Rules[1].State=="10 秒" && !session.Cooldowns[0].Warning &&
                    session.Cooldowns[0].State=="10 秒" && session.Cooldowns[1].State=="9 秒" &&
                    session.Cooldowns[2].State=="已就绪","one frame with inclusive buff and strict cooldown thresholds");
                var warned=session.Cooldowns.Where(t=>t.Warning).ToList();
                Check(warned.Count==2,"show only imminent or ready cooldowns");
                session.CooldownPanel.Display(game,warned,false);
                Render(session.CooldownPanel,"cooldown-active");
                session.ResetReadings();
                Check(!session.Cooldowns.Any(r=>r.Warning) && !session.Rules.Any(r=>r.Warning),
                    "suspend alerts when the capture becomes unavailable");
            }
            session.Read(empty);session.Read(empty);session.Read(empty);
            var effect=new PlayerMark(PlayerSignal.Name,new Point(645,416),null,80);
            using(var cover=new TestClients.Host(first.Left+636,first.Top))
            {
                cover.Size=new Size(644,720);
                var shown=new WindowLayer[]{d.hud,d.alert,session.Panel,session.CooldownPanel,d.players[0].Panel};
                var old=Native.GetForegroundWindow();
                Action show=delegate{
                    d.hud.Display(game,new Countdown(),1,0,false,false);
                    d.alert.ShowAlert(0,game,new[]{new ChatRule(ChatDebuff.Create()[2])},Rectangle.Empty);
                    session.Panel.Display(game,session.Rules,false);
                    session.CooldownPanel.Display(game,session.Cooldowns.ToList(),false);
                    d.players[0].Panel.Display(game,effect,100);
                };
                show();show();
                Check(cover.Bounds.IntersectsWith(d.hud.Bounds) && !cover.Bounds.Contains(d.hud.Bounds),
                    "partial cover without hiding remainder");
                foreach(var panel in shown) CheckLayer(panel,game,cover.Handle);
                Check(Native.GetForegroundWindow()==old,"showing overlays does not change focus");
                Check(session.CooldownPanel.LeftGrip && session.Panel.LeftGrip,"resize pinned panels from free side");
                // Simulate foreground selection without stealing focus from the user's desktop.
                first.BringToFront();
                var beforeStack=Native.GetForegroundWindow();
                WindowLayer.TestForeground=first.Handle;
                try
                {
                    // No display/timer tick between the event and the checks.
                    foreach(var panel in shown)
                    {
                        Check((Style(panel.Handle,-20)&8)!=0 && Z(panel.Handle)<Z(first.Handle),
                            panel.GetType().Name+" follows foreground client");
                        foreach(var handle in panel.OwnedForms.OfType<ResizeGrip>().Where(r=>r.Visible))
                            Check(Z(handle.Handle)<Z(panel.Handle),"foreground grip stays above its panel");
                    }
                    Check(Native.GetForegroundWindow()==beforeStack,"foreground stack preserves focus");
                }
                finally { WindowLayer.TestForeground=IntPtr.Zero; }
                cover.BringToFront();
                show();
                foreach(var panel in shown) CheckLayer(panel,game,cover.Handle);
                int visibilityChanges=0;
                EventHandler changed=delegate{ visibilityChanges++; };
                foreach(var panel in shown) panel.VisibleChanged+=changed;
                try
                {
                    for(int pass=0;pass<4;pass++)
                    {
                        first.BringToFront();
                        WindowLayer.TestForeground=first.Handle;
                        Check(shown.All(f=>Z(f.Handle)<Z(first.Handle)),"return restores layers before next frame");
                        cover.BringToFront();
                        WindowLayer.TestForeground=cover.Handle;
                        Check(shown.All(f=>Z(cover.Handle)<Z(f.Handle) && Z(f.Handle)<Z(first.Handle)),
                            "immediate occlusion without polling");
                    }
                    Check(visibilityChanges==0,"switching never hides or reshow panels");
                }
                finally
                {
                    WindowLayer.TestForeground=IntPtr.Zero;
                    foreach(var panel in shown) panel.VisibleChanged-=changed;
                }
                ForeignCover(game,shown,show);
                first.TopMost=true;
                show();
                Check(shown.All(panel=>Z(panel.Handle)<Z(first.Handle)),"topmost game remains below overlays");
                cover.TopMost=true;
                show();
                Check(shown.All(panel=>Z(cover.Handle)<Z(panel.Handle) && Z(panel.Handle)<Z(first.Handle)),
                    "topmost cover still obscures game and overlays");
                first.TopMost=false;
                cover.TopMost=false;
                cover.BringToFront();
                show();
                foreach(var panel in shown) CheckLayer(panel,game,cover.Handle);
                Render(session.Panel,"buff-missing");
                Render(session.CooldownPanel,"ready");
                var btn=session.CooldownPanel;
                var grip=btn.OwnedForms.OfType<ResizeGrip>().Single();
                Event(btn,"Down",25,21,1);Event(btn,"Move",-145,11,1);Event(btn,"Up",25,21,1);
                Check(btn.Offset.HasValue && btn.Offset.Value.X==bounds.Width-192-22-170,"drag stores client offset");
                Event(grip,"Down",12,12,1);Event(grip,"Move",108,12,1);Event(grip,"Up",12,12,1);
                Check(btn.Percent==150 && session.Panel.Percent==100,"independent cooldown resize");
                var prior=btn.Location;
                first.Location=new Point(bounds.X+139,bounds.Y+85);
                show();
                Check(btn.Left==prior.X+139 && btn.Top==prior.Y+85 && game.Bounds.Contains(btn.Bounds),
                    "cooldown window moves with the client");
                first.Bounds=bounds;
                show();
                // Keep a non-overlapping test window immediately above the
                // client. The user's foreground app may reject being used
                // as the insertion point for any window (ERROR_ACCESS_DENIED).
                cover.Left=bounds.Right+20;
                first.BringToFront();
                cover.BringToFront();
                Check(!cover.Bounds.IntersectsWith(first.Bounds) && shown.All(f=>Z(first.Handle)<Z(f.Handle)),
                    "returning client overtakes every layer before restacking");
                show();show();
                Check(shown.All(f=>Z(cover.Handle)<Z(f.Handle) && Z(f.Handle)<Z(first.Handle)),
                    "returning to game restores all layers");
                second.BringToFront();
                show();show();
                foreach(var panel in shown) CheckLayer(panel,game,second.Handle);
                first.WindowState=FormWindowState.Minimized;
                show();
                Check(shown.All(f=>!f.Visible),"minimizing client hides all five overlays");
                first.WindowState=FormWindowState.Normal;
                first.Bounds=bounds;
                show();
                Check(shown.All(f=>f.Visible),"restoring client restores overlays");
                using(var many=new ChatAlert())
                {
                    first.Size=new Size(800,600);
                    many.ChangeSize(250,false);
                    many.ShowAlert(0,game,ChatDebuff.Create().Select(status=>new ChatRule(status)).ToArray(),
                        Rectangle.Empty);
                    Check(many.Visible && many.Count==ChatDebuff.Create().Length && many.Percent>=OverlaySize.Min && game.Bounds.Contains(many.Bounds),
                        "many notices at high zoom wrap inside a small client");
                    first.Bounds=bounds;
                }
                d.hud.Hide();d.alert.Dismiss();session.Pause();d.players[0].Panel.Dismiss();
            }
            d.Hit(CooldownTile);
            d.Hit(d.BuffLock);
            Check(session.CooldownLocked && !session.Locked,"cooldown lock has its own setting");
            d.Hit(Back);
        }
    }
}
