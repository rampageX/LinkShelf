using LinkShelf.UI;
namespace LinkShelf;
internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) => Dark.ShowError(null, e.Exception.Message);
        if (args.Length > 0 && args[0] == LinkShelf.Core.RetargetRequest.Switch)
            return RetargetElevation.RunChild(args);
        Application.Run(new MainForm());
        return 0;
    }
}
