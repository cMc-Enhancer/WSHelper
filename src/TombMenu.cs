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
        private readonly int[] tombValues={100,0};
        private static readonly int[] lower={30,-35},upper={1000,100};
        private static readonly string[] labels={"提前时间","边缘间距"};
        private string tombNote="请先选择一个游戏进程",lastTomb="";
        private bool TombOn {get{return simulate || armed || tombNetwork.Busy;}}
        private string TombCaption {get{return !TombOn || tombGame==null?"狮子王远征  ·  可先模拟判定":
            (simulate?"仅模拟":tombNetwork.Active?"自动下线已启用":"处理中")+"  ·  PID "+tombGame.Pid;}}
        private Rectangle TombButton(int i)
        {
            if(i>=4) return new Rectangle(i==4?22:193,OptionsY+206,i==4?161:213,42);
            return new Rectangle(i%2==0?211:364,OptionsY+42*(i/2),42,36);
        }
        private void InitTomb()
        {
            try
            {
                var data=ProfileStore.Read(ProfileStore.Settings,"Tomb");
                for(int i=0;i<tombValues.Length && i<data.Length;i++)
                {
                    int v;
                    if(int.TryParse(data[i],out v) && v>=lower[i] && v<=upper[i]) tombValues[i]=v;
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
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && i+tombOffset<games.Count;i++) if(Row(i).Contains(p)) return i;
            for(int i=0;i<6;i++) if(TombButton(i).Contains(p)) return 600+i;
            return -1;
        }
        private void ClickTomb(int id)
        {
            if(id==10){LoadGames();return;}
            if(id<0) return;
            if(TombOn)
            {
                if((simulate && id==604) || (!simulate && id==605)) StopTomb();
                else if(simulate) lastTomb="请先停止模拟再修改设置或切换模式";
            }
            else if(id<Rows && id+tombOffset<games.Count)
            {
                tombGame=games[id+tombOffset];tombSelected=DateTime.UtcNow.ToFileTimeUtc();
                tombNote="已选 PID "+tombGame.Pid+"，建议先模拟";lastTomb="";
            }
            else if(id>=600 && id<604)
            {
                int i=(id-600)/2;
                int step=(i==0?10:1)*((ModifierKeys&Keys.Shift)!=0?10:1);
                tombValues[i]=Math.Max(lower[i],Math.Min(upper[i],tombValues[i]+(id%2==0?-step:step)));
                try {ProfileStore.Write(ProfileStore.Settings,"Tomb",Array.ConvertAll(tombValues,v=>v.ToString()));}
                catch(IOException){tombNote="设置未保存，本次仍可使用";}
                catch(UnauthorizedAccessException){tombNote="设置未保存，本次仍可使用";}
            }
            else if(id==604 || id==605)
            {
                if(tombGame==null) tombNote="请先选择一个游戏进程";
                else if(!tombGame.Update()){tombGame=null;tombNote=NetworkSession.Lost;}
                else
                {
                    lastTomb="";tombNote="等待读取画面";
                    if(id==604) simulate=true;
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
            if(tombFeed==null) tombFeed=new PlayerFeed(tombGame,new TombVision(tombValues[0],tombValues[1]));
            var mark=tombFeed.Poll(now,tombGame.Bounds.Size);
            var r=tombFeed.Reading;
            if(mark==null){tombNote=tombFeed.Failed?"采集失败，正在重试":"正在读取画面";return;}
            if(r==null) return;
            if(mark.Signal==PlayerSignal.NoHud){tombNote="等待角色进入地图";return;}
            long age=(long)(Stopwatch.GetTimestamp()*1000.0/Stopwatch.Frequency)-r.Sample;
            if(age<0 || age>100){tombNote="画面延迟，跳过本帧";return;}
            if(!r.Confirmed){tombNote=mark.Signal==PlayerSignal.Name?"角色已定位，等待多列光柱":"正在寻找角色名牌";return;}
            tombNote=r.Columns+" 列  ·  "+Math.Max(0,r.Remaining)+" ms  ·  "+
                (r.Gap==int.MaxValue?"位置不确定":"间距 "+r.Gap+" px");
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
            Theme.Text(g,"墓碑自动下线",68,13,220,35,22,Theme.Ink,true);
            Theme.Text(g,"仅断开所选进程，同进程重连后继续监测",69,46,335,20,13,Theme.Muted);
            Theme.Text(g,simulate?"仅模拟":tombNetwork.Active?"已启用":tombNetwork.Busy?"处理中":"未启用",
                303,20,105,30,14,TombOn?Theme.Amber:Theme.Muted,true,true);
            DrawGameList(g);
            int y=OptionsY;
            for(int i=0;i<tombValues.Length;i++)
            {
                int top=y+i*42;
                Theme.Text(g,labels[i],23,top,172,36,15,Theme.Ink,true);
                for(int j=2*i;j<=2*i+1;j++) Button(g,TombButton(j),j%2==0?"−":"＋",600+j,false);
                Theme.Text(g,i==0?(tombValues[0]/1000.0).ToString("0.00")+" 秒":tombValues[i]+" px",254,top,109,36,15,Theme.Ink,true,true);
            }
            Theme.Text(g,"0 为边缘相碰，负值允许重叠，正值向外扩展",22,y+83,388,22,13,Theme.Muted);
            Theme.Text(g,TombOn?"停用后可调整参数和目标":"墓碑半宽估算 35 px，按住 Shift 可大步调整",22,y+105,388,22,13,Theme.Muted);
            Theme.Box(g,new Rectangle(22,y+133,384,63),Theme.Panel,Theme.Border,9);
            Theme.Text(g,tombNote,33,y+138,364,24,13,Theme.Ink,true);
            string status=armed?tombNetwork.Status.Replace("快捷键仍有效","继续监测").Replace("按键请求已过期，请重新按键","请求已过期，继续监测"):
                lastTomb!=""?lastTomb:simulate?"只显示模拟结果，不断网":"画面估算有误差，启用需管理员授权";
            Theme.Text(g,status,33,y+164,364,24,13,Theme.Amber);
            Button(g,TombButton(4),simulate?"停止模拟":"仅模拟",604,false);
            Button(g,TombButton(5),armed?"停用自动下线":tombNetwork.Busy?"正在停用":"启用自动下线",605,false,armed);
        }
    }
}
