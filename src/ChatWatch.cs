using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class GrayPattern
    {
        public readonly string Normalized;
        public readonly int Id;
        private readonly ushort[] glyph;
        private readonly int ink;
        private static readonly byte[] BitCount=CreateCounts();
        private static byte[] CreateCounts()
        {
            var result=new byte[1<<ChatFrame.LineHeight];
            for(int i=1;i<result.Length;i++) result[i]=(byte)(result[i>>1]+(i&1));
            return result;
        }

        internal GrayPattern(int id,string text)
        {
            Id=id;
            Normalized=ChatReader.Normalize(text);
            // WingsMS draws 12 px SimSun without antialiasing. Matching a
            // rendered word avoids OCR mistakes on closely packed Chinese.
            using (var image = new Bitmap(ChatFrame.Columns + 40, 16))
            using (var font = new Font("SimSun",12,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var g = Graphics.FromImage(image))
            {
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                g.Clear(Color.Black);
                TextRenderer.DrawText(g, text, font, Point.Empty, Color.White, Color.Black,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                var bits = new ushort[image.Width];
                for (int x=0;x<image.Width;x++)
                    for (int y=0;y<ChatFrame.LineHeight;y++)
                        if (image.GetPixel(x,y).R>128) bits[x] |= (ushort)(1<<y);
                int first=Array.FindIndex(bits,n=>n!=0), last=Array.FindLastIndex(bits,n=>n!=0);
                if (first>=0 && last<ChatFrame.Columns)
                {
                    glyph = bits.Skip(first).Take(last-first+1).ToArray();
                    foreach(var col in glyph) ink+=BitCount[col];
                }
            }
        }

        // Use the original 12 px glyphs. Tolerate small baseline changes, gray
        // scene pixels and a few lost strokes without accepting just "诱惑".
        internal bool MatchesGray(ushort[] row,bool anywhere=false)
        {
            if(row==null || glyph==null) return false;
            int right=row.Length-glyph.Length;
            if(!anywhere) right=Math.Min(9,right);
            for(int dy=-2;dy<=2;dy++)
                for(int x=-2;x<=right;x++)
                {
                    int diff=0,characterInk=0,characterDiff=0;
                    for(int j=0;j<glyph.Length;j++)
                    {
                        int col=dy<0 ? glyph[j]>>-dy : (glyph[j]<<dy)&8191;
                        int change=BitCount[col^(x+j<0?0:row[x+j])];
                        diff+=change;
                        characterDiff+=change;
                        characterInk+=BitCount[col];
                        // A single different character can negate the entire message.
                        if(j%12==11 || j==glyph.Length-1)
                        {
                            if(characterDiff*2>characterInk) { diff=ink; break; }
                            characterInk=characterDiff=0;
                        }
                        if(diff*4>ink) break;
                    }
                    if(diff*4<=ink) return true;
                }
            return false;
        }

    }

    internal sealed class DebuffReader
    {
        // Share immutable masks between sessions and build them on the scan worker.
        private static readonly Lazy<GrayPattern[]> All=new Lazy<GrayPattern[]>(()=>ChatDebuff.Create()
            .SelectMany(d=>d.Patterns.Select(p=>new GrayPattern(d.Id,p))).ToArray());
        private static readonly string[] Endings={"解除","恢复正常","已消失","免疫","已结束","解除了","已恢复"};
        private static readonly Lazy<GrayPattern[]> EndingGlyphs=new Lazy<GrayPattern[]>(()=>
            Endings.Select(text=>new GrayPattern(0,text)).ToArray());

        private static int Match(ushort[] row)
        {
            if(row!=null)
                foreach(var p in All.Value)
                    if(p.MatchesGray(row))
                        return EndingGlyphs.Value.Any(s=>s.MatchesGray(row,true))?0:p.Id;
            return 0;
        }

        internal static int MatchText(string raw)
        {
            string text=ChatReader.Normalize(raw);
            if(Endings.Any(text.Contains)) return 0;
            foreach(var p in All.Value)
                if(text.StartsWith(p.Normalized,StringComparison.Ordinal)) return p.Id;
            return 0;
        }

        internal void Recognize(ChatFrame frame,ChatFrame old,ChatReader reader,ref bool glyphOnly)
        {
            frame.GrayRead=true;
            var uncertain=new List<int>();
            var masks=new List<ushort[]>();
            for(int line=0;line<ChatFrame.Lines;line++)
            {
                var row=frame.GrayRows[line];
                var recovered=frame.RecoveredRows[line];
                if(row==null && recovered==null) continue;
                if(old!=null && old.GrayRead)
                {
                    int cached=0;
                    while(cached<ChatFrame.Lines && !(ChatFrame.Same(row,old.GrayRows[cached]) &&
                        ChatFrame.Same(recovered,old.RecoveredRows[cached]))) cached++;
                    if(cached<ChatFrame.Lines)
                    {
                        frame.Debuffs[line]=old.Debuffs[cached];
                        continue;
                    }
                }
                // Both masks describe a single line. Resolve it to at most one
                // status before checking whether the message is new.
                int match=Match(row);
                bool alternate=recovered!=null && !ChatFrame.Same(row,recovered);
                if(match==0 && alternate) match=Match(recovered);
                if(match!=0) frame.Debuffs[line]=match;
                else if(!glyphOnly)
                {
                    if(row!=null) {uncertain.Add(line);masks.Add(row);}
                    if(alternate) {uncertain.Add(line);masks.Add(recovered);}
                }
            }
            if(uncertain.Count==0) return;
            try
            {
                var texts=reader.Read(masks);
                for(int i=0;i<texts.Length;i++)
                {
                    if(frame.Debuffs[uncertain[i]]!=0) continue;
                    frame.Debuffs[uncertain[i]]=MatchText(texts[i]);
                }
            }
            catch(Exception) { glyphOnly=true; }
        }

        internal static int[] Fresh(ChatFrame frame,ChatFrame old)
        {
            int first=frame.FirstNew(old);
            var hits=new HashSet<int>();
            for(int i=first;i<ChatFrame.Lines;i++)
            {
                int id=frame.Debuffs[i];
                if(id==0) continue;
                // When a row flickers, a surviving line can only have moved upwards.
                if(first==0 && old!=null && old.Debuffs.Skip(i).Contains(id)) continue;
                hits.Add(id);
            }
            return hits.ToArray();
        }
    }

    internal sealed class ChatResult
    {
        public string Status;
        public int[] Debuffs;
    }

    internal sealed class ChatWatch : IDisposable
    {
        private readonly Game game;
        public int Pid { get { return game.Pid; } }
        private BackgroundChat background;
        private long retryAfter;
        private readonly DebuffReader gray = new DebuffReader();
        private readonly ChatReader reader = new ChatReader();
        private ChatFrame previous;
        private Task<ChatResult> pending;
        private long after;
        private bool glyphOnly;
        public string Status { get; private set; }

        public ChatWatch(Game target)
        {
            game = target.ForChat();
            Status = "正在检查聊天区";
        }

        public bool IsFor(Game target) { return game.Same(target); }

        // Run at most one scan at a time. Neither screen capture nor Windows
        // OCR blocks the timer, and an old watch cannot publish after a rebind.
        public ChatResult Poll(long now)
        {
            ChatResult result = null;
            if (pending!=null && pending.IsCompleted)
            {
                result = pending.Result;
                Status = result.Status;
                pending = null;
            }
            if (pending==null && now>=after)
            {
                after = now + 350;
                pending = Task.Run(() => Scan());
            }
            return result;
        }

        private ChatResult Scan()
        {
            try
            {
                var frame=ChatFrame.Read(game);
                if(frame!=null || game.Minimized) CloseBackground();
                if(game.Minimized) return new ChatResult {Status="窗口已最小化，暂停预警"};
                if(frame==null)
                {
                    if(!game.Update()) return new ChatResult {Status="窗口已关闭"};
                    if(DateTime.UtcNow.Ticks<retryAfter) return new ChatResult { Status="后台捕获不可用，请露出聊天框" };
                    if(background==null)
                    {
                        background=new BackgroundChat();
                        background.Start(game.Handle);
                    }
                    frame=background.Read(game);
                    if(frame==null) return new ChatResult { Status="等待后台画面" };
                }
                gray.Recognize(frame,previous,reader,ref glyphOnly);
                var ids=DebuffReader.Fresh(frame,previous);
                previous=frame;
                string status=(background==null?"监测中":"后台捕获")+" · 灰字状态 · 最近 "+ChatFrame.Lines+" 行";
                if(glyphOnly) status+=" · 字形匹配";
                return new ChatResult {Status=status, Debuffs=ids};
            }
            catch (Exception)
            {
                CloseBackground();
                retryAfter=DateTime.UtcNow.AddSeconds(5).Ticks;
                return new ChatResult { Status="暂时无法读取聊天区" };
            }
        }

        private void CloseBackground()
        {
            if (background==null) return;
            var current=background;
            background=null;
            current.Dispose();
        }

        public void Dispose()
        {
            if (pending==null || pending.IsCompleted) CloseBackground();
            else pending.ContinueWith(t=>CloseBackground(),TaskScheduler.Default);
        }

    }
}
