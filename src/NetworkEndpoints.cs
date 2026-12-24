using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WSHelper
{
    internal sealed class NetworkResult
    {
        internal int Clients,Disconnected,Closed,Failed,Error;
        internal bool Expired;
        internal bool Warning {get{return Failed>0 || Expired;}}
        internal void Fail(int code) {Failed++;if(Error==0) Error=code;}
        internal string Summary
        {
            get
            {
                string done="已断开 "+Disconnected+" 个进程的 "+Closed+" 条连接";
                if(Failed>0)
                {
                    string reason=Error==5 || Error==317?"权限不足":Error!=0?"错误 "+Error:"操作失败";
                    return Closed>0?"断开 "+Closed+" 条，"+Failed+" 项失败（"+reason+"）":reason+"，请检查后重试";
                }
                if(Expired) return Closed>0?"断开 "+Closed+" 条，余下请求已过期":"按键请求已过期，请重新按键";
                if(Clients==0) return "所选游戏进程已退出，请重新选择";
                if(Closed==0) return "没有可断开的连接，快捷键仍有效";
                return done;
            }
        }
        internal static bool Fresh(long pressed)
        {
            long now=DateTime.UtcNow.ToFileTimeUtc();
            return pressed>0 && pressed<=now && now-pressed<=2*TimeSpan.TicksPerSecond;
        }
    }

#if !UI_TESTS
    internal static class NetworkEndpoints
    {
        // The first five DWORDs are MIB_TCPROW. Keep the exact address and
        // port bytes returned by IP Helper, including network byte order.
        [StructLayout(LayoutKind.Sequential)]
        internal struct Connection
        {
            internal uint State,LocalAddress,LocalPort,RemoteAddress,RemotePort;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Owned
        {
            internal Connection Row;
            internal int Pid;
        }
        private const int Inet=2,TcpOwnerConnections=4;
        private const uint Established=5,DeleteTcb=12,More=122,NoData=232;
        [DllImport("iphlpapi.dll")]
        private static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool sort,int family,int tableClass,uint reserved);
        [DllImport("iphlpapi.dll")]
        private static extern uint SetTcpEntry(ref Connection row);

        internal static unsafe HashSet<Owned> Read(ICollection<int> owners)
        {
            var result=new HashSet<Owned>();
            if(owners.Count==0) return result;
            int capacity=32768;
            for(int tries=0;tries<6;tries++)
            {
                var bytes=new byte[capacity];
                int size=capacity;
                fixed(byte* data=bytes)
                {
                    uint error=GetExtendedTcpTable((IntPtr)data,ref size,false,Inet,TcpOwnerConnections,0);
                    if(error==NoData) return result;
                    if(error==More)
                    {
                        if(size<0 || size>64*1024*1024) throw new Win32Exception((int)error);
                        capacity=size+4096;
                        continue;
                    }
                    if(error!=0) throw new Win32Exception((int)error);
                    int count=*(int*)data;
                    if(count<0 || count>(capacity-4)/sizeof(Owned)) throw new FormatException();
                    var entries=(Owned*)(data+4);
                    for(int i=0;i<count;i++)
                    {
                        var entry=entries[i];
                        if(entry.Row.State!=Established || !owners.Contains(entry.Pid) ||
                            entry.Row.LocalPort==0 || entry.Row.RemotePort==0) continue;
#if LOCAL_DISCONNECT_CHECK
                        if(entry.Row.LocalAddress!=0x0100007f || entry.Row.RemoteAddress!=0x0100007f) continue;
#endif
                        result.Add(entry);
                    }
                    return result;
                }
            }
            throw new Win32Exception((int)More);
        }

        private static uint Close(Owned entry)
        {
            var row=entry.Row;
#if LOCAL_DISCONNECT_CHECK
            if(row.LocalAddress!=0x0100007f || row.RemoteAddress!=0x0100007f)
                throw new InvalidOperationException("仅允许本机回环测试");
#endif
            row.State=DeleteTcb;
            return SetTcpEntry(ref row);
        }

        internal static void Disconnect(int selectedPid,Predicate<int> alive,long pressed,NetworkResult result)
        {
            if(selectedPid<=0 || !alive(selectedPid)) return;
            int[] owners={selectedPid};
            result.Clients=1;
            if(!NetworkResult.Fresh(pressed)) {result.Expired=true;return;}
            var initial=Read(owners);
            DisconnectOnce(initial,pid=>pid==selectedPid && alive(pid),entry=>Read(owners).Contains(entry),Close,pressed,result);
        }

        // Never extend the snapshot with new connections. SetTcpEntry itself
        // has no PID argument, so recheck the complete tuple with its owner
        // and the original process handle immediately before each close.
        internal static void DisconnectOnce(HashSet<Owned> initial,Predicate<int> alive,Predicate<Owned> stillOwned,
            Func<Owned,uint> close,long pressed,NetworkResult result)
        {
            var done=new HashSet<int>();
            foreach(var entry in initial)
            {
                if(!NetworkResult.Fresh(pressed)) {result.Expired=true;break;}
                if(!stillOwned(entry) || !alive(entry.Pid)) continue;
                uint code=close(entry);
                if(code==0)
                {
                    if(done.Add(entry.Pid)) result.Disconnected++;
                    result.Closed++;
                }
                else if(stillOwned(entry)) result.Fail((int)code);
            }
        }
    }
#endif
}
