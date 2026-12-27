using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;

namespace WSHelper
{
    internal sealed class UpdateManifest
    {
        internal string Version;
        internal string File;
        internal string Sha256;
        internal long Size;
        internal string Notes;
    }

    internal static class UpdateService
    {
        internal const string DefaultBaseUrl = "https://github.com/cMc-Enhancer/WSHelper/releases/latest/download/";
        internal const string ManifestUrl = DefaultBaseUrl + "update.json";
        internal static string BaseUrl = DefaultBaseUrl;

        static UpdateService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        }

        internal static UpdateManifest ParseManifest(string json)
        {
            Dictionary<string, object> data = Json.ParseObject(json);
            var manifest = new UpdateManifest();
            manifest.Version = NormalizeVersion(RequiredString(data, "version"));
            manifest.File = RequiredString(data, "file");
            if (!IsPlainExeName(manifest.File))
                throw new InvalidDataException("更新清单中的文件名无效");
            manifest.Sha256 = RequiredString(data, "sha256").ToLowerInvariant();
            if (!IsSha256(manifest.Sha256))
                throw new InvalidDataException("更新清单中的校验值无效");
            manifest.Size = RequiredSize(data, "size");
            object notes;
            manifest.Notes = data.TryGetValue("notes", out notes) && notes is string ? (string)notes : "";
            return manifest;
        }

        internal static int CompareVersions(string left, string right)
        {
            int[] a = ParseVersion(left), b = ParseVersion(right);
            for (int i = 0; i < 3; i++)
                if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            return 0;
        }

        internal static string NormalizeVersion(string value)
        {
            int[] parts = ParseVersion(value);
            return parts[0] + "." + parts[1] + "." + parts[2];
        }

        private static int[] ParseVersion(string value)
        {
            if (string.IsNullOrEmpty(value)) throw new FormatException("版本号无效");
            string text = value.Trim();
            if (text.Length > 0 && (text[0] == 'v' || text[0] == 'V')) text = text.Substring(1);
            string[] parts = text.Split('.');
            if (parts.Length != 3) throw new FormatException("版本号无效");
            var result = new int[3];
            for (int i = 0; i < 3; i++)
            {
                if (parts[i].Length == 0) throw new FormatException("版本号无效");
                for (int j = 0; j < parts[i].Length; j++)
                    if (parts[i][j] < '0' || parts[i][j] > '9') throw new FormatException("版本号无效");
                int parsed;
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out parsed))
                    throw new FormatException("版本号无效");
                result[i] = parsed;
            }
            return result;
        }

        private static bool IsSha256(string value)
        {
            if (value.Length != 64) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        private static bool IsPlainExeName(string value)
        {
            return !string.IsNullOrEmpty(value) && value == Path.GetFileName(value) &&
                value.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && value != "." && value != ".." &&
                value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
        }

        private static string RequiredString(Dictionary<string, object> data, string key)
        {
            object value;
            if (!data.TryGetValue(key, out value) || !(value is string) || ((string)value).Length == 0)
                throw new InvalidDataException("更新清单缺少 " + key);
            return (string)value;
        }

        private static long RequiredSize(Dictionary<string, object> data, string key)
        {
            object value;
            if (!data.TryGetValue(key, out value)) throw new InvalidDataException("更新清单缺少 " + key);
            if (value is long && (long)value > 0) return (long)value;
            if (value is double && (double)value > 0 && (double)value <= long.MaxValue && Math.Floor((double)value) == (double)value)
            {
                double d = (double)value;
                if (d <= 9007199254740992d) return (long)d;
            }
            throw new InvalidDataException("更新清单中的文件大小无效");
        }

        internal static UpdateManifest FetchManifest(string url)
        {
            HttpWebRequest request = CreateRequest(url);
            request.Accept = "application/json";
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string text = reader.ReadToEnd();
                if (text.Length > 128 * 1024) throw new InvalidDataException("更新清单过大");
                return ParseManifest(text);
            }
        }

        internal static HttpWebRequest CreateRequest(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "WSHelper/" + Release.Number;
            request.Timeout = 12000;
            request.ReadWriteTimeout = 12000;
            request.AllowAutoRedirect = true;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.BypassCache);
            return request;
        }

        private const string ReleasesApi="https://api.github.com/repos/cMc-Enhancer/WSHelper/releases/";
        private const string TaggedBase="https://github.com/cMc-Enhancer/WSHelper/releases/download/";

        internal static string AssetUrl(UpdateManifest manifest)
        {
            string root=BaseUrl==DefaultBaseUrl ? TaggedBase+"v"+NormalizeVersion(manifest.Version)+"/" : BaseUrl;
            return root+Uri.EscapeDataString(manifest.File);
        }

        internal static string AssetApiUrl(string json,UpdateManifest manifest)
        {
            var release=Json.ParseObject(json);
            object assets,draft,preview;
            if(NormalizeVersion(RequiredString(release,"tag_name"))!=manifest.Version ||
               !release.TryGetValue("draft",out draft) || !false.Equals(draft) ||
               !release.TryGetValue("prerelease",out preview) || !false.Equals(preview) ||
               !release.TryGetValue("assets",out assets) || !(assets is List<object>))
                throw new InvalidDataException("未找到对应正式版本");
            foreach(var item in (List<object>)assets)
            {
                var asset=item as Dictionary<string,object>;
                if(asset==null || RequiredString(asset,"name")!=manifest.File) continue;
                if(RequiredSize(asset,"size")!=manifest.Size)
                    throw new InvalidDataException("发布附件大小与清单不符");
                return ReleasesApi+"assets/"+RequiredSize(asset,"id").ToString(CultureInfo.InvariantCulture);
            }
            throw new InvalidDataException("未找到对应版本的安装文件");
        }

        internal static string FindAsset(UpdateManifest manifest)
        {
            var request=CreateRequest(ReleasesApi+"tags/v"+NormalizeVersion(manifest.Version));
            request.Accept="application/vnd.github+json";
            using(var response=request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8))
                return AssetApiUrl(reader.ReadToEnd(),manifest);
        }

        internal static void Download(UpdateManifest manifest, string path, Action<int> progress, Func<bool> cancelled)
        {
            DownloadWithRetry(manifest,path,progress,cancelled,FindAsset);
        }

        internal static void DownloadWithRetry(UpdateManifest manifest,string path,Action<int> progress,
            Func<bool> cancelled,Func<UpdateManifest,string> alternative)
        {
            for(int attempt=0;;attempt++)
            {
                if(cancelled!=null && cancelled()) throw new OperationCanceledException();
                try
                {
                    string url=attempt==0?AssetUrl(manifest):attempt==1?alternative(manifest):
                        BaseUrl+Uri.EscapeDataString(manifest.File);
                    if(cancelled!=null && cancelled()) throw new OperationCanceledException();
                    DownloadOnce(url,manifest,path,progress,cancelled);
                    return;
                }
                catch(WebException ex)
                {
                    if(ex.Response!=null) ex.Response.Close();
                    if(attempt>=2 || ex.Status==WebExceptionStatus.TrustFailure ||
                        ex.Status==WebExceptionStatus.SecureChannelFailure) throw;
                    if(progress!=null) progress(-attempt-1);
                }
            }
        }

        private static void DownloadOnce(string url,UpdateManifest manifest,string path,Action<int> progress,Func<bool> cancelled)
        {
            HttpWebRequest request=CreateRequest(url);
            request.Accept="application/octet-stream";
            request.Timeout=30000;
            request.ReadWriteTimeout=60000;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (Stream stream = response.GetResponseStream())
                using (var hash = SHA256.Create())
                using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[65536];
                    long total = 0;
                    int lastProgress = -1;
                    int read;
                    while (true)
                    {
                        if (cancelled != null && cancelled()) throw new OperationCanceledException();
                        try { read=stream.Read(buffer,0,buffer.Length); }
                        catch(IOException ex) { throw new WebException("下载连接中断",ex,WebExceptionStatus.ReceiveFailure,null); }
                        if(read==0) break;
                        if(read>manifest.Size-total) throw new InvalidDataException("更新文件超出清单大小");
                        file.Write(buffer, 0, read);
                        hash.TransformBlock(buffer, 0, read, null, 0);
                        total += read;
                        int percent = (int)Math.Min(99L, total * 100L / manifest.Size);
                        if (progress != null && percent != lastProgress)
                        {
                            lastProgress = percent;
                            progress(percent);
                        }
                    }
                    hash.TransformFinalBlock(new byte[0], 0, 0);
                    if (total != manifest.Size)
                        throw new InvalidDataException("更新文件大小不一致");
                    if (!string.Equals(Hex(hash.Hash), manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("更新文件校验失败");
                    if (progress != null) progress(100);
                }
            }
            catch
            {
                TryDelete(path);
                throw;
            }
        }

        private static string Hex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) text.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        internal static string TargetPath(string launcherPath, string version)
        {
            if (string.IsNullOrEmpty(launcherPath)) throw new InvalidOperationException("缺少启动器路径");
            string full = Path.GetFullPath(launcherPath);
            string directory = Path.GetDirectoryName(full);
            string name = Path.GetFileName(full);
            string normalized = NormalizeVersion(version);
            string prefix = "WSHelper-v";
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                name.Length > prefix.Length + 4)
            {
                string middle = name.Substring(prefix.Length, name.Length - prefix.Length - 4);
                try
                {
                    ParseVersion(middle);
                    return Path.Combine(directory, "WSHelper-v" + normalized + ".exe");
                }
                catch (FormatException) { }
            }
            return full;
        }

        internal static string Replace(string tempPath, string launcherPath, string version)
        {
            string target = TargetPath(launcherPath, version);
            if (File.Exists(target)) File.Replace(tempPath, target, null, true);
            else File.Move(tempPath, target);
            if (!string.Equals(Path.GetFullPath(launcherPath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(launcherPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return target;
        }

        internal static void Launch(string exePath, int waitPid)
        {
            string full = Path.GetFullPath(exePath);
            var info = new ProcessStartInfo(full, "--wait " + waitPid.ToString(CultureInfo.InvariantCulture));
            info.UseShellExecute = false;
            info.WorkingDirectory = Path.GetDirectoryName(full);
            Process.Start(info);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal sealed class Json
        {
            private readonly string text;
            private int index;

            private Json(string text)
            {
                this.text = text;
                index = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;
            }

            internal static Dictionary<string, object> ParseObject(string text)
            {
                var result=Parse(text) as Dictionary<string, object>;
                if(result==null) throw new InvalidDataException("更新清单格式错误");
                return result;
            }

            internal static object Parse(string text)
            {
                if (text == null) throw new InvalidDataException("更新清单为空");
                var reader = new Json(text);
                object value = reader.ReadValue();
                reader.SkipWhite();
                if (reader.index != reader.text.Length) throw reader.Fail();
                return value;
            }

            private InvalidDataException Fail()
            {
                return new InvalidDataException("更新清单格式错误");
            }

            private void SkipWhite()
            {
                while (index < text.Length && (text[index] == ' ' || text[index] == '\t' || text[index] == '\r' || text[index] == '\n'))
                    index++;
            }

            private object ReadValue()
            {
                SkipWhite();
                if (index >= text.Length) throw Fail();
                char c = text[index];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't' && Match("true")) return true;
                if (c == 'f' && Match("false")) return false;
                if (c == 'n' && Match("null")) return null;
                if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                throw Fail();
            }

            private bool Match(string literal)
            {
                if (index + literal.Length > text.Length || string.CompareOrdinal(text, index, literal, 0, literal.Length) != 0)
                    throw Fail();
                index += literal.Length;
                return true;
            }

            private Dictionary<string, object> ReadObject()
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                index++;
                SkipWhite();
                if (index < text.Length && text[index] == '}')
                {
                    index++;
                    return result;
                }
                while (true)
                {
                    SkipWhite();
                    if (index >= text.Length || text[index] != '"') throw Fail();
                    string key = ReadString();
                    SkipWhite();
                    if (index >= text.Length || text[index] != ':') throw Fail();
                    index++;
                    result[key] = ReadValue();
                    SkipWhite();
                    if (index >= text.Length) throw Fail();
                    if (text[index] == '}')
                    {
                        index++;
                        return result;
                    }
                    if (text[index] != ',') throw Fail();
                    index++;
                }
            }

            private List<object> ReadArray()
            {
                var result = new List<object>();
                index++;
                SkipWhite();
                if (index < text.Length && text[index] == ']')
                {
                    index++;
                    return result;
                }
                while (true)
                {
                    result.Add(ReadValue());
                    SkipWhite();
                    if (index >= text.Length) throw Fail();
                    if (text[index] == ']')
                    {
                        index++;
                        return result;
                    }
                    if (text[index] != ',') throw Fail();
                    index++;
                }
            }

            private string ReadString()
            {
                index++;
                var result = new StringBuilder();
                while (index < text.Length)
                {
                    char c = text[index++];
                    if (c == '"') return result.ToString();
                    if (c < ' ') throw Fail();
                    if (c != '\\')
                    {
                        result.Append(c);
                        continue;
                    }
                    if (index >= text.Length) throw Fail();
                    char escape = text[index++];
                    switch (escape)
                    {
                        case '"': result.Append('"'); break;
                        case '\\': result.Append('\\'); break;
                        case '/': result.Append('/'); break;
                        case 'b': result.Append('\b'); break;
                        case 'f': result.Append('\f'); break;
                        case 'n': result.Append('\n'); break;
                        case 'r': result.Append('\r'); break;
                        case 't': result.Append('\t'); break;
                        case 'u':
                            if (index + 4 > text.Length) throw Fail();
                            int code;
                            if (!int.TryParse(text.Substring(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                throw Fail();
                            result.Append((char)code);
                            index += 4;
                            break;
                        default: throw Fail();
                    }
                }
                throw Fail();
            }

            private object ReadNumber()
            {
                int start = index;
                if (text[index] == '-') index++;
                while (index < text.Length && ((text[index] >= '0' && text[index] <= '9') ||
                    text[index] == '.' || text[index] == 'e' || text[index] == 'E' || text[index] == '+' || text[index] == '-'))
                    index++;
                string token = text.Substring(start, index - start);
                long whole;
                if (token.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 &&
                    long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out whole))
                    return whole;
                double number;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    return number;
                throw Fail();
            }
        }
    }
}
