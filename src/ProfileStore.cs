using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WSHelper
{
    // Section values are numbered so existing rule encodings, empty positions
    // and user-captured icons survive round trips without delimiters changing.
    internal static class ProfileStore
    {
        internal static string Root {get{return Path.Combine(Program.ConfigDirectory,"Config");}}
        internal static string Settings {get{return Path.Combine(Root,"Settings.ini");}}
        internal static string Chat {get{return Path.Combine(Root,"Chat.ini");}}
        internal static string Waiting {get{return Path.Combine(Root,"Unassigned");}}
        internal static string Characters {get{return Path.Combine(Root,"Characters");}}
        internal static string Character(string id)
        {
            if(!Regex.IsMatch(id,@"\A[0-9A-F]{20}\z")) throw new IOException("无效的角色标识");
            return Path.Combine(Root,"Characters",id+".ini");
        }
        internal static string Pending(int pid,long handle)
        {
            return Path.Combine(Waiting,pid+"."+handle+".ini");
        }

        internal static string Resolve(CharacterId identity,string suggestion)
        {
            Directory.CreateDirectory(Characters);
            string match=null;
            foreach(var file in Directory.GetFiles(Characters,"*.ini"))
            {
                var info=Read(file,"Identity");
                if(info.Length==0) continue;
                if(info[0]==identity.Key) return file;
                if(info.Length>=2 && info[0]=="" && (identity.MatchesName(info[1]) ||
                    (!string.IsNullOrEmpty(suggestion) && suggestion==info[1]))) match=file;
            }
            return match??Character(identity.Key);
        }

        internal static void Attach(Game game,CharacterId identity,string suggestion,string file)
        {
            var binding=game.Binding;
            var info=Read(file,"Identity");
            string label=info.Length>1?info[1]:suggestion;
            if(string.IsNullOrWhiteSpace(label)) label="角色 "+identity.Key.Substring(0,6);
            if(info.Length<2 || info[0]!=identity.Key || info[1]!=label)
                Write(file,"Identity",new[]{identity.Key,label});
            if(binding.File==null) Import(Pending(game.Pid,game.Handle.ToInt64()),file,false);
            binding.Label=label;
            binding.Id=identity.Key;
            binding.File=file;
        }

        private static Dictionary<string,List<string>> Sections(string path)
        {
            var result=new Dictionary<string,List<string>>();
            if(!File.Exists(path)) return result;
            List<string> current=null;
            foreach(var line in File.ReadLines(path))
            {
                if(line.StartsWith("[") && line.EndsWith("]"))
                {
                    string key=line.Substring(1,line.Length-2);
                    if(result.ContainsKey(key)) throw new IOException("重复的配置项");
                    current=new List<string>();
                    result.Add(key,current);
                }
                else if(line.Length>0 && !line.StartsWith(";"))
                {
                    if(current==null || !line.StartsWith(current.Count+"=")) throw new IOException("配置格式有误");
                    current.Add(line.Substring(line.IndexOf('=')+1));
                }
            }
            return result;
        }
        private static void Commit(string path,Dictionary<string,List<string>> data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var w=new StreamWriter(temp,false,new UTF8Encoding(false)))
                    foreach(var pair in data)
                    {
                        w.WriteLine("["+pair.Key+"]");
                        int i=0;
                        foreach(string s in pair.Value) w.WriteLine((i++)+"="+s);
                    }
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally {if(File.Exists(temp)) File.Delete(temp);}
        }
        internal static string[] Read(string path,string section)
        {
            List<string> values;
            return Sections(path).TryGetValue(section,out values)?values.ToArray():new string[0];
        }
        internal static void Write(string path,string section,IEnumerable<string> lines)
        {
            var data=Sections(path);
            data[section]=lines.ToList();
            Commit(path,data);
        }
        internal static void Migrate()
        {
            Directory.CreateDirectory(Path.Combine(Root,"Characters"));
            foreach(string file in Directory.GetFiles(Program.ConfigDirectory,"WSHelper*.ini"))
            {
                string name=Path.GetFileName(file);
                string dest,section;
                switch(name.ToLowerInvariant())
                {
                    case "wshelper.ini":dest=Settings;section="Timer";break;
                    case "wshelper.network.ini":dest=Settings;section="Network";break;
                    case "wshelper.alert.ini":dest=Chat;section="Alert";break;
                    case "wshelper.chat.ini":dest=Chat;section="Chat";break;
                    default:
                        var m=Regex.Match(name,@"^WSHelper\.(player|buff|cooldown)\.(\d+)\.(\d+)\.ini$",RegexOptions.IgnoreCase);
                        if(!m.Success) continue;
                        dest=Path.Combine(Waiting,m.Groups[2].Value+"."+m.Groups[3].Value+".ini");
                        section=m.Groups[1].Value.ToLowerInvariant();
                        break;
                }
                var lines=File.ReadAllLines(file);
                var data=Sections(dest);
                if(!data.ContainsKey(section))
                {
                    Write(dest,section,lines);
                    if(!Read(dest,section).SequenceEqual(lines)) throw new IOException("配置迁移校验失败");
                }
                // Never replace a newer setting with a stale file on a second run.
                var backup=Directory.CreateDirectory(Path.Combine(Root,"Backup")).FullName;
                string copy=Path.Combine(backup,name+".bak");
                if(File.Exists(copy)) copy+="."+Guid.NewGuid().ToString("N");
                File.Move(file,copy);
            }
        }

        internal static void Import(string source,string dest,bool overwrite)
        {
            if(!File.Exists(source)) return;
            var data=Sections(dest);
            foreach(var pair in Sections(source))
            {
                if(!overwrite && data.ContainsKey(pair.Key) && !data[pair.Key].SequenceEqual(pair.Value)) return;
                data[pair.Key]=pair.Value;
            }
            Commit(dest,data);
            var backup=Directory.CreateDirectory(Path.Combine(Root,"Backup")).FullName;
            File.Move(source,Path.Combine(backup,Path.GetFileName(source)+"."+Guid.NewGuid().ToString("N")+".bak"));
        }
    }
}
