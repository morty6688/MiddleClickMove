using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

static partial class MiddleClickMove
{
    // The tray owns the lifetime of this pump. Only its own thread touches
    // the hook handle, watchdog and button capture state.
    sealed class MousePump : IDisposable {
        readonly ManualResetEventSlim ready=new ManualResetEventSlim();
        readonly Thread thread;
        Control dispatcher;
        public bool Started {get; private set;}

        public MousePump() {
            thread=new Thread(Pump) {Name="Mouse hook",IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
        }

        void Pump() {
            try {
                SetThreadDpiAwarenessContext(new IntPtr(-4));
                using(dispatcher=new Control()) {
                    dispatcher.CreateControl();
                    hook=InstallMouseHook();
                    if(hook==Zero) {
                        Diagnose("install-failed error="+Marshal.GetLastWin32Error());
                        return;
                    }
                    using(WatchMouseHook()) {
                        Started=true;
                        ready.Set();
                        Application.Run();
                    }
                }
            } finally {
                if(hook!=Zero) UnhookWindowsHookEx(hook);
                hook=Zero;
                ready.Set();
            }
        }

        public void Dispose() {
            if(Started && thread.IsAlive) {
                try {dispatcher.BeginInvoke(new Action(Application.ExitThread));}
                catch(InvalidOperationException) {} // Already leaving the message loop.
            }
            thread.Join();
            ready.Dispose();
        }
    }

    static long ElapsedMs(long start) {
        return (Stopwatch.GetTimestamp()-start)*1000/Stopwatch.Frequency;
    }

    // Keep file I/O and process name lookup out of the input path.
    static readonly BlockingCollection<Action<string>> reports=new BlockingCollection<Action<string>>(64);
    static void Diagnose(string message,IntPtr target=default(IntPtr)) {
        var time=DateTimeOffset.Now;
        int pid=0;
        if(target!=Zero) GetWindowThreadProcessId(target,out pid);
        reports.TryAdd(delegate(string dir) {
            string process="";
            if(pid!=0) {
                process=" pid="+pid;
                try {
                    using(var p=Process.GetProcessById(pid))
                        process+=" process="+p.ProcessName.Replace('\r',' ').Replace('\n',' ');
                } catch {process+=" process=?";}
            }
            Directory.CreateDirectory(dir);
            var file=new FileInfo(Path.Combine(dir,"hook.log"));
            string path=file.FullName;
            if(file.Exists && file.Length>=1024*1024) {
                File.Delete(path+".1");
                file.MoveTo(path+".1");
            }
            File.AppendAllText(path,time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")+" "+message+process+Environment.NewLine);
        });
    }

    [DllImport(U)] static extern IntPtr GetShellWindow();
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process,int access,out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    // Never write to a user-controlled log path with an elevated token.
    static void WriteReports() {
        try {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(String.IsNullOrEmpty(root)) return;
            string dir=Path.Combine(root,Name);
            string user=IsAdmin() ? Sid : null;
            foreach(var write in reports.GetConsumingEnumerable()) {
                try {
                    if(user==null) {write(dir);continue;}
                    // The shell may not exist yet at logon. Resolve it per report.
                    int pid;
                    if(GetWindowThreadProcessId(GetShellWindow(),out pid)==0) continue;
                    IntPtr token;
                    const int QueryAndDuplicate=0x0008|0x0002;
                    using(var shell=Process.GetProcessById(pid)) {
                        if(!OpenProcessToken(shell.Handle,QueryAndDuplicate,out token)) continue;
                    }
                    try {
                        using(WindowsIdentity.Impersonate(token)) {
                            if(Sid==user && !IsAdmin()) write(dir);
                        }
                    } finally {CloseHandle(token);}
                } catch { /* Retry on the next report. */ }
            }
        } catch { /* Diagnostics are optional; never interrupt input. */ }
    }

}
