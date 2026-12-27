using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace WSHelper
{
    internal enum PlayerSignal { NoHud, Searching, Name, Map, Brief }

    internal sealed class PlayerMark
    {
        public readonly PlayerSignal Signal;
        public readonly Point Position;
        public readonly Point? Dot;
        public readonly int Score;
        public readonly long EstimateAge;
        public bool Visible {get{return Signal==PlayerSignal.Name || Estimated;}}
        public bool Estimated {get{return Signal==PlayerSignal.Map || Signal==PlayerSignal.Brief;}}

        public PlayerMark(PlayerSignal signal,Point position,Point? dot,int score,long estimateAge=-1)
        {
            Signal=signal;Position=position;Dot=dot;Score=score;EstimateAge=estimateAge;
        }

        // Position is the centre of the name. The feet are 14 px above it.
        public Rectangle Box(int scale)
        {
            int width=(86*scale+50)/100, height=(94*scale+50)/100;
            return new Rectangle(Position.X-width/2,Position.Y-9-height,width,height);
        }
    }

    internal sealed unsafe class PlayerVision
    {
        private readonly PlayerName name=new PlayerName();
        private readonly MapMotion motion=new MapMotion();
        private Point plate,origin,lastConfirmed;
        private bool level,projecting;
        private Point? anchor;
        private long lastName=-1,lastFrame=-1,searchAt,unverifiedAt=-1;
        private Size size;
        private int previousStride;
        private readonly bool forTomb;
        private readonly int trackingMs;
        public PlayerVision(int tombTolerance=-1)
        {
            forTomb=tombTolerance>=0;
            trackingMs=forTomb?tombTolerance:5000;
        }

        public void Reset()
        {
            lastFrame=lastName=unverifiedAt=-1;
            searchAt=0;
            anchor=null;
            level=projecting=false;
            motion.Reset();
        }

        public PlayerMark Read(Bitmap image,long now)
        {
            if(image.Width<640 || image.Height<360 || image.Width>8192 || image.Height>4320)
            {
                Reset();
                return new PlayerMark(PlayerSignal.NoHud,Point.Empty,null,0);
            }
            var data=image.LockBits(new Rectangle(Point.Empty,image.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try {return Read((int*)data.Scan0,data.Stride/4,image.Size,now);}
            finally {image.UnlockBits(data);}
        }

        private PlayerMark Read(int* p,int stride,Size current,long now)
        {
            int w=current.Width,h=current.Height;
            bool changed;
            if(!name.Read(p,stride,h,out changed))
            {
                Reset();
                return new PlayerMark(PlayerSignal.NoHud,Point.Empty,null,0);
            }
            if(changed || current!=size || stride!=previousStride || now<lastFrame || now-lastFrame>350)
                Reset();
            previousStride=stride;
            size=current;
            long elapsed=now-lastFrame;
            lastFrame=now;
            var dot=MapMotion.Dot(p,stride,w,h);
            bool recent=lastName>=0 && now-lastName<=trackingMs;
            Point? exact=null;
            int score=0;
            if(recent)
            {
                var area=new Rectangle(plate.X-50,plate.Y-56,101,113);
                exact=name.Locate(p,w,h,area,forTomb?TombVision.MinScore:43,out score);
            }
            if(!exact.HasValue && now>=searchAt)
            {
                exact=name.Locate(p,w,h,new Rectangle(0,0,w,h),56,out score);
                searchAt=now+(recent && dot.HasValue?500:160);
            }
            bool canProject=recent && anchor.HasValue;
            var shift=motion.Update(p,stride,w,h,(canProject || (forTomb && recent)) && !exact.HasValue);
            if(exact.HasValue)
            {
                level=lastName>=0 && now-lastName<160 && Math.Abs(lastConfirmed.Y-exact.Value.Y)<=2;
                lastName=now;
                unverifiedAt=-1;
                projecting=false;
                lastConfirmed=plate=origin=exact.Value;
                anchor=dot;
                return new PlayerMark(PlayerSignal.Name,plate,dot,score);
            }
            // The camera can keep moving during one dropped map dot.
            if(shift.HasValue) origin.Offset(shift.Value);
            if(shift.HasValue && canProject && dot.HasValue)
            {
                int dx=dot.Value.X-anchor.Value.X,dy=dot.Value.Y-anchor.Value.Y;
                int rows=level?dy-Math.Sign(dy):dy;
                var guess=new Point(origin.X+16*dx,origin.Y+16*rows);
                if(Math.Abs(guess.X-plate.X)<=105 && Math.Abs(guess.Y-plate.Y)<=105 &&
                   guess.X>=0 && guess.X<w && guess.Y>20 && guess.Y<h-44)
                {
                    // Avoid pulling a stationary character toward a spell of
                    // the same colour. One map row of noise is common when
                    // several party dots overlap on a level platform.
                    Point next=dx==0 && dy==0 ? guess : name.Refine(p,w,h,guess);
                    if(level && Math.Abs(dy)<=1 && Math.Abs(next.Y-origin.Y)<=19) next.Y=origin.Y;
                    // A walking player often advances two map pixels (32
                    // client pixels) at once. Soften only the horizontal
                    // estimate, never a camera pan, fall or verified name.
                    if(projecting && elapsed>0 && elapsed<100)
                    {
                        int distance=next.X-plate.X-shift.Value.X;
                        if(Math.Abs(distance)<60)
                            next.X-=Math.Sign(distance)*Math.Min(12,Math.Abs(distance)*16/((int)elapsed+16));
                    }
                    plate=next;
                    projecting=true;
                    unverifiedAt=-1;
                    return new PlayerMark(PlayerSignal.Map,plate,dot,score,now-lastName);
                }
                // A sudden discontinuity can be a map transition or a
                // different yellow sprite. Do not freeze a marker on it.
                recent=false;
            }
            projecting=false;
            if(unverifiedAt<0) unverifiedAt=now;
            if(recent && (forTomb || now-unverifiedAt<=90))
            {
                // Without a minimap fix, assume the last position relative to the terrain.
                if(forTomb && shift.HasValue) plate.Offset(shift.Value);
                return new PlayerMark(PlayerSignal.Brief,plate,dot,score,now-lastName);
            }
            if(lastName>=0) searchAt=0;
            lastName=-1;
            anchor=null;
            return new PlayerMark(PlayerSignal.Searching,Point.Empty,dot,score);
        }
    }
}
