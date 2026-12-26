using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using WSHelper;

internal static partial class Tests
{
    sealed class FakeLogin : ILoginFields
    {
        Point selected;
        public string Account="saved",Password="old";
        public bool WrongFocus,IgnorePassword,IgnoreAccount,Truncate,RedrawOnBlur;
        public int PasswordClears;
        public int Pastes;
        public int Clicks;
        public int Ink(Point f)
        {
            if(f==LoginVision.Password) return Password.Length*6;
            return Account.Length*6+(RedrawOnBlur && selected==LoginVision.Account && Account.Length>0?7:0);
        }
        public void SelectField(Point f) { selected=WrongFocus?LoginVision.Account:f; }
        public void ClearField(Point f)
        {
            if(selected==LoginVision.Account) Account="";
            else { PasswordClears++; Password=""; }
        }
        public void Paste(string value)
        {
            Pastes++;
            if(selected==LoginVision.Account) { if(!IgnoreAccount) Account+=value; }
            else if(!IgnorePassword) Password+=Truncate?value.Substring(0,2):value;
        }
        public void Click(Point p) { if(p==LoginVision.Connect) Clicks++; }
    }
    static void LoginTests()
    {
        int masks=12,downs=0,ups=0;
        bool held=false;
        LoginInput.Erase(()=>masks*6,(k,up)=>{
            if(k==Keys.End) return;
            Check(k==Keys.Back && ups==0,"hold Backspace until empty");
            held=!up;
            if(up) ups++; else downs++;
        },()=>{if(held) masks--;});
        Check(masks==0 && downs>1 && ups==1 && !held,"saved account removed with one sustained hold");
        masks=2;
        LoginInput.Erase(()=>masks*6,(k,up)=>{if(k==Keys.Back && !up) masks--;},()=>{});
        Check(masks==0,"repeated key-down clears two saved characters");
        masks=2;
        LoginInput.Erase(()=>masks==2?6:0,(k,up)=>{
            if(k==Keys.Back && !up && !held && masks>0) masks--;
            if(k==Keys.Back) held=!up;
        },()=>{},true);
        Check(masks==0 && !held,"clear last mask even when it looks like the caret and repeat is ignored");
        masks=3;
        LoginInput.Erase(()=>masks*6,(k,up)=>{if(k==Keys.Delete && !up) masks--;},()=>{});
        Check(masks==0,"clear saved text after caret");
        bool stuck=false;
        try { LoginInput.Erase(()=>12,(k,up)=>{},()=>{}); }
        catch(InvalidOperationException) { stuck=true; }
        Check(stuck,"stop if game ignores erase keys");
        try
        {
            LoginInput.Erase(()=>12,(k,up)=>{if(k==Keys.Back) held=!up;},
                ()=>{if(held) throw new OperationCanceledException();});
        }
        catch(OperationCanceledException) {}
        Check(!held,"release held Backspace on lost focus");
        var trace=new List<string>();
        Action<Keys,bool> record=(key,up)=>trace.Add(key+(up?"-":"+"));
        LoginInput.PasteChord(record,ms=>trace.Add(ms.ToString()));
        Check(String.Join(",",trace)=="ControlKey+,60,V+,60,V-,40,ControlKey-","paste spans multiple frames");
        trace.Clear();
        try
        {
            LoginInput.PasteChord(record,ms=>{if(trace.Count==2) throw new OperationCanceledException();});
        }
        catch(OperationCanceledException) {}
        Check(String.Join(",",trace)=="ControlKey+,V+,V-,ControlKey-","release both keys after interrupted paste");
        trace.Clear();
        try
        {
            LoginInput.PasteChord((key,up)=>{
                if(key==Keys.V && !up) throw new OperationCanceledException();
                record(key,up);
            },ms=>{});
        }
        catch(OperationCanceledException) {}
        Check(String.Join(",",trace)=="ControlKey+,ControlKey-","release Ctrl when focus lost before V");
        const string sample="Test账号#🔑";
        var memory=Marshal.StringToHGlobalUni(sample);
        ulong size=2UL*(ulong)(sample.Length+1);
        try
        {
            Check(LoginClipboard.Matches(memory,size,sample),"unchanged UTF-16 clipboard text");
            Check(!LoginClipboard.Matches(memory,size-2,sample),"reject truncated clipboard buffer");
            Check(!LoginClipboard.Matches(memory,size,"Test"),"reject extra clipboard suffix");
            Check(!LoginClipboard.Matches(memory,size,"test账号#🔑"),"reject changed clipboard text");
        }
        finally { Marshal.FreeHGlobal(memory); }
        var desktop=new Rectangle(-1920,-1080,4480,2520);
        foreach(var point in new[]{desktop.Location,new Point(-900,-300),Point.Empty,new Point(2559,1439)})
        {
            var a=LoginInput.Absolute(point,desktop);
            Check(desktop.Left+(long)a.X*desktop.Width/65536==point.X &&
                  desktop.Top+(long)a.Y*desktop.Height/65536==point.Y,"virtual desktop pixel mapping");
        }
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".dat");
        try
        {
            var p=LoginProfile.Create("主号","demoUser","fake#$密");
            Check(LoginProfile.FromEncrypted(p.Encrypted).Open()[0]=="demoUser","protected login transfer");
            LoginProfile.Save(file,new List<LoginProfile>{p});
            string bytes=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file));
            Check(!bytes.Contains("demoUser") && !bytes.Contains("fake#$"),"login encrypted at rest");
            var profiles=LoginProfile.Load(file);
            Check(profiles.Count==1 && profiles[0].Name=="主号","login profile round trip");
            var fields=new FakeLogin();
            LoginInput.Fill(fields,profiles[0]);
            Check(fields.Account=="demoUser" && fields.Password=="fake#$密" && fields.Clicks==1,"replace fields and connect once");
            Check(fields.Pastes==2 && fields.PasswordClears==1,"one account paste and one direct password paste");
            var redraw=new FakeLogin{RedrawOnBlur=true};
            LoginInput.Fill(redraw,p);
            Check(redraw.Account=="demoUser" && redraw.Password=="fake#$密" && redraw.Clicks==1,
                "account redraw across focus change is not an edit");
            foreach(var failure in new[]{new FakeLogin{WrongFocus=true},new FakeLogin{IgnorePassword=true},new FakeLogin{IgnoreAccount=true},
                new FakeLogin{Truncate=true}})
            {
                bool stopped=false;
                try { LoginInput.Fill(failure,p); } catch(InvalidOperationException){ stopped=true; }
                Check(stopped && failure.Clicks==0 && !failure.Account.Contains("fake"),"failed paste or wrong focus blocks submission");
                if(failure.IgnoreAccount) Check(failure.Pastes==1 && failure.Password=="old","blank account prevents retry and password input");
                if(failure.WrongFocus) Check(failure.Pastes==1,"erase in wrong field stops before password");
                if(failure.Truncate) Check(failure.Pastes==2 && failure.Password.Length==2,"short mask blocks submission");
            }
            profiles.Clear();
            LoginProfile.Save(file,profiles);
            Check(LoginProfile.Load(file).Count==0,"delete final profile");
            Check(!LoginProfile.Valid("abc\n") && !LoginProfile.Valid(" ") && LoginProfile.Valid("#$@!"),"credential validation");
        }
        finally { File.Delete(file); }
        using(var b=new Bitmap(1280,720))
        using(var graphics=Graphics.FromImage(b))
        {
            graphics.Clear(Color.FromArgb(165,75,10));
            graphics.FillRectangle(Brushes.White,701,302,3,8);
            graphics.FillRectangle(Brushes.White,710,302,3,8);
            var reference=LoginVision.Sample(b,LoginVision.Account);
            var passwordBase=LoginVision.Sample(b,LoginVision.Password);
            using(var light=new SolidBrush(Color.FromArgb(95,255,255,255)))
                graphics.FillPolygon(light,new[]{new Point(709,295),new Point(772,295),new Point(719,345),new Point(656,345)});
            Check(LoginVision.SameAccount(reference,LoginVision.Sample(b,LoginVision.Account)) &&
                LoginVision.Ink(b,LoginVision.Account)==6,"diagonal light across account preserves glyphs");
            Check(LoginVision.ChangedColumns(passwordBase,LoginVision.Sample(b,LoginVision.Password))==0,
                "moving beam does not confirm password focus");
            using(var background=new SolidBrush(Color.FromArgb(165,75,10)))
                graphics.FillRectangle(background,710,302,3,8);
            Check(!LoginVision.SameAccount(reference,LoginVision.Sample(b,LoginVision.Account)),
                "real deletion under light stops login");
            graphics.Clear(Color.FromArgb(165,75,10));
            Check(!LoginVision.Matches(b),"no labels rejects game screen");
            graphics.FillRectangle(Brushes.White,689,301,1,10);
            Check(LoginVision.Ink(b,LoginVision.Account)<=2,"ignore caret");
            graphics.FillRectangle(Brushes.White,689,298,3,16);
            graphics.FillRectangle(Brushes.Black,684,299,137,1);
            Check(LoginVision.Ink(b,LoginVision.Account)<=2,"ignore caret and stray border pixels after deletion");
            graphics.FillRectangle(Brushes.Black,693,301,8,10);
            Check(LoginVision.Ink(b,LoginVision.Account)>2 && LoginVision.Ink(b,LoginVision.Password)==0,"field detection");
            var empty=LoginVision.Sample(b,LoginVision.Password);
            using(var panel=b.Clone(LoginVision.Panel,b.PixelFormat))
            {
                Check(LoginVision.BlankPassword(panel),"empty password skips long hold");
                Check(LoginVision.Ink(panel,LoginVision.Account)==LoginVision.Ink(b,LoginVision.Account),"panel and desktop use same account location");
                Check(LoginVision.ChangedColumns(empty,LoginVision.Sample(panel,LoginVision.Password))==0,"password mapping in panel crop");
            }
            graphics.FillRectangle(Brushes.White,686,327,3,16);
            Check(LoginVision.ChangedColumns(empty,LoginVision.Sample(b,LoginVision.Password))==0,"flashing caret is not a password");
            using(var mask=new SolidBrush(Color.FromArgb(105,40,5)))
            {
                graphics.FillRectangle(mask,691,332,4,5);
                Check(!LoginVision.BlankPassword(b),"a remaining mask disables fast path");
                graphics.FillRectangle(mask,699,332,4,5);
                Check(LoginVision.ChangedColumns(empty,LoginVision.Sample(b,LoginVision.Password))==8,"detect low contrast password masks");
                graphics.FillRectangle(mask,707,332,4,5);
                Check(LoginVision.ChangedColumns(empty,LoginVision.Sample(b,LoginVision.Password))==12,"longer masked password changes more columns");
            }
        }
    }
}
