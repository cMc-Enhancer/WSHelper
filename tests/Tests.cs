using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Linq;
using WSHelper;

internal static partial class Tests
{
    private static int count;
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new InvalidOperationException("Check failed: " + name);
        count++;
    }

    static void TombTests()
    {
        var row=new System.Collections.Generic.List<int>{500,780};
        var none=new System.Collections.Generic.List<int>();
        foreach(int margin in new[]{-10,0,10})
        foreach(int gap in new[]{-11,-10,-9,-1,0,1,9,10,11})
        foreach(int side in new[]{-1,1})
        foreach(int lead in new[]{100,350})
        {
            var vision=new TombVision(lead,margin);
            var mark=new PlayerMark(PlayerSignal.Name,new Point(500+side*(55+gap),547),null,80);
            for(int i=0;i<1900-lead;i+=50)
                Check(!vision.Step(i,mark,row,480,i>=300?2:0,Point.Empty).Evaluate(0),"no early trigger");
            Check(!vision.Step(2032-lead,mark,none,0,0,Point.Empty).Evaluate(0),"before lead");
            Check(vision.Step(2033-lead,mark,none,0,0,Point.Empty).Evaluate(0)==(gap<=margin),"signed gap");
            Check(!vision.Step(2034-lead,mark,none,0,0,Point.Empty).Evaluate(0),"no second trigger");
        }
        var r=new TombReading{Confirmed=true,Gap=0,Remaining=138,Gate=new TombGate(100,0)};
        Check(!r.Evaluate(37) && r.Evaluate(38) && !r.Evaluate(39),"include capture latency once");
        r.Gate=new TombGate(100,0);
        Check(!r.Evaluate(101),"stale frame");
        var custom=new TombReading{Confirmed=true,Gap=0,Remaining=80,EstimateAge=0,Gate=new TombGate(100,0,0)};
        Check(!custom.Evaluate(0),"zero tolerance disables estimates");
        custom.EstimateAge=-1;
        Check(custom.Evaluate(20),"zero tolerance still accepts a verified name");
        custom.EstimateAge=2980;custom.Gate=new TombGate(100,0,3000);
        Check(!custom.Evaluate(21) && custom.Evaluate(20),"custom three-second tolerance");
        foreach(var signal in new[]{PlayerSignal.Brief,PlayerSignal.Map})
        {
            var detector=new TombVision(100,0);
            for(int i=0;i<1940;i+=20)
                detector.Step(i,new PlayerMark(PlayerSignal.Name,new Point(500,547),null,80),row,480,i>=300?2:0,Point.Empty);
            var away=new PlayerMark(signal,new Point(640,547),null,0,1700);
            Check(!detector.Step(1940,away,row,480,2,Point.Empty).Evaluate(0),"estimated position outside impact");
            var near=new PlayerMark(signal,new Point(500,547),null,0,1980);
            var estimate=detector.Step(1950,near,row,480,2,Point.Empty);
            Check(!estimate.Evaluate(21) && estimate.Evaluate(20) && !estimate.Evaluate(20),
                "two second tomb tolerance includes capture latency and triggers once");
        }
        foreach(int mode in new[]{0,1,2,3,4})
        {
            var vision=new TombVision(100,0);
            var mark=new PlayerMark(PlayerSignal.Name,new Point(500,547),null,80);
            for(int i=0;i<1900;i+=50)
                vision.Step(i,mark,row,480,i>=300 && mode!=0?2:0,Point.Empty);
            if(mode==1) mark=new PlayerMark(PlayerSignal.Map,mark.Position,null,80);
            if(mode==2) vision.Reset();
            Check(!vision.Step(mode==3?2034:1940,mark,none,0,0,mode==4?(Point?)null:Point.Empty).Evaluate(0),"unsafe evidence rejected");
        }
    }

    static void Timing()
    {
        var t=new Countdown();
        Check(!t.Hit(50) && t.LastHit<0,"background ignored");
        t.Active=true;
        Check(t.Hit(220) && t.Left(220)==30000,"timer starts with no key");
        t.Active=false;
        Check(!t.Hit(5000) && t.Left(5000)==25220,"countdown continues in background");
        Check(t.Left(30219)==1 && t.Left(30220)==0 && t.Left(60000)==0,"30 second expiry");
        t.Active=true;
        Check(t.Hit(70000) && t.Left(70000)==30000,"reset after expiry");
    }

    static void Bar(Graphics g,int x,int y,int fill,Brush ink)
    {
        g.FillRectangle(Brushes.Black,x,y,52,10);
        g.FillRectangle(Brushes.White,x+1,y+1,50,8);
        g.FillRectangle(Brushes.Black,x+2,y+2,48,6);
        if(fill>0)
        {
            g.FillRectangle(ink,x+3,y+3,fill,3);
            g.FillRectangle(Brushes.DarkRed,x+3,y+6,fill,1);
        }
    }

    static void Vision()
    {
        var d=new Damage();
        using(var picture=new Bitmap(311,200))
        using(var g=Graphics.FromImage(picture))
        {
            g.Clear(Color.DarkSlateBlue);
            g.FillRectangle(Brushes.Lime,2,5,48,6);
            Bar(g,60,10,46,Brushes.Red);
            Bar(g,180,12,0,Brushes.Lime);
            Bar(g,10,40,42,Brushes.Orange);
            Bar(g,90,40,42,Brushes.Aqua);
            d.Scan(picture);
            Check(d.Bars.Count==0,"plain green and empty or non-green bars rejected");
            Bar(g,0,0,1,Brushes.Lime);
            Bar(g,259,190,46,Brushes.Lime);
            Bar(g,125,80,23,Brushes.Lime);
            d.Scan(picture);
            Check(d.Bars.Count==3,"low, full and partial HP at screen edges");
            var before=d.Bars[1];
            g.FillRectangle(Brushes.CornflowerBlue,143,80,10,10);
            d.Scan(picture);
            Check(d.Bars.Count==3 && Math.Abs(d.Bars[1].X-before.X)<=1,"partial skill overlay on bar");

            Bar(g,125,80,4,Brushes.Lime);
            d.Scan(picture);
            Check(d.Bars.Count==3 && d.Bars[1]==before,"bar length independent position");
        }
    }

    static void Session()
    {
        var timer=new Countdown {Active=true};
        var tracker=new HitTracker();
        var bars=new System.Collections.Generic.List<Point>();
        Check(!tracker.Frame(timer,100,bars),"no bar");
        bars.Add(new Point(400,220));
        Check(tracker.Frame(timer,160,bars) && timer.LastHit==160,"first appearance");
        for(int i=1;i<=15;i++)
        {
            bars[0]=new Point(400+9*i,220-i);
            Check(!tracker.Frame(timer,160+i*60,bars),"moving bar does not reset");
        }
        timer.Active=false;
        Check(!tracker.Frame(timer,1110,bars),"background ignored");
        timer.Active=true;
        Check(!tracker.Frame(timer,6200,bars) && timer.LastHit==160,"refocus with same bar");
        bars.Add(new Point(575,235));
        Check(tracker.Frame(timer,6260,bars) && timer.Hits==2,"new nearby monster also counts");
        bars.Clear();
        tracker.Frame(timer,6320,bars);
        bars.Add(new Point(575,235));
        Check(!tracker.Frame(timer,6440,bars),"short occlusion ignored");
        bars.Clear();
        tracker.Frame(timer,6600,bars);
        bars.Add(new Point(575,235));
        Check(tracker.Frame(timer,8600,bars) && timer.Left(8600)==30000,"bar returns after two full seconds missing");
        Check(!tracker.Frame(timer,38600,bars) && timer.Left(38600)==0,"continuous bar cannot hold clock");
        tracker=new HitTracker();
        tracker.Frame(timer,39000,new[]{new Point(100,50),new Point(180,50)});
        Check(!tracker.Frame(timer,39070,new[]{new Point(160,50),new Point(240,50)}),"pair moving together");
        tracker=new HitTracker();
        tracker.Frame(timer,41000,new[]{new Point(472,456)});
        tracker.Frame(timer,41080,new Point[0]);
        Check(!tracker.Frame(timer,41181,new[]{new Point(519,457)}) &&
              !tracker.Frame(timer,41264,new[]{new Point(520,389)}),"observed brief gap and vertical motion");
    }

    static void IndependentBars()
    {
        var timer=new Countdown {Active=true};
        var tracker=new HitTracker();
        var empty=new Point[0];
        var first=new Point(845,389);
        var shifted=new Point(839,389);
        var nearby=new Point(887,389);
        var far=new Point(390,457);
        // Replay the observed one-second reset, including the 117 ms dropout.
        Check(tracker.Frame(timer,0,new[]{first}),"first monster starts the clock");
        tracker.Frame(timer,117,empty);
        Check(!tracker.Frame(timer,1000,new[]{shifted}) && timer.Left(1000)==29000 &&
              timer.Hits==1,"same monster after one second keeps the original countdown");
        Check(tracker.Frame(timer,1060,new[]{nearby,shifted}) && timer.Hits==2 &&
              timer.Left(1060)==30000,"second nearby monster refreshes immediately");
        tracker.Frame(timer,1120,empty);
        Check(tracker.Frame(timer,1500,new[]{far}) && timer.Hits==3,
              "new monster during occlusion of both previous bars");
        Check(!tracker.Frame(timer,3119,new[]{shifted,far,nearby}) && timer.LastHit==1500,
              "both hidden bars return after 1999 ms without refreshing");
        tracker.Frame(timer,3200,new[]{far,nearby});
        tracker.Frame(timer,3900,new[]{far});
        Check(tracker.Frame(timer,5200,new[]{first,far}) && timer.Hits==4,
              "only the first bar has expired after two seconds");
        Check(!tracker.Frame(timer,5300,new[]{first,far,nearby}) && timer.LastHit==5200,
              "second bar keeps its own two-second grace period");
        tracker=new HitTracker();
        tracker.Frame(timer,6000,new[]{first});
        tracker.Frame(timer,6100,empty);
        Check(tracker.Frame(timer,6800,new[]{nearby}) && timer.Left(6800)==30000,
              "another monster 42 pixels away during a longer occlusion");
        Check(!tracker.Frame(timer,7000,new[]{first,nearby}) && timer.LastHit==6800,
              "original bar returning beside the second monster does not reset");
    }

    static void ReturnToGame()
    {
        var t=new Countdown {Active=true};
        var h=new HitTracker();
        var empty=new Point[0];
        var before=new[]{new Point(931,389)};
        var after=new[]{new Point(915,402)};
        h.Frame(t,280766,before);
        h.Frame(t,282316,before);
        h.Leave(282350);
        h.Leave(308900);
        Check(!h.Frame(t,309223,empty),"empty first frame only clears old bar");
        Check(h.Frame(t,310211,after) && t.Left(310211)==30000 && t.Hits==2,"observed missed refresh after long switch");
        Check(!h.Frame(t,310289,after) && !h.Frame(t,310906,after) && t.Left(310906)==29305,"original deadline no longer expires");
        h.Leave(311000);
        h.Frame(t,312999,empty);
        Check(!h.Frame(t,313150,after),"quick switch preserves the two-second tracking rule");
        h.Leave(314000);
        Check(!h.Frame(t,341000,after),"visible old bar on return does not trigger immediately");
        Check(!h.Frame(t,341080,empty) && !h.Frame(t,341200,after),"second frame cannot masquerade as first");
        h.Leave(342000);
        h.Frame(t,344000,empty);
        Check(!h.Frame(t,344120,after),"exactly two seconds is not longer than two seconds");
        h.Frame(t,350000,empty);
        Check(!h.Frame(t,350080,after),"a long frame alone does not mean the user switched");
    }

    static void HudNumber(Bitmap picture,int x,string digits)
    {
        string[] glyphs={"0E11111111110E","04060404040404","0E11100804021F","0E11100C10110E",
            "080C0A091F0808","1F01010E10110E","0E11010F11110E","1F101010080404",
            "0E11110E11110E","0E11111E10110E"};
        foreach(char digit in digits)
        {
            for(int y=0;y<7;y++)
            {
                int mask=Convert.ToInt32(glyphs[digit-'0'].Substring(2*y,2),16);
                for(int i=0;i<5;i++)
                    if((mask&(1<<i))!=0)picture.SetPixel(x+i,picture.Height-29+y,Color.White);
            }
            x+=6;
        }
    }

    static void ImpactPixels()
    {
        using(var picture=new Bitmap(640,360))
        using(var g=Graphics.FromImage(picture))
        {
            int max;
            foreach(var value in new[]{"0","9","17","302","8257","8237","10426","13095"})
            {
                g.Clear(Color.DarkSlateGray);
                HudNumber(picture,353,value);
                int x=353+value.Length*6;
                for(int y=0;y<7;y++)picture.SetPixel(x+6-y,picture.Height-29+y,Color.White);
                HudNumber(picture,x+8,"13095");
                Check(ManaReader.Read(picture,out max)==int.Parse(value) && max==13095,"MP glyphs "+value);
            }
            g.FillRectangle(Brushes.Black,353,330,12,10);
            Check(ManaReader.Read(picture,out max)<0,"covered MP must not look like zero");
            var d=new ImpactVision();
            foreach(bool incoming in new[]{true,false})
            {
                g.Clear(Color.SteelBlue);
                using(var ink=new LinearGradientBrush(new Rectangle(48,92,90,27),
                    incoming?Color.Purple:Color.FromArgb(255,36,0),
                    incoming?Color.Magenta:Color.FromArgb(255,232,0),90f))
                {
                    for(int i=0;i<4;i++)
                    {
                        int x=50+21*i;
                        g.FillRectangle(Brushes.Black,x-4,88,20,35);
                        g.FillRectangle(Brushes.White,x-2,90,16,31);
                        g.FillRectangle(ink,x,92,12,27);
                    }
                }
                d.Scan(picture,68);
                Check(d.Lines.Count==(incoming?0:1),"purple incoming vs orange outgoing");
            }
            g.Clear(Color.OrangeRed);
            d.Scan(picture,68);
            Check(d.Lines.Count==0,"orange background is not a damage number");
        }
    }

    static void ManaAndDamage()
    {
        var t=new Countdown {Active=true};
        var h=new HitTracker();
        var empty=new Point[0];
        var bar=new[]{new Point(450,340)};
        var damage=new[]{new Point(452,361)};
        var rising=new[]{new Point(450,351)};
        const int max=13073;
        h.Frame(t,0,empty,8281,max);
        Check(!h.Frame(t,65,empty,8257,max),"MP drop alone");
        Check(h.Frame(t,310,empty,8257,max,damage) && h.Source=="扣蓝 + 伤害","orange damage after spending MP, bar obscured");
        Check(!h.Frame(t,400,empty,8257,max,rising),"rising damage does not repeat");
        Check(!h.Frame(t,510,bar,8257,max,rising),"late appearance merges with auxiliary event");
        Check(!h.Frame(t,610,bar,8237,max,damage),"existing bar and same spell cannot refresh twice");
        Check(h.Frame(t,720,new[]{bar[0],new Point(474,372)},8237,max,damage) && h.Source=="新血条","different monster near fallback counts immediately");

        h=new HitTracker();
        h.Frame(t,1000,empty,8000,max);
        Check(!h.Frame(t,1100,empty,8100,max,damage),"MP recovery and numbers");
        Check(!h.Frame(t,1360,empty,8076,max,empty),"earlier numbers cannot consume a later MP drop");
        h=new HitTracker();
        h.Frame(t,2000,empty,8100,max,damage);
        Check(!h.Frame(t,2080,empty,8076,max,rising),"existing numbers are not fresh");
        h.Leave(2150);
        Check(!h.Frame(t,5200,empty,8000,max,damage),"no MP or digit evidence carried through switching");
        Check(!h.Frame(t,5300,empty,-1,0) && !h.Frame(t,5450,empty,7900,max,new[]{new Point(800,200)}),"obscured MP cannot imply a decrease");
        h=new HitTracker();
        h.Frame(t,5500,empty,8171,8171);
        Check(!h.Frame(t,5580,empty,8091,max,damage),"MP cap change resets baseline");
        h=new HitTracker();
        h.Frame(t,6000,empty,8281,max);
        Check(!h.Frame(t,6090,empty,8281,max,damage) && h.Frame(t,6170,empty,8257,max,rising),"damage can appear shortly before MP updates");
        h=new HitTracker();
        h.Frame(t,7000,empty,8281,max);
        Check(h.Frame(t,7060,bar,8257,max,damage) && h.Source=="新血条","green bar wins simultaneous detection");
        Check(!h.Frame(t,7400,bar,8257,max,new[]{new Point(980,185)}),"bar has consumed the MP evidence");
        h.Frame(t,7480,bar,8237,max);
        Check(!h.Frame(t,7680,bar,8237,max,damage),"same tracked monster stays deduplicated");
        h.Leave(8000);
        h.Frame(t,18000,bar,8281,max);
        Check(h.Frame(t,18100,bar,8257,max,damage),"additional evidence can confirm an uncredited returning bar");
        h=new HitTracker();
        h.Frame(t,20000,empty,8200,max);
        h.Frame(t,20090,empty,8176,max);
        for(long ms=20200;ms<=21100;ms+=100) h.Frame(t,ms,empty,8176,max);
        Check(!h.Frame(t,21200,empty,8176,max,damage),"expired MP cannot be paired with later digits");
    }

    static void Sizing()
    {
        Check(OverlaySize.Pixels(100) == new Size(224,58), "original overlay size");
        Check(OverlaySize.Pixels(150) == new Size(336,87), "scaled overlay");
        Check(OverlaySize.Pixels(0) == new Size(168,44), "minimum overlay size");
        Check(OverlaySize.Pixels(999) == new Size(560,145), "maximum overlay size");
        Check(OverlaySize.Drag(100,56,4,false,true) == 150, "resize from center");
        Check(OverlaySize.Drag(150,-56,0,false,true) == 100, "shrink from center");
        Check(OverlaySize.Drag(100,-112,0,true,false) == 150, "right pinned grows left");
        Check(OverlaySize.Drag(100,0,29,true,false) == 150, "vertical drag");
        Check(OverlaySize.Drag(100,0,-100,true,false) == 75, "lower clamp");
        Check(OverlaySize.Drag(100,10000,15,false,true) == 250, "upper clamp");
        for (int p = 75; p <= 250; p++)
        {
            var size = OverlaySize.Pixels(p);
            if (Math.Abs(size.Width * 58.0 / 224 - size.Height) > 0.65)
                throw new Exception("ratio mismatch");
        }
        Check(true, "aspect ratio at every supported scale");
        var leftScreen = new Rectangle(-1920,-100,1920,1080);
        var dimensions = OverlaySize.Pixels(171);
        Check(Overlay.KeepVisible(new Point(-1500,200),dimensions,leftScreen) == new Point(-1500,200), "negative monitor coordinates");
        Check(Overlay.KeepVisible(new Point(-2040,-200),dimensions,leftScreen) == leftScreen.Location, "upper corner clamped");
        Check(Overlay.KeepVisible(new Point(800,1200),dimensions,leftScreen) ==
            new Point(-dimensions.Width,980-dimensions.Height), "disconnected monitor fallback");
    }

    static void Chat()
    {
        var catalog=ChatDebuff.Create();
        var ids=new[]{120,121,122,123,124,125,126,128,132,133,134,135};
        Check(catalog.Select(d=>d.Id).OrderBy(x=>x).SequenceEqual(ids),"supported V16 monster status codes, no instant effects");
        var legacy=ChatDebuff.Create();
        ChatDebuff.Restore(legacy,new[]{"3\t归属将在30秒后失效","@debuff\t128\t1\t17",
            "蓝色关键词","@debuff\t137\t1\t30","@debuff\t136\t1\t99","@debuff\t135\t0\t-1"});
        Check(legacy.Single(d=>d.Enabled).Id==128 && legacy.Single(d=>d.Enabled).Seconds==17 &&
            !legacy.Any(d=>d.Id==136) && legacy.Single(d=>d.Id==135).Seconds==20,"ignore retired debuff and validate time");
        var detector=new DebuffReader();
        var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
        bool glyphOnly=true;
        using(var b=new Bitmap(ChatFrame.Columns,ChatFrame.Height))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            g.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
            foreach(var d in catalog)
            {
                using(var stream=typeof(ChatDebuff).Assembly.GetManifestResourceStream("WSHelper."+d.Id+".png"))
                using(var image=new Bitmap(stream))
                    Check(image.Width>0 && image.Height>0,"embedded affected frame "+d.Id);
                foreach(var p in d.Patterns)
                {
                    string text=p+"，效果生效。";
                    Check(DebuffReader.MatchText(" "+p+" ")==d.Id && DebuffReader.MatchText("已解除"+text)==0 &&
                        DebuffReader.MatchText(p+"已解除。")==0,"OCR beginning and negation "+p);
                    g.Clear(Color.Black);
                    TextRenderer.DrawText(g,text,font,new Point(0,0),Color.Silver,Color.Black,flags);
                    TextRenderer.DrawText(g,text,font,new Point(2,13),Color.FromArgb(102,204,255),Color.Black,flags);
                    TextRenderer.DrawText(g,"[队伍]"+text,font,new Point(0,26),Color.Silver,Color.Black,flags);
                    TextRenderer.DrawText(g,"未"+text,font,new Point(0,39),Color.Silver,Color.Black,flags);
                    TextRenderer.DrawText(g,text,font,new Point(-1,53),Color.FromArgb(176,176,176),Color.Black,flags);
                    TextRenderer.DrawText(g,p+"已解除。",font,new Point(0,65),Color.Silver,Color.Black,flags);
                    TextRenderer.DrawText(g,p+"已消失。",font,new Point(0,78),Color.Silver,Color.Black,flags);
                    var frame=ChatFrame.Filter(b);
                    detector.Recognize(frame,null,null,ref glyphOnly);
                    Check(frame.Debuffs.SequenceEqual(new[]{d.Id,0,0,0,d.Id,0,0,0}),"gray glyph "+p+" got "+String.Join(",",frame.Debuffs));
                    Check(DebuffReader.Fresh(frame,null).SequenceEqual(new[]{d.Id}),"coalesce same effect "+p);
                }
            }
            var negatives=new[]{"宠物还无法使用治愈的药水。","还无法使用治愈的药水。","归属将在30秒后失效。",
                "你已解除中毒状态。","未受到诅咒。","你的技能封印已解除。","你没有受到诱惑。","队友处于昏迷状态。"};
            g.Clear(Color.Black);
            for(int i=0;i<negatives.Length;i++)
                TextRenderer.DrawText(g,negatives[i],font,new Point(0,13*i),Color.Silver,Color.Black,flags);
            var negative=ChatFrame.Filter(b);
            detector.Recognize(negative,null,null,ref glyphOnly);
            Check(negative.Debuffs.All(n=>n==0) && negatives.All(t=>DebuffReader.MatchText(t)==0),
                "pet messages, old keyword and removals ignored");
        }
    }

    static void DebuffChat()
    {
        var catalog=ChatDebuff.Create();
        Check(catalog.Take(4).Select(d=>d.Seconds).SequenceEqual(new[]{30,30,10,30}),"Horntail skill durations");
        Check(catalog.All(d=>!d.Enabled),"presets are opt-in");
        catalog[3].Enabled=true;
        catalog[3].Seconds=26;
        var lines=catalog.Select(d=>d.Encode()).Concat(new[]{"2\t耗时","@debuff\t121\t1\t9999","@debuff\t200\t1\t4"}).ToArray();
        var restored=ChatDebuff.Create();
        ChatDebuff.Restore(restored,lines);
        Check(restored[3].Enabled && restored[3].Seconds==26 && restored[0].Seconds==30,"gray settings by skill id");
        Check(new ChatRule(restored[3]).SameKey(new ChatRule(catalog[3])),"key is the status ID");
        var detector=new DebuffReader();
        bool glyphOnly=true;
        // Recreate the eight rows at 31:26 in the native font, without the player's scaling.
        string[] messages={"你的技能被封印不能使用。","[停封情况] 玩家","因受到诱惑，而使行动受限。","公告",
            "你处于暗黑状态，命中率减少了。","[停封情况]","你处于虚弱状态，不能跳跃。","成功击退，共耗时 30 分钟！"};
        int[] expected={120,0,128,0,121,0,122,0};
        using(var b=new Bitmap(ChatFrame.Columns,ChatFrame.Height))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
            g.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
            var blue=Color.FromArgb(102,204,255);
            foreach(int level in new[]{136,170,192,204,218})
            {
                g.Clear(Color.Black);
                for(int i=0;i<8;i++)
                    TextRenderer.DrawText(g,messages[i],font,new Point(0,i*13),i%2==0 ?
                        Color.FromArgb(level,level+2,level):blue,Color.Black,flags);
                var f=ChatFrame.Filter(b);
                detector.Recognize(f,null,null,ref glyphOnly);
                Check(f.Debuffs.SequenceEqual(expected),"all four gray rows at "+level);
                Check(DebuffReader.Fresh(f,null).Length==4 && DebuffReader.Fresh(f,f).Length==0,"first frame only");
                var up=new ChatFrame();
                Array.Copy(f.Debuffs,1,up.Debuffs,0,7);
                Check(DebuffReader.Fresh(up,f).Length==0,"gray scroll does not restart");
                up.Debuffs[7]=128;
                Check(DebuffReader.Fresh(up,f).SequenceEqual(new[]{128}),"only new gray repeat restarts");
            }
            foreach(Color ink in new[]{blue,Color.White,Color.Yellow,Color.Magenta,Color.FromArgb(160,182,200)})
            {
                g.Clear(Color.Black);
                for(int i=0;i<catalog.Length;i++) TextRenderer.DrawText(g,catalog[i].Message,font,new Point(0,i*13),ink,Color.Black,flags);
                var f=ChatFrame.Filter(b);
                detector.Recognize(f,null,null,ref glyphOnly);
                Check(f.Debuffs.All(id=>id==0),"ignore same phrases in "+ink);
            }
            g.Clear(Color.Black);
            TextRenderer.DrawText(g,"解除暗黑状态、技能被封印、诱惑和虚弱。",font,Point.Empty,Color.Silver,Color.Black,flags);
            TextRenderer.DrawText(g,"你已解除虚弱状态，能跳跃了。",font,new Point(0,13),Color.Silver,Color.Black,flags);
            TextRenderer.DrawText(g,"未受到诱惑，而使行动受限。",font,new Point(0,26),Color.Silver,Color.Black,flags);
            var negative=ChatFrame.Filter(b);
            detector.Recognize(negative,null,null,ref glyphOnly);
            Check(negative.Debuffs.All(id=>id==0),"ignore gray descriptions and lifted effects");
            g.Clear(Color.Black);
            TextRenderer.DrawText(g,messages[2],font,new Point(-1,27),Color.Silver,Color.Black,flags);
            var shifted=ChatFrame.Filter(b);
            shifted.GrayRows[2][17]=0;
            detector.Recognize(shifted,null,null,ref glyphOnly);
            Check(shifted.Debuffs[2]==128,"slight baseline offset, clipped edge and lost pixels");
            g.Clear(Color.FromArgb(140,140,140));
            TextRenderer.DrawText(g,messages[0],font,new Point(0,91),Color.Silver,flags);
            var before=ChatFrame.Filter(b);
            var after=ChatFrame.Filter(b);
            detector.Recognize(after,before,null,ref glyphOnly);
            Check(DebuffReader.Fresh(after,before).SequenceEqual(new[]{120}),"first read after an unclassified frame on gray scene");
            var repeat=ChatFrame.Filter(b);
            detector.Recognize(repeat,after,null,ref glyphOnly);
            Check(repeat.Debuffs[7]==120 && DebuffReader.Fresh(repeat,after).Length==0,"cached gray recognition does not rearm");
        }
    }

    static void RecoveredGrayChat()
    {
        var catalog=ChatDebuff.Create();
        var detector=new DebuffReader();
        bool glyphOnly=true;
        using(var b=new Bitmap(ChatFrame.Columns,ChatFrame.Height))
        using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
        {
            using(var g=Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(40,48,64));
                g.TextRenderingHint=TextRenderingHint.SingleBitPerPixelGridFit;
                var flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
                for(int i=0;i<4;i++)
                    TextRenderer.DrawText(g,catalog[i].Message,font,new Point(0,i*13),Color.Silver,flags);
                TextRenderer.DrawText(g,"共耗时",font,new Point(0,52),Color.FromArgb(102,204,255),flags);
                TextRenderer.DrawText(g,catalog[2].Message,font,new Point(0,65),Color.White,flags);
                TextRenderer.DrawText(g,"未受到诱惑，而使行动受限。",font,new Point(0,78),Color.Silver,flags);
                TextRenderer.DrawText(g,catalog[2].Message,font,new Point(0,91),Color.FromArgb(102,204,255),flags);
            }
            var native=ChatFrame.Filter(b);
            detector.Recognize(native,null,null,ref glyphOnly);
            int[] expected={121,120,128,122,0,0,0,0};
            Check(native.Debuffs.SequenceEqual(expected),"one status per native line");
            // Vary every gray stroke in both brightness and saturation. No
            // original flat-color pixels should survive this transformation.
            for(int y=0;y<b.Height;y++)
                for(int x=0;x<ChatFrame.GrayWidth;x++)
                    if(b.GetPixel(x,y).ToArgb()==Color.Silver.ToArgb())
                    {
                        int value=155+((x*17+y*23)%46);
                        b.SetPixel(x,y,Color.FromArgb(value-8,value,value+8));
                    }
            var adjusted=ChatFrame.Filter(b);
            Check(adjusted.GrayRows.All(r=>r==null),"no usable single gray tone");
            Check(adjusted.RecoveredRows.Take(4).All(r=>r!=null),"recover nonuniform strokes");
            Check(adjusted.RecoveredRows[5]==null && adjusted.RecoveredRows[7]==null,"ignore white and blue");
            detector.Recognize(adjusted,native,null,ref glyphOnly);
            Check(adjusted.Debuffs.SequenceEqual(expected),"all four restored without OCR");
            Check(DebuffReader.Fresh(adjusted,native).Length==0,"native to restored does not retrigger");
            Check(DebuffReader.Fresh(native,adjusted).Length==0,"restored to native does not retrigger");
            Check(adjusted.GrayRows[4]==null && adjusted.RecoveredRows[4]==null,"colored text ignored in both paths");
        }
    }

    static BuffIcon Tile(int seed,int seconds)
    {
        var pixels=new int[1024];
        var random=new Random(seed);
        for(int i=0;i<1024;i++) pixels[i]=Color.FromArgb(random.Next(40,210),110,130).ToArgb();
        if(seconds>=0)
        {
            var digits=new[]{"1E333333333333331E","181C1E1A1818181818","1E333030181C06033F",
                "1E33301C303030331E","181C1C1A1A193F1818","3E06031F333030331E",
                "1C32031F333333331E","3F30181C0C0C060606","1E3333331E3333331E","1E333333333E30130E"};
            var value=seconds.ToString();
            for(int i=8;i<=22;i++)pixels[320+i]=0;
            for(int i=0;i<value.Length;i++)for(int y=0;y<9;y++)
            {
                int mask=Convert.ToInt32(digits[value[i]-'0'].Substring(2*y,2),16);
                for(int x=0;x<6;x++) pixels[(y+11)*32+(value.Length==1?13:9)+7*i+x]=
                    (mask&(1<<x))==0?0:seconds<=10?0xff0000:0xffff00;
            }
        }
        return new BuffIcon(pixels);
    }

    static void Buffs()
    {
        var first=Tile(72,60);
        for(int i=0;i<=60;i++) Check(Tile(72,i).Seconds==i,"seconds "+i);
        Check(first.Similarity(Tile(72,5))>.9 && first.Similarity(Tile(11,60))<.62,"identity ignores time");
        using(var rule=new BuffRule(first))
        {
            rule.Observe(Tile(72,11));
            Check(!rule.Warning,"above threshold");
            rule.Observe(Tile(72,10));
            Check(rule.Warning && !rule.Missing,"threshold inclusive");
            rule.Observe(Tile(72,-1));
            Check(!rule.Warning,"renewal clears alert");
            rule.Observe(null);rule.Observe(null);
            Check(!rule.Warning,"temporary gap");
            rule.Observe(null);rule.Observe(null);
            Check(rule.Warning && rule.Missing,"persistent missing alert");
            rule.Enabled=false;
            Check(!rule.Warning,"manual disable");
            rule.Threshold=25;
            using(var copy=BuffRule.Decode(rule.Encode()))
                Check(copy!=null && copy.Threshold==25 && !copy.Enabled && copy.Reference.Similarity(first)>.98,"buff setting roundtrip");
        }
        var client=new Rectangle(-1300,100,1280,720);
        Check(BuffPanel.ClientPosition(client,new Size(180,80),new Point(550,320))==new Point(-750,420),"relative on secondary monitor");
        Check(BuffPanel.ClientPosition(client,new Size(180,80),new Point(1270,715))==new Point(-200,740),"inside game after resize");
        Check(BuffPanel.ClientPosition(client,new Size(180,80),new Point(-99,-100))==client.Location,"inside game while dragging");
    }

    public static int Main(string[] args)
    {
        try
        {
            if(args.Length==1 && args[0]=="--loopback-test") return LoopbackClient();
            RunTests();
            return 0;
        }
        catch(Exception error)
        {
            Console.Error.WriteLine("{0} - {1}",error.GetType().Name,error.Message);
            return 1;
        }
    }

    private static void RunTests()
    {
        Timing();TombTests();LoginTests();
        Vision();
        Session();
        IndependentBars();
        ReturnToGame();
        ImpactPixels();
        ManaAndDamage();
        Sizing();
        Chat();
        DebuffChat();
        RecoveredGrayChat();
        Buffs();
        CatalogueAndCooldowns();
        PlayerTracking();
        NetworkChecks();
        UpdateChecks();
        Console.WriteLine("{0} checks passed", count);
    }
}
