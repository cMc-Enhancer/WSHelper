using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private readonly List<PlayerSession> players=new List<PlayerSession>();
        private PlayerSession player;
        private int playerOffset;
        private string playerNote;
        private int PlayerCount {get{return players.Count(s=>s.Enabled);}}
        private Rectangle PlayerMinus {get{return new Rectangle(184,OptionsY+14,36,34);}}
        private Rectangle PlayerPlus {get{return new Rectangle(294,OptionsY+14,36,34);}}
        private Rectangle PlayerReset {get{return new Rectangle(340,OptionsY+14,54,34);}}
        private Rectangle PlayerToggle {get{return new Rectangle(22,OptionsY+159,240,43);}}
        private Rectangle PlayerMinimize {get{return new Rectangle(273,OptionsY+159,133,43);}}

        private static string PlayerFile(PlayerSession s)
        {
            return s.Game.ProfileFile;
        }

        private void SavePlayer(PlayerSession s)
        {
            try
            {
                ProfileStore.Write(PlayerFile(s),"player",new[]{s.Enabled?"1":"0",s.Scale.ToString()});
                playerNote=null;
            }
            catch(IOException){playerNote="无法保存标注设置";}
            catch(UnauthorizedAccessException){playerNote="无法保存标注设置";}
        }

        private void LoadPlayer(PlayerSession s)
        {
            try
            {
                string file=PlayerFile(s);
                if(!File.Exists(file)) return;
                var lines=ProfileStore.Read(file,"player");
                int size;
                if(lines.Length<2 || !int.TryParse(lines[1],out size) || size<70 || size>160) return;
                s.Enabled=lines[0]=="1";
                s.Scale=size;
            }
            catch(IOException){playerNote="无法读取标注设置";}
            catch(UnauthorizedAccessException){playerNote="无法读取标注设置";}
        }

        private void RefreshPlayers()
        {
            playerOffset=Math.Max(0,Math.Min(games.Count-Rows,playerOffset));
            for(int i=players.Count-1;i>=0;i--)
            {
                var s=players[i];
                if(games.Exists(g=>s.Game.Same(g))) continue;
                if(s==player) player=null;
                s.Dispose();players.RemoveAt(i);
            }
            foreach(var game in games)
            {
                if(players.Exists(s=>s.Game.Same(game))) continue;
                var session=new PlayerSession(game);
                LoadPlayer(session);
                players.Add(session);
            }
            if(player==null) player=players.Find(s=>s.Enabled)??players.FirstOrDefault();
        }

        private int HitPlayer(Point p)
        {
            if(refresh.Contains(p)) return 10;
            for(int i=0;i<Rows && i+playerOffset<games.Count;i++) if(Row(i).Contains(p)) return i;
            if(player==null) return -1;
            if(PlayerToggle.Contains(p)) return 201;
            if(PlayerMinimize.Contains(p)) return 202;
            if(PlayerMinus.Contains(p)) return 203;
            if(PlayerPlus.Contains(p)) return 204;
            if(PlayerReset.Contains(p)) return 205;
            return -1;
        }

        private void ClickPlayer(int id)
        {
            if(id<0) return;
            if(id==10) {LoadGames();return;}
            if(id<Rows)
            {
                player=players.Find(s=>s.Game.Same(games[id+playerOffset]));
                playerNote=null;
            }
            else if(id==202) WindowState=FormWindowState.Minimized;
            else if(player!=null)
            {
                if(id==201) player.Enabled=!player.Enabled;
                if(id==203) player.Scale=Math.Max(70,player.Scale-10);
                if(id==204) player.Scale=Math.Min(160,player.Scale+10);
                if(id==205) player.Scale=100;
                SavePlayer(player);
                player.Step(time.ElapsedMilliseconds);
            }
            Invalidate();
        }

        private void PaintPlayer(Graphics g)
        {
            Theme.Text(g,"角色定位",68,13,194,35,22,Theme.Ink,true);
            Theme.Text(g,"每个窗口可单独开启，红框不拦截鼠标",69,46,327,20,13,Theme.Muted);
            int active=PlayerCount;
            Theme.Text(g,active+" 个已开启",296,17,110,30,13,active==0?Theme.Muted:Theme.Mint,true,true);
            DrawGameList(g);
            if(player==null) return;
            int y=OptionsY;
            Theme.Box(g,new Rectangle(22,y+2,384,58),Theme.Panel,Theme.Border,9);
            PlayerPanel.Draw(g,new Rectangle(36,y+20,22,24),false);
            Theme.Text(g,"红框大小",70,y+11,108,40,14,Theme.Ink,true);
            Button(g,PlayerMinus,"−",203,false);
            Theme.Text(g,player.Scale+"%",220,y+14,74,34,15,Theme.Ink,true,true,"Segoe UI");
            Button(g,PlayerPlus,"＋",204,false);
            Theme.Text(g,"还原",340,y+14,54,34,13,hover==205?Theme.Ink:Theme.Mint,false,true);
            Theme.Text(g,"实线跟随角色名牌，虚线表示临时估算的位置。",22,y+67,390,25,13,Theme.Ink);
            Theme.Text(g,"保持小地图展开，名牌被挡时可用黄点辅助定位。",22,y+92,390,23,13,Theme.Muted);
            string status=player.Enabled ? player.Status??"正在读取画面" : "开启后自动匹配底栏角色名。";
            Theme.Text(g,playerNote??status,22,y+119,385,29,13,
                playerNote!=null?Theme.Amber:player.Enabled?Theme.Mint:Theme.Muted);
            Button(g,PlayerToggle,player.Enabled?"停止标注":"开始标注",201,false,!player.Enabled);
            Button(g,PlayerMinimize,"最小化",202,false,player.Enabled);
        }
    }
}
