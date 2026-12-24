using System;
using System.Drawing;

namespace WSHelper
{
    // Some decorated tags retain a compact band of colour when the letters
    // are under a translucent panel. It can refine an existing map estimate
    // but must never acquire a new player or prolong the estimate's lifetime.
    internal sealed unsafe class PlateHint
    {
        private const int Radius=48, Pitch=256;
        private readonly int[] sums=new int[Pitch*144];
        private int half,r,g,b,chroma;

        public void Learn(int* p,int stride,int margin)
        {
            half=Math.Min(55,margin+1);
            int sr=0,sg=0,sb=0,n=0;
            for(int y=-6;y<=6;y+=2)
                for(int x=-half;x<=half;x+=2)
                {
                    int c=p[y*stride+x];
                    sr+=(c>>16)&255; sg+=(c>>8)&255; sb+=c&255;
                    n++;
                }
            int minimum=Math.Min(sr,Math.Min(sg,sb));
            r=(sr-minimum)/n;g=(sg-minimum)/n;b=(sb-minimum)/n;
            chroma=Math.Max(r,Math.Max(g,b));
        }

        private bool Similar(int c)
        {
            int cr=(c>>16)&255,cg=(c>>8)&255,cb=c&255;
            int lo=Math.Min(cr,Math.Min(cg,cb)),hi=Math.Max(cr,Math.Max(cg,cb));
            int span=hi-lo;
            if(span<chroma/3 || span>chroma*3 || lo>115) return false;
            int tolerance=span*chroma/3;
            return Math.Abs((cr-lo)*chroma-span*r)<=tolerance &&
                   Math.Abs((cg-lo)*chroma-span*g)<=tolerance &&
                   Math.Abs((cb-lo)*chroma-span*b)<=tolerance;
        }

        private int Band(int center,int dx,int dy)
        {
            int start=center-dx-(dy+1)*Pitch, end=center+dx+dy*Pitch;
            return sums[end]-sums[end-2*dx]-sums[start+2*dx]+sums[start];
        }

        public Point Refine(int* p,int stride,int w,int h,Point estimate)
        {
            if(chroma<48 || half<9) return estimate;
            int x0=estimate.X-Radius-half-12,y0=estimate.Y-Radius-21;
            int width=(Radius+half+12)*2,height=(Radius+21)*2;
            if(x0<0 || y0<0 || x0+width>=w || y0+height>=h-45) return estimate;
            for(int y=1;y<=height;y++)
            {
                int* line=p+(y0+y)*stride+x0;
                int total=0;
                for(int x=1;x<=width;x++)
                {
                    if(Similar(line[x])) total++;
                    sums[y*Pitch+x]=sums[(y-1)*Pitch+x]+total;
                }
            }
            int best=0;
            Point result=estimate;
            // A colour patch alone must never pull the box onto a nearby
            // damage number or another player's tag.
            for(int dy=-34;dy<=34;dy++)
                for(int dx=-22;dx<=22;dx++)
                {
                    int center=(Radius+21+dy)*Pitch+Radius+half+12+dx;
                    int inside=Band(center,half,6);
                    if(inside<half*15) continue;
                    int outer=Band(center,half,18)-inside;
                    if(outer>inside) continue;
                    int sides=Band(center,half+10,6)-inside;
                    int value=inside*4-outer*2-sides*2-(Math.Abs(dx)+Math.Abs(dy))*half/9;
                    if(value<=best) continue;
                    best=value;
                    result=new Point(estimate.X+dx,estimate.Y+dy);
                }
            return best>=half*37?result:estimate;
        }
    }
}
