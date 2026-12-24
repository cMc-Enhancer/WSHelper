using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace WSHelper
{
    internal static class ManaReader
    {
        // WingsMS MP uses white 5x7 glyphs, with 1 px between digits.
        private static readonly ulong[] glyphs={
            0x0E11111111110E,0x04060404040404,0x0E11100804021F,0x0E11100C10110E,0x080C0A091F0808,
            0x1F01010E10110E,0x0E11010F11110E,0x1F101010080404,0x0E11110E11110E,0x0E11111E10110E
        };
        private const ulong Slash=0x00001008040201;
        private static unsafe ulong Code(int* first,int stride)
        {
            ulong code=0;
            for(int y=0;y<7;y++)
            {
                uint row=0;
                for(int x=0;x<5;x++)
                    if((first[y*stride+x]&0xc0c0c0)==0xc0c0c0) row|=1u<<x;
                code=(code<<8)|row;
            }
            return code;
        }

        public static unsafe int Read(Bitmap image,out int maximum)
        {
            maximum=0;
            if(image.Width<421 || image.Height<29) return -1;
            var data=image.LockBits(new Rectangle(353,image.Height-29,68,7),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                int* start=(int*)data.Scan0;
                int stride=data.Stride/4;
                int value=0;
                for(int i=0;i<=5;i++)
                {
                    ulong code=Code(start+6*i,stride);
                    if(code==Slash && i>0)
                    {
                        for(int j=0;j<5;j++)
                        {
                            var next=Code(start+6*i+8+j*6,stride);
                            if(next==0) break;
                            int digit=Array.IndexOf(glyphs,next);
                            if(digit<0) return -1;
                            maximum=maximum*10+digit;
                        }
                        return maximum>0 && value<=maximum ? value : -1;
                    }
                    int n=Array.IndexOf(glyphs,code);
                    if(n<0) return -1;
                    value=value*10+n;
                }
                return -1;
            }
            finally { image.UnlockBits(data); }
        }
    }

    internal sealed class ImpactVision
    {
        public readonly List<Point> Lines=new List<Point>();
        private readonly List<Rectangle> runs=new List<Rectangle>();

        private static bool Orange(int p)
        {
            return (p&0xff0000)>=0xe00000 && (p&255)<=80;
        }

        // Find the red-to-yellow gradient across a run of outlined damage
        // digits. The green channel rises down the glyphs. Purple hits on the
        // player, MP changes, and stationary map text are not impacts.
        private static unsafe bool Digit(int* center,int stride)
        {
            int upper=0,lower=0,white=0,black=0;
            for(int dy=-16;dy<=16;dy+=2)
            {
                int* row=center+dy*stride;
                for(int dx=-12;dx<=12;dx+=2)
                {
                    int p=row[dx];
                    if((p&0xe0e0e0)==0xe0e0e0) white++;
                    else if((p&0xc0c0c0)==0) black++;
                    else if(Orange(p))
                    {
                        int g=(p>>8)&255;
                        if(dy<=-5 && g>=22 && g<=118) upper++;
                        if(dy>=4 && g>=164 && g<=244) lower++;
                    }
                }
            }
            return upper>=13 && lower>=9 && white>=7 && black>=5;
        }

        public unsafe void Scan(Bitmap image,int excludeBottom)
        {
            Lines.Clear();
            runs.Clear();
            var data=image.LockBits(new Rectangle(0,0,image.Width,image.Height-excludeBottom),
                ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                int stride=data.Stride/4;
                for(int y=16;y<data.Height-16;y+=2)
                {
                    int* row=(int*)data.Scan0+y*stride;
                    int first=-1,last=-1,count=0;
                    for(int x=12;x<data.Width-12;x+=2)
                    {
                        int p=row[x];
                        if(!Orange(p) || (p&0xff00)<0x7600 || (p&0xff00)>0xA200) continue;
                        // Skip solid orange scenery before the outline test.
                        if((row[x-8*stride]&0xff00)>0x7800 || (row[x+6*stride]&0xff00)<0x9400) continue;
                        if(!Digit(row+x,stride)) continue;
                        if(first>=0 && x-last>25)
                        {
                            AddRun(first,last,count,y);
                            first=-1;
                            count=0;
                        }
                        if(first<0) first=x;
                        last=x;count++;
                    }
                    if(first>=0) AddRun(first,last,count,y);
                }
            }
            finally {image.UnlockBits(data);}
            foreach(var r in runs)
                if(r.Width>=16 && r.Width<=180) Lines.Add(new Point(r.Left+r.Width/2,r.Top+r.Height/2));
        }

        private void AddRun(int first,int last,int count,int y)
        {
            if(count<2 || last-first>180) return;
            // Digits in a line bounce independently by several pixels.
            var next=Rectangle.FromLTRB(first,y,last,y+1);
            for(int i=runs.Count-1;i>=0;i--)
            {
                var prior=runs[i];
                if(y-prior.Top>12 || prior.Left>next.Right+26 || prior.Right<next.Left-26) continue;
                next=Rectangle.Union(prior,next);
                runs.RemoveAt(i);
            }
            runs.Add(next);
        }
    }
}
