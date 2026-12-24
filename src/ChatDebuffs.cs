using System;
using System.Collections.Generic;
using System.Linq;

namespace WSHelper
{
    // Status ids and durations reference BeiDou V16 Skill/MobSkill.img.
    // One status can have several localized system-message beginnings. Keep
    // short trigger examples separate from the explanatory UI text.
    internal sealed class ChatDebuff
    {
        public readonly int Id, DefaultSeconds;
        public readonly string Name, Hint, Message;
        public readonly string[] Patterns;
        public bool Enabled;
        public int Seconds;
        public const string Prefix="@debuff\t";

        private ChatDebuff(int id,string name,int seconds,string hint,string sample,params string[] alternatives)
        {
            Id=id;
            Name=name;
            Hint=hint;
            Message=sample;
            Patterns=new[]{sample.Split('，','。')[0]}.Concat(alternatives).Distinct().ToArray();
            Seconds=DefaultSeconds=seconds;
        }

        public static ChatDebuff[] Create()
        {
            return new[] {
                // Original four messages from the Horntail replay, then stun
                // from the Lion King replay. Keep ids stable across upgrades.
                new ChatDebuff(121,"暗黑状态",30,"命中率降低","你处于暗黑状态，命中率减少了。",
                    "你处于黑暗状态","处于黑暗状态"),
                new ChatDebuff(120,"技能被封印",30,"无法使用技能","你的技能被封印不能使用。",
                    "你的技能被封印","技能已被封印","你的技能已被封印","你处于封印状态"),
                new ChatDebuff(128,"诱惑",10,"行动受到控制","因受到诱惑，而使行动受限。",
                    "你受到了诱惑","你处于诱惑状态"),
                new ChatDebuff(122,"虚弱",30,"无法跳跃","你处于虚弱状态，不能跳跃。",
                    "处于虚弱状态"),
                new ChatDebuff(123,"昏迷",5,"眩晕，无法移动","你处于昏迷状态，不能移动。",
                    "你处于眩晕状态","你处于晕眩状态","处于眩晕状态","你处于晕厥状态","你陷入了昏迷"),
                // Compatibility phrases for the remaining ailments are not
                // verbatim transcripts. No bare status name is a trigger.
                new ChatDebuff(124,"诅咒",60,"获得的经验减少","你受到了诅咒",
                    "你受到诅咒","你被诅咒了","因受到诅咒","受到诅咒","你处于诅咒状态",
                    "你处于被诅咒状态","你中了诅咒"),
                new ChatDebuff(125,"中毒",60,"持续损失 HP","你处于中毒状态",
                    "你中毒了","处于中毒状态","你中了毒","你陷入中毒状态","你受到了中毒"),
                new ChatDebuff(126,"减速",10,"移动速度降低","你处于减速状态",
                    "你处于缓慢状态","你处于迟缓状态","你的移动速度降低","你的移动速度下降",
                    "你的移动速度减慢","你的移动速度减少","你的移动速度变慢","因受到减速","你处于慢速状态"),
                new ChatDebuff(132,"混乱",5,"方向键或操作反转","你处于混乱状态",
                    "你陷入混乱状态","你陷入了混乱","因受到混乱","你处于颠倒状态","你的方向键颠倒",
                    "方向键的方向相反","你的操作方向相反","你的方向键变成相反","你处于反向状态","左右方向键颠倒"),
                new ChatDebuff(133,"活死人",20,"不死化，治疗效果异常","你处于活死人状态",
                    "你处于不死状态","你处于不死化状态","你变成了活死人","你变成了不死族","你变成了僵尸",
                    "你处于僵尸状态","你处于不死族状态","你处于亡灵状态","你处于丧尸状态","你受到了不死化"),
                new ChatDebuff(134,"禁用药水",10,"药水封锁","你处于药水封印状态",
                    "你不能使用药水","你无法使用药水","你暂时无法使用药水","你暂时不能使用药水",
                    "你的药水被封印","因受到药水诅咒","你处于药水诅咒状态","你处于药水限制状态","你不能使用消耗品"),
                new ChatDebuff(135,"移动诅咒",20,"移动时受到伤害","你处于移动诅咒状态",
                    "你处于影子状态","你处于暗影状态","你受到了移动诅咒","你受到了影子诅咒",
                    "每次移动都会受到","你在移动时会受到","你在移动时受到","移动时会受到伤害","你移动时会受到"),
                new ChatDebuff(136,"致盲",10,"视野受限，区别于暗黑降命中","你处于致盲状态",
                    "你处于失明状态","你处于盲目状态","你处于盲眼状态","你的视野变窄","你的视野受到限制",
                    "你的视野受到了限制","你的视野被遮挡","你处于视野受限状态","你暂时失明了")
            };
        }

        public string Encode() { return Prefix+Id+"\t"+(Enabled?"1":"0")+"\t"+Seconds; }

        public static void Restore(ChatDebuff[] options, IEnumerable<string> lines)
        {
            foreach(var line in lines.Where(l=>l.StartsWith(Prefix,StringComparison.Ordinal)))
            {
                var parts=line.Split('\t');
                int id,seconds;
                if(parts.Length!=4 || !int.TryParse(parts[1],out id)) continue;
                var d=Array.Find(options,x=>x.Id==id);
                if(d==null) continue;
                d.Enabled=parts[2]=="1";
                d.Seconds=int.TryParse(parts[3],out seconds) && seconds>=1 && seconds<=300 ? seconds : d.DefaultSeconds;
            }
        }
    }
}
