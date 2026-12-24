using System;
using System.Drawing;
using System.Drawing.Imaging;
using WSHelper;

// Raw 1280 x 720 BGRA at 30 fps, from stdin. No network or live capture.
internal static class TombReplay
{
    static unsafe void Main(string[] args)
    {
        int step=int.Parse(args[0]);
        var vision=new TombVision(100,args.Length>1?int.Parse(args[1]):0);
        var player=new PlayerVision();
        byte[] buf=new byte[1280*720*4];
        var input=Console.OpenStandardInput();
        Console.WriteLine("frame,columns,confirmed,ms,signal,x,y,score,gap,trigger");
        fixed(byte* p=buf)
        using(var image=new Bitmap(1280,720,5120,PixelFormat.Format32bppRgb,(IntPtr)p))
        for(int i=0;;i+=step)
        {
            for(int k=0;k<buf.Length;)
            {
                int n=input.Read(buf,k,buf.Length-k);
                if(n==0)return;
                k+=n;
            }
            long now=(i*1000+15)/30;
            var mark=player.Read(image,now);
            var r=vision.Read(image,mark,now);
            if(r.Columns>0)Console.WriteLine("{0},{1},{2},{3},{4},{5},{6},{7},{8},{9}",i,r.Columns,r.Confirmed,r.Remaining,
                mark.Signal,mark.Position.X,mark.Position.Y,mark.Score,r.Gap==int.MaxValue?"":r.Gap.ToString(),r.Evaluate(0));
        }
    }
}
