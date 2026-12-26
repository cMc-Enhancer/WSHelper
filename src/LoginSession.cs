using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace WSHelper
{
    // One authenticated connection for the lifetime of the dashboard. Neither the command line nor the result contains credentials.
    internal sealed class LoginSession : IDisposable
    {
        internal const string Argument="--login-session";
        const string Prefix="WSHelper.Login.";
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint rights,bool inherit,int pid);
        [DllImport("advapi32.dll")] static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out IntPtr token);
        [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token,int type,IntPtr buffer,int length,out int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        internal static int Level(int pid)
        {
            using(var process=OpenProcess(0x1000,false,pid))
            {
                IntPtr token;
                if(process.IsInvalid || !OpenProcessToken(process,8,out token)) return -1;
                IntPtr buffer=Marshal.AllocHGlobal(256);
                try
                {
                    int size;
                    if(!GetTokenInformation(token,25,buffer,256,out size)) return -1;
                    var sid=new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
                    int level;
                    return int.TryParse(sid.Value.Substring(sid.Value.LastIndexOf('-')+1),out level)?level:-1;
                }
                finally { Marshal.FreeHGlobal(buffer); CloseHandle(token); }
            }
        }

        internal static bool NeedsElevation(int pid)
        {
            using(var current=Process.GetCurrentProcess())
            {
                int own=Level(current.Id),target=Level(pid);
                return own>=0 && target>own;
            }
        }

        NamedPipeServerStream pipe;
        Process worker;
        internal bool Active { get { return worker!=null && !worker.HasExited && pipe!=null && pipe.IsConnected; } }
#if UI_TESTS
        internal int WorkerId { get { return worker.Id; } }
#endif
        public void Dispose()
        {
            if(pipe!=null) { pipe.Dispose(); pipe=null; }
            if(worker!=null) { worker.Dispose(); worker=null; }
        }

        void Connect()
        {
            if(Active) return;
            Dispose();
            string token=Guid.NewGuid().ToString("N");
            var security=new PipeSecurity();
            using(var identity=WindowsIdentity.GetCurrent())
                security.AddAccessRule(new PipeAccessRule(identity.User,PipeAccessRights.FullControl,AccessControlType.Allow));
            using(var current=Process.GetCurrentProcess())
            {
                pipe=new NamedPipeServerStream(Prefix+token,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,security);
                var start=new ProcessStartInfo(Application.ExecutablePath,Argument+" "+current.Id+" "+token)
                {
                    WorkingDirectory=Application.StartupPath,UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden
                };
#if !UI_TESTS
                start.Verb="runas";
#endif
                try { worker=Process.Start(start); }
                catch(Win32Exception ex)
                {
                    if(ex.NativeErrorCode==1223) throw new InvalidOperationException("已取消管理员授权，未发送输入。");
                    throw new InvalidOperationException("登录助手启动失败，系统错误 "+ex.NativeErrorCode+"。");
                }
                if(worker==null || !pipe.WaitForConnectionAsync().Wait(8000))
                    throw new InvalidOperationException("未能连接登录助手，请使用同一 Windows 用户授权。");
                int peer;
                if(!NetworkSession.GetNamedPipeClientProcessId(pipe.SafePipeHandle,out peer) || peer!=worker.Id || worker.HasExited)
                    throw new UnauthorizedAccessException();
            }
        }

        internal void Run(Game game,LoginProfile profile)
        {
            long selectedAt=DateTime.UtcNow.ToFileTimeUtc();
            string result;
            try
            {
                Connect();
                AllowSetForegroundWindow(worker.Id);
                var data=profile.Encrypted;
                using(var writer=new BinaryWriter(pipe,Encoding.UTF8,true))
                {
                    writer.Write((byte)1);
                    writer.Write(game.Pid);
                    writer.Write(game.Handle.ToInt64());
                    writer.Write(selectedAt);
                    writer.Write(data.Length);
                    writer.Write(data);
                }
                int length=BitConverter.ToInt32(NetworkSession.Receive(pipe,4,20000),0);
                if(length<0 || length>2048) throw new InvalidDataException();
                result=length==0?null:Encoding.UTF8.GetString(NetworkSession.Receive(pipe,length,2000));
            }
            catch
            {
                Dispose();
                throw;
            }
            // A rejected login is a valid reply. Keep the authorized connection.
            if(result!=null) throw new InvalidOperationException(result);
        }

        internal static int Worker(string[] args)
        {
            int owner,peer;
            Guid token;
            if(args.Length!=3 || args[0]!=Argument || !int.TryParse(args[1],out owner) || owner<=0 ||
                !Guid.TryParseExact(args[2],"N",out token)) return 1;
            try
            {
                using(var current=Process.GetCurrentProcess())
                    if(owner==current.Id || !NetworkTarget.SameDesktopSession(owner,current.Id) ||
                        !NetworkTarget.SameProgram(owner,Application.ExecutablePath)) return 2;
                using(var pipe=new NamedPipeClientStream(".",Prefix+token.ToString("N"),PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Identification))
                {
                    pipe.Connect(4000);
                    if(!NetworkSession.GetNamedPipeServerProcessId(pipe.SafePipeHandle,out peer) || peer!=owner) return 3;
                    // Closing the parent pipe (including on process exit) ends the idle worker.
                    while(pipe.ReadByte()==1)
                    {
                        if(!Serve(pipe)) return 4;
                    }
                    return 0;
                }
            }
            catch { return 5; }
        }

        static bool Serve(NamedPipeClientStream pipe)
        {
            byte[] request=NetworkSession.Receive(pipe,24,4000);
            int pid=BitConverter.ToInt32(request,0),length=BitConverter.ToInt32(request,20);
            var hwnd=new IntPtr(BitConverter.ToInt64(request,4));
            if(length<1 || length>4096) return false;
            var profile=LoginProfile.FromEncrypted(NetworkSession.Receive(pipe,length,4000));
            string result="";
            try
            {
                using(var target=NetworkTarget.Bind(pid,hwnd,BitConverter.ToInt64(request,12)))
                {
                    if(target==null || !target.Alive) throw new InvalidOperationException(NetworkSession.Lost);
#if UI_TESTS
                    throw new InvalidOperationException("UI test: verified target");
#else
                    var game=Game.Find().Find(g=>g.Pid==pid && g.Handle==hwnd);
                    if(game==null || game.Minimized) throw new InvalidOperationException(NetworkSession.Lost);
                    using(var window=new Control()) new LoginInput(game,window.Handle).Run(profile);
#endif
                }
            }
            catch(InvalidOperationException error) { result=error.Message; }
            catch { result="登录助手执行失败，请检查窗口和剪贴板。"; }
            var bytes=Encoding.UTF8.GetBytes(result);
            pipe.Write(BitConverter.GetBytes(bytes.Length),0,4);
            if(bytes.Length!=0) pipe.Write(bytes,0,bytes.Length);
            return true;
        }
    }
}
