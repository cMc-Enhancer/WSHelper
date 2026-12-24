using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private Rectangle CooldownRow(int i) {return new Rectangle(22,OptionsY+51+75*i,384,66);}
        private Rectangle CooldownMinus(int i){return new Rectangle(255,CooldownRow(i).Y+16,35,34);}
        private Rectangle CooldownPlus(int i){return new Rectangle(357,CooldownRow(i).Y+16,35,34);}

        private int HitCooldowns(Point p)
        {
            for(int i=0;i<cooldownSelection.Cooldowns.Length;i++)
            {
                if(CooldownMinus(i).Contains(p)) return 130+i;
                if(CooldownPlus(i).Contains(p)) return 140+i;
                if(CooldownRow(i).Contains(p)) return 120+i;
            }
            if(BuffPreview.Contains(p)) return 162;
            if(BuffReset.Contains(p)) return 163;
            if(BuffLock.Contains(p)) return 164;
            return -1;
        }

        private void WheelCooldowns(MouseEventArgs e,int step)
        {
            var s=cooldownSelection;
            if(s==null || e.X<245) return;
            for(int i=0;i<s.Cooldowns.Length;i++)
                if(CooldownRow(i).Contains(e.Location))
                {
                    AdjustRule(s.Cooldowns[i],step);
                    SaveStatus(s,true);
                    return;
                }
        }

        private void ClickCooldowns(int id)
        {
            var s=cooldownSelection;
            if(s==null) return;
            if(id>=120 && id<150)
            {
                var r=s.Cooldowns[id%10];
                if(id<130)
                {
                    r.Enabled=!r.Enabled;
                    r.Reset();
                }
                else AdjustRule(r,id<140?-1:1);
            }
            else if(id==162)
            {
                if(!s.CooldownEnabled) {buffNote="请先勾选要监测的技能";Invalidate();return;}
                s.CooldownPreview=!s.CooldownPreview;
            }
            else if(id==163){s.CooldownPanel.CustomPosition=null;s.CooldownPanel.ChangeSize(100,false);}
            else if(id==164) s.CooldownLocked=!s.CooldownLocked;
            if(!s.CooldownEnabled) s.CooldownPreview=false;
            SaveStatus(s,true);
        }

        private void PaintCooldowns(Graphics g)
        {
            Theme.Text(g,"冷却提示",68,13,188,35,22,Theme.Ink,true);
            Theme.Text(g,"冷却小于设定秒数或已就绪时显示",69,46,325,20,13,Theme.Muted);
            int count=buffSessions.Count(s=>s.CooldownEnabled);
            Theme.Text(g,count+" 个已开启",296,17,110,30,13,count==0?Theme.Muted:Theme.Mint,true,true);
            DrawGameList(g);
            var session=cooldownSelection;
            if(session==null) return;
            int y=OptionsY;
            Theme.Text(g,"监测技能",22,y+6,99,34,14,Theme.Ink,true);
            Theme.Text(g,"提醒阈值   ·   1 至 60 秒",232,y+6,174,34,13,Theme.Muted,false,true);
            for(int i=0;i<session.Cooldowns.Length;i++)
            {
                var r=session.Cooldowns[i];
                Rectangle area=CooldownRow(i);
                Theme.Box(g,area,Theme.Panel,r.Enabled?Theme.Mint:hover==120+i?Theme.Muted:Theme.Border,9);
                if(r.Enabled) CheckMark(g,36,area.Y+25);
                else Theme.Box(g,new Rectangle(36,area.Y+25,16,16),Theme.Base,Theme.Muted,4);
                BuffPanel.DrawIcon(g,r.Picture,new Rectangle(67,area.Y+16,34,34));
                Theme.Text(g,r.Skill.Name,116,area.Y+8,137,25,15,Theme.Ink,true);
                string label=!r.Enabled?"已停用":session.Game.Minimized?"最小化暂停":
                    session.Feed==null || !session.Feed.Valid?"等待有效画面":r.State;
                Theme.Text(g,label,116,area.Y+33,138,24,13,!r.Enabled?Theme.Muted:r.Missing?Theme.Mint:Theme.Amber);
                Button(g,CooldownMinus(i),"−",130+i,false);
                Button(g,CooldownPlus(i),"＋",140+i,false);
                Theme.Text(g,r.Threshold+" 秒",291,area.Y+14,65,38,14,Theme.Ink,true,true);
            }
            Theme.Text(g,"就绪后持续显示，直到再次施放或手动停用。",22,y+275,384,28,13,Theme.Muted);
            string tip=session.CooldownPreview ? (session.CooldownLocked?"先解除锁定，再移动或调整大小。":"拖动图标移动，拖动绿色斜线缩放。") :
                "滚轮调秒数，按住 Shift 每次调 5 秒。各窗口独立保存。";
            Theme.Text(g,buffNote??tip,22,y+303,386,34,12,Theme.Muted);
            Button(g,BuffPreview,session.CooldownPreview?"完成调整":"预览与调整",162,session.CooldownPreview);
            Button(g,BuffReset,"还原布局",163,false);
            Button(g,BuffLock,session.CooldownLocked?"解除锁定":"锁定并穿透",164,session.CooldownLocked);
        }
    }
}
