using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private void RestoreTimerLayout(string[] lines)
        {
            if(lines.Length<4) return;
            int.TryParse(lines[2],out position);
            int x,y,percent;
            hud.CustomPosition=null;
            if(lines.Length>=8 && int.TryParse(lines[6],out x) && int.TryParse(lines[7],out y)
                && Math.Abs((long)x)<1000000 && Math.Abs((long)y)<1000000)
                hud.CustomPosition=new Point(x,y);
            hud.RestoreOffset(lines,8);
            if(position<0 || position>=positions.Length ||
                (position==Overlay.Free && !hud.CustomPosition.HasValue)) position=0;
            if(lines.Length>4 && int.TryParse(lines[4],out percent) && percent>0) hud.ChangeSize(percent,false);
            locked=lines.Length>5 && lines[5]=="1";
        }
        private void LoadTimerProfile(Game game)
        {
            if(game.Binding.Id==null) return;
            try {RestoreTimerLayout(ProfileStore.Read(game.ProfileFile,"Timer"));}
            catch(IOException){message="无法读取角色的倒计时设置";}
            catch(UnauthorizedAccessException){message="无法读取角色的倒计时设置";}
        }
        private void LoadChatProfile(Game game)
        {
            if(game.Binding.Id==null) return;
            try
            {
                var lines=ProfileStore.Read(game.ProfileFile,"Chat");
                if(lines.Length>4) ChatDebuff.Restore(debuffs,lines.Skip(4));
                LoadAlertLayout(game.ProfileFile);
            }
            catch(IOException){chatNote="无法读取角色的预警设置";}
            catch(UnauthorizedAccessException){chatNote="无法读取角色的预警设置";}
        }

        private static bool Target(Game game,string[] lines,int index)
        {
            if(lines.Length<4) return false;
            if(lines.Length>index && lines[index].Length>1) return lines[index]==game.Binding.Id;
            return lines[0]==game.Pid.ToString() && lines[1]==game.Handle.ToInt64().ToString();
        }

        private void BindCharacter(Game game,CharacterId id,string file)
        {
            var b=game.Binding;
            bool changed=b.Id!=null && b.Id!=id.Key;
            ProfileStore.Attach(game,id,b.Suggestion,file);
            b.Current=id;
            var old=buffSessions.Find(s=>s.Game.Same(game));
            var marker=players.Find(s=>s.Game.Same(game));
            bool buffSelected=old==buffs,cdSelected=old==cooldownSelection,playerSelected=marker==player;
            if(old!=null) {old.Dispose();buffSessions.Remove(old);}
            if(marker!=null) {marker.Dispose();players.Remove(marker);}
            RefreshBuffs();
            RefreshPlayers();
            if(buffSelected) buffs=buffSessions.Find(s=>s.Game.Same(game));
            if(cdSelected) cooldownSelection=buffSessions.Find(s=>s.Game.Same(game));
            if(playerSelected) player=players.Find(s=>s.Game.Same(game));

            // A timer and a chat watch each have just one target. Never take a
            // target away from another character because a third window opened.
            var timer=ProfileStore.Read(settings,"Timer");
            if(changed && game.Same(selected)) {Stop(false);selected=null;}
            if(Target(game,timer,10))
            {
                selected=game;
                offset=Math.Max(0,games.IndexOf(game)-Rows+1);
                LoadTimerProfile(game);
                if(timer[3]=="1" && (monitor==null || !monitor.Game.Same(game))) Start();
                else Save();
            }
            else if(game.Same(selected)) LoadTimerProfile(game);

            var chat=ProfileStore.Read(chatFile,"Chat");
            if(changed && game.Same(chatSelection))
            {
                if(watch!=null) watch.Dispose();
                watch=null;chatEnabled=false;chatSelection=null;alert.Dismiss();
            }
            if(Target(game,chat,2))
            {
                chatSelection=game;
                chatOffset=Math.Max(0,games.IndexOf(game)-Rows+1);
                LoadChatProfile(game);
                chatEnabled=chat[3]=="1" && debuffs.Any(d=>d.Enabled);
                ApplyChat();
            }
            else if(game.Same(chatSelection)) LoadChatProfile(game);
            buffTick=hudAt=0;
            Invalidate();
        }

        private void CheckCharacters(long now)
        {
            if(!Enabled || hud.Interacting || alert.Interacting) return;
            foreach(var game in games)
            {
                var b=game.Binding;
                if(b.Pending!=null && b.Pending.IsCompleted)
                {
                    var task=b.Pending;
                    b.Pending=null;
                    var id=task.Status==TaskStatus.RanToCompletion?task.Result:null;
                    if(id==null || !game.Update() || game.Minimized) b.Candidate=null;
                    else if(id.Key==b.Id) b.Candidate=null;
                    else if(id.Key!=b.Candidate) {b.Candidate=id.Key;b.Next=now+300;b.BackgroundAt=0;}
                    else
                    {
                        try
                        {
                            BindCharacter(game,id,ProfileStore.Resolve(id,b.Suggestion));
                            b.Candidate=null;
                        }
                        catch(IOException){b.Label="配置读写失败";}
                        catch(UnauthorizedAccessException){b.Label="配置目录不可写";}
                    }
                }
                if(b.Pending!=null || now<b.Next || game.Minimized) continue;
                b.Next=now+(b.Id==null?1600:3500);
                bool background=now>=b.BackgroundAt;
                if(background) b.BackgroundAt=now+(b.Id==null?4500:30000);
                var target=game.ForChat();
                b.Pending=Task.Run(delegate {
                    var id=CharacterId.Scan(target,background);
                    if(id!=null && id.Key!=b.Id && id.Key==b.Candidate)
                        b.Suggestion=id.Suggest();
                    return id;
                });
            }
        }

        private void ChooseProfile(Game game)
        {
            var b=game.Binding;
            if(b.Current==null || b.Candidate!=null)
            {
                b.Next=b.BackgroundAt=0;
                MessageBox.Show(this,"请先进入游戏，露出底部角色名并等待识别，再右键此窗口。","角色配置");
                return;
            }
            try
            {
                using(var dialog=new Form {Text="角色配置 · PID "+game.Pid,StartPosition=FormStartPosition.CenterParent,
                    ClientSize=new Size(412,197),FormBorderStyle=FormBorderStyle.FixedDialog,
                    MinimizeBox=false,MaximizeBox=false,Font=new Font("Microsoft YaHei UI",9F)})
                {
                    var name=new TextBox {Text=b.Label,MaxLength=20,Bounds=new Rectangle(20,43,370,26)};
                    var choices=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(20,105,370,26)};
                    choices.Items.Add("保留当前角色设置");
                    var files=Directory.GetFiles(ProfileStore.Characters,"*.ini")
                        .Where(f=>f!=b.File && ProfileStore.Read(f,"Identity").FirstOrDefault()=="")
                        .Concat(Directory.Exists(ProfileStore.Waiting)?Directory.GetFiles(ProfileStore.Waiting,"*.ini"):new string[0]).ToArray();
                    foreach(var f in files) choices.Items.Add(Path.GetFileNameWithoutExtension(f));
                    choices.SelectedIndex=0;
                    var ok=new Button {Text="保存",DialogResult=DialogResult.OK,Bounds=new Rectangle(295,149,95,31)};
                    var cancel=new Button {Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(190,149,95,31)};
                    dialog.Controls.AddRange(new Control[]{new Label {Text="角色备注（自动恢复依据底栏字形）",AutoSize=true,Location=new Point(18,17)},name,
                        new Label {Text="认领旧配置（覆盖相同功能的设置）",AutoSize=true,Location=new Point(18,80)},choices,ok,cancel});
                    dialog.AcceptButton=ok;dialog.CancelButton=cancel;
                    if(dialog.ShowDialog(this)!=DialogResult.OK || !game.Update() || !games.Exists(g=>g.Same(game))) return;
                    string label=name.Text.Trim();
                    if(choices.SelectedIndex>0)
                    {
                        string source=files[choices.SelectedIndex-1];
                        var info=ProfileStore.Read(source,"Identity");
                        if(info.Length>1 && label==b.Label) label=info[1];
                        ProfileStore.Import(source,b.File,true);
                    }
                    if(label.Length>0) ProfileStore.Write(b.File,"Identity",new[]{b.Id,label});
                    BindCharacter(game,b.Current,b.File);
                }
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,"无法保存角色配置");}
        }
    }
}
