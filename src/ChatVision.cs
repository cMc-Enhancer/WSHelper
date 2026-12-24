using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace WSHelper
{
    // The final eight expanded chat rows end immediately above the channel selector.
    internal sealed class ChatFrame
    {
        public const int Columns = 192, LineHeight = 13, Lines = 8;
        public const int Height = LineHeight * Lines, BottomOffset = Height + 69;
        // System messages start at the left edge. Limit the gray mask to their text.
        internal const int GrayWidth=Columns;
        public readonly ushort[][] GrayRows = new ushort[Lines][];
        public readonly ushort[][] RecoveredRows = new ushort[Lines][];
        public bool GrayRead;
        public readonly int[] Debuffs = new int[Lines];
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);

        private static bool Visible(IntPtr handle, Point origin)
        {
            // Reject covered windows instead of recognizing text from the covering app.
            var area=new Rectangle(origin,new Size(Columns,Height));
            if(!System.Windows.Forms.Screen.FromRectangle(area).Bounds.Contains(area)) return false;
            for (int y = 3; y < Height; y += 33)
                for (int x = 5; x < Columns; x += 66)
                    if (WindowFromPoint(new Point(origin.X + x, origin.Y + y)) != handle) return false;
            return true;
        }

        public static ChatFrame Read(Game game)
        {
            if (!game.Update() || game.Minimized || game.Bounds.Width < Columns || game.Bounds.Height < 200)
                return null;
            Point origin = new Point(game.Bounds.Left + 3, game.Bounds.Bottom - BottomOffset);
            if (!Visible(game.Handle, origin)) return null;
            using (var bitmap = new Bitmap(Columns, Height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                    g.CopyFromScreen(origin, Point.Empty, bitmap.Size, CopyPixelOperation.SourceCopy);
                if (!Visible(game.Handle, origin)) return null;
                return Filter(bitmap);
            }
        }

        internal static unsafe ChatFrame Filter(Bitmap b)
        {
            if (b.Width != Columns || b.Height != Height) throw new ArgumentException("Invalid chat area");
            var frame = new ChatFrame();
            var data = b.LockBits(new Rectangle(Point.Empty,b.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                var histogram=new int[256];
                for (int line = 0; line < Lines; line++)
                {
                    Array.Clear(histogram,0,histogram.Length);
                    int tone=0;
                    for (int y = 0; y < LineHeight; y++)
                    {
                        int* row = (int*)((byte*)data.Scan0 + (line * LineHeight + y) * data.Stride);
                        for (int x = 0; x < Columns; x++)
                        {
                            int p = row[x];
                            int r=(p>>16)&255, green=(p>>8)&255, blue=p&255;
                            if(green>=124 && green<=226 &&
                                Math.Max(Math.Max(r,green),blue)-Math.Min(Math.Min(r,green),blue)<=10)
                            {
                                histogram[green]++;
                            }
                        }
                    }
                    // Native chat strokes are flat-colored. A single repeated gray
                    // tone keeps the moving scenery out of the mask and OCR cache.
                    for(int c=124;c<=226;c++)
                        if(histogram[c]<=950 && histogram[c]>histogram[tone]) tone=c;
                    if(histogram[tone]<75) continue;
                    var gray=new ushort[GrayWidth];
                    int grayCount=0;
                    for(int y=0;y<LineHeight;y++)
                    {
                        int* row=(int*)((byte*)data.Scan0+(line*LineHeight+y)*data.Stride);
                        for(int x=0;x<GrayWidth;x++)
                        {
                            int p=row[x], green=(p>>8)&255;
                            if(Math.Abs(green-tone)>3 || Math.Abs(((p>>16)&255)-green)>10 ||
                                Math.Abs((p&255)-green)>10) continue;
                            gray[x]|=(ushort)(1<<y);
                            grayCount++;
                        }
                    }
                    if(grayCount>=92 && grayCount<=950) frame.GrayRows[line]=gray;
                }
                GrayRecovery.Read(data,frame.RecoveredRows);
            }
            finally { b.UnlockBits(data); }
            return frame;
        }

        public static bool Same(ushort[] a, ushort[] b)
        {
            if (a == null || b == null) return a == b;
            return a.SequenceEqual(b);
        }

        // Match the rows shared by two frames so scrolling an existing message
        // up the screen cannot raise a second alert.
        public int FirstNew(ChatFrame previous)
        {
            if (previous == null) return 0;
            for (int shift = 0; shift < Lines; shift++)
            {
                int i = 0;
                while (i < Lines - shift && Debuffs[i]==previous.Debuffs[i+shift]) i++;
                if (i == Lines - shift) return i;
            }
            return 0;
        }
    }

    internal sealed class ChatReader
    {
        private OcrEngine engine;

        internal static OcrEngine CreateChineseEngine()
        {
            return OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hans-CN"));
        }

        internal static string Normalize(string s)
        {
            var text = new StringBuilder();
            foreach (char c in s.Normalize(NormalizationForm.FormKC))
                if (!char.IsWhiteSpace(c)) text.Append(char.ToUpperInvariant(c));
            return text.ToString();
        }

        // Always called on a worker thread. Only single-color glyph masks are sent to
        // the local OCR engine. Resample integer pixels and separate tight rows.
        public string[] Read(IList<ushort[]> rows)
        {
            if (rows.Count == 0) return new string[0];
            if (engine == null)
            {
                engine = CreateChineseEngine();
                if (engine == null) throw new InvalidOperationException("缺少 Windows 简体中文 OCR");
            }
            const int scale = 3, pitch = 60, border = 12;
            int width = ChatFrame.Columns * scale + border * 2, height = rows.Count * pitch;
            byte[] pixels = new byte[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i]=255;
            for (int i=0;i<rows.Count;i++)
            {
                for (int x=0;x<rows[i].Length;x++)
                {
                    int column = rows[i][x];
                    for(int y=0; column!=0; y++,column >>= 1)
                    {
                        if ((column & 1) == 0) continue;
                        int index = (i * pitch + border + y * scale) * width + border + x * scale;
                        for (int dy=0;dy<scale;dy++)
                            for(int dx=0;dx<scale;dx++) pixels[index+dy*width+dx]=0;
                    }
                }
            }
            var result = new string[rows.Count];
            for(int i=0;i<result.Length;i++) result[i]="";
            using(var writer = new DataWriter())
            {
                writer.WriteBytes(pixels);
                using(var image = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Gray8, width,height))
                {
                    var op = engine.RecognizeAsync(image);
                    try
                    {
                        using (var completed = new System.Threading.ManualResetEventSlim(false))
                        {
                            op.Completed = delegate { completed.Set(); };
                            completed.Wait();
                        }
                        var words = op.GetResults().Lines.SelectMany(line=>line.Words).OrderBy(word=>word.BoundingRect.X);
                        foreach (var word in words)
                        {
                            var r=word.BoundingRect;
                            int row=(int)((r.Y+r.Height/2)/pitch);
                            if (row >= 0 && row < result.Length) result[row]+=Normalize(word.Text);
                        }
                    }
                    finally { op.Close(); }
                }
            }
            return result;
        }
    }
}
