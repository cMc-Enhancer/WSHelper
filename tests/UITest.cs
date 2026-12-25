using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
namespace WSHelper {
internal sealed partial class Dashboard {
    protected override bool ShowWithoutActivation {get {return true;} }
    static int passed;
    static void Check(bool ok, string label)
    {
        if(!ok) throw new Exception(label);
        Console.WriteLine("{0}: {1}", ++passed,label);
    }
    static void Render(Form f, string name)
    {
        using(var b=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));
            b.Save(Path.Combine(Application.StartupPath, name+".png"));
        }
    }
    void Hit(Rectangle r)
    {
        OnMouseClick(new MouseEventArgs(MouseButtons.Left,1,r.X+r.Width/2,r.Y+r.Height/2,0));
    }
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="GetWindowLongW")]
    private static extern int Style(IntPtr window,int index);
    static void Event(Control target,string method,int x,int y,int clicks)
    {
        var act=target.GetType().GetMethod("OnMouse"+method,BindingFlags.NonPublic|BindingFlags.Instance);
        act.Invoke(target,new object[]{new MouseEventArgs(MouseButtons.Left,clicks,x,y,0)});
    }
    [STAThread] public static int Main(string[] args)
    {
        try
        {
            if(args.Length>0 && args[0]==NetworkSession.Argument) return NetworkSession.Worker(args);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Native.EnableDpi(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length==1 && args[0]=="--test-cover") return RunCover();
            TestClients.Layered=args.Length==1 && args[0]=="--capture";
            using(new TestClients())
            {
                if(TestClients.Layered) CaptureTests();
                else RunTests();
            }
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void RunTests()
    {
        var dir=Directory.CreateDirectory(Path.Combine(Application.StartupPath,"configs-"+Guid.NewGuid().ToString("N"))).FullName;
        Program.ConfigDirectory=dir;
        File.WriteAllLines(Path.Combine(dir,"WSHelper.ini"),new[]{"0","0","2","0"});
        File.WriteAllLines(Path.Combine(dir,"WSHelper.chat.ini"),new[]{"0","0","0","1","3\t归属将在30秒后失效","@debuff\t128\t0\t10"});
        File.WriteAllLines(Path.Combine(dir,"WSHelper.alert.ini"),new[]{"100","0","",""});
        File.WriteAllText(Path.Combine(dir,"WSHelper.network.ini"),"0");
        File.WriteAllLines(Path.Combine(dir,"WSHelper.player.432588.1184726.ini"),new[]{"0","80"});
        ProfileStore.Migrate();
        ProfileStore.Migrate();
        Check(Directory.GetFiles(dir,"*.ini").Length==0 && ProfileStore.Read(ProfileStore.Pending(432588,1184726),"player")[1]=="80","legacy settings migrate once");
        Point saved=Point.Empty;
        Point alertSpot=Point.Empty;
        using(var d=new Dashboard(0))
        {
            Check(d.page==Page.Home && !d.Monitoring && d.hud.Percent==100, "home and 4 line legacy preferences");
            Check(d.ClientSize.Height==UpdateButton.Bottom+20 && UpdateButton.Top-TombTile.Bottom==12 && TombTile.Top-NetworkTile.Bottom==10 && ChatTile.Top-TimerTile.Bottom==10 &&
                BuffTile.Top-ChatTile.Bottom==10 && PlayerTile.Top-BuffTile.Bottom==10 &&
                CooldownTile.Top-PlayerTile.Bottom==10 && NetworkTile.Top-CooldownTile.Bottom==10,
                "home with seven features and update button");
            Render(d,"home");
            Check(d.HitTest(new Point(UpdateButton.X+UpdateButton.Width/2,UpdateButton.Y+UpdateButton.Height/2))==43,
                "update button hit test");
            d.Hit(UpdateButton);
            Check(Program.LauncherPath==null && d.updateState==UpdateState.Failed && d.updateMessage!=null,
                "update button requires release launcher");
            d.updateState=UpdateState.Idle; d.updateMessage=null;
            var msg=new Message();
            foreach(var key in new[]{Keys.D1,Keys.NumPad1,Keys.D2,Keys.NumPad2,Keys.D3,Keys.NumPad3,Keys.D4,Keys.NumPad4,Keys.D5,Keys.NumPad5,Keys.D6,Keys.NumPad6,Keys.D7,Keys.NumPad7})
            {
                var destinationPage=key==Keys.D1 || key==Keys.NumPad1 ? Page.Timer :
                    key==Keys.D2 || key==Keys.NumPad2 ? Page.Chat :
                    key==Keys.D3 || key==Keys.NumPad3 ? Page.Buffs :
                    key==Keys.D4 || key==Keys.NumPad4 ? Page.Player :
                    key==Keys.D7 || key==Keys.NumPad7 ? Page.Tomb :
                    key==Keys.D6 || key==Keys.NumPad6 ? Page.Network : Page.Cooldowns;
                Check(d.ProcessCmdKey(ref msg,key) && d.page==destinationPage && !d.hud.Visible,
                    "home shortcut "+key+" opens "+destinationPage);
                d.Hit(Back);
            }
            TestNetwork(d);
            ProfileStore.Write(ProfileStore.Settings,"Tomb",new[]{"130","-3","49"});
            d.InitTomb();
            Check(d.tombValues.SequenceEqual(new[]{130,-3}),"legacy half width ignored");
            d.Hit(TombTile);
            d.Hit(d.TombButton(5));
            Check(!d.TombOn && d.tombGame==null,"no auto target");
            d.Hit(d.Row(1));
            Render(d,"tomb");
            d.Hit(d.TombButton(2));
            Check(d.tombValues[1]==-4 && ProfileStore.Read(ProfileStore.Settings,"Tomb").SequenceEqual(new[]{"130","-4"}),"negative threshold saved");
            d.Hit(d.TombButton(4));
            Check(d.simulate && !d.tombNetwork.Active && !d.tombNetwork.Busy,"simulation requires no worker");
            d.Hit(d.TombButton(4));
            d.Hit(d.TombButton(5));
            WaitNetwork(d,()=>d.tombNetwork.Active,"auto worker armed");
            d.Hit(d.Row(0));
            Check(d.tombGame.Same(d.games[1]) && !d.network.Active,"auto target locked");
            d.tombNetwork.TriggerTomb();
            WaitNetwork(d,()=>d.tombNetwork.Status.Contains("没有可断开"),"simulated no connection");
            d.tombNetwork.TriggerTomb();
            WaitNetwork(d,()=>d.tombNetwork.Status.Contains("4 条连接"),"same process reconnected");
            d.Hit(d.TombButton(5));
            WaitNetwork(d,()=>!d.TombOn,"auto worker stopped");
            d.Hit(Back);
            d.Hit(PlayerTile);
            Check(d.page==Page.Player,"player page");
            if(d.games.Count>0)
            {
                d.Hit(d.Row(0));
                var first=d.player;
                if(first.Enabled) d.Hit(d.PlayerToggle);
                d.Hit(d.PlayerReset);
                d.Hit(d.PlayerPlus);
                Check(first.Scale==110 && d.hud.Percent==100 && d.alert.Percent==100,"independent marker scale");
                Render(d,"player");
                d.Hit(d.PlayerToggle);
                Check(first.Enabled && !d.Monitoring,"player only start");
                Check((Style(first.Panel.Handle,-20)&0x08080020)==0x08080020,"click-through layered marker without focus");
                Render(d,"player-active");
                if(d.games.Count>1)
                {
                    var game=d.selected;
                    d.Hit(d.Row(1));
                    Check(d.player!=first && first.Enabled && d.selected==game,"select another player without switching timer or stopping marker");
                    d.Hit(d.PlayerReset);
                    Check(first.Scale==110 && d.player.Scale==100,"per-window frame scale");
                    d.Hit(d.Row(0));
                }
                d.Hit(Back);
                Check(d.page==Page.Home && first.Enabled,"marker stays active on home");
                d.Hit(PlayerTile);
                d.Hit(d.PlayerToggle);
                Check(!first.Enabled && first.Feed==null && !first.Panel.Visible,"stop marker releases capture and hides it");
            }
            d.Hit(Back);
            d.Hit(TimerTile);
            Check(d.page==Page.Timer,"timer page");Render(d,"timer");
            d.Hit(d.TimerOverlayButton);
            Check(d.page==Page.TimerOverlay && d.hud.Visible && d.hud.OwnedForms.Length==1,"timer settings and preview");
            Render(d,"settings");Render(d.hud,"before");
            var grip = (ResizeGrip)d.hud.OwnedForms[0];
            Check(grip.Visible && grip.Region.IsVisible(12,12),"handle visible and hit test");
            int old=d.hud.Right;
            Event(grip,"Down",12,12,1);Event(grip,"Move",68,12,1);Event(grip,"Up",12,12,1);
            Check(d.hud.Percent==150 && d.hud.Right-old==56,"grip drag grows to 150 percent");
            Check(ProfileStore.Read(d.settings,"Timer")[4]=="150","size saved");
            Render(d.hud,"large");Render(grip,"grip");
            d.Hit(d.Place(1));Check(grip.FromLeft,"pinned corner");
            Event(grip,"Down",12,12,1);Event(grip,"Move",124,12,1);Event(grip,"Up",12,12,1);
            Check(d.hud.Percent==100,"left grip shrink");
            d.Hit(LockToggle);Check(!grip.Visible && d.locked,"lock hides grip");
            Check((Style(d.hud.Handle,-20) & 0x20)!=0,"locked overlay is click-through");
            Point pinned=d.hud.Location;
            Event(d.hud,"Down",30,20,1);Event(d.hud,"Move",120,30,1);Event(d.hud,"Up",30,20,1);
            Check(d.hud.Location==pinned && d.position==1,"lock prevents movement");
            d.Hit(LockToggle);Check(grip.Visible && !d.locked,"unlock restores grip");
            Check((Style(d.hud.Handle,-20)&0x08000020)==0x08000000,"unlocked accepts mouse without focus");
            d.SetSlider(397,true);Check(d.hud.Percent==250,"slider max");Render(d.hud,"max");
            d.SetSlider(31,true);Check(d.hud.Percent==75,"slider min");Render(d.hud,"min");
            Event(grip,"Down",12,12,2);Check(d.hud.Percent==100,"double click");
            d.hud.ChangeSize(125,true);
            Event(d.hud,"Down",30,20,1);Event(d.hud,"Up",30,20,1);
            Check(d.position==1, "click does not switch positions");
            Rectangle destination=d.selected.Bounds;
            saved=new Point(destination.Left+90,destination.Top+135);
            Point delta=new Point(saved.X-d.hud.Left,saved.Y-d.hud.Top);
            Event(d.hud,"Down",30,20,1);Event(d.hud,"Move",30+delta.X,20+delta.Y,1);
            d.UpdateOverlay(10);
            Check(d.hud.Location==saved,"overlay update during drag in "+Screen.AllScreens.Length+" monitor setup");
            Event(d.hud,"Up",30,20,1);
            d.UpdateOverlay(1000);
            Check(d.position==Overlay.Free && d.hud.Location==saved && d.hud.Percent==125,"drop retains scale and position");
            Check(grip.Right==d.hud.Right && grip.Bottom==d.hud.Bottom, "resize grip follows");
            d.Hit(d.Place(2));Check(d.hud.Location!=saved,"switch preset");
            d.Hit(d.Place(3));Check(d.hud.Location==saved,"restore free position");
            Render(d,"dragged");
            d.Hit(Done); Check(d.page==Page.Timer && !d.hud.Visible && !grip.Visible, "back to timer and hide preview");
            d.Hit(d.TimerOverlayButton); d.Hit(Back);
            Check(d.page==Page.Timer && !d.hud.Visible,"back from overlay settings returns to timer");
            d.Hit(d.TimerOverlayButton);
            Check(d.ProcessCmdKey(ref msg,Keys.Escape) && d.page==Page.Timer && !d.hud.Visible,
                "escape from overlay settings returns to timer");
            Check(d.ProcessCmdKey(ref msg,Keys.Escape) && d.page==Page.Home,"escape from timer returns home");
            d.Hit(ChatTile);
            Check(d.page==Page.Chat && d.AllRules().Length==0 && d.watch==null,"ignore legacy blue-only active flag");
            Check(!d.Controls.OfType<TextBox>().Any() && d.debuffs.Length==13,"only 13 debuffs in chat menu");
            Render(d,"chat");
            d.Hit(d.ChatToggle);
            Check(d.watch==null && d.chatNote!=null,"no monitoring with no selections");
            for(int i=0;i<d.debuffs.Length;i++)
            {
                var row=d.DebuffRow(i);
                Check(d.ClientRectangle.Contains(row) && row.Bottom<d.ChatFooter,"debuff row visible "+i);
                d.Hit(row);
                Check(d.debuffs[i].Enabled && d.AllRules().Single().DebuffId==d.debuffs[i].Id,"toggle "+d.debuffs[i].Name);
                int previous=d.debuffs[i].Seconds;
                d.Hit(d.DebuffPlus(i));
                Check(d.debuffs[i].Seconds==previous+1,"individual seconds "+i);
                d.Hit(d.DebuffMinus(i));d.Hit(row);
            }
            Check(ProfileStore.Read(d.chatFile,"Chat").Skip(4).All(line=>line.StartsWith(ChatDebuff.Prefix)),
                "old keywords omitted on save");
            d.Hit(d.Preview);Check(d.alert.Visible,"preview opens");
            Render(d.alert,"popup");
            d.alert.Step(80000);
            Check(d.alert.Visible && d.alert.IsPreview,"preview stays until done");
            var corner=(ResizeGrip)d.alert.OwnedForms[0];
            Check(corner.FromLeft && corner.Visible,"default left grip");
            int edge=d.alert.Right;
            Event(corner,"Down",12,12,1);Event(corner,"Move",-160,12,1);Event(corner,"Up",12,12,1);
            Check(d.alert.Percent==150 && d.alert.Size==new Size(516,126) && d.alert.Right==edge,"alert grip scales from right edge");
            Check(d.hud.Percent==125 && d.hud.CustomPosition==saved, "timer independent of chat size");
            alertSpot=new Point(destination.Left+105,destination.Top+250);
            Event(d.alert,"Down",40,40,1);
            Event(d.alert,"Move",40+alertSpot.X-d.alert.Left,40+alertSpot.Y-d.alert.Top,1);
            Event(d.alert,"Up",40,40,1);
            Check(d.alert.CustomPosition==alertSpot && !corner.FromLeft,"alert dragged to free position");
            d.Hit(d.DebuffRow(2));
            Check(d.alert.Location==alertSpot && d.alert.Percent==150,"alert placement shared across icons");
            Render(d.alert,"scaled-alert");
            Render(d,"alert-controls");
            d.Hit(d.AlertLock);
            Check(!corner.Visible && (Style(d.alert.Handle,-20)&0x20)!=0,"alert lock click-through");
            d.Hit(d.AlertLock);
            Check(corner.Visible && (Style(d.alert.Handle,-20)&0x20)==0,"alert unlocked");
            d.Hit(d.Preview);Check(!d.alert.Visible && !corner.Visible,"leave preview");
            Render(d,"chat-seduce");
            d.alert.ShowAlert(100,d.chatSelection,new[]{new ChatRule(d.debuffs[2])},Rectangle.Empty,false);
            Check(d.alert.Location==alertSpot && d.alert.Percent==150,"live alert uses preview layout");
            d.alert.Step(10099);
            Check(d.alert.Visible,"alert still visible at 9999ms");
            d.alert.Step(10100);
            Check(!d.alert.Visible,"alert ends at 10 seconds");
            d.alert.ShowAlert(11000,d.chatSelection,new[]{new ChatRule(d.debuffs[2])},Rectangle.Empty,false);
            Event(d.alert,"Down",20,20,1);Event(d.alert,"Move",35,40,1);
            d.alert.Step(21000);
            Check(d.alert.Visible,"do not hide while dragging");
            Event(d.alert,"Up",20,20,1);
            alertSpot.Offset(15,20);
            d.alert.Step(21100);
            Check(!d.alert.Visible && !corner.Visible && d.alert.CustomPosition==alertSpot,"save move on real alert at expiry");
            d.Hit(d.DebuffRow(0));
            var pair=d.AllRules();
            Check(pair.Length==2 && pair[0].DebuffId==121 && pair[1].DebuffId==128,"separate debuff icons");
            d.Hit(d.Preview);
            Check(d.alert.Count==2 && d.alert.IsPreview && d.alert.Item(1).DebuffId==128,"all icons in preview");
            d.StartPosition=FormStartPosition.Manual;
            d.Location=new Point(-25000,-25000);
            d.ShowInTaskbar=false;
            d.Show();
            Render(d,"rules");Render(d.alert,"pair");
            d.Hide();
            d.Hit(d.Preview);
            d.alert.ShowAlert(30000,d.chatSelection,pair,Rectangle.Empty,false);
            Check(d.alert.Count==2 && d.alert.Item(0).DebuffId==121,"same frame shows both icons");
            d.alert.ShowAlert(34500,d.chatSelection,new[]{pair[1]},Rectangle.Empty,false);
            d.alert.Step(40000);
            Check(d.alert.Count==2,"repeat extends only seduce");
            Render(d.alert,"overlap");
            d.alert.Step(44500);
            Check(d.alert.Visible && d.alert.Count==1 && d.alert.Item(0).Word=="暗黑状态","expire refreshed icon");
            d.alert.Step(60000);
            Check(!d.alert.Visible && d.alert.Count==0,"second expiry");
            d.Hit(d.SelectDebuffs);
            Check(d.AllRules().Length==d.debuffs.Length,"select all statuses");
            Render(d,"debuffs");
            var defaults=Array.ConvertAll(d.debuffs,status=>new ChatRule(status));
            d.alert.ShowAlert(44500,d.chatSelection,defaults,Rectangle.Empty,false);
            d.alert.Step(46000);
            Render(d.alert,"all-debuffs");
            d.alert.Dismiss();
            d.Hit(d.DebuffPlus(1));
            Check(d.debuffs[1].Seconds==31 && d.debuffs[1].Enabled,"adjust individual preset time");
            Render(d,"debuffs-adjusted");
            d.Hit(d.Preview);
            Check(d.alert.Count==d.debuffs.Length && d.alert.Item(2).DebuffId==128,"combined preview");
            Render(d.alert,"combined");
            d.Hit(d.Preview);
            var active=new[]{new ChatRule(d.debuffs[0]),new ChatRule(d.debuffs[1]),new ChatRule(d.debuffs[2]),
                new ChatRule(d.debuffs[3])};
            d.alert.ShowAlert(50000,d.chatSelection,active,Rectangle.Empty,false);
            d.alert.Step(55000);
            Check(d.alert.Count==4,"four independent active debuffs");
            Render(d.alert,"debuff-alert");
            d.alert.Step(60000);
            Check(d.alert.Count==3 && d.alert.Item(2).DebuffId==122,"expire only 10 second alerts");
            d.alert.ShowAlert(65000,d.chatSelection,new[]{active[0]},Rectangle.Empty,false);
            d.alert.Step(80000);
            Check(d.alert.Count==2,"only refreshed and custom debuffs remain");
            d.alert.Step(81000);
            Check(d.alert.Count==1 && d.alert.Item(0).DebuffId==121,"custom time elapsed");
            d.alert.Step(95000);
            Check(!d.alert.Visible,"last debuff expired");
            d.Hit(d.DebuffRow(2));
            Check(d.AllRules().Length==d.debuffs.Length-1 && !d.debuffs[2].Enabled,"turn off one debuff only");
            d.Hit(Back);
            if(d.games.Count>=2)
            {
                d.Hit(BuffTile);
                d.Hit(d.Row(0));
                var session=d.buffs;
                Check(d.page==Page.Buffs && session.Game.Same(d.games[0]),"buff page and window");
                while(session.Rules.Count>0) d.Hit(d.BuffRemove(0));
                var pixels=new int[1024];
                var rand=new Random(4);
                for(int i=0;i<pixels.Length;i++) pixels[i]=rand.Next(0xffffff);
                var icon=new BuffIcon(pixels);
                session.Read(new System.Collections.Generic.List<BuffIcon>{icon});
                d.Hit(d.BuffSlot(0));
                Check(session.Enabled && session.Rules.Count==1 && session.Rules[0].Threshold==10,"select individual buff");
                d.Hit(d.BuffPlus(0));
                Check(session.Rules[0].Threshold==11,"per-buff threshold");
                d.Hit(d.BuffPreview);
                Check(session.Preview,"preview activated");
                d.Hit(d.Row(1));
                Check(!session.Preview && d.buffs!=session && session.Enabled,"switch clients without stopping monitoring");
                d.Hit(d.Row(0));d.Hit(d.BuffRow(0));
                Check(!session.Enabled,"manual disable");
                d.Hit(d.BuffSlot(0));
                Check(session.Enabled && session.Rules.Count==1,"resume existing rule by icon");
                d.Hit(d.BuffRemove(0));
                Check(session.Rules.Count==0,"remove only selected client rule");
                d.Hit(Back);
                WindowTests(d);
            }
            d.Close();
        }
        using(var d=new Dashboard(0))
        {
            Check(d.position==Overlay.Free && d.hud.Percent==125 && d.page==Page.Home,"settings after restart");
            Check(d.networkKey==(Keys.Control|Keys.Shift|Keys.Alt|Keys.F22) &&
                !d.network.Active && !d.network.Busy && !d.awaitingNetwork,
                "restore only the recorded combo after restart, never a session or target");
            Check(d.buffSessions[0].Rules.Count==2 && d.buffSessions[0].Rules[0].Skill.Id=="2311003" &&
                  d.buffSessions[0].CooldownEnabled && d.buffSessions[0].Cooldowns[1].Threshold==11 &&
                  !d.buffSessions[1].Enabled && !d.buffSessions[1].CooldownEnabled,"independent saved catalogue and cooldown rules");
            var cds=d.buffSessions[0];
            Check(cds.CooldownPanel.Offset==new Point(896,205) && cds.CooldownPanel.Percent==150 &&
                cds.CooldownLocked && !cds.Panel.Offset.HasValue && cds.Panel.Percent==100 && !cds.Locked,
                "client-relative cooldown placement, lock and scale survive restart");
            if(d.games.Count>0) Check(d.players[0].Scale==110 && !d.players[0].Enabled,"restore marker preference after restart");
            d.Hit(ChatTile);
            Check(d.AllRules().Length==d.debuffs.Length-1 && d.debuffs[1].Seconds==31 && !d.debuffs[2].Enabled,
                "restore enabled presets and seconds");
            d.Hit(d.DebuffMinus(1));
            d.Hit(d.SelectDebuffs);d.Hit(d.SelectDebuffs);
            Check(d.AllRules().Length==0 && d.debuffs[1].Seconds==30,"clear all statuses");
            d.Hit(d.Preview);
            Check(d.alert.Location==alertSpot && d.alert.Percent==150,"alert layout after restart");
            d.Hit(d.AlertReset);
            d.Hit(d.SelectDebuffs);
            Check(d.alert.Count==d.debuffs.Length,"all statuses in preview after select all");
            Render(d.alert,"many-icons");
            Check(d.alert.CustomPosition==null && d.alert.Percent==100,"reset alert only");
            d.Hit(Back);
            Check(!d.alert.Visible && !d.editingAlert,"leaving chat hides preview");
            d.Hit(TimerTile);d.Hit(d.TimerOverlayButton);
            Check(d.hud.Location==saved,"position after restart");d.Hit(Done);
            if(d.selected!=null){
                d.Hit(d.Toggle);var m=d.monitor;
                d.Hit(d.TimerOverlayButton);d.Hit(Done);
                Check(d.page==Page.Timer && m!=null && d.monitor==m && d.hud.Visible, "timer settings retain monitor");
                d.Hit(Back);
                var clock=m.Timer;
                clock.Active=true;clock.Hit(100);
                d.UpdateOverlay(30100); Render(d.hud,"expired");
                d.UpdateOverlay(30600); Render(d.hud,"dim");
                clock.Hit(31000);
                d.UpdateOverlay(31000); Render(d.hud,"renewed");
                Check(clock.Left(31000)==30000,"timer resumes after expiry");
                if(d.games.Count>=2){
                    d.Hit(ChatTile); d.Hit(d.Row(1)); d.Hit(d.ChatToggle);
                    Check(d.watch!=null && d.watch.Pid==d.games[1].Pid && d.monitor==m,"independent window selection");
                    d.Hit(Back);Render(d,"both");d.Hit(ChatTile);d.Hit(d.ChatToggle);d.Hit(Back);
                    Check(d.watch==null && d.monitor==m,"stopping chat retains timer");
                    d.Hit(ChatTile);
                    d.Hit(d.SelectDebuffs);
                    d.Hit(d.DebuffRow(1));d.Hit(d.ChatToggle);
                    var running=d.watch;
                    Check(running!=null && d.AllRules().Length==1,"one gray status active");
                    d.Hit(d.DebuffPlus(1));
                    Check(d.watch==running,"preserve deduplication on changing seconds");
                    d.Hit(d.DebuffRow(1));
                    Check(d.watch==null && d.AllRules().Length==0,"switch off last active rule");
                    d.Hit(Back);
                }
                Render(d,"active");
                d.Hit(TimerTile); d.Hit(d.Toggle);
                Check(!d.Monitoring && !d.hud.Visible,"stop hides HUD");
            }
            d.Close();
        }
        var previousConfig=ProfileStore.Chat;
        var restoredLines=new[]{"0","0","0","0","3\t旧版蓝字","@debuff\t121\t0\t30","@debuff\t120\t0\t30",
            "@debuff\t128\t1\t10","@debuff\t122\t0\t30"};
        ProfileStore.Write(previousConfig,"Chat",restoredLines);
        using(var d=new Dashboard(0))
        {
            d.Hit(ChatTile);
            var only=d.AllRules().Single();
            Check(only.DebuffId==128 && only.Duration==10000 && d.watch==null &&
                ProfileStore.Read(previousConfig,"Chat").SequenceEqual(restoredLines),"old seduce selection retained without rewriting source");
            Render(d,"chat-migration");
            d.Hit(d.DebuffPlus(2));
            Check(ProfileStore.Read(previousConfig,"Chat").Length==4+d.debuffs.Length &&
                ProfileStore.Read(previousConfig,"Chat").Skip(4).All(s=>s.StartsWith(ChatDebuff.Prefix)) &&
                d.AllRules().Single().Duration==11000,"first settings save migrates only active gray data");
            d.Close();
        }
        CharacterTests();
    }

    private static CharacterId FakeName(string name,int width)
    {
        using(var b=new Bitmap(width,32))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            g.Clear(Color.DarkSlateGray);
            g.FillRectangle(Brushes.White,10,10,5,10);
            g.FillRectangle(Brushes.White,219,2,4,6);
            g.FillRectangle(Brushes.White,328,2,4,6);
            g.DrawLine(Pens.Silver,210,10,210,31);
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            TextRenderer.DrawText(g,name,font,new Point(86,15),Color.White,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
            return CharacterId.Read(b);
        }
    }
    private static void CharacterTests()
    {
        string legacy=ProfileStore.Pending(432588,1184726);
        Program.ConfigDirectory=Directory.CreateDirectory(Path.Combine(Program.ConfigDirectory,"role-switch")).FullName;
        var first=FakeName("星河",800);
        var again=FakeName("星河",1280);
        var other=FakeName("星河侠",1280);
        Check(first!=null && other!=null && first.Key==again.Key && first.Key!=other.Key && FakeName("",1280)==null,"HUD key stable across sizes and rejects blank");
        Check(first.MatchesName("星河") && !other.MatchesName("星河"),"exact preset name without OCR");
        var file=Path.Combine(ProfileStore.Characters,"星河.ini");
        ProfileStore.Write(file,"Identity",new[]{"","星河"});
        ProfileStore.Import(legacy,file,false);
        Check(ProfileStore.Resolve(first,"")==file && ProfileStore.Resolve(other,"")!=file,"unclaimed priest profile identified");
        using(var d=new Dashboard(0))
        {
            d.Show();
            var game=d.games[0];
            d.BindCharacter(game,first,file);
            var mark=d.players.Single(s=>s.Game.Same(game));
            Check(mark.Scale==80 && !mark.Enabled,"priest scale restored");
            var status=d.buffSessions.Single(s=>s.Game.Same(game));
            status.Cooldowns[0].Threshold=19;
            d.SaveStatus(status,true);
            d.selected=game;d.Start();
            d.chatSelection=game;d.debuffs[2].Enabled=true;d.chatEnabled=true;d.ApplyChat();
            d.Close();
        }
        using(var d=new Dashboard(0))
        {
            d.Show();
            var g=d.games[1];
            d.BindCharacter(d.games[0],other,ProfileStore.Resolve(other,""));
            Check(!d.Monitoring && d.watch==null,"different role cannot claim targets");
            d.BindCharacter(g,again,ProfileStore.Resolve(again,""));
            Check(d.players.Single(s=>s.Game.Same(g)).Scale==80 &&
                d.buffSessions.Single(s=>s.Game.Same(g)).Cooldowns[0].Threshold==19,"profile follows changed window");
            Check(d.monitor!=null && d.monitor.Game.Same(g) && d.watch!=null && d.watch.IsFor(g),"timer and chat reattach after restart");
            d.BindCharacter(g,other,ProfileStore.Resolve(other,""));
            Check(!d.Monitoring && d.watch==null && d.players.Single(s=>s.Game.Same(g)).Scale==100,"switching role drops old state");
            d.Close();
        }
    }
}}
