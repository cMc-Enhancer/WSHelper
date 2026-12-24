using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private bool awaitingNetwork;
        private string displayedNetworkStatus;
        private readonly NetworkSession network=new NetworkSession();
        private readonly string networkFile=ProfileStore.Settings;
        private Keys networkKey;
        private bool recordingKey;
        private string networkNote;
        private Game networkSelection;
        private long networkSelectedAt;
        private int networkOffset;
        private int NetworkHeight {get{return OptionsY+237;}}
        private Rectangle KeyField {get{return new Rectangle(22,OptionsY+33,291,40);}}
        private Rectangle ClearKey {get{return new Rectangle(322,OptionsY+33,84,40);}}
        private Rectangle NetworkEnable {get{return new Rectangle(22,OptionsY+173,230,43);}}
        private Rectangle NetworkMinimize {get{return new Rectangle(263,OptionsY+173,143,43);}}

        private void RefreshNetworkSelection()
        {
            networkOffset=Math.Max(0,Math.Min(games.Count-Rows,networkOffset));
            if(networkSelection==null) return;
            networkSelection=games.Find(g=>g.Same(networkSelection));
            if(networkSelection!=null) return;
            StopNetwork();
            networkNote=NetworkSession.Lost;
        }

        private string NetworkCaption
        {
            get
            {
                if(network.Busy) return network.Status;
                if(networkKey==Keys.None) return "选择一个游戏进程，按快捷键断开当前连接";
                string key=NetworkHotkey.Label(networkKey).Replace(" + ","+");
                return network.Active && networkSelection!=null?"已启用  ·  "+key+"  ·  PID "+networkSelection.Pid:key+"  ·  未启用，点击选择进程";
            }
        }

        private void InitNetwork()
        {
            try
            {
                int value;
                if(File.Exists(networkFile) && int.TryParse(string.Join("",ProfileStore.Read(networkFile,"Network")),out value) &&
                    NetworkHotkey.Validation((Keys)value)==null) networkKey=(Keys)value;
            }
            catch(IOException) {networkNote="无法读取快捷键设置";}
            catch(UnauthorizedAccessException) {networkNote="无法读取快捷键设置";}
        }
        private void SaveNetworkKey()
        {
            try {ProfileStore.Write(networkFile,"Network",new[]{((int)networkKey).ToString()});}
            catch(IOException) {networkNote="无法保存快捷键，本次仍可使用";}
            catch(UnauthorizedAccessException) {networkNote="无法保存快捷键，本次仍可使用";}
        }
        private void RecordNetworkKey(Keys combo)
        {
            if(NetworkHotkey.OnlyModifier(combo&Keys.KeyCode)) return;
            if((combo&Keys.KeyCode)==Keys.Escape)
            {
                recordingKey=false;
                networkNote=null;
            }
            else
            {
                networkNote=NetworkHotkey.Validation(combo);
                if(networkNote==null)
                {
                    networkKey=combo;
                    recordingKey=false;
                    SaveNetworkKey();
                }
            }
            Invalidate();
        }
        protected override void OnDeactivate(EventArgs e)
        {
            recordingKey=false;
            base.OnDeactivate(e);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if(network!=null && awaitingNetwork) StopNetwork();
            if(tombNetwork!=null && TombOn) StopTomb();
            base.OnHandleDestroyed(e);
        }
        private void StopNetwork()
        {
            recordingKey=false;
            network.Stop();
        }
        private void TickNetwork()
        {
            if(!awaitingNetwork) return;
            if(network.Active || network.Busy)
            {
                string current=network.Status;
                if(current!=displayedNetworkStatus)
                {
                    displayedNetworkStatus=current;
                    networkNote=null;
                    Invalidate();
                }
                return;
            }
            awaitingNetwork=false;
            if(network.Status==NetworkSession.Lost) networkSelection=null;
            networkNote=network.Status;
            Invalidate();
        }
        private int HitNetwork(Point p)
        {
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && i+networkOffset<games.Count;i++) if(Row(i).Contains(p)) return i;
            if(KeyField.Contains(p)) return 501;
            if(ClearKey.Contains(p)) return 502;
            if(NetworkEnable.Contains(p)) return 503;
            if(NetworkMinimize.Contains(p)) return 504;
            return -1;
        }

        private void ClickNetwork(int id)
        {
            bool wasRecording=recordingKey;
            recordingKey=false;
            networkNote=null;
            if(id==10) LoadGames();
            else if(id>=0 && id<Rows && id+networkOffset<games.Count)
            {
                if(network.Active || network.Busy) networkNote="请先停用快捷键再切换进程";
                else
                {
                    networkSelection=games[id+networkOffset];
                    networkSelectedAt=DateTime.UtcNow.ToFileTimeUtc();
                }
            }
            else if(id==501 || id==502)
            {
                if(network.Active || network.Busy) networkNote="请先停用快捷键再更改设置";
                else if(id==501) recordingKey=!wasRecording;
                else {networkKey=Keys.None;SaveNetworkKey();}
            }
            else if(id==503)
            {
                if(network.Active || network.Busy) StopNetwork();
                else if(networkSelection==null) networkNote="请先选择一个游戏进程";
                else if(!networkSelection.Update()) {networkSelection=null;networkNote=NetworkSession.Lost;LoadGames();}
                else
                {
                    // Check for conflicts before requesting elevation. Only the
                    // worker owns the registration once the shortcut is armed.
                    using(var probe=new NetworkHotkey()) networkNote=probe.Register(Handle,networkKey);
                    if(networkNote==null)
                    {
                        try {displayedNetworkStatus=null;network.Start(networkKey,networkSelection,networkSelectedAt);awaitingNetwork=true;}
                        catch(Exception){StopNetwork();networkNote="启动失败，请重新启用";}
                    }
                }
            }
            else if(id==504) WindowState=FormWindowState.Minimized;
            Invalidate();
        }

        private void PaintNetwork(Graphics g)
        {
            Theme.Text(g,"进程断网",68,13,202,35,22,Theme.Ink,true);
            Theme.Text(g,"只断开所选进程的当前连接，随后可重连",69,46,326,20,13,Theme.Muted);
            Theme.Text(g,network.Busy?"处理中":network.Active?"已启用":"未启用",
                317,20,90,30,14,network.Active?Theme.Mint:Theme.Muted,true,true);
            DrawGameList(g);
            int y=OptionsY;
            Theme.Text(g,"全局快捷键",22,y,140,26,14,Theme.Ink,true);
            Theme.Text(g,network.Active?"最小化后仍有效":"启用需管理员确认",244,y,171,26,13,Theme.Muted,false,true);
            Button(g,KeyField,recordingKey?"按下按键或组合键，Esc 取消":NetworkHotkey.Label(networkKey),501,recordingKey);
            Button(g,ClearKey,"清除",502,false);
            Theme.Box(g,new Rectangle(22,y+88,384,71),Theme.Panel,Theme.Border,9);
            string info=networkNote??(network.Active || network.Busy?network.Status:recordingKey?"按 Esc 取消录入":
                networkSelection==null?"请先选择一个游戏进程":networkKey==Keys.None?"请先录入一个快捷键":"确认所选进程后启用快捷键");
            Theme.Text(g,info,36,y+96,356,26,13,networkNote!=null || (network.Active && network.Warning)?Theme.Amber:Theme.Ink,true);
            string target=networkSelection==null?"未选择进程":"PID "+networkSelection.Pid;
            Theme.Text(g,target+"  ·  进程退出后自动停用，重开需重新选择",36,y+124,358,24,13,Theme.Muted);
            Button(g,NetworkEnable,network.Busy?"取消启用":network.Active?"停用快捷键":"启用快捷键",
                503,false,!network.Active && !network.Busy);
            Button(g,NetworkMinimize,"最小化",504,false);
        }
    }
}
