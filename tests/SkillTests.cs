using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using WSHelper;

internal static partial class Tests
{
    private static void CheckStatusDigits()
    {
        using(var b=StatusSamples.Window(1280,720))
        {
            // No top row or neighboring icon. An unframed cooldown can be
            // in a later slot even when another icon is covered by the cursor.
            for(int t=0;t<=60;t++)
            {
                foreach(bool minutes in new[]{false,true})
                {
                    if(minutes && t==0) continue;
                    int slot=0;
                    foreach(var entry in SkillCatalog.Cooldowns)
                    {
                        slot+=5;
                        StatusSamples.Add(b,entry.Id,slot,63,t,minutes,false,true,t%17,t<10 && t%2==1);
                    }
                    var frame=BuffVision.Capture(b);
                    Check(frame!=null && frame.Buffs.Count==0 && frame.Cooldowns.Count==3,
                        "borderless row "+t+" min="+minutes);
                    foreach(var entry in SkillCatalog.Cooldowns)
                    {
                        var item=frame.Cooldowns.Single(i=>i.Skill==entry);
                        Check((minutes ? item.Seconds<0 && item.Minutes==t : item.Seconds==t && item.Minutes<0),
                            "bottom digits "+entry.Id+" "+t+" min="+minutes+" observed "+item.Remaining);
                    }
                }
            }
        }
        foreach(var entry in SkillCatalog.Cooldowns)
        {
            using(var b=StatusSamples.Window(800,600))
            using(var r=new BuffRule(entry,true))
            {
                for(int n=14;n>0;n--)
                {
                    StatusSamples.Add(b,entry.Id,0,55,n,false,true,false,n,n<6);
                    var f=BuffVision.Capture(b);
                    r.Observe(f.Cooldowns.Single(icon=>icon.Skill==entry));
                    Check(r.Warning==(n<10) && !r.Missing && r.Current.Seconds==n,"cooldown tick "+n+" / "+entry.Id);
                }
                r.Observe(null);r.Observe(null);
                Check(!r.Missing,"no ready flash while fading");
                r.Observe(null);
                Check(r.Missing && r.State=="已就绪","ready after fading");
                StatusSamples.Add(b,entry.Id,0,55,4,true,true,true);
                r.Observe(BuffVision.Capture(b).Cooldowns.Single());
                Check(!r.Warning && r.State=="4 分","a new cast in minutes is not within threshold");
                StatusSamples.Add(b,entry.Id,0,55,-1);
                r.Observe(BuffVision.Capture(b).Cooldowns.Single());
                Check(!r.Warning && r.State=="冷却中","a masked time is not zero");
            }
        }
    }

    private static void PaintSkill(Bitmap image,string id,int slot,int top,int seconds,bool grey)
    {
        var skill=SkillCatalog.Get(id);
        var time=Tile(17,seconds);
        for(int y=0;y<32;y++) for(int x=0;x<32;x++)
        {
            int i=x+32*y;
            int c=skill.Reference.Pixels[i],v=BuffIcon.Light(c);
            int a=x>=16 || y<8 ? 95 : 55;
            Color pixel=grey?Color.FromArgb(v*a/100,v*a/100,v*a/100):
                Color.FromArgb(((c>>16)&255)*a/100,((c>>8)&255)*a/100,(c&255)*a/100);
            if(seconds>=0 && x>=8 && x<=22 && y>=10 && y<=20)
                pixel=Color.FromArgb(time.Pixels[i]);
            if(x==0 || y==0 || x==31 || y==31) pixel=Color.FromArgb(6,7,6);
            image.SetPixel(image.Width-3-32*(slot+1)+x,top+y,pixel);
        }
    }

    private static void CatalogueAndCooldowns()
    {
        CheckStatusDigits();
        var visible=SkillCatalog.Search("全部职业","");
        Check(visible.Length==91 && visible.All(s=>s.Jobs.Length>0),"selectable buff count");
        var removed=new[]{"暗影双刀","战神","魂骑士","炎术士","风灵使者","夜行者","奇袭者"};
        foreach(string job in removed.Concat(new[]{"骑士团","Aran","血刀"}))
        {
            Check(SkillCatalog.Search(job,"").Length==0 && SkillCatalog.Search(null,job).Length==0,"removed class "+job);
            Check(!visible.Any(s=>s.Description.Contains(job) || s.Jobs.Contains(job)),"no removed class label "+job);
        }
        Check(SkillCatalog.Search(null,"隐身术").Single().Description=="隐士 / 侠盗","shared thief skill");
        Check(SkillCatalog.Search(null,"影分身").Single().Id=="4111002" &&
              SkillCatalog.Search(null,"自然力重置").Single().Id=="22121001","same names, correct surviving IDs");
        Check(SkillCatalog.Search(null,"快速双刀").Length==0 && SkillCatalog.Search(null,"21120007").Length==0 &&
              SkillCatalog.Search(null,"战精灵").Length==0,"exclusive entries excluded by name, id or alias");
        // Validate the complete reference set, including the old saved rules.
        SkillInfo[] all;
        using(var reader=new System.IO.StreamReader(typeof(SkillCatalog).Assembly.GetManifestResourceStream("WSHelper.Skills.tsv")))
            all=reader.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                .Select(line=>SkillCatalog.Get(line.Split('\t')[0])).Where(s=>s.AsBuff).ToArray();
        Check(all.Length==121 && all.All(t=>t.Picture.Width==32 && t.Picture.Height==32),"icon assets");
        Check(all.Except(visible).All(s=>s.Jobs.Length==0 && s.Description==""),"only retired exclusives hidden");
        Check(all.Select(s=>s.Id).Distinct().Count()==all.Length,"unique buff ids");
        Check(!all.Any(s=>s.Id=="2321006"||s.Id=="2321009"),"cooldown only skills excluded from buff search");
        Check(SkillCatalog.Search("主教","祭司 祈祷").Single().Id=="2311003","prior class alias + skill");
        Check(SkillCatalog.Search("主教","花").Single().Id=="2311003","common HS nickname");
        Check(SkillCatalog.Search("主教","魔法盾").Single().Id=="2001002","inherits first job skills");
        Check(SkillCatalog.Search("战士系","神圣之火").Single().Id=="1301007","warrior family search");
        Check(SkillCatalog.Search("法师","神圣之火").Length==0,"unrelated skill excluded");
        Check(SkillCatalog.Search("龙神","灵魂之石").Single().Id=="22181003","Evan");
        Check(SkillCatalog.Search("冰雷","火魔兽").Single().Id=="2221005","shared summon");
        Check(SkillCatalog.Search("船长","超级章鱼").Single().Id=="5220002","upgraded summon");
        Check(SkillCatalog.Search("龙神","魔法盾").Single().Id=="2001002","shared status icon");
        Check(SkillCatalog.Search("冰雷","精神力").Single().Id=="2101001","WS name and legacy alias");
        Check(SkillCatalog.Search(null,"holy shield").Single().Id=="2321005","English search");
        foreach(string job in SkillCatalog.Classes)
            Check(SkillCatalog.Search(job,"").Length>=6,"job dropdown "+job);
        foreach(var info in all)
        {
            Check(info.Reference.Skill==info,"unmodified reference "+info.Id);
            using(var saved=new BuffRule(info,false,13,false))
            using(var copy=BuffRule.Decode(saved.Encode()))
                Check(copy!=null && !copy.Enabled && copy.Threshold==13 && copy.Skill==info && !copy.Cooldown,
                    "catalogue round trip "+info.Id);
        }
        Check(BuffRule.Decode("10 1 id:2321006")==null && BuffRule.Decode("10 1 cd:2001002")==null &&
            BuffRule.Decode("10 1 id:999999999")==null,"reject unknown ids and mismatched kinds");
        Check(SkillCatalog.Cooldowns.Select(s=>s.Name).SequenceEqual(new[]{"复活术","勇士的意志","圣灵之盾"}),"three cooldowns");
        using(var b=StatusSamples.Window(1280,720))
            foreach(var s in all.Concat(SkillCatalog.Cooldowns).Distinct())
                foreach(bool grey in new[]{false,true})
                    for(int phase=0;phase<=16;phase++)
                    {
                        StatusSamples.Add(b,s.Id,0,23,11,false,true,grey,phase);
                        using(var crop=b.Clone(new Rectangle(b.Width-35,23,32,32),b.PixelFormat))
                        {
                            var icon=BuffIcon.FromBitmap(crop);
                            Check(icon.Skill==s && icon.Seconds==11,"masked "+s.Id+" phase "+phase+" grey="+grey);
                        }
                    }
        using(var b=StatusSamples.Window(1366,768))
        {
            StatusSamples.Add(b,"2321005",0,23,33,false,true,false);
            StatusSamples.Add(b,"2321006",0,64,7,false,false,true,15,false,3);
            StatusSamples.Add(b,"2321009",1,64,41,false,true,false,10,false,-4);
            StatusSamples.Add(b,"2321005",2,64,55,false,false,true,9,false,-11);
            var fast=BuffVision.Capture(b,false);
            Check(!fast.CheckedCooldowns && fast.Cooldowns.Count==0 && fast.Buffs.Count==1,"buff-only fast path");
            var f=BuffVision.Capture(b);
            Check(f.CheckedCooldowns && f.Cooldowns.Count==3 && f.Buffs.Single().Seconds==33 &&
                f.Cooldowns.Single(t=>t.Skill.Id=="2321005").Seconds==55 &&
                f.Cooldowns.Single(t=>t.Skill.Id=="2321009").Seconds==41 &&
                f.Cooldowns.Single(t=>t.Skill.Id=="2321006").Seconds==7,"different spacing and right edge in cooldown row");
        }
        foreach(var info in SkillCatalog.Cooldowns)
        {
            using(var r=new BuffRule(info,true))
            {
                Check(!r.Warning,"not ready on startup");
                r.Observe(null);r.Observe(null);
                Check(!r.Warning,"debounce initial ready");
                r.Observe(null);
                Check(r.Warning && r.State=="已就绪","ready in an empty row");
                r.Observe(Tile(5,44));
                Check(!r.Warning,"recast");
                r.Observe(Tile(5,10));
                Check(!r.Warning,"strict cooldown threshold");
                r.Observe(Tile(5,9));
                Check(r.Warning && r.State=="9 秒","less than threshold");
                r.Observe(Tile(5,-1));
                Check(!r.Warning && r.State=="冷却中","time unreadable is not ready");
                r.Threshold=27;
                using(var saved=BuffRule.Decode(r.Encode()))
                    Check(saved!=null && saved.Cooldown && saved.Enabled && saved.Threshold==27 &&
                          saved.Skill==info && !saved.Warning,"cooldown round trip without stale state");
                r.Reset();
                Check(!r.Missing && !r.Warning,"pause resets evidence");
            }
        }
        using(var b=new Bitmap(1280,720))
            Check(BuffVision.Capture(b)==null,"black frame is unavailable");
        using(var b=StatusSamples.Window(1280,720))
        {
            var empty=BuffVision.Capture(b);
            Check(empty!=null && empty.Buffs.Count==0 && empty.Cooldowns.Count==0,"valid empty status bars");
            using(var g=Graphics.FromImage(b)) g.FillRectangle(Brushes.Black,BuffVision.Area(b.Size));
            Check(BuffVision.Capture(b)==null,"black strip with retained HUD is unavailable");
            foreach(var s in all)
            {
                foreach(int phase in new[]{0,4,8,12,16})
                {
                    StatusSamples.Add(b,s.Id,0,23,11,false,true,false,phase);
                    var x=BuffVision.Capture(b,false);
                    Check(x!=null && x.Buffs.Count==1 && x.Buffs[0].Skill==s && x.Buffs[0].Seconds==11,
                        "bottom timer on radial mask "+phase+" "+s.Id+" "+s.Name);
                }
                PaintSkill(b,s.Id,0,23,7,false);
                var f=BuffVision.Capture(b);
                Check(f!=null && f.Buffs.Count==1 && f.Buffs[0].Skill==s && f.Buffs[0].Seconds==7 &&
                    f.Cooldowns.Count==0,"catalogue under shadow and red digit "+s.Id+" found="+(f==null?"no frame":String.Join(" ",f.Buffs.Select(v=>(v.Skill==null?"?":v.Skill.Id)+"/"+v.Seconds))+" cd="+f.Cooldowns.Count));
            }
        }
        foreach(int width in new[]{800,1024,1280,1366,1600,1920,2560})
            foreach(int y in new[]{55,57,60,63,67,75,85})
            using(var b=StatusSamples.Window(width,600))
            {
                PaintSkill(b,"2321005",0,23,6,false);
                PaintSkill(b,"2311003",1,23,44,false);
                PaintSkill(b,"2321009",0,y,59,true);
                PaintSkill(b,"2321005",1,y,10,true);
                PaintSkill(b,"2321006",2,y,9,true);
                var f=BuffVision.Capture(b);
                Check(f.Buffs.Count==2 && f.Buffs[0].Seconds==6 && f.Buffs[0].Skill.Id=="2321005" &&
                    f.Buffs[1].Skill.Id=="2311003","top row independent at "+width+" / "+y);
                Check(f.Cooldowns.Count==3 && f.Cooldowns.Single(t=>t.Skill.Id=="2321009").Seconds==59 &&
                    f.Cooldowns.Single(t=>t.Skill.Id=="2321005").Seconds==10 &&
                    f.Cooldowns.Single(t=>t.Skill.Id=="2321006").Seconds==9,"second row order under greyscale "+width+" / "+y);
            }
        using(var b=StatusSamples.Window(1280,720))
        {
            PaintSkill(b,"2321006",0,55,12,false);
            var f=BuffVision.Capture(b);
            Check(f.Buffs.Count==0 && f.Cooldowns.Single().Skill.Id=="2321006","no active buff needed");
        }
    }
}
