using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WSHelper
{
    // Keep the selected process object for the entire armed session.
    internal sealed class NetworkTarget:IDisposable
    {
        private const uint QueryLimited=0x1000, Sync=0x100000, WaitTimeout=258;
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern SafeProcessHandle OpenProcess(uint rights,bool inherit,int pid);
        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process,out long creation,out long exit,out long kernel,out long user);
        [DllImport("kernel32.dll")]
        private static extern uint WaitForSingleObject(SafeProcessHandle process,uint milliseconds);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        private static extern bool QueryFullProcessImageName(SafeProcessHandle process,uint flags,StringBuilder path,ref int length);
        [DllImport("kernel32.dll")]
        private static extern bool ProcessIdToSessionId(int pid,out uint session);

        internal static bool SameDesktopSession(int pid,int peer)
        {
            uint a,b;
            return ProcessIdToSessionId(pid,out a) && ProcessIdToSessionId(peer,out b) && a==b;
        }
        private static string Image(SafeProcessHandle process)
        {
            int length=32768;
            var path=new StringBuilder(length);
            return !process.IsInvalid && QueryFullProcessImageName(process,0,path,ref length)?path.ToString():null;
        }
        internal static bool SameProgram(int pid,string exe)
        {
            using(var h=OpenProcess(QueryLimited,false,pid))
                return string.Equals(Image(h),exe,StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsGame(string path)
        {
            return string.Equals(Path.GetFileName(path),Game.ProcessName,StringComparison.OrdinalIgnoreCase);
        }

        private readonly SafeProcessHandle process;
        private readonly IntPtr window;
        internal readonly int Pid;
        private NetworkTarget(int pid,IntPtr hwnd,SafeProcessHandle handle)
        {
            Pid=pid;window=hwnd;process=handle;
        }

        internal bool Alive
        {
            get
            {
                int owner;
                return !process.IsClosed && WaitForSingleObject(process,0)==WaitTimeout &&
                    Native.GetWindowThreadProcessId(window,out owner)!=0 && owner==Pid;
            }
        }
        internal static NetworkTarget Bind(int pid,IntPtr hwnd,long selectedAt)
        {
            if(pid<=0 || hwnd==IntPtr.Zero || selectedAt<=0 || selectedAt>DateTime.UtcNow.ToFileTimeUtc()) return null;
            using(var current=Process.GetCurrentProcess())
                if(!SameDesktopSession(pid,current.Id)) return null;
            var handle=OpenProcess(QueryLimited|Sync,false,pid);
            bool keep=false;
            try
            {
                long created,exit,kernel,user;
                if(handle.IsInvalid || !GetProcessTimes(handle,out created,out exit,out kernel,out user) ||
                   created>selectedAt || !Native.IsWindowVisible(hwnd)) return null;
#if UI_TESTS
                if(!SameProgram(pid,System.Windows.Forms.Application.ExecutablePath)) return null;
#else
                var cls=new StringBuilder(128);
                if(!IsGame(Image(handle)) || Native.GetClassName(hwnd,cls,cls.Capacity)==0 ||
                    cls.ToString()!="MapleStoryClass") return null;
#endif
                var target=new NetworkTarget(pid,hwnd,handle);
                if(!target.Alive) return null;
                keep=true;
                return target;
            }
            finally {if(!keep) handle.Dispose();}
        }
#if !UI_TESTS
        internal NetworkResult Disconnect(long pressed)
        {
            var result=new NetworkResult();
            if(Alive) NetworkEndpoints.Disconnect(Pid,pid=>pid==Pid && Alive,pressed,result);
            return result;
        }
#endif
        public void Dispose(){process.Dispose();}
    }
}
