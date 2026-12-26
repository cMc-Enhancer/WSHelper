using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WSHelper
{
    internal sealed class LoginProfile
    {
        public readonly string Name;
        private readonly byte[] secret;
        private LoginProfile(string name,byte[] data) { Name=name; secret=data; }
        internal byte[] Encrypted { get { return (byte[])secret.Clone(); } }
        internal static LoginProfile FromEncrypted(byte[] data) { return new LoginProfile("",data); }
        public override string ToString() { return Name; }

        public static bool Valid(string text)
        {
            return !String.IsNullOrWhiteSpace(text) && text.Length<=128 && !Array.Exists(text.ToCharArray(),Char.IsControl);
        }

        public static LoginProfile Create(string name,string account,string password)
        {
            if(!Valid(name)||!Valid(account)||!Valid(password)) throw new ArgumentException();
            byte[] raw=Encoding.UTF8.GetBytes(account+"\0"+password);
            try { return new LoginProfile(name,Protect(raw)); }
            finally { Array.Clear(raw,0,raw.Length); }
        }
        public string[] Open()
        {
            byte[] raw=Unprotect(secret);
            try { return Encoding.UTF8.GetString(raw).Split('\0'); }
            finally { Array.Clear(raw,0,raw.Length); }
        }

        internal static byte[] Protect(byte[] data)
        {
            return ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser);
        }
        internal static byte[] Unprotect(byte[] data)
        {
            return ProtectedData.Unprotect(data,null,DataProtectionScope.CurrentUser);
        }
        internal static void Write(string path,byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllBytes(tmp,Protect(data));
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
        public static List<LoginProfile> Load(string path)
        {
            var list=new List<LoginProfile>();
            if(!File.Exists(path)) return list;
            using(var stream=new MemoryStream(Unprotect(File.ReadAllBytes(path))))
            using(var r=new BinaryReader(stream))
            {
                if(r.ReadString()!="WSLogin1") throw new InvalidDataException();
                while(stream.Position<stream.Length)
                {
                    string name=r.ReadString();
                    list.Add(new LoginProfile(name,Convert.FromBase64String(r.ReadString())));
                }
            }
            return list;
        }
        public static void Save(string path,List<LoginProfile> profiles)
        {
            using(var stream=new MemoryStream())
            using(var w=new BinaryWriter(stream))
            {
                w.Write("WSLogin1");
                foreach(var p in profiles) { w.Write(p.Name); w.Write(Convert.ToBase64String(p.secret)); }
                w.Flush();
                Write(path,stream.ToArray());
            }
        }
    }
}
