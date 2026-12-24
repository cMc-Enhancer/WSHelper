using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;

namespace WSHelper
{
    // stdin and (optionally) stdout are raw BGRA client frames. Use the same
    // vision and drawing paths as the real-time window, with video timestamps.
    internal static class PlayerReplay
    {
        public static unsafe int Main(string[] args)
        {
            try
            {
                int step=int.Parse(args[1]),phase=int.Parse(args[2]);
                bool render=args.Length==4 && args[3]=="render";
                if(step<1 || phase<0 || phase>=step) throw new ArgumentOutOfRangeException("phase");
                var tracker=new PlayerVision();
                var clock=new Stopwatch();
                var pixels=new byte[1280*720*4];
                PlayerMark mark=null;
                using(var input=Console.OpenStandardInput())
                using(var output=render?Console.OpenStandardOutput():Stream.Null)
                using(var log=new StreamWriter(args[0]))
                fixed(byte* ptr=pixels)
                using(var bitmap=new Bitmap(1280,720,1280*4,PixelFormat.Format32bppRgb,(IntPtr)ptr))
                {
                    log.WriteLine("frame,time,source,nameX,nameY,miniX,miniY,score,ms");
                    for(int i=0;;i++)
                    {
                        int offset=0;
                        while(offset<pixels.Length)
                        {
                            int n=input.Read(pixels,offset,pixels.Length-offset);
                            if(n==0)
                            {
                                if(offset!=0 || i==0) throw new InvalidDataException("Incomplete video frame");
                                return 0;
                            }
                            offset+=n;
                        }
                        if(i%step==phase)
                        {
                            clock.Restart();
                            mark=tracker.Read(bitmap,i*1000L/60);
                            clock.Stop();
                            log.WriteLine(string.Format(CultureInfo.InvariantCulture,
                                "{0},{1:F3},{2},{3},{4},{5},{6},{7},{8:F3}",i,i/60.0,mark.Signal,
                                mark.Position.X,mark.Position.Y,mark.Dot.HasValue?mark.Dot.Value.X.ToString():"",
                                mark.Dot.HasValue?mark.Dot.Value.Y.ToString():"",mark.Score,clock.Elapsed.TotalMilliseconds));
                        }
                        if(!render) continue;
                        if(mark!=null && mark.Visible)
                            using(var g=Graphics.FromImage(bitmap)) PlayerPanel.Draw(g,mark.Box(100),mark.Estimated);
                        output.Write(pixels,0,pixels.Length);
                    }
                }
            }
            catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        }
    }
}
