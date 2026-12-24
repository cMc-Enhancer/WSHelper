using System;
using System.Collections.Generic;
using System.Drawing;

namespace WSHelper
{
    // The name under the job in the status bar uses the same glyphs as the
    // character's nameplate. Match stroke/background pairs, not the RGB of
    // a particular title, outfit, font colour or language.
    internal sealed unsafe class PlayerName
    {
        private const int Width=122, Height=14;
        private readonly byte[] hud=new byte[Width*Height], sample=new byte[Width*Height];
        private readonly int[] colors=new int[Width*Height];
        private struct Edge
        {
            public int Ink,Paper;
            public Edge(int ink,int paper) {Ink=ink;Paper=paper;}
        }
        private Edge[] edges;
        private int row, half,first,last,mid;
        private int tint,polarity,pass;
        private readonly PlateHint hint=new PlateHint();
        private static int Light(int p) {return ((p&255)+((p>>8)&255)*2+((p>>16)&255))>>2;}

        public bool Read(int* p,int stride,int height,out bool changed)
        {
            changed=false;
            int* bottom=p+(height-1)*stride;
            // LV, HP, MP, and the vertical partition beside the name.
            // No anchors on loading, character selection, or login screens.
            if(Light(bottom[12-17*stride])<145 || Light(bottom[220-27*stride])<155 ||
               Light(bottom[329-27*stride])<155 || Light(bottom[210-11*stride])<85 ||
               Light(bottom[211-11*stride])>100) return false;

            int left=Width,right=-1,ink=0,diff=0;
            for(int y=0;y<Height;y++)
            {
                int* src=bottom+(y-16)*stride+85;
                for(int x=0;x<Width;x++)
                {
                    int v=Light(src[x]),i=y*Width+x;
                    sample[i]=(byte)v;
                    if(v>158)
                    {
                        if(x<left) left=x;
                        if(x>right) right=x;
                        ink++;
                    }
                    if(Math.Abs(v-hud[i])>64) diff++;
                }
            }
            if(ink<15 || right-left<4 || ink>(right-left+1)*9 || left>7) return false;
            if(edges!=null && row==stride && diff<=Math.Max(5,ink/10)) return true;

            changed=true;
            edges=null;
            polarity=pass=0;
            row=stride;
            first=left;last=right;mid=(left+right+1)/2;
            half=Math.Max(mid-left,right-mid);
            var pairs=new List<Edge>();
            for(int x=Math.Max(1,left);x<=Math.Min(Width-2,right);x++)
                for(int y=1;y<Height-1;y++)
                {
                    int v=sample[y*Width+x];
                    if(v<185) continue;
                    int a=(y-7)*stride+x-mid;
                    for(int k=0;k<4;k++)
                    {
                        int dx=k<2?1-2*k:0, dy=k<2?0:5-2*k;
                        for(int d=1;d<=2;d++)
                        {
                            int xx=x+dx*d,yy=y+dy*d;
                            if(xx<0 || xx>=Width || yy<0 || yy>=Height) break;
                            int u=sample[yy*Width+xx];
                            if(u>118 || v-u<96) continue;
                            pairs.Add(new Edge(a,a+(dx+dy*stride)*d));
                            break;
                        }
                    }
                }
            if(pairs.Count<24) return false;
            // Spread the inexpensive early tests over the full word.
            edges=new Edge[Math.Min(192,pairs.Count)];
            int step=(int)(pairs.Count*.618034);
            while(Gcd(step,pairs.Count)!=1) step++;
            int pos=pairs.Count/2;
            for(int i=0;i<edges.Length;i++)
            {
                edges[i]=pairs[pos];
                pos=(pos+step)%pairs.Count;
            }
            Array.Copy(sample,hud,sample.Length);
            return true;
        }

        private static int Gcd(int a,int b)
        {
            while(b!=0) {int t=a%b; a=b;b=t;}
            return a;
        }

        private static int MaxAbs(int r,int g,int b)
        {
            return Math.Max(Math.Abs(r),Math.Max(Math.Abs(g),Math.Abs(b)));
        }

        private static int Clip(int v) {return v>21?21:v< -21?-21:v;}

        // Clip each pair before averaging so one bright skill effect cannot
        // outweigh an entire word. A pale nameplate can carry dark letters.
        private static int Score(int* center,Edge* list,int length,int floor)
        {
            int r=0,g=0,b=0;
            for(int i=0;i<length;i++)
            {
                int a=center[list[i].Ink],c=center[list[i].Paper];
                r+=Clip(((a>>16)&255)-((c>>16)&255));
                g+=Clip(((a>>8)&255)-((c>>8)&255));
                b+=Clip((a&255)-(c&255));
                if(i==11 && MaxAbs(r,g,b)<72) return 0;
                if(i==35 && MaxAbs(r,g,b)<floor*6) return 0;
            }
            int strongest=Math.Abs(r)>Math.Abs(g)?r:g;
            if(Math.Abs(b)>Math.Abs(strongest)) strongest=b;
            return 100*strongest/(length*21);
        }

        private bool PanelText(int* center,int x,int w)
        {
            // The player's highlighted row in the damage table extends well
            // past the text, across the adjacent numeric column.
            if(x+112<w)
            {
                int band=0;
                for(int j=50;j<=112;j+=3)
                {
                    int v=center[j],l=Light(v);
                    if((v&255)-((v>>16)&255)>15 && l>80 &&
                       Light(center[j-10*row])>l+15 && Light(center[j+10*row])>l+15) band++;
                }
                if(band>=8) return true;
            }
            // The party list repeats the player's exact name next to a
            // 66 px framed HP bar, even when the list is moved over the map.
            for(int d=40;d<=90;d++)
            {
                int sx=d-half;
                if(x+sx+66>=w) break;
                int* p=center+sx;
                if(Light(p[-5*row])<140 && Light(p[-6*row])<140) continue;
                for(int dy=-7;dy<=-3;dy++)
                {
                    int* a=p+dy*row;
                    int valid=0;
                    for(int j=3;j<63;j+=9)
                        if(Light(a[j])>155 && Light(a[j+8*row])>155 &&
                           Light(a[j+row])+40<Light(a[j]) && Light(a[j+7*row])+40<Light(a[j+8*row])) valid++;
                    if(valid>=6) return true;
                }
            }
            return false;
        }

        private bool PlateEdge(int* p,int sign)
        {
            // Reject unframed text in chat and damage rankings. A tag has
            // a horizontal transition just above and below the glyphs.
            int sides=0;
            for(int side=-1;side<=1;side+=2)
                for(int j=6;j<=12;j++)
                {
                    int strong=0;
                    int* a=p+side*j*row;
                    for(int i=-half;i<=half;i+=2)
                        if(Math.Abs(Light(a[i])-Light(a[i+side*row]))>=18) strong++;
                    if(strong*100>=(half+1)*(sign<0?58:46)) {sides++;break;}
                }
            return sides==2;
        }

        private static int InkColor(int* p,Edge* list,int n,int sign)
        {
            int r=0,g=0,b=0,count=0;
            for(int i=0;i<n;i++)
            {
                int c=p[list[i].Ink],d=p[list[i].Paper];
                int dr=((c>>16)&255)-((d>>16)&255),dg=((c>>8)&255)-((d>>8)&255),db=(c&255)-(d&255);
                if(sign>0 ? Math.Max(dr,Math.Max(dg,db))<12 : Math.Min(dr,Math.Min(dg,db))> -12) continue;
                r+=(c>>16)&255;g+=(c>>8)&255;b+=c&255;
                count++;
            }
            return count==0?0:(r/count<<16)|(g/count<<8)|(b/count);
        }

        private bool Compatible(int c)
        {
            int dr=(c>>16)-(tint>>16),dg=((c>>8)&255)-((tint>>8)&255),db=(c&255)-(tint&255);
            return MaxAbs(dr,dg,db)<86 && MaxAbs(dr-dg,dg-db,db-dr)<61;
        }

        // Native text has a solid ink colour, even on a decorated plate.
        // Compare *extra* strokes only. A rope can hide a correct letter,
        // while a teammate with the same prefix can add letters or strokes.
        private bool ExtraLetters(int* p)
        {
            int count=0;
            for(int y=0;y<Height;y++)
                for(int x=first;x<=last;x++)
                    if(hud[y*Width+x]>=250) colors[count++]=p[(y-7)*row+x-mid]&0xffffff;
            if(count<5) return false;
            Array.Sort(colors,0,count);
            int best=0,color=0;
            for(int i=0;i<count;)
            {
                int j=i+1;
                while(j<count && colors[j]==colors[i]) j++;
                if(j-i>best) {best=j-i;color=colors[i];}
                i=j;
            }
            if(best<5 || best*3<count) return false;
            int extra=0;
            for(int x=first;x<=last;x++)
                for(int y=0;y<Height;y++)
                    if(hud[y*Width+x]<92 && (p[(y-7)*row+x-mid]&0xffffff)==color && ++extra>=4)
                        return true;
            for(int side=-1;side<=1;side+=2)
            {
                int n=0,columns=0;
                for(int j=1;j<=5;j++)
                {
                    int off=(side<0?first:last)-mid+j*side;
                    int pixels=0;
                    for(int y=-6;y<=5;y++) if((p[y*row+off]&0xffffff)==color) pixels++;
                    if(pixels>0 && pixels<11) {n+=pixels;columns++;}
                }
                if(n>=6 && columns>=2) return true;
            }
            return false;
        }

        public Point Refine(int* p,int w,int h,Point projection)
        {
            return hint.Refine(p,row,w,h,projection);
        }

        public Point? Locate(int* pixels,int w,int h,Rectangle range,int threshold,out int best)
        {
            best=0;
            if(edges==null) return null;
            range.Intersect(Rectangle.FromLTRB(half+5,25,w-half-5,h-68-13));
            if(range.IsEmpty) return null;
            Point found=Point.Empty;
            int second=0,chosen=0,color=0;
            bool local=threshold<56 && polarity!=0;
            // After a miss, try a different colour channel, then a different
            // set of strokes. One blocked edge or a low contrast colour
            // cannot permanently prevent acquisition. Score still uses RGB.
            int channel=16-8*(pass%3),offset=7*(pass/3);
            fixed(Edge* list=edges)
            {
                for(int y=range.Top;y<range.Bottom;y++)
                {
                    int* p=pixels+y*row+range.Left;
                    for(int x=range.Left;x<range.Right;x++,p++)
                    {
                        // Cheap signed contrast sieve before the RGB check.
                        if(!local)
                        {
                            int votes=0;
                            for(int k=0;k<7;k++)
                            {
                                int a=p[list[offset+k].Ink],b=p[list[offset+k].Paper];
                                int d=((a>>channel)&255)-((b>>channel)&255);
                                votes+=d>10?1:d< -10?-1:0;
                                if(k==2 && votes==0) break;
                            }
                            if(votes<4 && votes> -4) continue;
                        }
                        else
                        {
                            int a=p[list[0].Ink],b=p[list[0].Paper];
                            if(MaxAbs((a&255)-(b&255),((a>>8)&255)-((b>>8)&255),
                                ((a>>16)&255)-((b>>16)&255))<8 && p[list[1].Ink]==p[list[1].Paper]) continue;
                        }
                        int signed=Score(p,list,edges.Length,threshold);
                        int value=Math.Abs(signed);
                        if(value<threshold || value<=second) continue;
                        if(local && Math.Sign(signed)!=polarity) continue;
                        if(PanelText(p,x,w)) continue;
                        bool border=PlateEdge(p,signed);
                        int ink=InkColor(p,list,edges.Length,signed);
                        if(local && !Compatible(ink)) continue;
                        if(!border && (signed<0 || (!local && (value<74 || (x<570 && y>h-180))))) continue;
                        if(ExtraLetters(p)) continue;
                        if(Math.Abs(x-found.X)>8 || Math.Abs(y-found.Y)>5)
                            second=Math.Max(second,Math.Min(value,best));
                        if(value>best) {best=value;found=new Point(x,y);chosen=Math.Sign(signed);color=ink;}
                    }
                }
            }
            if(best<threshold || (second>0 && best-second<7))
            {
                if(!local) pass=(pass+1)%9;
                return null;
            }
            if(!local || best>=74) {polarity=chosen;tint=color;}
            if(!local || best>=65) hint.Learn(pixels+found.Y*row+found.X,row,half);
            return found;
        }
    }
}
