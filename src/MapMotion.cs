using System;
using System.Drawing;

namespace WSHelper
{
    // The yellow dot reports movement in map space, not client space.
    // Measure the scrolling field independently when the name is obscured.
    internal sealed unsafe class MapMotion
    {
        private const int Columns=12,Rows=6,Radius=38,Span=2*Radius+1;
        private readonly byte[] tiles=new byte[Columns*Rows*16];
        private readonly bool[] usable=new bool[Columns*Rows];
        private readonly int[] votes=new int[Span*Span];
        private bool cached;

        private static bool White(int p)
        {
            return (p&255)>211 && ((p>>8)&255)>211 && ((p>>16)&255)>211;
        }

        private static int Yellow(int p)
        {
            int r=(p>>16)&255,g=(p>>8)&255,b=p&255;
            return r<155 || g<155 || Math.Abs(r-g)>51 ? 0 : Math.Max(0,Math.Min(r,g)-b);
        }

        public static Point? Dot(int* p,int stride,int w,int h)
        {
            // Require the map's white frame. Never search the field for
            // arbitrary yellow effects when the mini map has been folded.
            if(!White(p[77*stride+4]) || !White(p[84*stride+4])) return null;
            int endY=0,endX=0;
            for(int y=88;y<Math.Min(390,h-90);y++)
            {
                int* a=p+y*stride;
                if(!White(a[10]) || !White(a[54])) continue;
                int n=0;
                for(int x=8;x<112;x+=5) if(White(a[x])) n++;
                if(n>=19){endY=y;break;}
            }
            if(endY==0) return null;
            for(int x=109;x<Math.Min(w-4,520);x++)
            {
                int n=0;
                for(int i=0;i<10;i++)
                    if(White(p[(74+i*(endY-75)/10)*stride+x])) n++;
                if(n>=9){endX=x;break;}
            }
            if(endX==0) return null;
            int highest=0;
            Point pos=Point.Empty;
            for(int y=73;y<endY;y++)
                for(int x=8;x<endX;x++)
                {
                    int* a=p+y*stride+x;
                    int v=*a;
                    if(((v>>16)&255)<207 || ((v>>8)&255)<207 || (v&255)>171) continue;
                    // The native sprite has a distinctive 2 x 2 pale core.
                    if((v&0xffffff)==0xffff88 && (a[-1]&0xffffff)==0xffff88 &&
                       (a[-stride]&0xffffff)==0xffff88 && (a[-stride-1]&0xffffff)==0xffff88 &&
                        Yellow(a[1])+Yellow(a[stride])>350) return new Point(x,y);
                    int score=0;
                    for(int i=-2;i<=2;i++)
                    {
                        int* b=a+i*stride;
                        for(int j=-2;j<=2;j++) score+=Yellow(b[j]);
                    }
                    if(score>highest){highest=score;pos=new Point(x,y);}
                }
            return highest>=2060?(Point?)pos:null;
        }

        private static int Gray(int p) {return ((p&255)+((p>>8)&255)*2+((p>>16)&255))>>2;}

        // Small, widely spaced textured patches vote on one translation.
        // Moving players, text and effects should not win over the map.
        private static int Error(int* p,int stride,byte* tile,int limit)
        {
            int sum=0;
            for(int i=0;i<4;i++,p+=4*stride,tile+=4)
            {
                sum+=Math.Abs(Gray(p[0])-tile[0])+Math.Abs(Gray(p[4])-tile[1])+
                     Math.Abs(Gray(p[8])-tile[2])+Math.Abs(Gray(p[12])-tile[3]);
                if(sum>=limit) break;
            }
            return sum;
        }

        private static int Shift(int* p,int stride,byte* data)
        {
            int best=Error(p,stride,data,240);
            int key=Radius*Span+Radius;
            if(best<=50) return key;
            if(best>240) best=240;
            for(int y=-Radius;y<=Radius;y++)
            {
                int* a=p+y*stride-Radius;
                for(int x=-Radius;x<=Radius;x++,a++)
                {
                    if(Math.Abs(Gray(*a)-data[0])>31 || Math.Abs(Gray(a[12*stride+12])-data[15])>31) continue;
                    int cost=Error(a,stride,data,best);
                    if(cost>=best) continue;
                    best=cost;
                    key=(Radius+y)*Span+Radius+x;
                    if(best<=12) return key;
                }
            }
            return best<240?key:-1;
        }

        public void Reset() {cached=false;}

        public Point? Update(int* p,int stride,int w,int h,bool measure)
        {
            measure=measure && cached;
            Array.Clear(votes,0,votes.Length);
            int winner=0,total=0;
            fixed(byte* start=tiles)
                for(int i=0;i<Rows*Columns;i++)
                {
                    int x=54+(w-128)*(i%Columns)/(Columns-1);
                    int y=116+(h-288)*(i/Columns)/(Rows-1);
                    if(y<180 && x<280) continue;
                    int* a=p+y*stride+x;
                    byte* tile=start+i*16;
                    if(measure && usable[i])
                    {
                        int key=Shift(a,stride,tile);
                        if(key>=0)
                        {
                            total++;
                            if(++votes[key]>votes[winner]) winner=key;
                        }
                    }
                    int min=255,max=0;
                    for(int k=0;k<16;k++)
                    {
                        int v=Gray(a[4*(k%4)+stride*(4*(k/4))]);
                        if(v>max) max=v;
                        if(v<min) min=v;
                        tile[k]=(byte)v;
                    }
                    usable[i]=max-min>=58;
                }
            cached=true;
            if(!measure || votes[winner]<3 || votes[winner]*4<total) return null;
            return new Point(winner%Span-Radius,winner/Span-Radius);
        }
    }
}
