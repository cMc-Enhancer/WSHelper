// Built separately by check_network.ps1. Can only operate on loopback TCP
// sockets of its own fixtures. No game code, PID or endpoint input.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class TestClient : IDisposable
    {
        private readonly Process child;
        internal int Pid {get{return child.Id;}}
        internal bool Alive {get{return !child.HasExited;}}
        internal TestClient()
        {
            child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--fixture"){
                WorkingDirectory=Application.StartupPath,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true
            });
            if(Read()!="ready") throw new IOException("无法创建回环连接");
        }
        private string Read()
        {
            var read=child.StandardOutput.ReadLineAsync();
            if(!read.Wait(5000) || String.IsNullOrEmpty(read.Result)) throw new IOException("测试进程未响应");
            return read.Result;
        }
        internal string Probe()
        {
            child.StandardInput.WriteLine("check");
            return Read();
        }
        internal void Reconnect()
        {
            child.StandardInput.WriteLine("reconnect");
            if(Read()!="ready") throw new IOException("回环重连失败");
        }
        public void Dispose()
        {
            if(!child.HasExited) child.StandardInput.Close();
            child.WaitForExit(3000);
            child.Dispose();
        }
    }

    internal static class NetworkLive
    {
        private static Socket Local(bool tcp)
        {
            var socket=new Socket(AddressFamily.InterNetwork,tcp?SocketType.Stream:SocketType.Dgram,
                tcp?ProtocolType.Tcp:ProtocolType.Udp);
            socket.Bind(new IPEndPoint(IPAddress.Loopback,0));
            socket.ReceiveTimeout=socket.SendTimeout=500;
            return socket;
        }
        private static string Exchange(Socket sender,Socket receiver,byte seq)
        {
            try
            {
                sender.Send(new[]{seq});
                var b=new byte[1];
                var limit=Stopwatch.StartNew();
                while(limit.ElapsedMilliseconds<1200 && receiver.Receive(b)>0)
                    if(b[0]==seq) return "ok";
            }
            catch(SocketException){}
            return "off";
        }
        private static int Fixture()
        {
            for(;;)
            using(var acceptor=Local(true))
            using(var tcp=Local(true))
            using(var udp=Local(false))
            using(var inbox=Local(false))
            {
                acceptor.Listen(1);
                tcp.Connect(acceptor.LocalEndPoint);udp.Connect(inbox.LocalEndPoint);
                using(var peer=acceptor.Accept())
                {
                    peer.ReceiveTimeout=500;
                    Console.WriteLine("ready");
                    byte i=0;
                    for(;;)
                    {
                        var line=System.Threading.Tasks.Task.Run(()=>Console.ReadLine());
                        if(!line.Wait(30000)) return 0;
                        if(line.Result=="reconnect") break;
                        if(line.Result!="check") return 0;
                        i++;
                        Console.WriteLine(Exchange(tcp,peer,i)+" "+Exchange(udp,inbox,i));
                    }
                }
            }
        }
        private static void Press(TestClient a,TestClient b)
        {
            int[] owners={a.Pid};
            var sockets=NetworkEndpoints.Read(owners);
            Verify(sockets.Count==2 && sockets.All(s=>s.Row.LocalAddress==0x0100007f &&
                s.Row.RemoteAddress==0x0100007f && s.Pid==a.Pid),"仅选择一个自建进程的回环连接");
            var untouched=NetworkEndpoints.Read(new[]{b.Pid});
            var result=new NetworkResult();
            NetworkEndpoints.Disconnect(a.Pid,pid=>pid==a.Pid && a.Alive,
                DateTime.UtcNow.ToFileTimeUtc(),result);
            Console.WriteLine(result.Summary);
            if(result.Error!=0) throw new Win32Exception(result.Error);
            Verify(!result.Warning && result.Disconnected==1 && result.Closed>=1,"仅所选进程已断开");
            Thread.Sleep(80);
            Verify(a.Probe()=="off ok" && b.Probe()=="ok ok" && untouched.SetEquals(NetworkEndpoints.Read(new[]{b.Pid})),
                "所选 TCP 断开，未选实例保持原连接，UDP 均正常");
        }
        private static void Verify(bool ok,string line)
        {
            if(!ok) throw new Exception(line);
            Console.WriteLine("通过   "+line);
        }
        public static int Main(string[] args)
        {
            try
            {
                if(args.Length==1 && args[0]=="--fixture") return Fixture();
                if(args.Length!=1 || (args[0]!="--loopback" && args[0]!="--loopback-log")) return 2;
                if(args[0]=="--loopback-log")
                {
                    string path=Path.Combine(Application.StartupPath,"check-"+Guid.NewGuid().ToString("N")+".log");
                    var writer=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
                    writer.AutoFlush=true;
                    Console.SetOut(writer);Console.SetError(writer);
                }
                using(var control=new TestClient())
                using(var b=new TestClient())
                {
                    using(var a=new TestClient())
                    {
                        Verify(a.Probe()=="ok ok" && b.Probe()=="ok ok" && control.Probe()=="ok ok","三个实例均正常通信");
                        Press(a,b);
                        Verify(control.Probe()=="ok ok","独立对照进程保持连接");
                        a.Reconnect();
                        Thread.Sleep(250);
                        Verify(a.Probe()=="ok ok" && b.Probe()=="ok ok","相同进程可立即重连，未持续阻断");
                    }
                    using(var next=new TestClient())
                    {
                        Verify(next.Probe()=="ok ok" && b.Probe()=="ok ok","新实例未继承原进程选择");
                        Press(b,next);
                        Verify(control.Probe()=="ok ok","第二轮对照进程保持连接");
                        b.Reconnect();
                        Verify(next.Probe()=="ok ok" && b.Probe()=="ok ok","第二次断开后仍能立即重连");
                    }
                }
                return 0;
            }
            catch(Win32Exception e)
            {
                bool denied=e.NativeErrorCode==5 || e.NativeErrorCode==317;
                Console.Error.WriteLine("Windows 错误 "+e.NativeErrorCode+" "+(denied?"需要管理员权限":e.Message));
                return denied?5:1;
            }
            catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
        }
    }
}
