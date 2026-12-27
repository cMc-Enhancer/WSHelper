using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WSHelper
{
    internal sealed partial class Dashboard
    {
        private enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

        private static Rectangle UpdateButton { get { return new Rectangle(22, LoginTile.Bottom + 14, 244, 42); } }

        private static Rectangle HistoryButton { get { return new Rectangle(276,UpdateButton.Y,130,42); } }
        private UpdateState updateState;
        private UpdateManifest pendingUpdate;
        private int updateProgress;
        private string updateMessage;
        private int updateRequest;
        private long autoUpdateAt = 0;
        private bool autoUpdatePending = false;
        private volatile bool closing;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
#if !UI_TESTS && !TEST_NO_OCR && !TEST_NO_CAPTURE
            if (Program.LauncherPath != null && !autoUpdatePending)
            {
                autoUpdatePending = true;
                autoUpdateAt = time.ElapsedMilliseconds + 1200;
            }
#endif
        }

        private void UpdateTick(long now)
        {
            if (!autoUpdatePending || now < autoUpdateAt) return;
            autoUpdatePending = false;
            BeginUpdateCheck(false);
        }

        private void ClickUpdate()
        {
            if (updateState == UpdateState.Checking || updateState == UpdateState.Downloading || updateState == UpdateState.Installing)
                return;
            if (Program.LauncherPath == null)
            {
                updateState = UpdateState.Failed;
                updateMessage = "仅支持从发布版 exe 启动";
                Invalidate();
                return;
            }
            autoUpdatePending = false;
            if (updateState == UpdateState.Available && pendingUpdate != null)
            {
                ConfirmUpdate(pendingUpdate);
                return;
            }
            BeginUpdateCheck(true);
        }

        private void BeginUpdateCheck(bool manual)
        {
            if (updateState == UpdateState.Checking || updateState == UpdateState.Downloading || updateState == UpdateState.Installing)
                return;
            int id = ++updateRequest;
            updateState = UpdateState.Checking;
            updateMessage = null;
            Invalidate();
            Task.Run(delegate
            {
                UpdateManifest manifest = null;
                Exception error = null;
                try { manifest = UpdateService.FetchManifest(UpdateService.ManifestUrl); }
                catch (Exception ex) { error = ex; }
                PostUpdate(delegate
                {
                    if (closing || id != updateRequest) return;
                    if (error != null)
                    {
                        updateState = UpdateState.Failed;
                        updateMessage = "检查失败，点击重试";
                        Invalidate();
                        if (manual)
                            MessageBox.Show(this, "检查更新失败：\n" + DescribeUpdateError(error),
                                "WSHelper · 检查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (UpdateService.CompareVersions(manifest.Version, Release.Number) > 0)
                    {
                        pendingUpdate = manifest;
                        updateState = UpdateState.Available;
                        Invalidate();
                        ConfirmUpdate(manifest);
                    }
                    else
                    {
                        pendingUpdate = null;
                        updateState = UpdateState.UpToDate;
                        Invalidate();
                        if (manual)
                            MessageBox.Show(this, "当前已是最新版本 v" + Release.Number + "。",
                                "WSHelper · 检查更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                });
            });
        }

        private void ConfirmUpdate(UpdateManifest manifest)
        {
            if (Program.LauncherPath == null || updateState == UpdateState.Downloading || updateState == UpdateState.Installing)
                return;
            string notes = (manifest.Notes ?? "").Trim();
            if (notes.Length > 1500) notes = notes.Substring(0, 1500) + "\n…";
            string text = "发现新版本 v" + manifest.Version + "（当前 v" + Release.Number + "）。\n\n" +
                (notes.Length == 0 ? "本次更新未附说明。" : notes) +
                "\n\n是否立即下载并安装？安装完成后程序会自动重启，正在运行的监测会停止。";
            if (MessageBox.Show(this, text, "WSHelper · 发现新版本", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;
            BeginUpdateDownload(manifest);
        }

        private void BeginUpdateDownload(UpdateManifest manifest)
        {
            if (Program.LauncherPath == null) return;
            string temp;
            try { temp = UpdateService.TargetPath(Program.LauncherPath, manifest.Version) + ".download"; }
            catch (Exception ex)
            {
                int failedId = ++updateRequest;
                FailUpdate(failedId, ex);
                return;
            }
            int id = ++updateRequest;
            updateState = UpdateState.Downloading;
            updateProgress = 0;
            updateMessage = null;
            Invalidate();
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Task.Run(delegate
            {
                Exception error = null;
                try
                {
                    UpdateService.Download(manifest, temp,
                        delegate(int percent) { PostUpdate(delegate
                        {
                            if (closing || id != updateRequest || updateState != UpdateState.Downloading) return;
                            updateProgress = percent;
                            Invalidate();
                        }); },
                        delegate { return closing; });
                }
                catch (Exception ex) { error = ex; }
                PostUpdate(delegate
                {
                    if (closing || id != updateRequest) return;
                    if (error != null)
                    {
                        if (error is OperationCanceledException) return;
                        FailUpdate(id, error);
                        return;
                    }
                    FinishUpdate(id, manifest, temp);
                });
            });
        }

        private void FailUpdate(int id, Exception error)
        {
            if (id != updateRequest) return;
            updateState = UpdateState.Failed;
            updateMessage = "更新失败，点击重试";
            Invalidate();
            string message="更新失败：\n"+DescribeUpdateError(error);
            if(error is System.Net.WebException && pendingUpdate!=null)
            {
                string tag="v"+pendingUpdate.Version;
                if(MessageBox.Show(this,message+"\n\n是否用浏览器打开 "+tag+" 的 GitHub 发布页？"+
                    "\n可手动下载 EXE，放在原程序目录内，保留 Config 文件夹。",
                    "WSHelper · 下载失败",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)
                {
                    string url="https://github.com/cMc-Enhancer/WSHelper/releases/tag/"+tag;
                    try { Process.Start(new ProcessStartInfo(url){UseShellExecute=true}); }
                    catch(System.ComponentModel.Win32Exception) { MessageBox.Show(this,url,"WSHelper · 手动下载"); }
                }
                return;
            }
            MessageBox.Show(this, message,
                "WSHelper · 检查更新", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void FinishUpdate(int id, UpdateManifest manifest, string temp)
        {
            if (id != updateRequest) return;
            updateState = UpdateState.Installing;
            Invalidate();
            try
            {
                string installed = UpdateService.Replace(temp, Program.LauncherPath, manifest.Version);
                UpdateService.Launch(installed, Process.GetCurrentProcess().Id);
                closing = true;
                Close();
            }
            catch (Exception ex)
            {
                try { File.Delete(temp); } catch (Exception) { }
                FailUpdate(id, ex);
            }
        }

        private static string DescribeUpdateError(Exception error)
        {
            if (error is UnauthorizedAccessException)
                return "无法写入程序所在目录，请将 WSHelper 放在可写目录后重试。";
            var web = error as System.Net.WebException;
            if (web != null)
            {
                if (web.Status == System.Net.WebExceptionStatus.Timeout || web.Status == System.Net.WebExceptionStatus.ConnectFailure)
                    return "无法连接更新服务器，请检查网络后重试。";
                var response = web.Response as System.Net.HttpWebResponse;
                if (response != null && response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return "尚未找到发布版本，请稍后重试。";
                return "网络请求失败：" + web.Message;
            }
            return error.Message;
        }

        private void PostUpdate(Action action)
        {
            if (closing || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        private void DrawUpdateButton(Graphics g)
        {
            Rectangle r = UpdateButton;
            bool busy = updateState == UpdateState.Checking || updateState == UpdateState.Downloading || updateState == UpdateState.Installing;
            bool active = hover == 43 && !busy;
            Theme.Box(g, r, active ? Color.FromArgb(25, 33, 44) : Theme.Panel, active ? Theme.Mint : Theme.Border, 11);
            int y = r.Top + r.Height / 2;
            Color iconColor = updateState == UpdateState.Available ? Theme.Mint : updateState == UpdateState.Failed ? Theme.Amber : Theme.Muted;
            using (var pen = new Pen(iconColor, 2))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawArc(pen, 38, y - 8, 16, 16, -60, 290);
                g.DrawLines(pen, new[] { new Point(47, y - 11), new Point(53, y - 9), new Point(52, y - 3) });
            }
            var log=HistoryButton;
            Theme.Box(g,log,hover==45?Color.FromArgb(25,33,44):Theme.Panel,hover==45?Theme.Mint:Theme.Border,11);
            using(var pen=new Pen(Theme.Muted,1.6f))
            {
                for(int i=-1;i<=1;i++)
                {
                    g.DrawLine(pen,298,y+i*6,300,y+i*6);
                    g.DrawLine(pen,304,y+i*6,316,y+i*6);
                }
            }
            Theme.Text(g,"更新日志",326,log.Y,76,log.Height,14,Theme.Ink,true);
            string status;
            Color color;
            switch (updateState)
            {
                case UpdateState.Checking:
                    status = "正在检查更新…";
                    color = Theme.Muted;
                    break;
                case UpdateState.UpToDate:
                    status = "检查更新";
                    color = Theme.Muted;
                    break;
                case UpdateState.Available:
                    status = "更新至 v" + pendingUpdate.Version;
                    color = Theme.Mint;
                    break;
                case UpdateState.Downloading:
                    status = updateProgress==-1 ? "正在切换下载地址…" :
                        updateProgress==-2 ? "正在重新连接…" : "正在下载 " + updateProgress + "%";
                    color = Theme.Mint;
                    break;
                case UpdateState.Installing:
                    status = "正在安装并重启…";
                    color = Theme.Mint;
                    break;
                case UpdateState.Failed:
                    status = updateMessage ?? "检查失败，点击重试";
                    color = Theme.Amber;
                    break;
                default:
                    status = "检查更新";
                    color = Theme.Muted;
                    break;
            }
            bool idle=updateState==UpdateState.Idle || updateState==UpdateState.UpToDate;
            Theme.Text(g,status,66,r.Top,idle?90:190,r.Height,14,idle?Theme.Ink:color,true);
            if(idle) Theme.Text(g,(updateState==UpdateState.UpToDate?"最新 ":"")+"v"+Release.Number,
                150,r.Top,108,r.Height,13,Theme.Muted,false,true);
        }
    }
}
