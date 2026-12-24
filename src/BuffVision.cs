using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace WSHelper
{
    // A single 32 px status tile. Keep its local colors so it can be selected
    // and drawn without depending on the current order of the icons.
    internal sealed class BuffIcon
    {
        public const int Side=32;
        public readonly int[] Pixels;
        private readonly sbyte[] edges;
        private readonly short[] shape;
        private readonly double norm;
        private readonly short[] tint;
        private readonly double tintNorm;
        private bool classified;
        private SkillInfo skill;
        public SkillInfo Skill
        {
            get
            {
                if(!classified) {skill=SkillCatalog.Identify(this);classified=true;}
                return skill;
            }
        }
        public readonly int Seconds;
        public readonly int Minutes;
        public readonly bool Crisp;
        public string Remaining
        {
            get {return Seconds>=0 ? Seconds+" 秒" : Minutes>0 ? Minutes+" 分" : "已生效";}
        }

        private static readonly ulong[] yellow=Codes(
            "1E333333333333331E 181C1E1A1818181818 1E333030181C06033F 1E33301C303030331E 181C1C1A1A193F1818 "+
            "3E06031F333030331E 1C32031F333333331E 3F30181C0C0C060606 1E3333331E3333331E 1E333333333E30130E");
        private static readonly ulong[] white=Codes(
            "1E212121212121211E 080C0A08080808083E 1E212020100804023F 1E2120201C2020211E 10181412113F101010 "+
            "3F01011F202020211E 1C02011F212121211E 3F2010080804040404 1E2121211E2121211E 1E2121213E2020211E");
        // StatusBar.img / number uses a second 5x7 face along the bottom.
        private static readonly ulong[] small=Codes(
            "0E11111111110E 04060404040404 0E11100804021F 0E11100C10110E 080C0A091F0808 "+
            "1F01010E10110E 0E11010F11110E 1F101010080404 0E11110E11110E 0E11111E10110E");

        private static ulong[] Codes(string masks)
        {
            return Array.ConvertAll(masks.Split(' '),s=>{
                ulong code=0;
                for(int j=0;j<s.Length;j+=2) code=(code<<6)|byte.Parse(s.Substring(j,2),NumberStyles.HexNumber);
                return code;
            });
        }

        private int Digit(int x,int y,bool seconds)
        {
            ulong bits=0;
            for(int j=0;j<9;j++)
            {
                int row=0;
                for(int i=0;i<6;i++)
                {
                    int p=Pixels[(y+j)*32+x+i];
                    int r=(p>>16)&255,g=(p>>8)&255,b=p&255;
                    if(seconds ? r>115 && (g<45 || g>110) && b<55 : r>246 && g>246 && b>246)
                        row|=1<<i;
                }
                bits=(bits<<6)|(uint)row;
            }
            int digit=-1,errors=seconds?5:4;
            for(int i=0;i<10;i++)
            {
                ulong diff=bits^(seconds?yellow:white)[i];
                int count=0;
                while(diff!=0 && count<errors) {diff&=diff-1;count++;}
                if(count<errors) {errors=count;digit=i;}
            }
            return digit;
        }

        private static bool Colored(int p,bool minutes)
        {
            int r=(p>>16)&255,g=(p>>8)&255,b=p&255;
            return minutes ? g>=143 && g-r>=17 && g-b>=32 :
                r>=150 && r>=g-10 && r-b>=48 && (g>100 || r-g>65);
        }
        private int SmallDigit(int x,bool minutes)
        {
            ulong bits=0;
            for(int y=21;y<28;y++)
            {
                int row=0;
                for(int i=0;i<5;i++)
                    if(Colored(Pixels[y*32+x+i],minutes)) row|=1<<i;
                bits=(bits<<6)|(uint)row;
            }
            int best=-1,errors=3;
            for(int i=0;i<10;i++)
            {
                ulong diff=bits^small[i];
                int count=0;
                while(diff!=0 && count<=errors) {diff&=diff-1;count++;}
                if(count==errors) best=-1;
                if(count<errors) {best=i;errors=count;}
            }
            return best;
        }

        private int BottomNumber(bool minutes)
        {
            int ink=0,outer=0;
            for(int y=21;y<28;y++)
                for(int x=10;x<=20;x++)
                    if(Colored(Pixels[y*32+x],minutes))
                    {
                        ink++;
                        if(x<13 || x>17) outer++;
                    }
            if(ink<7) return -1;
            if(outer<=2) return SmallDigit(13,minutes);
            int first=SmallDigit(10,minutes),last=SmallDigit(16,minutes);
            if(first<1 || last<0 || first*10+last>60) return -1;
            return first*10+last;
        }

        public BuffIcon(int[] pixels)
        {
            Pixels=pixels;
            Seconds=Minutes=-1;
            int outline=0;
            for(int i=7;i<25;i++) if((pixels[320+i]&0xffffff)==0) outline++;
            if(outline>=4)
            {
                int tens=Digit(9,11,true),ones=Digit(16,11,true);
                if(tens>=0 && ones>=0 && tens*10+ones<=60) Seconds=tens*10+ones;
                else Seconds=Digit(13,11,true);
            }
            if(Seconds<0)
            {
                int first=Digit(3,20,false),last=Digit(10,20,false);
                if(first>=0) Minutes=last<0?first:first*10+last;
            }
            if(Seconds<0 && Minutes<0)
            {
                Minutes=BottomNumber(true);
                if(Minutes<0) Seconds=BottomNumber(false);
            }
            // Compare local contrast signs outside both numeral boxes. The
            // radial dark timer mask changes intensity but preserves most edges.
            var values=new List<sbyte>(700);
            int identical=0;
            for(int y=2;y<=29;y++)
                for(int x=2;x<=29;x++)
                {
                    if(y<29 && pixels[y*32+x]==pixels[(y+1)*32+x]) identical++;
                    if (InDigits(x,y)) continue;
                    int index=y*32+x;
                    if(x<29 && !InDigits(x+1,y)) values.Add(Edge(pixels[index],pixels[index+1]));
                    if(y<29 && !InDigits(x,y+1)) values.Add(Edge(pixels[index],pixels[index+32]));
                }
            edges=values.ToArray();
            Crisp=identical>=160;
            // A second descriptor uses wider gradients. These survive the
            // dimmed radial countdown, greyscale icons and video resampling.
            shape=new short[Pairs.Length/2];
            long energy=0;
            for(int n=0;n<shape.Length;n++)
            {
                int d=Light(pixels[Pairs[n*2]])-Light(pixels[Pairs[n*2+1]]);
                shape[n]=(short)d;
                energy+=d*d;
            }
            norm=Math.Sqrt(energy);
            tint=new short[Samples.Length*2];energy=0;
            for(int n=0;n<Samples.Length;n++)
            {
                int p=pixels[Samples[n]],green=(p>>8)&255;
                int u=((p>>16)&255)-green,v=(p&255)-green;
                tint[2*n]=(short)u;tint[2*n+1]=(short)v;
                energy+=u*u+v*v;
            }
            tintNorm=Math.Sqrt(energy);
        }

        private static readonly int[] Pairs,Samples;
        static BuffIcon()
        {
            var pairs=new List<int>();var samples=new List<int>();
            for(int y=2;y<30;y++) for(int x=2;x<30;x++)
            {
                if(!Detail(x,y)) continue;
                int a=y*32+x;
                samples.Add(a);
                foreach(Point step in new[]{new Point(2,0),new Point(0,2),new Point(3,3),new Point(3,-3)})
                {
                    int u=x+step.X,v=y+step.Y;
                    if(!Detail(u,v)) continue;
                    pairs.Add(a);pairs.Add(v*32+u);
                }
            }
            Pairs=pairs.ToArray();Samples=samples.ToArray();
        }
        private static bool Detail(int x,int y)
        {
            return x>=2 && x<=29 && y>=2 && y<=29 && !(y>=9 && y<=21 && x>=7 && x<=24)
                && !(y>=18 && x<=21);
        }
        internal static int Light(int p) {return (((p>>16)&255)+2*((p>>8)&255)+(p&255))>>2;}
        // A small separable [1,4,1] filter approximates loss of fine lines
        // under resampling. Used for a second check of close candidates.
        public BuffIcon SoftReference()
        {
            var output=new int[Pixels.Length];
            for(int y=1;y<31;y++) for(int x=1;x<31;x++)
            {
                int value=0;
                for(int v=-1;v<=1;v++)
                {
                    int p=(y+v)*32+x;
                    value+=(v==0?4:1)*(Light(Pixels[p-1])+4*Light(Pixels[p])+Light(Pixels[p+1]));
                }
                output[y*32+x]=((value+18)/36)*0x10101;
            }
            return new BuffIcon(output);
        }
        public static BuffIcon FromBitmap(Bitmap bitmap)
        {
            int[] pixels=new int[1024];
            for(int i=0;i<1024;i++) pixels[i]=bitmap.GetPixel(i%32,i/32).ToArgb();
            return new BuffIcon(pixels);
        }
        public double Match(BuffIcon other)
        {
            if(norm<120 || other.norm<120) return 0;
            int dot=0;
            for(int i=0;i<shape.Length;i++) dot+=shape[i]*other.shape[i];
            double score=dot/(norm*other.norm);
            if(score<.68 || tintNorm<180 || other.tintNorm<180) return score;
            dot=0;
            for(int i=0;i<tint.Length;i++) dot+=tint[i]*other.tint[i];
            return .88*score+.12*dot/(tintNorm*other.tintNorm);
        }

        // On a native tile the countdown is effectively two gains applied to
        // one picture. A moving radial edge can spoil the gradient score of
        // a pale icon. Check the two dominant gains without guessing the angle.
        public double MaskAgreement(BuffIcon reference)
        {
            int[] votes=new int[40];
            int eligible=0;
            foreach(int i in Samples)
            {
                int p=Pixels[i],q=reference.Pixels[i];
                int a=Light(p),b=Light(q);
                if(b<36 && a<36) continue;
                eligible++;
                if(b<36) continue;
                // Darkening neutral artwork cannot create saturated color.
                if(Math.Abs(((q>>16)&255)-(q&255))<10 && Math.Abs(((p>>16)&255)-(p&255))>32) continue;
                int ratio=(a*32+b/2)/b;
                if(ratio>=6 && ratio<=36) votes[ratio]++;
            }
            if(eligible<100) return 0;
            int matched=0;
            for(int n=0;n<2;n++)
            {
                int best=0,at=0;
                for(int i=5;i<=35;i++)
                {
                    int v=votes[i]+votes[i+1]+votes[i+2];
                    if(v>best){best=v;at=i;}
                }
                matched+=best;
                votes[at]=votes[at+1]=votes[at+2]=0;
            }
            return matched/(double)eligible;
        }

        // Sparse, signed contrasts for a borderless cooldown candidate.
        // The full tile is compared only after this inexpensive prefilter.
        private volatile int[] probes;
        public bool MayMatch(byte[] strip,int start,int stride)
        {
            var test=probes;
            if(test==null)
            {
                var locations=new List<int>(72);
                for(int i=0;i<shape.Length && locations.Count<72;i+=1)
                {
                    int q=(i*227)%shape.Length;
                    if(Math.Abs((int)shape[q])<52) continue;
                    int a=Pairs[q*2],b=Pairs[q*2+1];
                    if(shape[q]<0){int t=a;a=b;b=t;}
                    locations.Add(a/Side*stride+a%Side);
                    locations.Add(b/Side*stride+b%Side);
                }
                probes=test=locations.ToArray();
            }
            int count=test.Length/2,need=(count*6+9)/10;
            if(count<12) return false;
            for(int i=0;i<count;i++)
            {
                int delta=strip[start+test[2*i]]-strip[start+test[2*i+1]];
                if(delta>8 && --need==0) return true;
                if(need>count-i-1) return false;
            }
            return false;
        }

        private static bool InDigits(int x,int y)
        {
            return y>=10 && y<=20 && x>=8 && x<=22 || y>=19 && x<=17;
        }

        private static sbyte Edge(int a,int b)
        {
            int d=((a>>16)&255)+2*((a>>8)&255)+(a&255)-((b>>16)&255)-2*((b>>8)&255)-(b&255);
            return (sbyte)(d>60?1:d< -60?-1:0);
        }

        public double Similarity(BuffIcon other)
        {
            int aligned=0,both=0,one=0;
            for(int i=0;i<edges.Length;i++)
            {
                int a=edges[i],b=other.edges[i];
                if(a!=0 && b!=0){both++;aligned+=a*b;}
                else if(a!=b)one++;
            }
            return both<22 ? 0 : aligned/(both+one*0.45);
        }

        public Bitmap Image()
        {
            var b=new Bitmap(32,32,PixelFormat.Format32bppRgb);
            var bits=b.LockBits(new Rectangle(0,0,32,32),ImageLockMode.WriteOnly,b.PixelFormat);
            try { Marshal.Copy(Pixels,0,bits.Scan0,1024); }
            finally {b.UnlockBits(bits);}
            return b;
        }
    }

    internal sealed class StatusFrame
    {
        public bool CheckedCooldowns=true;
        public readonly List<BuffIcon> Buffs=new List<BuffIcon>();
        public readonly List<BuffIcon> Cooldowns=new List<BuffIcon>();
    }

    internal static class BuffVision
    {
        [ThreadStatic] private static int[] scratch;
        [ThreadStatic] private static byte[] luminance;
        public const int Slots=16;
        private const int Start=20,End=124,Right=3,Width=Slots*32+Right;
        public static Rectangle Area(Size client)
        {
            return new Rectangle(client.Width-Width,Start,Width,End-Start);
        }

        // The same LV, HP, MP and name separator as the player locator.
        // A black loading screen must not be interpreted as "all ready".
        public static bool InGame(Bitmap image)
        {
            int h=image.Height;
            return image.Width>=330 && h>=28 && BuffIcon.Light(image.GetPixel(12,h-18).ToArgb())>=145 &&
                BuffIcon.Light(image.GetPixel(220,h-28).ToArgb())>=155 &&
                BuffIcon.Light(image.GetPixel(329,h-28).ToArgb())>=155 &&
                BuffIcon.Light(image.GetPixel(210,h-12).ToArgb())>=85 &&
                BuffIcon.Light(image.GetPixel(211,h-12).ToArgb())<=100;
        }
        public static StatusFrame Capture(Bitmap image)
        {
            return Capture(image,true);
        }

        public static StatusFrame Capture(Bitmap image,bool cooldowns)
        {
            return InGame(image)?Read(image,Area(image.Size),cooldowns):null;
        }
        public static StatusFrame Read(Bitmap image,Rectangle area,bool cooldowns=true)
        {
            if(area.Width!=Width || area.Height!=End-Start) throw new ArgumentException("状态栏尺寸错误");
            var data=image.LockBits(area,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            int[] pixels=scratch??(scratch=new int[area.Width*area.Height]);
            try
            {
                for(int y=0;y<area.Height;y++)
                    Marshal.Copy(data.Scan0+y*data.Stride,pixels,y*area.Width,area.Width);
            }
            finally {image.UnlockBits(data);}
            int light=0;
            for(int i=0;i<pixels.Length;i+=11)
                if(BuffIcon.Light(pixels[i])>14 && ++light>=32) break;
            if(light<32) return null;
            var frame=new StatusFrame{CheckedCooldowns=cooldowns};
            int first=ReadRow(pixels,21,25,frame.Buffs);
            if(!cooldowns) return frame;
            // The second row may have different spacing, or be the only
            // visible row. Check only supported skills, never top-row timers.
            int lower=first<0?52:first+31;
            var tone=luminance??(luminance=new byte[pixels.Length]);
            for(int i=(lower-Start)*Width;i<pixels.Length;i++) tone[i]=(byte)BuffIcon.Light(pixels[i]);
            foreach(var skill in SkillCatalog.Cooldowns)
            {
                var extra=FindCooldown(pixels,tone,lower,skill);
                if(extra!=null) frame.Cooldowns.Add(extra);
            }
            return frame;
        }

        private static BuffIcon FindCooldown(int[] pixels,byte[] tone,int lower,SkillInfo skill)
        {
            // Compare at full pixel precision. This also tolerates a gap
            // between tiles and a slightly different margin on the right.
            double best=.68;
            BuffIcon found=null;
            for(int y=lower;y<=End-32;y++)
            {
                int left=(y-Start)*Width;
                for(int start=left+Width-32;start>=left;start--)
                {
                    if(!skill.Reference.MayMatch(tone,start,Width)) continue;
                    var candidate=Tile(pixels,start);
                    double value=skill.Reference.Match(candidate);
                    if(value<=best || candidate.Skill!=skill) continue;
                    best=value;found=candidate;
                    if(best>=.88) return candidate;
                }
            }
            return found;
        }
        private static int Border(int[] pixels,int start)
        {
            int dark=0,inside=0,edge=0,contrast=0,native=0;
            for(int n=3;n<=28;n++)
            {
                int a=start+n,b=start+n*Width;
                Accumulate(pixels,a,a+2*Width,ref dark,ref inside,ref edge,ref contrast,ref native);
                Accumulate(pixels,a+31*Width,a+29*Width,ref dark,ref inside,ref edge,ref contrast,ref native);
                Accumulate(pixels,b,b+2,ref dark,ref inside,ref edge,ref contrast,ref native);
                Accumulate(pixels,b+31,b+29,ref dark,ref inside,ref edge,ref contrast,ref native);
            }
            // Translucent frames on bright maps may have no near-black
            // outline. In that case insist on a strong inward transition.
            if(inside<104*34) return -1;
            if(native>=95 && contrast>34) return 30000+native*150+contrast;
            if(contrast<68 || inside-edge<104*33) return -1;
            return (inside-edge)/4+dark*9+contrast*19;
        }

        private static void Accumulate(int[] p,int a,int b,ref int dark,ref int inside,ref int edge,ref int contrast,ref int native)
        {
            int e=BuffIcon.Light(p[a]),v=BuffIcon.Light(p[b]);
            if(e<45) dark++;
            if(e>0 && e<17) native++;
            if(v-e>12) contrast++;
            edge+=e;inside+=v;
        }

        private static BuffIcon Tile(int[] pixels,int start)
        {
            int[] tile=new int[1024];
            for(int y=0;y<32;y++) Array.Copy(pixels,start+y*Width,tile,y*32,32);
            return new BuffIcon(tile);
        }

        private static int ReadRow(int[] pixels,int min,int max,List<BuffIcon> items)
        {
            // Anchor on the rightmost tile. Inspect the next tile as well
            // when a tooltip or the cursor partly covers the first one.
            int line=-1,best=-1;
            for(int y=min;y<=max;y++)
            {
                int end=(y-Start+1)*Width-Right;
                int a=Border(pixels,end-32),b=Border(pixels,end-64);
                int score=Math.Max(a,b)+Math.Max(0,Math.Min(a,b))/2;
                if(score>best){best=score;line=y;}
            }
            if(line<0) return -1;
            int stop=0;
            for(int s=0;s<Slots && stop<2;s++)
            {
                int offset=(line-Start+1)*Width-Right-(s+1)*32;
                bool framed=Border(pixels,offset)>=0;
                var tile=Tile(pixels,offset);
                // A bright hit can wash out a single frame. Only recover a
                // borderless tile on an anchored row with a timer AND a known
                // illustration. Never add an unframed patch of scenery.
                if(!framed)
                {
                    if((tile.Minutes>0 || tile.Seconds>=0) && tile.Skill!=null)
                    {
                        items.Add(tile);stop=0;
                    }
                    else stop++;
                    continue;
                }
                // Empty dark scenery can have four dark edges. Require an
                // actual framed tile, or a strong match against a known icon.
                int solid=0;
                for(int n=3;n<=28;n++)
                {
                    if(BuffIcon.Light(tile.Pixels[n])<40) solid++;
                    if(BuffIcon.Light(tile.Pixels[n+992])<40) solid++;
                    if(BuffIcon.Light(tile.Pixels[n*32])<40) solid++;
                    if(BuffIcon.Light(tile.Pixels[n*32+31])<40) solid++;
                }
                if(solid<86 && tile.Skill==null) {stop++;continue;}
                items.Add(tile);
                stop=0;
            }
            return items.Count==0?-1:line;
        }
    }
}
