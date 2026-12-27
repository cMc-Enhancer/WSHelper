using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace WSHelper
{
    // At most one pending capture per enabled window. No pixels leave the
    // worker, and a result belongs to one particular client and client size.
    internal sealed class PlayerFeed : IDisposable
    {
        private readonly Game target;
        private readonly PlayerVision vision;
        private BackgroundChat capture;
        private Task<PlayerMark> pending;
        private Size sampled,markSize;
        private long sampleAt,lastGood=-1,retryAt,openedAt,nextAt;
        private bool failed;
        public long FrameAt {get;private set;}
        public bool Failed {get;private set;}
        public PlayerMark Mark {get;private set;}

        private readonly TombVision tomb;
        private TombReading scanned;
        internal TombReading Reading {get;private set;}
        public PlayerFeed(Game game,TombVision detector=null)
        {
            target=game.ForChat();tomb=detector;
            vision=new PlayerVision(detector==null?-1:detector.OcclusionMs);
        }
        private PlayerMark Analyze(Bitmap image,long now)
        {
            var mark=vision.Read(image,tomb==null?now:capture.FrameMilliseconds);
            if(tomb!=null) scanned=tomb.Read(image,mark,capture.FrameMilliseconds);
            return mark;
        }

        private void CloseCapture()
        {
            var old=capture;
            capture=null;
            vision.Reset();
            if(tomb!=null) tomb.Reset();
            if(old==null) return;
            // Tearing down a closed HWND or a removed display may also
            // invalidate the WinRT capture objects while releasing them.
            try {old.Dispose();}
            catch(COMException) {}
            catch(InvalidOperationException) {}
        }

        private PlayerMark Scan(long now)
        {
            try
            {
                if(!target.Update() || target.Minimized) return null;
                sampled=target.Bounds.Size;
                if(capture!=null && now-Math.Max(lastGood,openedAt)>2000) CloseCapture();
                if(capture==null)
                {
                    openedAt=now;
                    capture=new BackgroundChat();
                    capture.Start(target.Handle);
                }
                var area=new Rectangle(Point.Empty,sampled);
                var result=capture.ReadArea(target,area,b=>Analyze(b,now),true);
                if(result!=null) lastGood=now;
                return result;
            }
            catch(Exception)
            {
                failed=true;
                CloseCapture();
                return null;
            }
        }

        public PlayerMark Poll(long now,Size size)
        {
            Reading=null;
            if(markSize!=size) Mark=null;
            if(pending!=null && pending.IsCompleted)
            {
                PlayerMark result=null;
                try {result=pending.GetAwaiter().GetResult();}
                catch(Exception) {failed=true;}
                pending=null;
                if(failed) {Failed=true;retryAt=now+1500;Mark=null;failed=false;}
                else if(result!=null)
                {
                    FrameAt=sampleAt;
                    Failed=false;
                    markSize=sampled;
                    Mark=sampled==size?result:null;
                    if(Mark!=null) Reading=scanned;
                }
                else if(now-Math.Max(lastGood,openedAt)>900) Failed=true;
            }
            if(pending==null && now>=retryAt && now>=nextAt)
            {
                sampleAt=now;
                nextAt=now+(Mark!=null && Mark.Signal==PlayerSignal.NoHud?250:tomb!=null?12:24);
                pending=Task.Run(()=>Scan(now));
            }
            return Mark!=null && now-FrameAt<=220 ? Mark:null;
        }

        public void Dispose()
        {
            if(pending==null || pending.IsCompleted) CloseCapture();
            else pending.ContinueWith(t=>CloseCapture(),TaskScheduler.Default);
        }
    }

    internal sealed class PlayerSession : IDisposable
    {
        public readonly Game Game;
        public readonly PlayerPanel Panel=new PlayerPanel();
        public bool Enabled;
        public int Scale=100;
        public PlayerFeed Feed {get;private set;}
        public string Status {get;private set;}

        public PlayerSession(Game game) {Game=game.ForChat();}

        public void Step(long now)
        {
            if(!Enabled || !Game.Update() || Game.Minimized)
            {
                Pause();
                Status=Enabled?"窗口最小化，已暂停":"未开启";
                return;
            }
            if(Feed==null) Feed=new PlayerFeed(Game);
            var mark=Feed.Poll(now,Game.Bounds.Size);
            bool shown=Panel.Display(Game,mark,Scale);
            if(mark==null) Status=Feed.Failed?"暂时无法采集，正在重试":"正在读取画面";
            else if(mark.Signal==PlayerSignal.NoHud) Status="等待游戏底部角色栏";
            else if(!mark.Visible) Status="正在寻找角色名牌";
            else if(!shown) Status="角色位置被窗口遮挡";
            else Status=mark.Signal==PlayerSignal.Name?"名牌定位中":
                mark.Signal==PlayerSignal.Map?"小地图估算中":"等待名牌恢复";
        }

        public void Pause()
        {
            Panel.Dismiss();
            if(Feed!=null){Feed.Dispose();Feed=null;}
        }

        public void Dispose(){Pause();Panel.Dispose();}
    }
}
