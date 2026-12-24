using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace WSHelper
{
    internal sealed class CharacterBinding
    {
        public string Id,File,Label,Candidate;
        public CharacterId Current;
        public string Suggestion;
        public long Next,BackgroundAt;
        public Task<CharacterId> Pending;
    }
    internal sealed class CharacterId
    {
        public string Key;
        private ushort[] columns;

        // Only the fixed name row, never the level, EXP, job or world coordinates.
        public static unsafe CharacterId Read(Bitmap image)
        {
            if(image.Width<336 || image.Height<32) return null;
            var data=image.LockBits(new Rectangle(0,image.Height-32,336,32),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                bool changed;
                int* p=(int*)data.Scan0;
                int stride=data.Stride/4;
                if(!new PlayerName().Read(p,stride,32,out changed)) return null;
                var bits=new ushort[122];
                for(int x=0;x<122;x++)
                    for(int y=0;y<14;y++)
                        if(BuffIcon.Light(p[(15+y)*stride+85+x])>158) bits[x]|=(ushort)(1<<y);
                var normalized=Trim(bits);
                if(normalized.Length<5) return null;
                var bytes=new byte[normalized.Length*2];
                Buffer.BlockCopy(normalized,0,bytes,0,bytes.Length);
                using(var hash=SHA256.Create())
                    return new CharacterId {Key=BitConverter.ToString(hash.ComputeHash(bytes),0,10).Replace("-",""),columns=bits};
            }
            finally {image.UnlockBits(data);}
        }

        private static ushort[] Trim(ushort[] columns)
        {
            int start=Array.FindIndex(columns,n=>n!=0),end=Array.FindLastIndex(columns,n=>n!=0);
            if(start<0) return new ushort[0];
            var result=columns.Skip(start).Take(end-start+1).ToArray();
            while(result.All(v=>(v&1)==0))
                for(int i=0;i<result.Length;i++) result[i]>>=1;
            return result;
        }

        public bool MatchesName(string name)
        {
            if(string.IsNullOrEmpty(name) || name.Length>20) return false;
            using(var image=new Bitmap(256,20))
            using(var font=new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
            {
                using(var g=Graphics.FromImage(image))
                {
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
                    TextRenderer.DrawText(g,name,font,Point.Empty,Color.White,Color.Black,
                        TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                }
                var expected=new ushort[256];
                for(int x=0;x<256;x++)
                    for(int y=0;y<16;y++)
                        if(image.GetPixel(x,y).R>158) expected[x]|=(ushort)(1<<y);
                return Trim(expected).SequenceEqual(Trim(columns));
            }
        }

        public string Suggest()
        {
            try
            {
                var text=new ChatReader().Read(new[]{columns})[0];
                return text.Length<=20 ? text : "";
            }
            catch(Exception) {return "";}
        }

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point pt);
        private static bool Visible(Game game,Rectangle r)
        {
            for(int x=3;x<r.Width;x+=9)
                for(int y=3;y<32;y+=7)
                    if(WindowFromPoint(new Point(r.Left+x,r.Top+y))!=game.Handle) return false;
            return true;
        }

        internal static CharacterId Scan(Game g,bool background)
        {
            try
            {
                if(!g.Update() || g.Minimized || g.Bounds.Width<640 || g.Bounds.Height<360) return null;
                var bounds=g.Bounds;
                var r=new Rectangle(bounds.Left,bounds.Bottom-32,336,32);
                if(Visible(g,r))
                {
                    using(var image=new Bitmap(336,32,PixelFormat.Format32bppRgb))
                    {
                        using(var canvas=Graphics.FromImage(image))
                            canvas.CopyFromScreen(r.Location,Point.Empty,r.Size);
                        if(g.Update() && !g.Minimized && bounds==g.Bounds && Visible(g,r)) return Read(image);
                    }
                }
                if(!background) return null;
                using(var capture=new BackgroundChat())
                {
                    capture.Start(g.Handle);
                    var area=new Rectangle(0,bounds.Height-32,336,32);
                    for(int i=0;i<20;i++)
                    {
                        Thread.Sleep(40);
                        if(!g.Update() || g.Minimized || g.Bounds!=bounds) break;
                        var frame=capture.ReadArea(g,area,b=>new[]{Read(b)},true);
                        if(frame!=null) return frame[0];
                    }
                }
            }
            catch(Exception) {}
            return null;
        }
    }
}
