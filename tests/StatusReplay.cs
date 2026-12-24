using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using WSHelper;

// Read just the two status rows and bottom HUD anchors. No window capture.
internal static class StatusReplay
{
    private static bool Load(Stream input,Bitmap image,Rectangle area,byte[] block)
    {
        int length=area.Width*area.Height*4;
        int pos=0;
        while(pos<length)
        {
            int got=input.Read(block,pos,length-pos);
            if(got==0) return false;
            pos+=got;
        }
        var data=image.LockBits(area,ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
        try
        {
            for(int row=0;row<area.Height;row++)
                Marshal.Copy(block,row*area.Width*4,data.Scan0+row*data.Stride,area.Width*4);
        }
        finally {image.UnlockBits(data);}
        return true;
    }
    private static string Name(BuffIcon icon)
    {
        return (icon.Skill==null?"?":icon.Skill.Id)+":"+(icon.Seconds>=0?icon.Seconds.ToString():
            icon.Minutes>0?icon.Minutes+"m":"-");
    }
    private static int Main(string[] args)
    {
        int w=int.Parse(args[0]),h=int.Parse(args[1]);
        bool scenario=args.Length==3 && args[2]=="--scenario";
        var rules=SkillCatalog.Cooldowns.Select(s=>new BuffRule(s,true)).ToArray();
        var rect=BuffVision.Area(new Size(w,h));
        var hud=new Rectangle(0,h-32,336,32);
        var bytes=new byte[rect.Width*rect.Height*4];
        var watch=new System.Diagnostics.Stopwatch();
        int n=0;
        using(var input=Console.OpenStandardInput())
        using(var frame=new Bitmap(w,h,PixelFormat.Format32bppRgb))
        {
            Console.WriteLine("sample,valid,buffs,cooldowns"+(scenario?",states,warnings":""));
            while(Load(input,frame,rect,bytes) && Load(input,frame,hud,bytes))
            {
                if(scenario)
                {
                    // Three staggered simulated casts, on the in-memory copy only.
                    // The source is never modified and no video frames are saved.
                    int slot=0;
                    for(int j=0;j<rules.Length;j++)
                    {
                        int phase=(n+62-j*9)%62;
                        if(phase<5 || phase>=54) continue;
                        bool minutes=phase<9;
                        int seconds=minutes?2:15-(phase-9)/3;
                        StatusSamples.Add(frame,rules[j].Skill.Id,slot,56+4*((n/62)%4),seconds,minutes,
                            (n/31)%2==0,(n/23)%2==0,phase%17,seconds<=5,-3*slot);
                        slot++;
                    }
                }
                watch.Start();
                var row=BuffVision.Capture(frame);
                string output=row==null?"0,,":"1,"+String.Join(" ",row.Buffs.Select(Name))+","+
                    String.Join(" ",row.Cooldowns.Select(Name));
                if(scenario)
                {
                    foreach(var rule in rules)
                    {
                        if(row==null) rule.Reset();
                        else rule.Observe(row.Cooldowns.Find(t=>t.Skill==rule.Skill));
                    }
                    output+=","+String.Join(" ",rules.Select(r=>r.Missing?"ready":r.Current==null?"waiting":
                        r.Current.Seconds>=0?r.Current.Seconds.ToString():"minutes"))+
                        ","+String.Concat(rules.Select(r=>r.Warning?"1":"0"));
                }
                watch.Stop();
                Console.WriteLine((n++)+","+output);
            }
        }
        foreach(var rule in rules) rule.Dispose();
        Console.Error.WriteLine("{0} samples, {1} ms in recognizer",n,watch.ElapsedMilliseconds);
        return 0;
    }
}
