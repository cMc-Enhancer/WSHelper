using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using WSHelper;

internal static partial class Tests
{
    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return true; }
        return false;
    }

    private static string Sha256(byte[] data)
    {
        using (var hash = SHA256.Create())
        {
            var text = new StringBuilder();
            foreach (byte value in hash.ComputeHash(data)) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }

    private static void ServeOnce(TcpListener listener, byte[] body)
    {
        using (var client = listener.AcceptTcpClient())
        using (var stream = client.GetStream())
        {
            var buffer = new byte[8192];
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer, total, buffer.Length - total);
                if (read <= 0) break;
                total += read;
                if (Encoding.ASCII.GetString(buffer, 0, total).Contains("\r\n\r\n")) break;
            }
            string header = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " +
                body.Length + "\r\nConnection: close\r\n\r\n";
            byte[] bytes = Encoding.ASCII.GetBytes(header);
            stream.Write(bytes, 0, bytes.Length);
            stream.Write(body, 0, body.Length);
        }
    }

    private static T WithServer<T>(byte[] body, Func<string, T> client)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(delegate
            {
                try { ServeOnce(listener, body); }
                catch (SocketException) { }
                catch (IOException) { }
            });
            T result = client("http://127.0.0.1:" + port + "/");
            Check(server.Wait(5000), "update loopback server completed");
            return result;
        }
        finally { listener.Stop(); }
    }

    private static void UpdateChecks()
    {
        var history=ReleaseEntry.Initial();
        var response=@"[{""tag_name"":""v1.2.0"",""draft"":false,""prerelease"":false,""body"":""duplicate""},
            {""tag_name"":""v1.3.0"",""draft"":false,""prerelease"":false,""body"":""- first\n- second""},
            {""tag_name"":""v1.10.0"",""draft"":false,""prerelease"":false,""body"":""latest""},
            {""tag_name"":""v1.10.1"",""draft"":false,""prerelease"":true},
            {""tag_name"":""v1.11.0"",""draft"":true,""prerelease"":false},
            {""tag_name"":""v1.1.1"",""draft"":false,""prerelease"":false}]";
        ReleaseEntry.Append(history,response);
        Check(history.Count==3 && history[0].Version=="1.10.0" && history[2].Notes=="初版","history filters and sorts published versions");
        Check(history[1].Notes=="first\nsecond","history shows release notes");
        Check(UpdateService.CompareVersions("1.2.0", "1.1.1") > 0 &&
              UpdateService.CompareVersions("v1.2.0", "1.2.0") == 0 &&
              UpdateService.CompareVersions("1.1.10", "1.1.9") > 0 &&
              UpdateService.CompareVersions("1.2.0", "1.2.1") < 0, "update version compare");
        Check(Throws<FormatException>(delegate { UpdateService.CompareVersions("1.2", "1.2.0"); }) &&
              Throws<FormatException>(delegate { UpdateService.CompareVersions("1.a.0", "1.2.0"); }) &&
              Throws<FormatException>(delegate { UpdateService.CompareVersions("", "1.2.0"); }), "update version rejects invalid");

        var payload = new byte[150000];
        new Random(7).NextBytes(payload);
        string sha = Sha256(payload);
        string json = "{\"version\":\"v1.2.0\",\"file\":\"WSHelper-v1.2.0.exe\",\"sha256\":\"" + sha +
            "\",\"size\":" + payload.Length + ",\"notes\":\"\\u4fee\\u590d\\r\\n第二行\",\"extra\":[1,true,null]}";
        UpdateManifest manifest = UpdateService.ParseManifest(json);
        string releaseJson=@"{""tag_name"":""v1.2.0"",""draft"":false,""prerelease"":false,
            ""assets"":[{""name"":""WSHelper-v1.2.0.exe"",""id"":42,""size"":150000}]}";
        Check(UpdateService.AssetUrl(manifest).EndsWith("/download/v1.2.0/WSHelper-v1.2.0.exe") &&
              UpdateService.AssetApiUrl(releaseJson,manifest)=="https://api.github.com/repos/cMc-Enhancer/WSHelper/releases/assets/42",
              "download pinned release and trusted GitHub asset");
        Check(Throws<InvalidDataException>(delegate { UpdateService.AssetApiUrl(releaseJson.Replace("150000","150001"),manifest); }) &&
              Throws<InvalidDataException>(delegate { UpdateService.AssetApiUrl(releaseJson.Replace("1.2.0","1.2.1"),manifest); }),
              "alternate download rejects incorrect release or asset size");
        Check(manifest.Version == "1.2.0" && manifest.File == "WSHelper-v1.2.0.exe" && manifest.Sha256 == sha &&
              manifest.Size == payload.Length && manifest.Notes == "修复\r\n第二行", "update manifest parse");
        Check(UpdateService.ParseManifest("\uFEFF" + json).Version == "1.2.0", "update manifest accepts BOM");
        Check(Throws<InvalidDataException>(delegate { UpdateService.ParseManifest(json + "x"); }) &&
              Throws<InvalidDataException>(delegate { UpdateService.ParseManifest("{\"version\":\"1.2.0\",\"file\":\"../WSHelper.exe\",\"sha256\":\"" + sha + "\",\"size\":1}"); }) &&
              Throws<InvalidDataException>(delegate { UpdateService.ParseManifest("{\"version\":\"1.2.0\",\"file\":\"WSHelper.exe\",\"sha256\":\"abc\",\"size\":1}"); }) &&
              Throws<InvalidDataException>(delegate { UpdateService.ParseManifest("{\"version\":\"1.2.0\",\"file\":\"WSHelper.exe\",\"sha256\":\"" + sha + "\",\"size\":0}"); }),
              "update manifest rejects invalid");

        string dir = Path.Combine(Path.GetTempPath(), "wshelper-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string oldBase = UpdateService.BaseUrl;
        try
        {
            string official = Path.Combine(dir, "WSHelper-v1.1.1.exe");
            string renamed = Path.Combine(dir, "WSHelper.exe");
            Check(UpdateService.TargetPath(official, "1.2.0") == Path.GetFullPath(Path.Combine(dir, "WSHelper-v1.2.0.exe")) &&
                  UpdateService.TargetPath(renamed, "1.2.0") == Path.GetFullPath(renamed), "update target path");

            string file = Path.Combine(dir, "update.download");
            UpdateManifest fetched = WithServer(Encoding.UTF8.GetBytes(json), delegate(string root)
            {
                return UpdateService.FetchManifest(root + "update.json");
            });
            Check(fetched.Version == "1.2.0" && fetched.Notes == "修复\r\n第二行", "update manifest over loopback");

            int last = -1, updates = 0;
            WithServer(payload, delegate(string root)
            {
                UpdateService.BaseUrl = root + "download/";
                Check(UpdateService.AssetUrl(manifest) == root + "download/WSHelper-v1.2.0.exe", "update asset url");
                UpdateService.Download(manifest, file, delegate(int percent) { last = percent; updates++; }, delegate { return false; });
                return 0;
            });
            Check(last == 100 && updates > 1 && Sha256(File.ReadAllBytes(file)) == sha, "update download verified");
            WithServer(payload,delegate(string root)
            {
                UpdateService.BaseUrl="http://127.0.0.1:1/";
                int retries=0;
                UpdateService.DownloadWithRetry(manifest,file,delegate(int p){if(p<0) retries++;},null,
                    delegate {return root+"alternate";});
                Check(retries==1 && Sha256(File.ReadAllBytes(file))==sha,"failed connection switches to verified alternate");
                return 0;
            });

            byte[] altered = (byte[])payload.Clone();
            altered[0] ^= 0xff;
            bool checksumRejected = false, cancelled = false, sizeRejected = false;
            WithServer(altered, delegate(string root)
            {
                UpdateService.BaseUrl = root + "download/";
                try { UpdateService.Download(manifest, file, null, null); }
                catch (InvalidDataException) { checksumRejected = true; }
                return 0;
            });
            Check(checksumRejected && !File.Exists(file), "update download rejects checksum");
            WithServer(payload, delegate(string root)
            {
                UpdateService.BaseUrl = root + "download/";
                bool started=false;
                try { UpdateService.Download(manifest, file, delegate(int p){started=true;}, delegate { return started; }); }
                catch (OperationCanceledException) { cancelled = true; }
                return 0;
            });
            Check(cancelled && !File.Exists(file), "update download cancels");
            var shorter = new UpdateManifest { Version = manifest.Version, File = manifest.File, Sha256 = manifest.Sha256, Size = payload.Length + 1 };
            WithServer(payload, delegate(string root)
            {
                UpdateService.BaseUrl = root + "download/";
                try { UpdateService.Download(shorter, file, null, null); }
                catch (InvalidDataException) { sizeRejected = true; }
                return 0;
            });
            Check(sizeRejected && !File.Exists(file), "update download rejects size");

            File.WriteAllText(official, "old-official");
            string temp = Path.Combine(dir, "WSHelper-v1.2.0.exe.download");
            File.WriteAllText(temp, "new-official");
            string installed = UpdateService.Replace(temp, official, "1.2.0");
            Check(installed == Path.GetFullPath(Path.Combine(dir, "WSHelper-v1.2.0.exe")) &&
                  File.ReadAllText(installed) == "new-official" && !File.Exists(official) && !File.Exists(temp),
                  "update replaces versioned launcher");
            File.WriteAllText(renamed, "old-renamed");
            string temp2 = renamed + ".download";
            File.WriteAllText(temp2, "new-renamed");
            string installed2 = UpdateService.Replace(temp2, renamed, "1.2.1");
            Check(installed2 == Path.GetFullPath(renamed) && File.ReadAllText(renamed) == "new-renamed" &&
                  !File.Exists(Path.Combine(dir, "WSHelper-v1.2.1.exe")), "update overwrites renamed launcher");
        }
        finally
        {
            UpdateService.BaseUrl = oldBase;
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
