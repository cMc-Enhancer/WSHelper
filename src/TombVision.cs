using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace WSHelper
{
    internal sealed class TombReading
    {
        internal int Columns,Remaining,Gap=int.MaxValue;
        internal bool Confirmed;
        internal long Sample;
        internal long EstimateAge=-1;
        internal TombGate Gate;
        internal bool Evaluate(long age)
        {
            return Gate!=null && Gate.Check(this,age);
        }
    }

    // Each confirmed cast has one gate. Evaluate on delivery, after capture,
    // analysis and scheduling, against the capture clock.
    internal sealed class TombGate
    {
        private readonly int lead,margin,tolerance;
        private bool fired;
        internal TombGate(int milliseconds,int extra,int toleranceMs=TombVision.DefaultOcclusionMs)
        {lead=milliseconds;margin=extra;tolerance=toleranceMs;}
        internal bool Check(TombReading r,long age)
        {
            if(fired || !r.Confirmed || age<0 || age>100 || r.Remaining<age ||
               (r.EstimateAge>=0 && (tolerance==0 || r.EstimateAge>tolerance-age)) ||
               r.Remaining-age>lead || r.Gap>margin) return false;
            fired=true;
            return true;
        }
    }

    // Client pixels. The HUD and sprite sizes stay fixed when the viewport widens.
    internal sealed unsafe class TombVision
    {
        internal const int DefaultOcclusionMs=2000,MaxOcclusionMs=5000,MinScore=47;
        internal readonly int OcclusionMs;
        internal const int StoneRadius=35;
        private const int PlayerHalfWidth=20;
        private readonly int advance,margin;
        private readonly MapMotion motion=new MapMotion();
        private readonly List<int> anchors=new List<int>();
        private readonly byte[] reference=new byte[128*32];
        private readonly int[] votes=new int[241];
        // Track castle masonry directly against the last seal frame. Comparing
        // to a fixed reference allows recovery after a flash hides the field.
        private int? Castle(int* p,int s,int w,int h,bool save)
        {
            Array.Clear(votes,0,votes.Length);
            int winner=0,total=0;
            for(int k=0;k<128;k++)
            {
                int* q=p+(125+(h-330)*(k/16)/7)*s+140+(w-316)*(k%16)/15;
                if(save)
                {
                    int min=255,max=0;
                    for(int i=0;i<32;i++)
                    {
                        int v=Green(q[i]);min=Math.Min(min,v);max=Math.Max(max,v);
                        reference[k*32+i]=(byte)v;
                    }
                    if(max-min<42) reference[k*32]=255;
                    continue;
                }
                if(reference[k*32]==255) continue;
                int best=320,dx=0;
                for(int d=-120;d<=120;d++)
                {
                    int cost=0;
                    for(int i=0;i<32 && cost<best;i++) cost+=Math.Abs(Green(q[d+i])-reference[k*32+i]);
                    if(cost<best){best=cost;dx=d;}
                }
                if(best>=320) continue;
                total++;
                if(++votes[dx+120]>votes[winner]) winner=dx+120;
            }
            int count=votes[winner]+(winner>0?votes[winner-1]:0)+(winner<240?votes[winner+1]:0);
            return count>=5 && count*4>=total?(int?)(winner-120):null;
        }
        private readonly List<int> columns=new List<int>();
        private long start=-1,last=-1,seen,impact,beam=-1;
        private int floor,evidence;
        private bool tracked;
        private TombGate gate;
        private Size size;

        internal TombVision(int leadMs,int extra,int toleranceMs=DefaultOcclusionMs)
        {
            advance=leadMs;margin=extra;
            OcclusionMs=Math.Max(0,Math.Min(MaxOcclusionMs,toleranceMs));
        }

        // Luma samples of a 34 x 48 ground seal at 3 px intervals (frame 810).
        private static readonly byte[] seal=Convert.FromBase64String(
            "T5/UT+nYlZBAzqtkx4qkxcKwwYd5tYTMu61HQrjErWJBf0+fhVZIa8LXVlGcSMSWak+wyoxWr426csK3y77EQki2nLrFmbLIxk9FvcRkeUG3u8C9SS9nZZ94e7e4qLaqndVkvbi7t725wby6z1ZZQSiBtrzbZn3MZa/B0GuqudJbP+DMaJNcm4SlzGFGXZpkubd/aWLncU06tHHVbKJ/fq7TTljGptdkpImltNA/TL8=");
        private static readonly int sum;
        private static readonly double norm;
        static TombVision()
        {
            int squares=0;
            foreach(int v in seal){sum+=v;squares+=v*v;}
            norm=seal.Length*squares-sum*sum;
        }
        private static int Green(int p){return (p>>8)&255;}
        private static double Score(int* p,int s)
        {
            int a=0,b=0,c=0,k=0;
            for(int j=1;j<48;j+=3)
                for(int i=-16;i<=14;i+=3)
                {
                    int v=p[j*s+i];
                    int g=(77*((v>>16)&255)+150*Green(v)+29*(v&255))>>8;
                    a+=g;b+=g*g;c+=g*seal[k++];
                }
            if(k*b-a*a<k*k*100) return 0;
            return (k*c-a*sum)/Math.Sqrt(norm*(k*b-a*a));
        }
        private static bool Gold(int* p,int s)
        {
            int n=0;
            for(int j=-176;j<-36;j+=3)
                for(int i=-6;i<=6;i+=2)
                {
                    int v=p[j*s+i],r=(v>>16)&255,g=Green(v),b=v&255;
                    if(r>205 && g>166 && r-b>40 && g-b>15 && ++n>95) return true;
                }
            return false;
        }

        private struct Hit {internal int X,Y;internal double Score;}
        private readonly List<Hit> hits=new List<Hit>();
        private readonly List<int> row=new List<int>();
        private int Detect(int* p,int s,int w,int h,out int y)
        {
            hits.Clear();row.Clear();y=0;
            int lo=start<0?Math.Max(178,h/2-90):floor-6;
            int hi=start<0?h-124:floor+6;
            for(int j=Math.Max(178,lo);j<=Math.Min(h-60,hi);j++)
            {
                int* q=p+(j+10)*s+17;
                for(int i=17;i<w-17;i++,q++)
                {
                    int t=Green(*q)+32;
                    if(t>Green(q[5]) || t>Green(q[-9]) || t>Green(q[s*7]) || Green(q[10])+23>Green(q[5])) continue;
                    double score=Score(q-s*10,s);
                    if(score<.62) continue;
                    hits.Add(new Hit{X=i,Y=j,Score=score});
                    if(hits.Count>100) return 0;
                }
            }
            hits.Sort((a,b)=>b.Score.CompareTo(a.Score));
            var group=new List<int>();
            foreach(var a in hits)
            {
                group.Clear();
                foreach(var b in hits)
                {
                    if(Math.Abs(a.Y-b.Y)>2 || Math.Abs((b.X-a.X+14035)%70-35)>3) continue;
                    bool duplicate=false;
                    foreach(int x in group) if(Math.Abs(x-b.X)<10){duplicate=true;break;}
                    if(!duplicate) group.Add(b.X);
                }
                if(group.Count>row.Count){row.Clear();row.AddRange(group);y=a.Y;}
            }
            int beams=0;
            foreach(int x in row) if(Gold(p+y*s+x,s)) beams++;
            return beams;
        }

        internal void Reset()
        {
            start=last=beam=-1;evidence=0;gate=null;tracked=false;
            columns.Clear();anchors.Clear();motion.Reset();
        }
        internal TombReading Read(Bitmap image,PlayerMark mark,long now)
        {
            if(size!=image.Size || now<=last || now-last>200 || (start>=0 && now>impact+100)) Reset();
            size=image.Size;
            if(mark.Signal==PlayerSignal.NoHud || size.Width<640 || size.Height<360 || size.Width>8192 || size.Height>4320)
            {Reset();return new TombReading();}
            var data=image.LockBits(new Rectangle(Point.Empty,size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                int* p=(int*)data.Scan0;
                int stride=data.Stride/4,y;
                int beams=Detect(p,stride,size.Width,size.Height,out y);
                var pan=motion.Update(p,stride,size.Width,size.Height,start>=0);
                if(row.Count<2 && anchors.Count>0)
                {
                    int? dx=Castle(p,stride,size.Width,size.Height,false);
                    if(dx.HasValue)
                    {
                        columns.Clear();columns.AddRange(anchors);tracked=true;
                        pan=new Point(dx.Value,0);
                    }
                }
                var reading=Step(now,mark,row,y,beams,pan);
                if(row.Count>=2)
                {
                    Castle(p,stride,size.Width,size.Height,true);
                    anchors.Clear();anchors.AddRange(columns);
                }
                return reading;
            }
            finally {image.UnlockBits(data);}
        }

        internal TombReading Step(long now,PlayerMark mark,List<int> markers,int y,int beams,Point? pan)
        {
            var r=new TombReading{Sample=now};
            last=now;
            if(start<0)
            {
                if(markers.Count<2) return r;
                start=now;impact=start+2033;gate=new TombGate(advance,margin,OcclusionMs);
            }
            if(pan.HasValue)
            {
                for(int i=0;i<columns.Count;i++) columns[i]+=pan.Value.X;
                floor+=pan.Value.Y;
            }
            else tracked=false;
            if(markers.Count>=2)
            {
                // Correct the pan estimate from the 70 px grid, retaining occluded columns.
                if(columns.Count>0)
                {
                    int dx=(markers[0]-columns[0]+14035)%70-35;
                    if(!tracked && Math.Abs(dx)>25) columns.Clear();
                    for(int i=0;i<columns.Count;i++) columns[i]+=dx;
                }
                foreach(int x in markers)
                {
                    bool known=false;
                    foreach(int old in columns) if(Math.Abs(x-old)<8){known=true;break;}
                    if(!known) columns.Add(x);
                }
                seen=now;floor=y;tracked=true;
                if(beams>=2)
                {
                    if(beam<0){beam=now;impact=Math.Min(impact,beam+1733);}
                    if(beam-start>=100 && beam-start<=650 && now-beam<350) evidence++;
                }
            }
            if(now-seen>500){Reset();return r;}
            r.Columns=columns.Count;r.Confirmed=evidence>=2;r.Remaining=(int)(impact-now);
            if(mark.Estimated) r.EstimateAge=mark.EstimateAge;
            bool located=mark.Signal==PlayerSignal.Name && mark.Score>=MinScore;
            bool estimated=OcclusionMs>0 && mark.Estimated && r.EstimateAge>=0 && r.EstimateAge<=OcclusionMs;
            if(tracked && (located || estimated) &&
               mark.Position.Y>=floor-150 && mark.Position.Y<=floor+90)
                foreach(int x in columns)
                    r.Gap=Math.Min(r.Gap,Math.Abs(mark.Position.X-x)-StoneRadius-PlayerHalfWidth);
            r.Gate=gate;
            return r;
        }
    }
}
