using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace WSHelper
{
    internal static class StartupCheck
    {
        private const string Title="WSHelper · 运行环境检测";
        private static Process installation;
        private static readonly Timer progress=new Timer { Interval=750 };
        private static string Preference
        {
            get
            {
#if TEST_NO_OCR
                return Path.Combine(Program.ConfigDirectory,"test-skip-ocr");
#else
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WSHelper","skip-ocr");
#endif
            }
        }

        // Keep optional WinRT types out of the caller's JIT compilation.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProbeOcr()
        {
#if TEST_NO_OCR
            return false;
#else
            return ChatReader.CreateChineseEngine()!=null;
#endif
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProbeCapture()
        {
#if TEST_NO_CAPTURE
            return false;
#else
            return Windows.Foundation.Metadata.ApiInformation.IsApiContractPresent(
                "Windows.Foundation.UniversalApiContract",8) &&
                Windows.Graphics.Capture.GraphicsCaptureSession.IsSupported();
#endif
        }

        private static bool Available(Func<bool> probe)
        {
            try {return probe();}
            catch(Exception) {return false;}
        }

        internal static void Run(Form owner)
        {
            if(installation!=null)
            {
                MessageBox.Show(owner,"Windows 正在安装中文组件。完成后会自动重新检测。",Title);
                return;
            }
            bool capture=Available(ProbeCapture);
            bool ocr=Available(ProbeOcr);
            if(!capture)
                MessageBox.Show(owner,"后台窗口捕获不可用。请检查系统版本（Windows 10 1903 或更新版本）和屏幕捕获权限。\n\n仍可继续使用。监测时请让游戏画面保持可见。",
                    Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            if(ocr)
            {
                if(owner!=null && capture) MessageBox.Show(owner,
                    ".NET Framework、后台窗口捕获和简体中文 OCR 均可用。",Title);
                return;
            }
            bool muted=File.Exists(Preference);
            if(muted && owner==null) return;
            using(var form=new Form {
                Text=Title, FormBorderStyle=FormBorderStyle.FixedDialog,
                StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
                MinimizeBox=false, MaximizeBox=false, ShowInTaskbar=owner==null,
                Font=new Font("Microsoft YaHei UI",9F), AutoScaleMode=AutoScaleMode.Dpi,
                AutoScaleDimensions=new SizeF(96,96), ClientSize=new Size(456,222),
                BackColor=Color.White, Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)})
            {
                var heading=new Label {Text="简体中文 OCR 暂不可用",AutoSize=true,
                    Font=new Font(form.Font.FontFamily,13F,FontStyle.Bold),Location=new Point(20,17)};
                var details=new Label {Bounds=new Rectangle(21,58,417,85),
                    Text="异常状态预警将使用内置字形匹配，部分灰字可能漏报。其他功能仍可使用。\n\n安装需联网并授权 Windows 添加简体中文基础组件和 OCR。"};
                var skip=new CheckBox {Text="下次不再提醒",AutoSize=true,Location=new Point(23,145),Checked=muted};
                var install=new Button {Text="立即安装",Bounds=new Rectangle(216,174,104,33)};
                var later=new Button {Text="跳过并继续",Bounds=new Rectangle(330,174,104,33),DialogResult=DialogResult.Cancel};
                install.Click+=delegate{form.DialogResult=DialogResult.OK;};
                form.Controls.AddRange(new Control[]{heading,details,skip,install,later});
                form.CancelButton=later;
                form.AcceptButton=later;
                bool requested=form.ShowDialog(owner)==DialogResult.OK;
                if(muted!=skip.Checked)
                {
                    try
                    {
                        if(skip.Checked)
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(Preference));
                            File.WriteAllText(Preference,"1");
                        }
                        else File.Delete(Preference);
                    }
                    catch(Exception) {MessageBox.Show(owner,"无法保存提醒偏好。可在首页按 F1 重新检测。",Title);}
                }
                if(requested) Install(owner);
            }
        }

        private static void Install(Form owner)
        {
            string result;
            try
            {
                var start=new ProcessStartInfo {
                    FileName=Path.Combine(Environment.SystemDirectory,"dism.exe"),
                    WorkingDirectory=Environment.SystemDirectory,UseShellExecute=true,Verb="runas",
                    Arguments="/Online /Add-Capability /CapabilityName:Language.Basic~~~zh-CN~0.0.1.0 "+
                        "/CapabilityName:Language.OCR~~~zh-CN~0.0.1.0 /NoRestart"};
                installation=Process.Start(start);
                if(installation==null) throw new InvalidOperationException("无法启动 DISM。");
                // The dashboard continues running while Windows downloads language components.
                progress.Tick+=CheckInstallation;
                progress.Start();
                return;
            }
            catch(Win32Exception ex) { result=ex.NativeErrorCode==1223?"已取消安装。":"无法启动 Windows 安装工具。"+ex.Message; }
            catch(Exception ex) {result="无法完成安装。"+ex.Message;}
            if(!Available(ProbeOcr)) result+="\n异常状态预警继续使用字形匹配。可在首页按 F1 重试。";
            MessageBox.Show(owner,result,Title);
        }

        private static void CheckInstallation(object sender,EventArgs args)
        {
            if(!installation.HasExited) return;
            progress.Stop();
            progress.Tick-=CheckInstallation;
            int code=installation.ExitCode;
            installation.Dispose();
            installation=null;
            string result;
            if(Available(ProbeOcr)) result="已检测到简体中文 OCR。已开启的聊天监测请停用后重新开启。";
            else if(code==3010) result="安装完成，请在方便时重启 Windows。";
            else if(code==0) result="Windows 已完成安装，OCR 尚未就绪。请重启 WSHelper 后按 F1 复查。";
            else result="安装未完成（0x"+code.ToString("X8")+"）。请检查网络和 Windows 更新服务，按 F1 重试。";
            MessageBox.Show(result,Title);
        }
    }
}
