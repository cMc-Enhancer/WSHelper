using System;
using System.ComponentModel;
using System.Text;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace WSHelper
{
    // Each authenticated session binds exactly once, before registering the key.
    internal sealed class NetworkSession
    {
        private const byte Confirm=1,Exit=2,Ready=3,Pressed=4,Conflict=5,Gone=6;
        internal const string Lost="所选进程或窗口已失效，请重新选择";
        internal const string Argument="--network-session";
        private enum Phase { Off, Starting, Armed, Stopping }
        private volatile Phase phase;
        private volatile string note="未启用";
        private volatile bool warning,stop;
        private readonly object gate=new object();
        private Keys combo;
        private const Keys Automatic=(Keys)(-1);
        private long request;
        internal void StartTomb(Game game,long selectionTime)
        {
            Start(Automatic,game,selectionTime);
        }
        internal void TriggerTomb()
        {
            lock(gate)
            {
                if(!Active || stop || combo!=Automatic) return;
                request=DateTime.UtcNow.ToFileTimeUtc();
                changed.Set();
            }
        }
        private int selectedPid;
        private long selectedWindow,selectedAt;
#if UI_TESTS
        internal IntPtr TestWindow;
        internal int TestId;
#endif
        private readonly AutoResetEvent changed=new AutoResetEvent(false);
        internal bool Active {get {return phase==Phase.Armed;}}
        internal bool Busy {get {return phase==Phase.Starting || phase==Phase.Stopping;}}
        internal bool Warning {get{return warning;}}
        internal string Status {get{return note;}}

        [DllImport("kernel32.dll")]
        internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int pid);
        [DllImport("kernel32.dll")]
        internal static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);

        internal void Start(Keys shortcut,Game game,long selectionTime)
        {
            if(phase!=Phase.Off) return;
            combo=shortcut;
            request=0;
            selectedPid=game.Pid;
            selectedWindow=game.Handle.ToInt64();
            selectedAt=selectionTime;
            stop=warning=false;
            changed.Reset();
            note="正在等待管理员确认";
            phase=Phase.Starting;
            Task.Run((Action)Run);
        }
        internal void Stop()
        {
            lock(gate)
            {
                if(phase==Phase.Off) return;
                stop=true;
                phase=Phase.Stopping;
                note="正在停用";
                changed.Set();
            }
        }

        private static string PipeName(string token){return "WSHelper.Network."+token;}
        private static Process StartWorker(string token)
        {
            int owner;
            using(var current=Process.GetCurrentProcess()) owner=current.Id;
            var start=new ProcessStartInfo(Application.ExecutablePath,Argument+" "+owner+" "+token)
            {
                WorkingDirectory=Application.StartupPath,UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden
            };
#if !UI_TESTS
            start.Verb="runas";
#endif
            return Process.Start(start);
        }

        internal static byte[] Receive(PipeStream pipe,int length,int milliseconds)
        {
            var buffer=new byte[length];
            int offset=0;
            while(offset<length)
            {
                var op=pipe.ReadAsync(buffer,offset,length-offset);
                if(!op.Wait(milliseconds)) throw new TimeoutException();
                if(op.Result==0) throw new EndOfStreamException();
                offset+=op.Result;
            }
            return buffer;
        }

        private void Run()
        {
            string result="快捷键已停用";
            try
            {
                if(stop) return;
                string token=Guid.NewGuid().ToString("N");
                var security=new PipeSecurity();
                using(var identity=WindowsIdentity.GetCurrent())
                    security.AddAccessRule(new PipeAccessRule(identity.User,PipeAccessRights.FullControl,AccessControlType.Allow));
                using(var server=new NamedPipeServerStream(PipeName(token),PipeDirection.InOut,1,
                    PipeTransmissionMode.Byte,PipeOptions.Asynchronous,512,512,security))
                using(var worker=StartWorker(token))
                {
                    if(worker==null) throw new InvalidOperationException();
                    if(!server.WaitForConnectionAsync().Wait(8000)) throw new TimeoutException();
                    int peer;
                    if(!GetNamedPipeClientProcessId(server.SafePipeHandle,out peer) || peer!=worker.Id || worker.HasExited)
                        throw new UnauthorizedAccessException();
                    if(stop) return;
                    server.Write(BitConverter.GetBytes((int)combo),0,4);
                    server.Write(BitConverter.GetBytes(selectedPid),0,4);
                    server.Write(BitConverter.GetBytes(selectedWindow),0,8);
                    server.Write(BitConverter.GetBytes(selectedAt),0,8);
                    byte response=Receive(server,1,5000)[0];
                    if(response==Gone){result=Lost;return;}
                    if(response==Conflict){result="快捷键注册失败，请检查是否被占用";return;}
                    if(response!=Ready) throw new InvalidDataException();
#if UI_TESTS
                    TestWindow=new IntPtr(BitConverter.ToInt64(Receive(server,8,2000),0));
                    TestId=BitConverter.ToInt32(Receive(server,4,2000),0);
#endif
                    lock(gate)
                    {
                        if(stop) return;
                        note=combo==Automatic?"已授权，等待墓碑":"已启用，等待按键";
                        phase=Phase.Armed;
                    }
                    while(!stop)
                    {
                        if(combo==Automatic)
                        {
                            if(!changed.WaitOne(100))
                            {
                                if(worker.HasExited){result=Lost;return;}
                                continue;
                            }
                            lock(gate)
                            {
                                if(stop) break;
                                if(request==0) continue;
                                server.WriteByte(Confirm);
                                server.Write(BitConverter.GetBytes(request),0,8);
                                request=0;
                            }
                            ReadResult(server);
                            continue;
                        }
                        var signal=new byte[1];
                        // A pending pipe read can complete after Stop. Let its
                        // Task own the wait handle through the I/O callback.
                        var read=server.ReadAsync(signal,0,1);
                        if(WaitHandle.WaitAny(new WaitHandle[]{changed,((IAsyncResult)read).AsyncWaitHandle})==0) break;
                        if(read.Result!=1) throw new EndOfStreamException();
                        if(signal[0]==Gone){result=Lost;worker.WaitForExit(2000);return;}
                        if(signal[0]!=Pressed) throw new InvalidDataException();
                        lock(gate)
                        {
                            if(stop) break;
                            server.WriteByte(Confirm);
                        }
                        ReadResult(server);
                    }
                    server.WriteByte(Exit);
                    worker.WaitForExit(2000);
                }
            }
            catch(Win32Exception e){result=e.NativeErrorCode==1223?"已取消管理员授权，未启用":"无法启动网络助手，错误 "+e.NativeErrorCode;}
            catch(TimeoutException){result="网络助手响应超时，请重新启用";}
            catch(Exception){result="网络助手连接中断，请重新启用";}
            finally
            {
                lock(gate)
                {
                    note=stop?(combo==Automatic?"自动下线已停用":"快捷键已停用"):result;
                    warning=!stop;
                    phase=Phase.Off;
                }
            }
        }

        private void ReadResult(PipeStream server)
        {
            var header=Receive(server,2,8000);
            if(header[0]>1 || header[1]==0) throw new InvalidDataException();
            string message=Encoding.UTF8.GetString(Receive(server,header[1],2000));
            warning=header[0]!=0;
            note=DateTime.Now.ToString("HH:mm:ss")+"   "+message;
        }

        private static void Reply(PipeStream channel,NetworkResult result)
        {
            var text=Encoding.UTF8.GetBytes(result.Summary);
            if(text.Length>255) throw new InvalidDataException();
            channel.WriteByte((byte)(result.Warning?1:0));
            channel.WriteByte((byte)text.Length);
            channel.Write(text,0,text.Length);
        }

        private static int WatchTomb(PipeStream pipe,NetworkTarget target)
        {
            pipe.WriteByte(Ready);
#if UI_TESTS
            pipe.Write(new byte[12],0,12);
#endif
            var command=new byte[1];
            while(target.Alive)
            {
                var read=pipe.ReadAsync(command,0,1);
                while(!read.Wait(250)) if(!target.Alive) return 7;
                if(read.Result!=1 || command[0]!=Confirm) return 0;
                long stamp=BitConverter.ToInt64(Receive(pipe,8,1000),0);
                if(!target.Alive) return 7;
                Reply(pipe,DateTime.UtcNow.ToFileTimeUtc()-stamp>100*TimeSpan.TicksPerMillisecond
                    ?new NetworkResult{Expired=true}:Execute(stamp,target));
            }
            return 7;
        }

        private static NetworkResult Execute(long pressed,NetworkTarget target)
        {
            if(!NetworkResult.Fresh(pressed)) return new NetworkResult{Expired=true};
            var result=new NetworkResult();
            try
            {
#if UI_TESTS
                return SimulatedNetwork.DisconnectGame(target.Pid);
#else
                return target.Disconnect(pressed);
#endif
            }
            catch(Win32Exception e){result.Fail(e.NativeErrorCode);}
            catch(Exception){result.Fail(0);}
            return result;
        }

        // The command line authenticates the parent. Only the initial handshake
        // can identify a target. No press can specify or change an endpoint.
        internal static int Worker(string[] args)
        {
            int owner,peer,self;
            Guid token;
            if(args.Length!=3 || args[0]!=Argument || !int.TryParse(args[1],out owner) || owner<=0 ||
                !Guid.TryParseExact(args[2],"N",out token)) return 1;
            try
            {
                using(var current=Process.GetCurrentProcess()) self=current.Id;
                if(owner==self || !NetworkTarget.SameDesktopSession(owner,self) ||
                    !NetworkTarget.SameProgram(owner,Application.ExecutablePath)) return 2;
                using(var pipe=new NamedPipeClientStream(".",PipeName(token.ToString("N")),PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Identification))
                {
                    pipe.Connect(4000);
                    if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out peer) || peer!=owner) return 3;
                    var request=Receive(pipe,24,4000);
                    Keys shortcut=(Keys)BitConverter.ToInt32(request,0);
                    using(var target=NetworkTarget.Bind(BitConverter.ToInt32(request,4),
                        new IntPtr(BitConverter.ToInt64(request,8)),BitConverter.ToInt64(request,16)))
                    {
                        if(target==null){pipe.WriteByte(Gone);return 7;}
                        if(shortcut==Automatic) return WatchTomb(pipe,target);
                        using(var listener=new ShortcutWindow()) return listener.Listen(pipe,shortcut,target);
                    }
                }
            }
            catch(Exception){return 6;}
        }

        // Register in the already-authorized worker so Windows can deliver
        // WM_HOTKEY while an elevated application has focus. Never poll keys.
        private sealed class ShortcutWindow:Control
        {
            private readonly NetworkHotkey hotkey=new NetworkHotkey();
            private PipeStream channel;
            private readonly byte[] reply=new byte[1];
            private Task<int> pending;
            private bool handling;
            private NetworkTarget target;

            private bool Available()
            {
                if(pending.IsCompleted){Application.ExitThread();return false;}
                if(target.Alive) return true;
                try {channel.WriteByte(Gone);} catch(IOException) {}
                Application.ExitThread();
                return false;
            }
            internal int Listen(PipeStream pipe,Keys shortcut,NetworkTarget selected)
            {
                channel=pipe;
                target=selected;
                using(hotkey)
                using(var lifetime=new System.Windows.Forms.Timer {Interval=100})
                {
                    if(hotkey.Register(Handle,shortcut)!=null){pipe.WriteByte(Conflict);return 4;}
                    pending=pipe.ReadAsync(reply,0,1);
                    pipe.WriteByte(Ready);
#if UI_TESTS
                    pipe.Write(BitConverter.GetBytes(Handle.ToInt64()),0,8);
                    pipe.Write(BitConverter.GetBytes(hotkey.TestId),0,4);
#endif
                    // While idle, data or EOF means stop. A confirmation is
                    // only accepted synchronously inside a real hotkey event.
                    lifetime.Tick+=delegate {Available();};
                    lifetime.Start();
                    Application.Run();
                    return 0;
                }
            }
            protected override void WndProc(ref Message m)
            {
                if(hotkey==null || !hotkey.Matches(m)){base.WndProc(ref m);return;}
                if(handling || pending==null || !Available()) return;
                handling=true;
                try
                {
                    long pressed=DateTime.UtcNow.ToFileTimeUtc();
                    channel.WriteByte(Pressed);
                    if(!pending.Wait(1500) || pending.Result!=1 || reply[0]!=Confirm)
                    {Application.ExitThread();return;}
                    pending=channel.ReadAsync(reply,0,1);
                    Reply(channel,Execute(pressed,target));
                }
                catch(Exception){Application.ExitThread();}
                finally {handling=false;}
            }
        }
    }
}
