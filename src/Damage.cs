using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace WSHelper
{
    internal sealed class Damage
    {
        public readonly List<Point> Bars = new List<Point>();

        private static bool White(int pixel)
        {
            return (pixel & 255)>=220 && (pixel & 0xff00)>=0xdc00 && (pixel & 0xff0000)>=0xdc0000;
        }

        private static bool Green(int pixel)
        {
            int green=(pixel>>8)&255;
            return green>=112 && green-(pixel&255)>=50 && green-((pixel>>16)&255)>=40;
        }

        private static bool Dark(int pixel)
        {
            return (pixel & 0x808080)==0;
        }

        // The WingsMS bar is 52 x 10: black outside, white inside, black inset,
        // then three green rows above a red shadow. Skill effects may cover a
        // portion of either edge, so sample both borders and allow interruptions.
        private const int Width=52, Height=10;
        private static unsafe bool IsBar(int* top,int stride)
        {
            int* bottom=top+7*stride;
            int borders=0;
            for(int x=2;x<=48;x+=2)
            {
                if(White(top[x]) && Dark(top[x-stride])) borders++;
                if(White(bottom[x]) && Dark(bottom[x+stride])) borders++;
            }
            if (borders<32) return false;
            int rows=0;
            for(int y=2;y<=4;y++)
            {
                int* line=top+y*stride;
                int filled=0,empty=0,first=Width;
                for(int x=2;x<=47;x++)
                {
                    if(Green(line[x])) {if(filled==0) first=x;filled++;}
                    else if(Dark(line[x])) empty++;
                }
                if(first<=5 && filled+empty>=36 && ++rows>=2) return true;
            }
            return false;
        }

        public unsafe void Scan(Bitmap image, int excludeBottom=0)
        {
            Bars.Clear();
            var bits=image.LockBits(new Rectangle(0,0,image.Width,image.Height-excludeBottom),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                int stride=bits.Stride/4;
                int w=bits.Width,h=bits.Height;
                for(int y=1;y<=h-Height+1;y++)
                {
                    int* row=(int*)bits.Scan0+y*stride;
                    // Anchor a partly obscured white edge by either end. Tracking
                    // uses the outline and is independent of current HP.
                    for(int x=1;x<w-1;x+=12)
                    {
                        if(!White(row[x]) || !Dark(row[x-stride])) continue;
                        int left=x,right=x+1;
                        while(left>0 && x-left<52 && White(row[left-1])) left--;
                        while(right<w && right-left<53 && White(row[right])) right++;
                        x=right-1;
                        if(right-left<13 || right-left>51) continue;
                        int start=left;
                        if (start<1 || start>w-51 || !IsBar(row+start,stride))
                        {
                            start=right-50;
                            if(start==left || start<1 || start>w-51 || !IsBar(row+start,stride)) continue;
                        }
                        Bars.Add(new Point(start+25,y));
                        x=start+49;
                    }
                }
            }
            finally {image.UnlockBits(bits);}
        }
    }
}
