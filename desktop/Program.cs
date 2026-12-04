using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;

namespace XiaobaDesktop
{
    internal static class Program
    {
        private static readonly string Instance = @"Local\XiaobaDesktop-" + WindowsIdentity.GetCurrent().User.Value;

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                bool openCenter = args.Length == 1 && args[0] == "--messages";
                if (args.Length > 0 && !openCenter)
                {
                    if (args.Length < 4 || args[0] != "--notify") return 2;
                    int fields = args.Length;
                    string url = null;
                    if (fields >= 6 && args[fields - 2] == "--url") { url = args[fields - 1]; fields -= 2; }
                    if (fields != 4 && fields != 5) return 2;
                    var n = new Notice { source = args[1], title = args[2], text = args[3],
                        state = fields == 5 ? args[4] : "review", url = url };
                    if (!n.Valid() || (url != null && n.SourceLink() == null)) return 2;
                    Messages.Send(n);
                    // The notification is durable even if the GUI is just starting.
                    using (var mutex = new Mutex(false, Instance))
                    {
                        bool absent;
                        try { absent = mutex.WaitOne(0); }
                        catch (AbandonedMutexException) { absent = true; }
                        if (absent)
                        {
                            mutex.ReleaseMutex();
                            Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location) { UseShellExecute = false });
                        }
                    }
                    return 0;
                }

                using (var mutex = new Mutex(false, Instance))
                using (var recall = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + "-Recall"))
                using (var center = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + "-Messages"))
                {
                    bool primary;
                    try { primary = mutex.WaitOne(0); }
                    catch (AbandonedMutexException) { primary = true; }
                    if (openCenter) center.Set();
                    if (!primary) { if (!openCenter) recall.Set(); return 0; }
                    try
                    {
                        Directory.CreateDirectory(Messages.Inbox);
                        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                        return app.Run(new PetWindow(recall, center));
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            catch (Exception ex)
            {
                if (args.Length == 0) MessageBox.Show(ex.Message, "小巴桌宠");
                return 1;
            }
        }
    }
}
