using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace WSHelper
{
    // Synthetic status areas, produced without any live screen capture.
    internal static class StatusSamples
    {
        private static readonly int[][] Numbers={
            new[]{14,17,17,17,17,17,14},new[]{4,6,4,4,4,4,4},new[]{14,17,16,8,4,2,31},
            new[]{14,17,16,12,16,17,14},new[]{8,12,10,9,31,8,8},new[]{31,1,1,14,16,17,14},
            new[]{14,17,1,15,17,17,14},new[]{31,16,16,16,8,4,4},new[]{14,17,17,14,17,17,14},
            new[]{14,17,17,30,16,17,14}
        };
        public static Bitmap Window(int w,int h)
        {
            var b=new Bitmap(w,h,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b)) g.Clear(Color.FromArgb(104,98,157));
            b.SetPixel(12,h-18,Color.White);b.SetPixel(220,h-28,Color.White);
            b.SetPixel(329,h-28,Color.White);b.SetPixel(210,h-12,Color.White);
            b.SetPixel(211,h-12,Color.Black);
            return b;
        }

        public static void Add(Bitmap b,string id,int slot,int top,int time,bool minutes=false,
            bool border=true,bool grey=true,int phase=9,bool red=false,int offset=0)
        {
            int left=b.Width-3-32*(slot+1)+offset;
            var reference=SkillCatalog.Get(id).Reference;
            for(int y=0;y<32;y++) for(int x=0;x<32;x++)
            {
                int c=reference.Pixels[y*32+x];
                double t=(Math.Atan2(x-15.5,15.5-y)/(2*Math.PI)+1)%1;
                int strength=t*16<phase?50:95;
                int v=BuffIcon.Light(c)*strength/100;
                Color color=grey?Color.FromArgb(v,v,v):Color.FromArgb(
                    ((c>>16)&255)*strength/100,((c>>8)&255)*strength/100,(c&255)*strength/100);
                if(x==0||y==0||x==31||y==31) color=border?Color.FromArgb(6,7,6):Color.FromArgb(190,196,207);
                b.SetPixel(left+x,top+y,color);
            }
            if(time<0) return;
            string text=time.ToString();
            int start=left+(text.Length==1?13:10);
            Color ink=minutes?Color.FromArgb(112,230,72):red?Color.FromArgb(253,25,20):Color.FromArgb(253,212,40);
            using(var g=Graphics.FromImage(b)) g.FillRectangle(Brushes.Black,left+9,top+20,13,9);
            for(int i=0;i<text.Length;i++)
                for(int y=0;y<7;y++) for(int x=0;x<5;x++)
                    if((Numbers[text[i]-'0'][y]&(1<<x))!=0) b.SetPixel(start+6*i+x,top+21+y,ink);
        }
    }
}
