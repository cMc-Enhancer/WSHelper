using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WSHelper {
    internal sealed class ChatReplay {
        [STAThread]
        public static int Main(string[] args) {
            try {
                Native.EnableDpi();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Run(args);
                return 0;
            } catch (Exception e) {
                Console.Error.WriteLine("Replay error "+e.GetType().Name+" "+e.Message);
                return 1;
            }
        }
        static bool Read(Stream stream,byte[] buffer) {
            int pos=0;
            while(pos<buffer.Length) {
                int n=stream.Read(buffer,pos,buffer.Length-pos);
                if(n==0) {
                    if(pos!=0) throw new EndOfStreamException();
                    return false;
                }
                pos+=n;
            }
            return true;
        }
        static void Run(string[] args) {
            string output=args[0];
            int fps=int.Parse(args[1]);
            bool render=args.Contains("render");
            var reader=new DebuffReader();
            var ocr=new ChatReader();
            bool glyphOnly=false;
            var presets=ChatDebuff.Create();
            string selected=args.Length>2 && args[2]!="render" ? args[2] : "all";
            foreach(var d in presets) d.Enabled=selected=="all" || d.Id.ToString()==selected;
            if(!presets.Any(d=>d.Enabled)) throw new ArgumentException("Unknown debuff");
            ChatFrame previous=null;
            var buffer=new byte[ChatFrame.Columns*ChatFrame.Height*4];
            var pinned=GCHandle.Alloc(buffer,GCHandleType.Pinned);
            try {
                using(var input=Console.OpenStandardInput())
                using(var file=new StreamWriter(Path.Combine(output,"rows.csv"),false,System.Text.Encoding.UTF8))
                using(var img=new Bitmap(ChatFrame.Columns,ChatFrame.Height,ChatFrame.Columns*4,PixelFormat.Format32bppRgb,pinned.AddrOfPinnedObject()))
                using(var panel=new ChatAlert()) {
                    file.WriteLine("frame,ms,ids,new,active");
                    // Capture only the panel via DrawToBitmap. Leave the user's desktop alone.
                    panel.Opacity=0;
                    panel.Locked=true;
                    panel.ChangeSize(150,false);
                    int index=0;
                    long next=0;
                    while(Read(input,buffer)) {
                        long now=index*1000L/fps;
                        panel.Step(now);
                        if(now>=next) {
                            var frame=ChatFrame.Filter(img);
                            reader.Recognize(frame,previous,ocr,ref glyphOnly);
                            var fresh=DebuffReader.Fresh(frame,previous)
                                .Where(id=>presets.Any(d=>d.Enabled && d.Id==id)).ToArray();
                            var rules=presets.Where(d=>fresh.Contains(d.Id)).Select(d=>new ChatRule(d)).ToArray();
                            if(render && rules.Length!=0) panel.Replay(now,new Rectangle(0,0,1280,720),rules);
                            file.WriteLine("{0},{1},{2},{3},{4}",index,now,String.Join(" ",frame.Debuffs),String.Join(" ",fresh),
                                String.Join(" ",Enumerable.Range(0,panel.Count).Select(i=>panel.Item(i).DebuffId)));
                            previous=frame;
                            next=now+350;
                        }
                        if(render) {
                            using(var canvas=new Bitmap(864,126,PixelFormat.Format32bppArgb)) {
                                if(panel.Count>0) {
                                    using(var panelImage=new Bitmap(panel.Width,panel.Height,PixelFormat.Format32bppArgb))
                                    using(var g=Graphics.FromImage(canvas)) {
                                        panel.DrawToBitmap(panelImage,panel.ClientRectangle);
                                        g.SetClip(panel.Region,System.Drawing.Drawing2D.CombineMode.Replace);
                                        g.DrawImageUnscaled(panelImage,0,0);
                                    }
                                }
                                canvas.Save(Path.Combine(output,index.ToString("D5")+".png"),ImageFormat.Png);
                            }
                        }
                        index++;
                    }
                    Console.WriteLine("Frames "+index+" @ "+fps+" fps. Glyph only "+glyphOnly);
                }
            } finally {pinned.Free();}
        }
    }
}
