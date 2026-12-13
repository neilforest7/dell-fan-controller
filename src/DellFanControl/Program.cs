using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DellFanControl;

internal static class Program
{
    private const string MutexName = @"Global\DellFanControl.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) => Log.Error("界面线程未处理异常", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("未处理异常", e.ExceptionObject as Exception);

        using var mutex = new Mutex(true, MutexName, out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("Dell 风扇控制器已在运行中。", "Dell Fan Control",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        DellFanControl.UI.NativeDark.Init();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args));
        GC.KeepAlive(mutex);
    }
}
