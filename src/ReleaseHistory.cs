using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed class ReleaseEntry
    {
        internal const string First="1.2.0";
        internal readonly string Version,Date,Notes;
        internal ReleaseEntry(string version,string date,string notes)
        {
            Version=version;Date=date;Notes=notes;
        }
        internal static List<ReleaseEntry> Initial()
        {
            return new List<ReleaseEntry>{new ReleaseEntry(First,"2026-12-25","初版")};
        }
        internal static int Append(List<ReleaseEntry> entries,string json)
        {
            var items=UpdateService.Json.Parse(json) as List<object>;
            if(items==null) throw new InvalidDataException();
            foreach(var item in items)
            {
                var data=item as Dictionary<string,object>;
                object tag,draft,preview,body,published;
                if(data==null || !data.TryGetValue("tag_name",out tag) ||
                    !data.TryGetValue("draft",out draft) || !false.Equals(draft) ||
                    !data.TryGetValue("prerelease",out preview) || !false.Equals(preview)) continue;
                string version;
                try { version=UpdateService.NormalizeVersion(tag as string); }
                catch(FormatException) { continue; }
                if(UpdateService.CompareVersions(version,First)<=0 || entries.Exists(x=>x.Version==version)) continue;
                data.TryGetValue("published_at",out published);
                string date=published as string ?? "";
                date=date.Length>=10?date.Substring(0,10):"";
                data.TryGetValue("body",out body);
                var lines=new List<string>();
                foreach(string line in (body as string ?? "").Split('\n'))
                {
                    string text=line.Trim().TrimStart('#','-','*','>',' ').Replace("**","").Replace("`","").Trim();
                    if(text.Length==0 || text.StartsWith("Full Changelog") || text=="WSHelper v"+version) continue;
                    lines.Add(text);
                    if(lines.Count>=64) break;
                }
                string notes=lines.Count==0?"此版本未提供更新说明。":String.Join("\n",lines);
                if(notes.Length>4096) notes=notes.Substring(0,char.IsHighSurrogate(notes[4094])?4094:4095)+"…";
                entries.Add(new ReleaseEntry(version,date,notes));
            }
            entries.Sort((a,b)=>UpdateService.CompareVersions(b.Version,a.Version));
            return items.Count;
        }
        internal static List<ReleaseEntry> Fetch()
        {
            var entries=Initial();
            for(int page=1;;page++)
            {
                var request=UpdateService.CreateRequest("https://api.github.com/repos/cMc-Enhancer/WSHelper/releases?per_page=100&page="+page);
                request.Accept="application/vnd.github+json";
                using(var response=request.GetResponse())
                using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
                {
                    var text=new StringBuilder();
                    var buffer=new char[8192];
                    int count;
                    while((count=reader.Read(buffer,0,buffer.Length))>0)
                    {
                        text.Append(buffer,0,count);
                        if(text.Length>8*1024*1024) throw new InvalidDataException();
                    }
                    if(Append(entries,text.ToString())<100) return entries;
                }
            }
        }
    }

    internal sealed partial class Dashboard
    {
        List<ReleaseEntry> releases=ReleaseEntry.Initial();
        bool historyLoading,historyFailed;
        int historyScroll,historyExtent;
        static readonly Rectangle HistoryRefresh=new Rectangle(326,22,80,34);
        int HistoryHeight { get { return Math.Min(490,Math.Max(216,historyExtent+121)); } }
        int HistoryLimit {get{return Math.Max(0,historyExtent-(HistoryHeight-121));}}
        void ShowHistory()
        {
            historyScroll=0;
            MeasureHistory();
            Navigate(Page.History);
#if !UI_TESTS
            FetchHistory();
#endif
        }
        void FetchHistory()
        {
            if(historyLoading) return;
            historyLoading=true;
            Invalidate();
            Task.Run(delegate {
                List<ReleaseEntry> result=null;
                try { result=ReleaseEntry.Fetch(); } catch(Exception) { }
                PostUpdate(delegate {
                    historyLoading=false;
                    historyFailed=result==null;
                    if(result!=null)
                    {
                        releases=result;
                        historyScroll=0;
                        MeasureHistory();
                    }
                    if(page==Page.History) { FitPage(); Invalidate(); }
                });
            });
        }
        int[] historyHeights;
        // Return the same line heights when measuring and painting. GDI+ does
        // not reliably fall back to the emoji font for supplementary characters.
        static int LayoutNotes(Graphics g,string notes,int top,bool paint)
        {
            int y=top;
            using(var body=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel))
            using(var heading=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var emoji=new Font("Segoe UI Emoji",17,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Theme.Ink))
            using(var amber=new SolidBrush(Theme.Amber))
            using(var mint=new SolidBrush(Theme.Mint))
            foreach(string line in notes.Split('\n'))
            {
                if(line.Length==0) continue;
                bool symbol=CharUnicodeInfo.GetUnicodeCategory(line,0)==UnicodeCategory.OtherSymbol;
                string icon=symbol?StringInfo.GetNextTextElement(line):"";
                string text=line.Substring(icon.Length).TrimStart('\uFE0F',' ');
                bool warning=icon.StartsWith("⚠",StringComparison.Ordinal);
                int inset=symbol?26:0;
                if(symbol && y>top) y+=7;
                var font=symbol && !warning?heading:body;
                int height=Math.Max(23,(int)Math.Ceiling(g.MeasureString(text,font,350-inset).Height));
                if(paint)
                {
                    if(symbol)
                        TextRenderer.DrawText(g,icon.TrimEnd('\uFE0F'),emoji,new Rectangle(37,y-2,24,25),
                            warning || icon=="✨"?Theme.Amber:Theme.Mint,
                            TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|
                            TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping);
                    g.DrawString(text,font,warning?amber:symbol?mint:ink,new RectangleF(37+inset,y,350-inset,height+1));
                }
                y+=height+2;
            }
            return y-top;
        }

        void MeasureHistory()
        {
            historyExtent=0;
            historyHeights=new int[releases.Count];
            using(var g=CreateGraphics())
                for(int i=0;i<releases.Count;i++)
                {
                    historyHeights[i]=Math.Max(84,59+LayoutNotes(g,releases[i].Notes,0,false));
                    historyExtent+=historyHeights[i]+10;
                }
        }
        void ScrollHistory(int delta)
        {
            historyScroll=Math.Max(0,Math.Min(HistoryLimit,historyScroll+delta));
            Invalidate();
        }
        bool HistoryKey(Keys key)
        {
            if(key==Keys.Up || key==Keys.Down) ScrollHistory(key==Keys.Up?-42:42);
            else if(key==Keys.PageDown || key==Keys.PageUp) ScrollHistory((HistoryHeight-155)*(key==Keys.PageUp?-1:1));
            else return false;
            return true;
        }
        int HitHistory(Point p) { return !historyLoading && HistoryRefresh.Contains(p)?46:-1; }
        void ClickHistory(int id) { if(id==46) FetchHistory(); }
        void PaintHistory(Graphics g)
        {
            Theme.Text(g,"更新日志",68,21,220,35,22,Theme.Ink,true);
            Button(g,HistoryRefresh,historyLoading?"读取中":"刷新",46,false);
            var state=g.Save();
            int view=HistoryHeight-121;
            g.SetClip(new Rectangle(20,72,390,view));
            int y=73-historyScroll;
            for(int i=0;i<releases.Count && y<72+view;i++)
            {
                int h=historyHeights[i];
                var release=releases[i];
                if(y+h>=72)
                {
                    Theme.Box(g,new Rectangle(22,y,384,h),Theme.Panel,Theme.Border,10);
                    Theme.Text(g,"v"+release.Version,38,y+10,150,26,17,Theme.Mint,true,false,"Segoe UI");
                    if(release.Version==Release.Number) Theme.Text(g,"当前版本",145,y+10,95,26,13,Theme.Muted);
                    Theme.Text(g,release.Date,296,y+10,106,26,13,Theme.Muted,false,true,"Segoe UI");
                    LayoutNotes(g,release.Notes,y+45,true);
                }
                y+=h+10;
            }
            g.Restore(state);
            if(HistoryLimit>0)
            {
                int thumb=Math.Max(15,view*view/historyExtent);
                using(var pen=new SolidBrush(Theme.Muted)) g.FillRectangle(pen,414,72+historyScroll*(view-thumb)/HistoryLimit,3,thumb);
            }
            string info=historyFailed?"无法连接 GitHub，已保留本地记录。":"GitHub Releases   ·   "+releases.Count+" 个正式版本";
            Theme.Text(g,info,22,HistoryHeight-42,384,24,13,historyFailed?Theme.Amber:Theme.Muted);
        }
    }
}
