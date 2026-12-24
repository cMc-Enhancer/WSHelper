using System;
using System.Drawing.Imaging;

namespace WSHelper
{
    // Recover strokes whose pixels no longer share one flat gray. Work on
    // the same native 192 x 104 area used for the system-message prefixes.
    internal static class GrayRecovery
    {
        private const int Width=ChatFrame.GrayWidth, Height=ChatFrame.Height;

        // Twice the median, including the two middle values for even counts.
        private static int MedianPair(int[] histogram,int count)
        {
            int first=-1, total=0;
            for(int value=0;value<histogram.Length;value++)
            {
                total+=histogram[value];
                if(first<0 && total>(count-1)/2) first=value;
                if(total>count/2) return first+value;
            }
            throw new InvalidOperationException("Empty histogram");
        }

        internal static unsafe void Read(BitmapData data, ushort[][] rows)
        {
            var luminance=new byte[Width*Height];
            var chroma=new byte[Width*Height];
            var horizontal=new ushort[Width*Height];
            for(int y=0;y<Height;y++)
            {
                int* line=(int*)((byte*)data.Scan0+y*data.Stride);
                int start=y*Width;
                for(int x=0;x<Width;x++)
                {
                    int p=line[x], b=p&255, g=(p>>8)&255, r=(p>>16)&255;
                    luminance[start+x]=(byte)((9798*r+19235*g+3735*b+16384)>>15);
                    chroma[start+x]=(byte)(Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b)));
                }
                // Separable 3x3 Gaussian (sigma 0.75), reflected borders.
                // Keep the first pass unrounded, just like the 8-bit replay filter.
                for(int x=0;x<Width;x++)
                {
                    int i=start+x;
                    int left=x==0?i+1:i-1, right=x==Width-1?i-1:i+1;
                    horizontal[i]=(ushort)(58*(luminance[left]+luminance[right])+140*luminance[i]);
                }
            }

            var tones=new int[256];
            var spreads=new int[256];
            for(int line=0;line<ChatFrame.Lines;line++)
            {
                Array.Clear(tones,0,tones.Length);
                Array.Clear(spreads,0,spreads.Length);
                int count=0,ink=0,warm=0,neutralBackground=0;
                var mask=new ushort[Width];
                var warmMask=new ushort[Width];
                for(int dy=0;dy<ChatFrame.LineHeight;dy++)
                {
                    int y=line*ChatFrame.LineHeight+dy;
                    int above=y==0?Width:-Width, below=y==Height-1?-Width:Width;
                    for(int x=0;x<Width;x++)
                    {
                        int i=y*Width+x;
                        int blurred=(58*(horizontal[i+above]+horizontal[i+below])+140*horizontal[i]+32768)>>16;
                        if(2*luminance[i]-blurred<148)
                        {
                            if(chroma[i]<30) neutralBackground++;
                            continue;
                        }
                        // Use all bright strokes for the color check, before dropping
                        // colorful pixels. Otherwise a blue line can appear neutral.
                        count++;
                        tones[luminance[i]]++;
                        spreads[chroma[i]]++;
                        int pixel=((int*)((byte*)data.Scan0+y*data.Stride))[x];
                        if(((pixel>>16)&255)-(pixel&255)>18) warm++;
                        if(chroma[i]<92) warmMask[x]|=(ushort)(1<<dy);
                        if(chroma[i]>=60) continue;
                        mask[x]|=(ushort)(1<<dy);
                        ink++;
                    }
                }
                if(count<92) continue;
                int tone=MedianPair(tones,count);
                int spread=MedianPair(spreads,count);
                if(spread<=2*32 && ink>=92 && ink<=950 && tone>=2*123 && tone<=2*218)
                    rows[line]=mask;
                // On red scenery the replay's 4:2:0 chroma bleeds into
                // thin neutral strokes. Only allow this second mask when
                // foreground AND background are tinted and tones vary.
                // Solid-colored text and cool blue announcements stay out.
                else if(count<=950 && spread<=2*65 && tone>=2*145 && tone<=2*204 &&
                    warm*3>=count*2 && neutralBackground*2<Width*ChatFrame.LineHeight-count &&
                    tones[tone/2]*5<count)
                    rows[line]=warmMask;
            }
        }
    }
}
