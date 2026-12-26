using System;
using System.Drawing;

namespace WSHelper
{
    // Client coordinates at 1280 x 720, excluding the frame and caption.
    internal static class LoginVision
    {
        internal static readonly Point Account=new Point(754,306);
        internal static readonly Point Password=new Point(754,335);
        internal static readonly Point Connect=new Point(880,312);
        internal static readonly Rectangle Panel=new Rectangle(620,278,320,128);

        static Point Origin(Bitmap frame)
        {
            return frame.Size==Panel.Size ? Panel.Location : Point.Empty;
        }

        // Only take the fast path when the unfocused field contains wood alone.
        // A mask, a highlight or an uncertain pixel triggers normal erasure.
        internal static bool BlankPassword(Bitmap frame)
        {
            var origin=Origin(frame);
            for(int x=682;x<827;x++)
            for(int y=Password.Y-8;y<=Password.Y+8;y++)
            {
                Color c=frame.GetPixel(x-origin.X,y-origin.Y);
                if(c.R<120 || c.R-c.B<65 || c.R-c.G<32) return false;
            }
            return true;
        }

        static bool Label(Bitmap frame,int x,int y,int width,int height)
        {
            int bright=0,wood=0;
            var origin=Origin(frame);
            x-=origin.X;
            y-=origin.Y;
            for(int j=y;j<y+height;j++)
            for(int i=x;i<x+width;i++)
            {
                Color c=frame.GetPixel(i,j);
                if(c.B>110 && c.G>130 && c.R>150) bright++;
                if(c.R>105 && c.R>c.G+48 && c.G>c.B+27) wood++;
            }
            int area=width*height;
            return bright>area/8 && bright<area/2 && wood>area/3;
        }

        internal static bool Matches(Bitmap frame)
        {
            return ((frame.Width==1280 && frame.Height==720) || frame.Size==Panel.Size) &&
                Label(frame,635,299,31,15) && Label(frame,635,328,31,15) &&
                Label(frame,853,298,54,26) && Label(frame,662,366,45,14);
        }

        // The diagonal light brightens the wood and anti-aliased edges, but
        // the solid strokes of the account font remain white.
        static bool Stroke(Color c)
        {
            return (c.R>=240 && c.G>=240 && c.B>=240) || (c.R<65 && c.G<65 && c.B<65);
        }
        internal static bool SameAccount(int[] reference,int[] current)
        {
            int changed=0;
            for(int i=0;i<reference.Length;i++)
                if(Stroke(Color.FromArgb(reference[i]))!=Stroke(Color.FromArgb(current[i])) && ++changed>3)
                    return false;
            return true;
        }

        // Ignore isolated texture pixels and the tall narrow caret. Keep short
        // marks such as password bullets, even near the left edge.
        internal static int Ink(Bitmap frame,Point field)
        {
            int count=0,tall=0;
            var origin=Origin(frame);
            for(int x=682;x<827;x++)
            {
                int pixels=0;
                for(int y=field.Y-8;y<=field.Y+8;y++)
                {
                    Color c=frame.GetPixel(x-origin.X,y-origin.Y);
                    if(field==Account ? Stroke(c) : c.B>140 || c.R<95) pixels++;
                }
                if(pixels>=2) count++;
                if(pixels>=12) tall++;
            }
            return count<=4 && tall>=1 ? 0 : count;
        }

        // Use the actual empty field as a reference. A mask can be much
        // darker than the surrounding wood without being near black.
        internal static int[] Sample(Bitmap frame,Point field)
        {
            var pixels=new int[145*19];
            var origin=Origin(frame);
            int i=0;
            for(int x=682;x<827;x++)
                for(int y=field.Y-9;y<=field.Y+9;y++)
                    pixels[i++]=frame.GetPixel(x-origin.X,y-origin.Y).ToArgb();
            return pixels;
        }

        internal static int ChangedColumns(int[] baseline,int[] current)
        {
            int count=0;
            for(int i=0;i<baseline.Length;i+=19)
            {
                int changes=0;
                for(int j=i;j<i+19;j++)
                {
                    Color a=Color.FromArgb(baseline[j]),b=Color.FromArgb(current[j]);
                    // An illuminated orange background is still wood, not a mask.
                    if(a.R>=120 && b.R>=120 && a.R-a.B>60 && b.R-b.B>60) continue;
                    int delta=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
                    if(delta>=85) changes++;
                }
                // Omit tall columns from the blinking insertion point.
                if(changes>=2 && changes<13) count++;
            }
            return count;
        }
    }
}
