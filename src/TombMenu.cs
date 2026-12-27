using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private readonly NetworkSession tombNetwork=new NetworkSession();
        private Game tombGame;
        private long tombSelected;
        private PlayerFeed tombFeed;
        private bool simulate,armed;
        private TombGate simulatedHit;
        private bool TombWindowAlive()
        {
            int pid;
            return tombGame!=null && Native.GetWindowThreadProcessId(tombGame.Handle,out pid)!=0 && pid==tombGame.Pid;
        }
        private int tombOffset;
        private readonly int[] tombValues={100,0,TombVision.DefaultOcclusionMs};
        private static readonly int[] lower={30,-35,0},upper={1000,100,TombVision.MaxOcclusionMs};
        private static readonly string[] labels={"提前时间","边缘间距","名牌遮挡容错"};
        private static readonly string[] hints={
            "墓碑落地前多久开始判断是否断线。延迟高可调大。",
            "0 表示碰到就断线，正数不用碰到，负数要重叠才断。",
            "名牌被挡后最多估算多久。设为 0 则不估算。"
        };
        private string tombNote="请先选择一个游戏进程",lastTomb="";
        private bool TombOn {get{return simulate || armed || tombNetwork.Busy;}}
        private Rectangle TombButton(int i)
        {
            if(i>=6) return new Rectangle(i==6?22:193,OptionsY+275,i==6?161:213,42);
            return new Rectangle(i%2==0?211:364,OptionsY+66*(i/2),42,36);
        }
        private void InitTomb()
        {
            try
            {
                var data=ProfileStore.Read(ProfileStore.Settings,"Tomb");
                // Older builds stored a numeric half-width in slot 3.
                tombValues[2]=TombVision.DefaultOcclusionMs;
                for(int i=0;i<tombValues.Length && i<data.Length;i++)
                {
                    int v;
                    string value=data[i];
                    if(i==2)
                    {
                        if(!value.StartsWith("ms:",StringComparison.Ordinal)) continue;
                        value=value.Substring(3);
                    }
                    if(int.TryParse(value,out v) && v>=lower[i] && v<=upper[i]) tombValues[i]=v;
                }
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
        private void PauseTomb()
        {
            if(tombFeed!=null){tombFeed.Dispose();tombFeed=null;}
        }
        private void StopTomb()
        {
            simulate=armed=false;PauseTomb();tombNetwork.Stop();
            tombNote="已停用";
        }
        private void RefreshTomb()
        {
            tombOffset=Math.Max(0,Math.Min(games.Count-Rows,tombOffset));
            if(tombGame==null) return;
            tombGame=games.Find(g=>g.Same(tombGame))??(TombOn && TombWindowAlive()?tombGame:null);
            if(tombGame==null){StopTomb();tombNote=NetworkSession.Lost;}
        }
        private int HitTomb(Point p)
        {
            int game=HitGameList(p);
            if(game>=0) return game;
            for(int i=0;i<8;i++) if(TombButton(i).Contains(p)) return 600+i;
            return -1;
        }
        private void ClickTomb(int id)
        {
            if(id==10){LoadGames();return;}
            if(id<0) return;
            if(TombOn)
            {
                if((simulate && id==606) || (!simulate && id==607)) StopTomb();
                else if(simulate) lastTomb="请先停止模拟再修改设置或切换模式";
            }
            else if(id<Rows && id+tombOffset<games.Count)
            {
                tombGame=games[id+tombOffset];tombSelected=DateTime.UtcNow.ToFileTimeUtc();
                tombNote="已选 PID "+tombGame.Pid+"，建议先模拟";lastTomb="";
            }
            else if(id>=600 && id<606)
            {
                int i=(id-600)/2;
                int step=(i==0?10:i==1?1:100)*((ModifierKeys&Keys.Shift)!=0?10:1);
                tombValues[i]=Math.Max(lower[i],Math.Min(upper[i],tombValues[i]+(id%2==0?-step:step)));
                try {ProfileStore.Write(ProfileStore.Settings,"Tomb",new[]{tombValues[0].ToString(),tombValues[1].ToString(),"ms:"+tombValues[2]});}
                catch(IOException){tombNote="设置未保存，本次仍可使用";}
                catch(UnauthorizedAccessException){tombNote="设置未保存，本次仍可使用";}
            }
            else if(id==606 || id==607)
            {
                if(tombGame==null) tombNote="请先选择一个游戏进程";
                else if(!tombGame.Update()){tombGame=null;tombNote=NetworkSession.Lost;}
                else
                {
                    lastTomb="";tombNote="等待读取画面";
                    if(id==606) simulate=true;
                    else
                    {
                        try {tombNetwork.StartTomb(tombGame,tombSelected);armed=true;}
                        catch(Exception){StopTomb();tombNote="无法启动网络助手";}
                    }
                }
            }
            Invalidate();
        }

        private void TickTomb(long now)
        {
            if(!simulate && !armed) return;
            if(armed && !tombNetwork.Active)
            {
                tombNote=tombNetwork.Status;
                if(!tombNetwork.Busy)
                {
                    if(tombNote==NetworkSession.Lost) tombGame=null;
                    armed=false;PauseTomb();Invalidate();
                }
                return;
            }
            if(!TombWindowAlive())
            {StopTomb();tombGame=null;tombNote=NetworkSession.Lost;return;}
            if(!tombGame.Update() || tombGame.Minimized){PauseTomb();tombNote="等待游戏窗口恢复";return;}
            if(tombFeed==null) tombFeed=new PlayerFeed(tombGame,new TombVision(tombValues[0],tombValues[1],tombValues[2]));
            var mark=tombFeed.Poll(now,tombGame.Bounds.Size);
            var r=tombFeed.Reading;
            if(mark==null){tombNote=tombFeed.Failed?"采集失败，正在重试":"正在读取画面";return;}
            if(r==null) return;
            if(mark.Signal==PlayerSignal.NoHud){tombNote="等待角色进入地图";return;}
            long age=(long)(Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency)-r.Sample;
            if(age<0 || age>100){tombNote="画面延迟，跳过本帧";return;}
            if(!r.Confirmed){tombNote=mark.Signal==PlayerSignal.Name?"角色已定位，等待多列光柱":"正在寻找角色名牌";return;}
            tombNote=r.Columns+" 列  ·  "+Math.Max(0,r.Remaining)+" ms  ·  "+
                (r.Gap==int.MaxValue?"位置不确定":(mark.Estimated?"估算间距 ":"间距 ")+r.Gap+" px");
            if(!r.Evaluate(age))
            {
                if(simulate && r.Gate!=simulatedHit && r.Remaining>=age && r.Remaining-age<=tombValues[0])
                    lastTomb=DateTime.Now.ToString("HH:mm:ss")+(r.Gap==int.MaxValue?"  位置不确定，跳过":"  未触发，间距 "+r.Gap+" px");
                return;
            }
            if(simulate)
            {
                simulatedHit=r.Gate;
                lastTomb=DateTime.Now.ToString("HH:mm:ss")+"  模拟下线，间距 "+r.Gap+" px，未断网";
            }
            else tombNetwork.TriggerTomb();
        }

        private void PaintTomb(Graphics g)
        {
            Theme.Text(g,"墓碑自动下线",68,21,220,35,22,Theme.Ink,true);
            Theme.Text(g,simulate?"仅模拟":tombNetwork.Active?"已启用":tombNetwork.Busy?"处理中":"未启用",
                303,20,105,30,14,TombOn?Theme.Amber:Theme.Muted,true,true);
            DrawGameList(g);
            int y=OptionsY;
            for(int i=0;i<tombValues.Length;i++)
            {
                int top=y+i*66;
                Theme.Text(g,hints[i],23,top+36,386,24,13,Theme.Muted);
                Theme.Text(g,labels[i],23,top,172,36,15,Theme.Ink,true);
                for(int j=2*i;j<=2*i+1;j++) Button(g,TombButton(j),j%2==0?"−":"＋",600+j,false);
                Theme.Text(g,i==1?tombValues[i]+" px":(tombValues[i]/1000.0).ToString(i==0?"0.00":"0.0")+" 秒",254,top,109,36,15,Theme.Ink,true,true);
            }
            Theme.Box(g,new Rectangle(22,y+202,384,63),Theme.Panel,Theme.Border,9);
            Theme.Text(g,tombNote,33,y+207,364,24,13,Theme.Ink,true);
            string status=armed?tombNetwork.Status.Replace("快捷键仍有效","继续监测").Replace("按键请求已过期，请重新按键","请求已过期，继续监测"):
                lastTomb!=""?lastTomb:simulate?"只显示模拟结果，不断网":"画面估算有误差，启用需管理员授权";
            Theme.Text(g,status,33,y+233,364,24,13,Theme.Amber);
            Button(g,TombButton(6),simulate?"停止模拟":"仅模拟",606,false);
            Button(g,TombButton(7),armed?"停用自动下线":tombNetwork.Busy?"正在停用":"启用自动下线",607,false,armed);
        }
    }
}
