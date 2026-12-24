using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace WSHelper
{
    // A skill ID, not its position in this list, is persisted in a rule.
    internal sealed class SkillInfo
    {
        public readonly string Id, Name, Kind, Aliases;
        public readonly string[] Jobs;
        public readonly Bitmap Picture;
        public readonly BuffIcon Reference;
        public readonly Lazy<BuffIcon> Soft;
        public bool AsBuff { get { return Kind!="C"; } }
        public bool AsCooldown { get { return Kind.EndsWith("C",StringComparison.Ordinal); } }
        public string Description
        {
            get
            {
                if(Jobs.Length==0) return "";
                string suffix=Kind=="S" ? "  ·  召唤" : Kind=="X" ? "  ·  特殊" : "";
                return (Jobs[0]=="通用"?"各职业可用":Jobs.Length>5?"多职业共用":String.Join(" / ",Jobs))+suffix;
            }
        }
        public SkillInfo(string[] cols,Bitmap picture)
        {
            Id=cols[0];Name=cols[1];Kind=cols[3];Aliases=cols[4];
            // Keep every reference for recognition and existing saved IDs.
            // Only jobs in the picker can appear on a shared skill or in search.
            Jobs=cols[2].Split(',').Where(j=>j=="通用" || SkillCatalog.Classes.Contains(j)).ToArray();
            Picture=picture;
            Reference=BuffIcon.FromBitmap(picture);
            Soft=new Lazy<BuffIcon>(Reference.SoftReference);
        }
    }

    internal static class SkillCatalog
    {
        // Row order is also the tile order in jobs.png. Only playable jobs
        // are buttons. Family names remain searchable as aliases.
        public static readonly string[][] JobRows={
            new[]{"英雄","圣骑士","黑骑士"},
            new[]{"火毒","冰雷","主教"},
            new[]{"神射手","箭神"},
            new[]{"隐士","侠盗"},
            new[]{"冲锋队长","船长"},
            new[]{"龙神"}
        };
        public static readonly string[] Classes=JobRows.SelectMany(row=>row).ToArray();
        private static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{
            {"通用","新手 初心者 初心者技能"},
            {"英雄","战士系 剑士 剑客 勇士"},
            {"圣骑士","战士系 剑士 准骑士 骑士 白骑士"},
            {"黑骑士","战士系 剑士 枪战士 龙骑士 黑骑 龙骑"},
            {"火毒","魔法师系 法师 火毒法师 火毒巫师 火毒魔导师"},
            {"冰雷","魔法师系 法师 冰雷法师 冰雷巫师 冰雷魔导师"},
            {"主教","魔法师系 法师 牧师 祭司 祭祀 奶妈 Bishop"},
            {"神射手","弓箭手系 猎人 射手 弓手 神箭手"},
            {"箭神","弓箭手系 弩弓手 游侠 弩手 弩神"},
            {"隐士","飞侠系 刺客 无影人 标飞"},
            {"侠盗","飞侠系 侠客 独行客 刀飞"},
            {"冲锋队长","海盗系 拳手 斗士 拳霸"},
            {"船长","海盗系 火枪手 大副 枪手"},
            {"龙神","英雄职业 Evan"}
        };
        private static readonly Dictionary<string,SkillInfo> All=Load();
        public static readonly SkillInfo[] Cooldowns={Get("2321006"),Get("2321009"),Get("2321005")};

        private static Dictionary<string,SkillInfo> Load()
        {
            var result=new Dictionary<string,SkillInfo>();
            var a=typeof(SkillCatalog).Assembly;
            using(var stream=a.GetManifestResourceStream("WSHelper.Skills.png"))
            using(var sheet=new Bitmap(stream))
            using(var reader=new StreamReader(a.GetManifestResourceStream("WSHelper.Skills.tsv"),Encoding.UTF8))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    if(line.Length==0) continue;
                    var cols=line.Split('\t');
                    var tile=sheet.Clone(new Rectangle(0,result.Count*32,32,32),sheet.PixelFormat);
                    var skill=new SkillInfo(cols,tile);
                    result.Add(skill.Id,skill);
                }
                if(sheet.Width!=32 || sheet.Height!=result.Count*32) throw new InvalidDataException("技能图集与目录不一致");
            }
            return result;
        }
        public static SkillInfo Get(string id)
        {
            SkillInfo s;
            return id!=null && All.TryGetValue(id,out s)?s:null;
        }
        // Compare with the whole book, including disabled rules. Otherwise
        // one weapon booster can be mistaken for another similar-looking one.
        public static SkillInfo Identify(BuffIcon tile)
        {
            SkillInfo best=null,second=null;
            double score=0,runner=0;
            foreach(var s in All.Values)
            {
                double value=s.Reference.Match(tile);
                if(value>score){runner=score;second=best;score=value;best=s;}
                else if(value>runner) {runner=value;second=s;}
            }
            if(tile.Crisp && runner>.72 && score-runner<.09)
            {
                // The silver and gold hawks have nearly identical contours.
                double firstFit=tile.MaskAgreement(best.Reference),secondFit=tile.MaskAgreement(second.Reference);
                if(secondFit>.91 && secondFit>firstFit+.04) return second;
            }
            // On a clean pixel grid, similar illustrations (e.g. attack and
            // booster skills) are not enough. Require full pattern agreement.
            if(tile.Crisp && score<.81)
                return score>=.49 && tile.MaskAgreement(best.Reference)>=.91?best:null;
            // A resampled or low-contrast tile needs a clear lead over the second candidate.
            bool confident=score>=.61 || score>=.51 && score-runner>.14 ||
                score>=.44 && score-runner>.19 && runner<.26;
            if(!confident && score>=.31 && score-runner>.125 && (tile.Minutes>0 || tile.Seconds>=0))
            {
                double soft=best.Soft.Value.Match(tile);
                if(soft>.455 && (second==null || soft-second.Soft.Value.Match(tile)>.125)) return best;
            }
            return confident?best:null;
        }
        private static bool Has(string text,string term)
        {
            return text.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        }
        private static bool InClass(SkillInfo s,string job)
        {
            return String.IsNullOrEmpty(job) || job=="全部职业" || s.Jobs.Contains("通用") ||
                s.Jobs.Any(j=>j==job || Paths[j].Split(' ').Contains(job));
        }
        public static SkillInfo[] Search(string job,string query)
        {
            if(!String.IsNullOrEmpty(job) && job!="全部职业" && !Paths.ContainsKey(job) &&
                !Paths.Values.Any(names=>names.Split(' ').Contains(job))) return new SkillInfo[0];
            string[] terms=(query??"").Trim().Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries);
            return All.Values.Where(s=>s.AsBuff && s.Jobs.Length>0 && InClass(s,job) && terms.All(t=>
                Has(s.Name,t) || Has(s.Aliases,t) || Has(s.Id,t) ||
                s.Jobs.Any(j=>Has(j,t) || Has(Paths[j],t))))
                .OrderBy(s=>terms.Length>0 && s.Name==terms[0]?0:
                    terms.Length>0 && Has(s.Name,terms[0])?1:2)
                .ThenBy(s=>s.Jobs[0]=="通用"?2:s.Kind=="B" || s.Kind=="BC"?0:1)
                .ThenBy(s=>s.Name,StringComparer.CurrentCulture)
                .ThenBy(s=>s.Id,StringComparer.Ordinal).ToArray();
        }
    }
}
