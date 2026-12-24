#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shlobj.h>
#include <string>
#include <vector>
#include "Version.h"

static const wchar_t title[]=L"WSHelper · 运行环境检测";
static bool Supported() {
    SYSTEM_INFO info={};
    GetNativeSystemInfo(&info);
    if (info.wProcessorArchitecture!=PROCESSOR_ARCHITECTURE_AMD64 &&
        info.wProcessorArchitecture!=PROCESSOR_ARCHITECTURE_ARM64) {
        MessageBoxW(nullptr,L"WSHelper 需要支持 x64 应用的 64 位 Windows。",title,MB_ICONWARNING);
        return false;
    }
    DWORD release=0, size=sizeof(release);
    RegGetValueW(HKEY_LOCAL_MACHINE,L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v4\\Full",
        L"Release",RRF_RT_REG_DWORD|RRF_SUBKEY_WOW6464KEY,nullptr,&release,&size);
#ifdef TEST_NO_FRAMEWORK
    release=0;
#endif
    if(release>=528040) return true;
    const wchar_t url[]=L"https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48";
    if(MessageBoxW(nullptr,L"未检测到 .NET Framework 4.8 或更高版本。\n\n"
       L"是否打开微软官方下载页？请选择运行时（Runtime），安装后重新打开 WSHelper。",
       title,MB_YESNO|MB_ICONWARNING)==IDYES &&
       (INT_PTR)ShellExecuteW(nullptr,L"open",url,nullptr,nullptr,SW_SHOWNORMAL)<=32)
        MessageBoxW(nullptr,url,L"请在浏览器中打开以下地址",MB_ICONINFORMATION);
    return false;
}

// Compare with the bundled build before every launch, including cached copies.
static bool Matches(HANDLE file,const void* data,DWORD size) {
    if(file==INVALID_HANDLE_VALUE || GetFileSize(file,nullptr)!=size) return false;
    std::vector<BYTE> buffer(size);
    DWORD read=0;
    return ReadFile(file,buffer.data(),size,&read,nullptr) && read==size &&
        memcmp(buffer.data(),data,size)==0;
}

static HANDLE Prepare(const std::wstring& path) {
    auto res=FindResourceW(nullptr,MAKEINTRESOURCEW(101),RT_RCDATA);
    if(!res) return INVALID_HANDLE_VALUE;
    auto data=LockResource(LoadResource(nullptr,res));
    auto size=SizeofResource(nullptr,res);
    if(!data || !size) return INVALID_HANDLE_VALUE;
    for(int pass=0;pass<2;pass++) {
        HANDLE file=CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,0,nullptr);
        if(Matches(file,data,size)) return file;
        if(file!=INVALID_HANDLE_VALUE) CloseHandle(file);
        if(pass) break;
        std::wstring temp=path+L"."+std::to_wstring(GetCurrentProcessId())+L".tmp";
        file=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,0,nullptr);
        if(file==INVALID_HANDLE_VALUE) break;
        DWORD written=0;
        bool saved=WriteFile(file,data,size,&written,nullptr) && written==size;
        CloseHandle(file);
        if(!saved || !MoveFileExW(temp.c_str(),path.c_str(),MOVEFILE_REPLACE_EXISTING))
            DeleteFileW(temp.c_str());
    }
    return INVALID_HANDLE_VALUE;
}

int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR args,int) {
    if(!Supported()) return 2;
    wchar_t local[MAX_PATH],source[MAX_PATH];
    if(FAILED(SHGetFolderPathW(nullptr,CSIDL_LOCAL_APPDATA,nullptr,SHGFP_TYPE_CURRENT,local)) ||
       GetModuleFileNameW(nullptr,source,MAX_PATH)>=MAX_PATH) {
        MessageBoxW(nullptr,L"无法获取用户目录或程序路径过长。请将程序复制到较短的路径。",title,MB_ICONERROR);
        return 3;
    }
    std::wstring folder=std::wstring(local)+L"\\WSHelper\\Runtime\\" BUILD_ID;
    std::wstring exe=folder+L"\\WSHelper.exe";
    SHCreateDirectoryExW(nullptr,folder.c_str(),nullptr);
    HANDLE file=Prepare(exe);
    if(file==INVALID_HANDLE_VALUE) {
        MessageBoxW(nullptr,L"无法准备 WSHelper 运行文件。请检查本地应用数据目录的可用空间和写入权限。",title,MB_ICONERROR);
        return 3;
    }
    std::wstring command=L"\""+exe+L"\" --launcher \""+source+L"\" "+args;
    STARTUPINFOW startup={sizeof(startup)};
    PROCESS_INFORMATION process={};
    BOOL ok=CreateProcessW(exe.c_str(),&command[0],nullptr,nullptr,FALSE,0,nullptr,folder.c_str(),&startup,&process);
    DWORD error=GetLastError();
    CloseHandle(file);
    if(!ok) {
        wchar_t message[240];
        swprintf_s(message,L"无法启动 WSHelper（Windows 错误 %lu）。请检查 x64 应用支持和 .NET Framework 4.8 运行环境。",error);
        MessageBoxW(nullptr,message,title,MB_ICONERROR);
        return 4;
    }
    CloseHandle(process.hThread);
    CloseHandle(process.hProcess);
    return 0;
}
