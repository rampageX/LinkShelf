using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using LinkShelf.Core;

namespace LinkShelf.UI;

internal static class RetargetElevation
{
    internal const int ReportedFailure=1;

    static bool IsAdministrator
    {
        get
        {
            using var identity=WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    // Retry only a direct Windows permission failure. In particular, do not
    // elevate a wrapped rollback error or a failed portable journal write.
    internal static bool CanRetry(Win32Exception error) =>
        (error.NativeErrorCode is 5 or 1314) && !IsAdministrator;

    internal static async Task<int?> RunAsync(RetargetRequest request)
    {
        var start=new ProcessStartInfo(Environment.ProcessPath ??
            throw new IOException(L.T("无法定位当前程序的 exe 文件。")))
        {
            UseShellExecute=true, Verb="runas", WorkingDirectory=AppContext.BaseDirectory
        };
        foreach(var arg in request.Arguments()) start.ArgumentList.Add(arg);
        Process? child;
        try { child=Process.Start(start); }
        catch(Win32Exception e) when(e.NativeErrorCode==1223) { return null; }
        using(child)
        {
            if(child==null) throw new IOException(L.T("无法启动管理员修改进程。"));
            await child.WaitForExitAsync();
            return child.ExitCode;
        }
    }

    // Never create the main window or connect to Everything in this mode.
    internal static int RunChild(string[] args)
    {
        try
        {
            if(!IsAdministrator) throw new IOException(L.T("修改指向子进程需要管理员权限。"));
            RetargetRequest.Parse(args).Execute();
            return 0;
        }
        catch(Exception e)
        {
            Dark.ShowError(null,e.Message);
            return ReportedFailure;
        }
    }
}
