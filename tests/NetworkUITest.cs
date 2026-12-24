using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WSHelper
{
    // A separate non-elevated worker exercises the real handshake and hotkey.
    // In UI_TESTS the native disconnect code is excluded at compile time.
    internal static class SimulatedNetwork
    {
        private static int presses;
        internal static NetworkResult DisconnectGame(int pid)
        {
            if(pid<=0) throw new InvalidOperationException();
            switch(++presses)
            {
                case 1:return new NetworkResult{Clients=1};
                case 2:return new NetworkResult{Clients=1,Disconnected=1,Closed=4};
                case 3:return new NetworkResult{Clients=1};
                case 4:return new NetworkResult{Clients=1,Disconnected=1,Closed=3};
                case 5:throw new System.ComponentModel.Win32Exception(317);
                case 6:return new NetworkResult{Clients=1,Disconnected=1,Closed=3,Failed=1,Error=5};
                default:return new NetworkResult{Clients=1,Disconnected=1,Closed=presses};
            }
        }
    }

    internal sealed partial class Dashboard
    {
        private static void WaitNetwork(Dashboard d,Func<bool> until,string label)
        {
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<6500 && !until())
            {
                Application.DoEvents();Thread.Sleep(10);
            }
            if(!until()) throw new Exception(label+" failed: "+d.network.Status);
            Check(true,label);
        }

        [DllImport("user32.dll",EntryPoint="PostMessageW")]
        private static extern bool SendTestShortcut(IntPtr window,int msg,IntPtr id,IntPtr param);
        // Only address our non-elevated UI_TESTS process. The release worker
        // never exposes a window through the authenticated channel.
        private static void TestPress(Dashboard d,long param)
        {
            if(!d.network.Active || !SendTestShortcut(d.network.TestWindow,NetworkHotkey.MessageId,(IntPtr)d.network.TestId,(IntPtr)param))
                throw new Exception("Missing test listener");
        }
        private static bool ShortcutFree(Keys combo)
        {
            using(var check=new NetworkHotkey())return check.Register(TestClients.Hosts[1].Handle,combo)==null;
        }
        private static void TestNetwork(Dashboard d)
        {
            var msg=new Message();
            d.Hit(NetworkTile);
            Check(d.page==Page.Network && d.ClientSize.Height==d.NetworkHeight && d.networkKey==Keys.None &&
                !d.awaitingNetwork,"no default key or auto-arm");
            Render(d,"network");
            Check(d.networkSelection==null && d.HitTest(new System.Drawing.Point(100,122))==0,"no implicit target");
            d.Hit(d.Row(1));
            var selected=d.games[1];
            Check(d.networkSelection.Same(selected),"select the second game independently");
            d.Hit(d.NetworkEnable);
            Check(!d.network.Active && d.networkNote!=null,"must record key before enabling");
            d.Hit(d.KeyField);
            Render(d,"network-recording");
            Check(d.ProcessCmdKey(ref msg,Keys.ControlKey|Keys.Control) && d.recordingKey,"wait for non-modifier");
            d.ProcessCmdKey(ref msg,Keys.Escape);
            Check(d.page==Page.Network && !d.recordingKey && d.networkKey==Keys.None,"escape cancels key entry");
            d.Hit(d.KeyField);d.ProcessCmdKey(ref msg,Keys.F12);
            Check(d.networkKey==Keys.None && d.recordingKey,"reserved key rejected");
            d.ProcessCmdKey(ref msg,Keys.Alt|Keys.F8);
            Check(!d.recordingKey && d.networkKey==(Keys.Alt|Keys.F8),"record shortcut");
            d.Hit(d.ClearKey);Check(d.networkKey==Keys.None,"clear shortcut");
            d.Hit(d.KeyField);
            var combo=Keys.Control|Keys.Shift|Keys.Alt|Keys.F22;
            d.ProcessCmdKey(ref msg,combo);
            Render(d,"network-key");
            d.games.Clear();d.RefreshNetworkSelection();d.FitPage();
            d.Hit(d.NetworkEnable);
            Check(d.networkSelection==null && !d.network.Active && !d.network.Busy && d.networkNote.Contains("选择"),"no target cannot arm");
            Render(d,"network-empty");
            d.LoadGames();
            Check(d.networkSelection==null,"new games never become implicit target");
            d.Hit(d.Row(1));
            Check(NetworkTarget.Bind(selected.Pid,selected.Handle,1)==null,"reject a process created after selection");
            Check(NetworkTarget.Bind(selected.Pid+1,selected.Handle,DateTime.UtcNow.ToFileTimeUtc())==null,"wrong window owner rejected");
            using(var conflict=new NetworkHotkey())
            {
                Check(conflict.Register(TestClients.Hosts[1].Handle,combo)==null,"register unused test combination");
                d.Hit(d.NetworkEnable);
                Check(!d.network.Busy && !d.network.Active && d.networkNote.Contains("占用"),
                    "a conflicting hotkey cannot arm a session");
            }
            d.Hit(d.NetworkEnable);
            WaitNetwork(d,()=>d.network.Active,"enable selected game");
            Check(d.network.Status.Contains("等待按键") && !ShortcutFree(combo),"arming does not disconnect");
            d.Hit(d.Row(0));
            Check(d.networkSelection.Same(selected),"reject changing target while active");
            int id=d.network.TestId;
            long param=((long)(combo&Keys.KeyCode)<<16)|NetworkHotkey.Modifiers(combo);
            TestPress(d,param+1);Thread.Sleep(120);
            Check(d.network.Status.Contains("等待按键"),"ignore wrong combination");
            var oldWindow=d.network.TestWindow;
            d.Hit(Back);
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("没有可断开"),"no connection in selected client keeps shortcut");
            Render(d,"network-home");
            d.Hit(NetworkTile);
            Check(d.games.Count>0 && !ShortcutFree(combo),"new game windows do not change registration");
            d.Hit(d.KeyField);
            Check(!d.recordingKey && d.networkKey==combo,"cannot edit an active key");
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("1 个进程的 4 条连接"),"one press disconnects one client");
            d.TickNetwork();
            Check(d.networkNote==null,"latest worker result replaces transient editing warning");
            Render(d,"network-disconnected");
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("没有可断开"),"repeat on disconnected clients does not hold a block");
            d.games.Clear();
            d.LoadGames();
            Check(d.network.Active && !ShortcutFree(combo) && d.networkSelection.Same(selected),"game list refresh keeps original target");
            d.Hit(d.NetworkMinimize);
            Check(d.WindowState==FormWindowState.Minimized && !ShortcutFree(combo),"minimizing preserves the shortcut");
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("1 个进程的 3 条连接"),"reconnected game on next press while minimized");
            d.WindowState=FormWindowState.Normal;
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Warning && d.network.Status.Contains("权限不足"),"report permission errors");
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("1 项失败"),"partial failure is explicit");
            Render(d,"network-partial");
            TestPress(d,param);
            TestPress(d,param);
            WaitNetwork(d,()=>d.network.Status.Contains("8 条连接") && !d.network.Warning,"two rapid presses run independently");
            d.Hit(d.NetworkEnable);
            WaitNetwork(d,()=>!d.network.Active && !d.network.Busy,"stop persistent shortcut");
            Check(ShortcutFree(combo),"stop rejects old hotkey messages");
            d.Hit(d.NetworkEnable);
            WaitNetwork(d,()=>d.network.Active,"re-enable after stop");
            Check(oldWindow!=d.network.TestWindow,"previously queued key cannot affect next session");
            var stale=Message.Create(d.Handle,NetworkHotkey.MessageId,(IntPtr)id,(IntPtr)param);d.WndProc(ref stale);Thread.Sleep(100);Check(d.network.Status.Contains("等待按键"),"stale hotkey ignored by the dashboard");
            d.Hit(d.NetworkEnable);
            WaitNetwork(d,()=>!d.network.Active && !d.network.Busy,"end second session");
            Check(string.Join("",ProfileStore.Read(d.networkFile,"Network"))==((int)combo).ToString(),"only the key is persisted");
            d.Hit(d.NetworkEnable);d.Hit(d.NetworkEnable);
            WaitNetwork(d,()=>!d.network.Active && !d.network.Busy,"cancel worker during start");
            Check(ShortcutFree(combo),"an aborted worker cannot leave a registered key");
            using(var transient=new TestClients.Host(-19000,-19000))
            {
                TestClients.Hosts.Add(transient);
                d.LoadGames();d.Hit(d.Row(2));
                Check(d.networkSelection.Handle==transient.Handle,"choose another target after disarming");
                d.Hit(d.NetworkEnable);
                WaitNetwork(d,()=>d.network.Active,"arm transient target");
                TestClients.Hosts.Remove(transient);
                transient.Close();
                WaitNetwork(d,()=>!d.network.Active && !d.network.Busy,"window loss stops worker");
                d.TickNetwork();d.LoadGames();
                Check(d.networkSelection==null && ShortcutFree(combo),"no fallback or automatic rearm after exit");
            }
            d.Hit(Back);
        }
    }
}
