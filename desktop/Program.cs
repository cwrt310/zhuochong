using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace XiaobaDesktop
{
    internal static class Program
    {
        private static readonly string Instance = Profile.Channel;
        internal static readonly Dictionary<string, string> Actions = new Dictionary<string, string> {
            { "waving", "挥挥手" }, { "jumping", "跳一跳" }, { "fishing", "摸鱼" }, { "nap", "打个盹" },
            { "pat", "摸摸头" }, { "invite", "探头打招呼" },
            { "running", "专心工作" }, { "waiting", "等一等" }, { "review", "检查成果" },
            { "failed", "有点委屈" }, { "running-left", "向左跑" }, { "running-right", "向右跑" }, { "idle", "休息" }
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int cb;
            public IntPtr reserved, desktop, title;
            public int x, y, width, height, xChars, yChars, fill, flags;
            public short show, reservedBytes;
            public IntPtr reservedData, stdin, stdout, stderr;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo
        {
            public IntPtr process, thread;
            public int processId, threadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcess(string file, StringBuilder commandLine, IntPtr processAttributes,
            IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string cwd,
            ref StartupInfo startup, out ProcessInfo process);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private static void Launch(string arguments)
        {
            // Framework Process.Start may keep redirected hook pipes alive for the entire GUI session.
            string file = Assembly.GetExecutingAssembly().Location;
            var startup = new StartupInfo { cb = Marshal.SizeOf(typeof(StartupInfo)) };
            ProcessInfo child;
            var command = new StringBuilder("\"" + file + "\" " + arguments);
            if (!CreateProcess(file, command, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero,
                Path.GetDirectoryName(file), ref startup, out child))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(child.thread);
            CloseHandle(child.process);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length == 1 && args[0] == "--version")
                {
                    Console.WriteLine(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                    return 0;
                }
                bool openCenter = args.Length == 1 && args[0] == "--messages";
                bool codexStop = args.Length == 1 && args[0] == "--codex-stop";
                bool json = args.Length == 1 && args[0] == "--notify-json";
                bool play = args.Length == 2 && (args[0] == "--play" || args[0] == "--start-with");
                if (play && !Actions.ContainsKey(args[1])) return 2;
                if (play && args[0] == "--play")
                {
                    EventWaitHandle signal;
                    if (EventWaitHandle.TryOpenExisting(Instance + "-Play-" + args[1], out signal))
                    {
                        using (signal) signal.Set();
                    }
                    else Launch("--start-with " + args[1]);
                    return 0;
                }
                if (args.Length > 0 && !openCenter && !play)
                {
                    Notice n;
                    if (json || codexStop)
                    {
                        using (var input = Console.OpenStandardInput()) n = Messages.FromInput(input, codexStop);
                    }
                    else
                    {
                        if (args.Length < 4 || args[0] != "--notify") return 2;
                        int fields = args.Length;
                        string url = null;
                        if (fields >= 6 && args[fields - 2] == "--url") { url = args[fields - 1]; fields -= 2; }
                        if (fields != 4 && fields != 5) return 2;
                        n = new Notice { source = args[1], title = args[2], text = args[3],
                            state = fields == 5 ? args[4] : "review", url = url };
                    }
                    if (n == null || !n.Valid()) return 2;
                    bool wake = Messages.Send(n);
                    // The notification is durable even if the GUI is just starting.
                    if (wake) using (var mutex = new Mutex(false, Instance))
                    {
                        bool absent;
                        try { absent = mutex.WaitOne(0); }
                        catch (AbandonedMutexException) { absent = true; }
                        if (absent)
                        {
                            mutex.ReleaseMutex();
                            Launch("");
                        }
                    }
                    if (codexStop) Console.WriteLine("{}");
                    return 0;
                }

                using (var mutex = new Mutex(false, Instance))
                using (var recall = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + "-Recall"))
                using (var center = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + "-Messages"))
                {
                    var signals = new Dictionary<string, EventWaitHandle>();
                    try
                    {
                        foreach (string name in Actions.Keys)
                            signals[name] = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + "-Play-" + name);
                        bool primary;
                        try { primary = mutex.WaitOne(0); }
                        catch (AbandonedMutexException) { primary = true; }
                        if (openCenter) center.Set();
                        if (play) signals[args[1]].Set();
                        if (!primary) { if (!openCenter && !play) recall.Set(); return 0; }
                        try
                        {
                            Directory.CreateDirectory(Messages.Inbox);
                            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                            return app.Run(new PetWindow(recall, center, signals));
                        }
                        finally { mutex.ReleaseMutex(); }
                    }
                    finally { foreach (var signal in signals.Values) signal.Dispose(); }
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
