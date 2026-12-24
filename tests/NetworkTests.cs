using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WSHelper;

internal static partial class Tests
{
    // Child processes only listen on loopback. No external bind, connection,
    // privileged call, packet interception or live firewall rule is needed.
    private sealed class ClientSockets : IDisposable
    {
        private readonly List<Socket> opened=new List<Socket>();
        internal readonly List<int> Ports=new List<int>();
        public void Open(IPAddress localhost)
        {
            var listener=new Socket(localhost.AddressFamily,SocketType.Stream,ProtocolType.Tcp);
            opened.Add(listener);
            listener.Bind(new IPEndPoint(localhost,0));listener.Listen(1);
            var active=new Socket(localhost.AddressFamily,SocketType.Stream,ProtocolType.Tcp);
            opened.Add(active);
            active.Connect(listener.LocalEndPoint);
            opened.Add(listener.Accept());
            var udp=new Socket(localhost.AddressFamily,SocketType.Dgram,ProtocolType.Udp);
            opened.Add(udp);
            udp.Bind(new IPEndPoint(localhost,0));
            Ports.Add(((IPEndPoint)active.LocalEndPoint).Port);
            Ports.Add(((IPEndPoint)listener.LocalEndPoint).Port);
            Ports.Add(((IPEndPoint)udp.LocalEndPoint).Port);
        }
        public void Dispose(){foreach(var socket in opened) socket.Dispose();}
    }

    private static int LoopbackClient()
    {
        for(;;)
        {
            using(var local=new ClientSockets())
            {
                local.Open(IPAddress.Loopback);
                if(Socket.OSSupportsIPv6) local.Open(IPAddress.IPv6Loopback);
                Console.WriteLine(String.Join(" ",local.Ports));
                Console.Out.Flush();
                var command=System.Threading.Tasks.Task.Run(()=>Console.ReadLine());
                if(!command.Wait(25000) || command.Result!="close") return 0;
            }
            Console.WriteLine("closed");
            Console.Out.Flush();
            var connect=System.Threading.Tasks.Task.Run(()=>Console.ReadLine());
            if(!connect.Wait(25000) || connect.Result!="connect") return 0;
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly Process Process;
        internal int[] Ports;
        internal Fixture()
        {
            Process=System.Diagnostics.Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--loopback-test"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true
            });
            Ports=Read().Split(' ').Select(int.Parse).ToArray();
        }
        private string Read()
        {
            var result=Process.StandardOutput.ReadLineAsync();
            if(!result.Wait(6000) || String.IsNullOrEmpty(result.Result)) throw new Exception("loopback peer unavailable");
            return result.Result;
        }
        internal void ClosePair()
        {
            Process.StandardInput.WriteLine("close");
            Check(Read()=="closed","child closed its own socket pair");
        }
        internal void Reconnect()
        {
            Process.StandardInput.WriteLine("connect");
            Ports=Read().Split(' ').Select(int.Parse).ToArray();
        }
        public void Dispose()
        {
            if(!Process.HasExited) Process.StandardInput.Close();
            Check(Process.WaitForExit(6000) && Process.ExitCode==0,"loopback peer closed");
            Process.Dispose();
        }
    }

    private static int Port(uint raw)
    {
        return ((int)(raw&255)<<8) | (int)((raw>>8)&255);
    }

    private static void CooperativePress(Fixture a,Fixture b,Fixture control)
    {
        // Only the final close is substituted. The two children close their
        // own sockets, so this exercises reconnects without admin rights.
        int[] others={b.Process.Id,control.Process.Id},selected={a.Process.Id};
        var unaffected=NetworkEndpoints.Read(others);
        var initial=NetworkEndpoints.Read(selected);
        var result=new NetworkResult{Clients=1};
        Check(initial.Count==2 && unaffected.Count==4,"one selected client, two untouched clients");
        NetworkEndpoints.DisconnectOnce(initial,p=>p==selected[0] && !a.Process.HasExited,
            e=>NetworkEndpoints.Read(selected).Contains(e),
            e=>{Check(e.Pid==selected[0],"selected owner only");a.ClosePair();return 0;},DateTime.UtcNow.ToFileTimeUtc(),result);
        Check(result.Disconnected==1 && result.Closed==1 && NetworkEndpoints.Read(selected).Count==0,
            "only selected process disconnected, peer end skipped");
        a.Reconnect();
        var now=NetworkEndpoints.Read(selected);
        Check(now.Count==2 && !now.Overlaps(initial),"same process can immediately reconnect");
        Check(unaffected.SetEquals(NetworkEndpoints.Read(others)),"other same-executable instances keep their original connections");
    }

    private static void NetworkChecks()
    {
        Check(Marshal.SizeOf(typeof(NetworkEndpoints.Connection))==20 &&
              Marshal.SizeOf(typeof(NetworkEndpoints.Owned))==24 &&
              Marshal.OffsetOf(typeof(NetworkEndpoints.Owned),"Pid").ToInt32()==20,"Windows TCP owner structure offsets");
        Check(NetworkHotkey.Validation(Keys.Control|Keys.Alt|Keys.D7)==null &&
              NetworkHotkey.Label(Keys.Shift|Keys.D7)=="Shift + 7","hotkey display and validation");
        Check(NetworkHotkey.Validation(Keys.None)!=null && NetworkHotkey.Validation(Keys.F12)!=null &&
              NetworkHotkey.Validation(Keys.LWin)!=null && NetworkHotkey.Validation((Keys)int.MaxValue)!=null,"reject invalid keys");
        Check(NetworkTarget.IsGame(@"G:\WingsMS\WMS.BIN") && !NetworkTarget.IsGame(@"G:\WingsMS\wms.bin.exe") &&
              !NetworkTarget.IsGame(@"G:\WingsMS\other-wms.bin") && !NetworkTarget.IsGame(null),"exact game filename only");
        Check(NetworkSession.Worker(new[]{NetworkSession.Argument,"1","bad-token"})!=0 &&
            NetworkSession.Worker(new[]{NetworkSession.Argument,"1",Guid.NewGuid().ToString("N"),"123"})!=0,
            "worker rejects invalid identity and arbitrary targets");
        Check(NetworkEndpoints.Read(new int[0]).Count==0,"empty owner set");
        using(var b=new Fixture())
        using(var control=new Fixture())
        using(var a=new Fixture())
        {
            int first=a.Process.Id,second=b.Process.Id;
            Check(NetworkTarget.SameProgram(first,Application.ExecutablePath) &&
                  NetworkTarget.SameProgram(second,Application.ExecutablePath) &&
                  NetworkTarget.SameDesktopSession(first,second),"same local session, different processes");
            var owners=new[]{first,second};
            var initial=NetworkEndpoints.Read(owners);
            Check(initial.Count==4 && initial.All(e=>e.Pid==first || e.Pid==second),"only established IPv4 TCP, both clients");
            foreach(var fixture in new[]{a,b})
            {
                var outbound=initial.Single(e=>e.Pid==fixture.Process.Id && Port(e.Row.LocalPort)==fixture.Ports[0]);
                Check(outbound.Row.LocalAddress==0x0100007f && outbound.Row.RemoteAddress==0x0100007f &&
                    Port(outbound.Row.RemotePort)==fixture.Ports[1] && outbound.Row.State==5,"network byte order and ownership");
                Check(!initial.Any(e=>e.Pid==fixture.Process.Id && Port(e.Row.LocalPort)==fixture.Ports[2]),
                    "UDP, IPv6 and listeners out of scope");
            }
            Check(initial.SetEquals(NetworkEndpoints.Read(owners)),"stable snapshot");
            var called=new HashSet<NetworkEndpoints.Owned>();
            var result=new NetworkResult{Clients=2};
            NetworkEndpoints.DisconnectOnce(initial,p=>true,e=>NetworkEndpoints.Read(owners).Contains(e),
                e=>{Check(called.Add(e),"attempt once per socket");return 0;},DateTime.UtcNow.ToFileTimeUtc(),result);
            Check(called.SetEquals(initial) && result.Closed==4 && result.Disconnected==2 && !result.Warning,
                "every client, multiple TCP connections, unrelated application skipped");
            var replacement=NetworkEndpoints.Read(new[]{control.Process.Id});
            result=new NetworkResult{Clients=2};
            NetworkEndpoints.DisconnectOnce(initial,p=>p!=first,e=>replacement.Contains(e),
                e=>{throw new Exception("reconnected socket inherited the old press");},DateTime.UtcNow.ToFileTimeUtc(),result);
            Check(result.Closed==0 && result.Failed==0,"new endpoints not in old snapshot");
            result=new NetworkResult{Clients=2};
            NetworkEndpoints.DisconnectOnce(initial,p=>p==first,e=>true,
                e=>{Check(e.Pid==first,"never act on reused pid");return 0;},DateTime.UtcNow.ToFileTimeUtc(),result);
            Check(result.Closed==2 && result.Disconnected==1,"skip exited clients");
            result=new NetworkResult{Clients=2};
            NetworkEndpoints.DisconnectOnce(initial,p=>true,e=>true,e=>e.Pid==first?5u:0u,DateTime.UtcNow.ToFileTimeUtc(),result);
            Check(result.Closed==2 && result.Failed==2 && result.Warning && result.Error==5 &&
                  result.Summary.Contains("权限不足"),"one failure does not stop other clients");
            result=new NetworkResult{Clients=2};
            NetworkEndpoints.DisconnectOnce(initial,p=>true,e=>true,e=>{throw new Exception("stale request");},
                DateTime.UtcNow.AddSeconds(-5).ToFileTimeUtc(),result);
            Check(result.Expired && result.Closed==0 && !NetworkResult.Fresh(0) &&
                !NetworkResult.Fresh(DateTime.UtcNow.AddMinutes(1).ToFileTimeUtc()),"no stale or future requests");
            Check(initial.SetEquals(NetworkEndpoints.Read(owners)) &&
                replacement.SetEquals(NetworkEndpoints.Read(new[]{control.Process.Id})),"mock run never changed any socket");
        }
        using(var b=new Fixture())
        using(var control=new Fixture())
        {
            using(var a=new Fixture()) CooperativePress(a,b,control);
            using(var replacement=new Fixture()) CooperativePress(b,replacement,control);
        }
    }
}
