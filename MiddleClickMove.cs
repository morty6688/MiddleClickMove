using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

static class MiddleClickMove
{
    const string Name = "MiddleClickMove";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string Command = "\"" + Application.ExecutablePath + "\"";
    static readonly IntPtr Zero = IntPtr.Zero;
    static readonly Hook callback = Mouse;
    static IntPtr hook;
    static bool paused, captured;
    static readonly Queue<IntPtr> queue = new Queue<IntPtr>();
    static bool running;
    static readonly bool trace=Environment.GetEnvironmentVariable("MCM_TRACE")=="1";
    static void Log(string msg) {
        if(trace && !IsAdmin()) try { System.IO.File.AppendAllText(Application.ExecutablePath+".log",DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+"\r\n"); } catch {}
    }

    delegate IntPtr Hook(int code, IntPtr msg, IntPtr data);
    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr param);
    [StructLayout(LayoutKind.Sequential)]
    struct Rect {
        public int L,T,R,B;
        public int W { get {return R-L;} }
        public int H { get {return B-T;} }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Info { public int size; public Rect screen, work; public int flags; }
    const string U="user32.dll";
    [DllImport(U)] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
    [DllImport(U,SetLastError=true)] static extern IntPtr SetWindowsHookEx(int type,Hook proc,IntPtr module,int thread);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport(U)] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport(U)] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr msg,IntPtr data);
    [DllImport(U)] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport(U)] static extern IntPtr GetAncestor(IntPtr h,int flags);
    [DllImport(U)] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr wp,IntPtr lp,int flags,int timeout,out IntPtr result);
    [DllImport(U)] static extern IntPtr GetForegroundWindow();
    [DllImport(U)] static extern bool IsZoomed(IntPtr h);
    [DllImport(U)] static extern bool IsIconic(IntPtr h);
    [DllImport(U)] static extern bool IsWindowVisible(IntPtr h);
    [DllImport(U)] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport(U)] static extern bool ShowWindowAsync(IntPtr h,int cmd);
    [DllImport(U)] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport(U)] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,int flags);
    [DllImport(U)] static extern IntPtr MonitorFromWindow(IntPtr h,int flags);
    [DllImport(U)] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorProc proc,IntPtr data);
    [DllImport(U)] static extern bool GetMonitorInfo(IntPtr m,ref Info info);
    [DllImport(U)] static extern int GetDpiForWindow(IntPtr h);
    [DllImport(U)] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport(U)] static extern int GetClassName(IntPtr h,StringBuilder b,int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect r,int size);
    [DllImport(U)] static extern bool DestroyIcon(IntPtr icon);

    static bool Caption(IntPtr data, out IntPtr h) {
        var pt=(Point)Marshal.PtrToStructure(data,typeof(Point));
        h=GetAncestor(WindowFromPoint(pt),2);
        if(h==Zero || !IsWindowEnabled(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
        // Avoid synchronous hit tests against Explorer's taskbars.
        var name=new StringBuilder(64);
        GetClassName(h,name,name.Capacity);
        if(name.ToString()=="Shell_TrayWnd" || name.ToString()=="Shell_SecondaryTrayWnd") return false;
        IntPtr result;
        var xy=new IntPtr((pt.X&65535)|(pt.Y<<16));
        bool ok=SendMessageTimeout(h,0x84,Zero,xy,2,35,out result)!=Zero;
        return ok && result.ToInt64()==2;
    }

    static IntPtr Mouse(int code,IntPtr msg,IntPtr data) {
        if(code>=0) {
            if(msg.ToInt64()==0x208 && captured) {captured=false;return new IntPtr(1);}
            if(msg.ToInt64()==0x207 && !paused) {
                IntPtr h;
                if(Caption(data,out h) && Monitors().Count>1) {
                    bool background=GetForegroundWindow()!=h;
                    lock(queue) {
                        if(queue.Count<8) queue.Enqueue(h);
                        if(!running) {running=true;ThreadPool.QueueUserWorkItem(Drain);}
                    }
                    // Let Windows activate a background caption through the real click.
                    if(background) return CallNextHookEx(hook,code,msg,data);
                    captured=true;
                    return new IntPtr(1);
                }
            }
        }
        return CallNextHookEx(hook,code,msg,data);
    }

    static void Drain(object unused) {
        var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            while(true) {
                IntPtr h;
                lock(queue) {
                    if(queue.Count==0) {running=false;return;}
                    h=queue.Dequeue();
                }
                try { Log("begin "+h); Move(h);Log("done"); } catch(Exception ex) { Log(ex.ToString()); }
            }
        } finally {SetThreadDpiAwarenessContext(old);}
    }

    static Rect Work(IntPtr m) {
        Info i=new Info(); i.size=Marshal.SizeOf(typeof(Info));
        if(!GetMonitorInfo(m,ref i)) throw new InvalidOperationException();
        return i.work;
    }
    static List<IntPtr> Monitors() {
        var ms=new List<IntPtr>();
        EnumDisplayMonitors(Zero,Zero,delegate(IntPtr m,IntPtr dc,IntPtr r,IntPtr p){ms.Add(m);return true;},Zero);
        return ms;
    }

    static bool Wait(Func<bool> ready) {
        var sw=Stopwatch.StartNew();
        do { if(ready()) return true; Thread.Sleep(6); } while(sw.ElapsedMilliseconds<450);
        return ready();
    }
    static int Map(int x,int from,int space,int to,int free) {
        double part=space<=0 ? .5 : Math.Max(0,Math.Min(1,(x-from)/(double)space));
        return to+(int)Math.Round(part*Math.Max(0,free));
    }
    static Rect Frame(IntPtr h,Rect outer) {
        Rect r;
        return DwmGetWindowAttribute(h,9,out r,16)==0 && r.W>0 && r.H>0 ? r : outer;
    }
    static Rect ScaleFrame(Rect frame,Rect src,Rect dst) {
        int w=Math.Max(1,(int)Math.Round(Math.Min(1,frame.W/(double)src.W)*dst.W));
        int h=Math.Max(1,(int)Math.Round(Math.Min(1,frame.H/(double)src.H)*dst.H));
        int x=Map(frame.L,src.L,src.W-frame.W,dst.L,dst.W-w);
        int y=Map(frame.T,src.T,src.H-frame.H,dst.T,dst.H-h);
        return new Rect {L=x,T=y,R=x+w,B=y+h};
    }
    // SetWindowPos uses the outer rectangle. Invisible borders can change with DPI.
    static Rect OuterForFrame(Rect desired,Rect outer,Rect frame) {
        return new Rect {L=desired.L+outer.L-frame.L,T=desired.T+outer.T-frame.T,
                         R=desired.R+outer.R-frame.R,B=desired.B+outer.B-frame.B};
    }
    static bool Outside(Rect r,Rect a,int margin) {
        return r.L<a.L-margin || r.T<a.T-margin || r.R>a.R+margin || r.B>a.B+margin;
    }
    const int SteamPosition = 0x400 | 0x10 | 0x04; // NOSENDCHANGING | NOACTIVATE | NOZORDER
    const int NoSize = 0x01;
    static bool SameBounds(Rect r, Rect area) {
        return r.L==area.L && r.T==area.T && r.R==area.R && r.B==area.B;
    }
    static void AlignSteam(IntPtr h, IntPtr target, Rect area) {
        // A single resize to rcWork can expand a maximized SDL window by the
        // system frame. Size it one pixel off, then move without resizing.
        for(int attempt=0;attempt<2;attempt++) {
            Rect r;
            if(!IsZoomed(h) || IsIconic(h) || MonitorFromWindow(h,2)!=target ||
               !GetWindowRect(h,out r) || SameBounds(r,area)) return;
            if(r.W!=area.W || r.H!=area.H) {
                if(!SetWindowPos(h,Zero,area.L,area.T+1,area.W,area.H,SteamPosition)) return;
            }
            if(!IsZoomed(h) || IsIconic(h) || MonitorFromWindow(h,2)!=target) return;
            if(!SetWindowPos(h,Zero,area.L,area.T,0,0,SteamPosition|NoSize)) return;
        }
    }
    [DllImport(U,EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);


    static void Move(IntPtr h) {
        if(!IsWindowVisible(h)||IsIconic(h)) return;
        // The worker can run before Windows dispatches the button down.
        // Never reactivate at the end of a move after the user has clicked elsewhere.
        if(GetForegroundWindow()!=h) {
            var timer=Stopwatch.StartNew();
            while(GetForegroundWindow()!=h && timer.ElapsedMilliseconds<60) Thread.Sleep(2);
            if(!IsWindowVisible(h) || !IsWindowEnabled(h) || IsIconic(h)) return;
        }
        var ms=Monitors();
        if(ms.Count<2) return;
        ms.Sort(delegate(IntPtr x,IntPtr y){
            var a=Work(x);var b=Work(y);
            return a.L!=b.L?a.L.CompareTo(b.L):a.T.CompareTo(b.T);
        });
        int index=ms.IndexOf(MonitorFromWindow(h,2));
        if(index<0) return;
        IntPtr target=ms[(index+1)%ms.Count];
        Rect src=Work(ms[index]),dst=Work(target),r;
        if(src.W<=0 || src.H<=0 || dst.W<=0 || dst.H<=0 || !GetWindowRect(h,out r)) return;
        int pid; GetWindowThreadProcessId(h,out pid);
        StringBuilder cls=new StringBuilder(128);GetClassName(h,cls,128);

        // Fixed-size windows own their layout. Reposition after any system scaling.
        const int GWL_STYLE=-16, WS_THICKFRAME=0x40000;
        if(!IsZoomed(h) && (GetWindowLong(h,GWL_STYLE)&WS_THICKFRAME)==0) {
            Rect actual;
            int flags=0x14|NoSize;
            if(!SetWindowPos(h,Zero,dst.L,dst.T,0,0,flags) ||
               MonitorFromWindow(h,2)!=target || !GetWindowRect(h,out actual)) return;
            SetWindowPos(h,Zero,Map(r.L,src.L,src.W-r.W,dst.L,dst.W-actual.W),
                Map(r.T,src.T,src.H-r.H,dst.T,dst.H-actual.H),0,0,flags);
            return;
        }
        bool steam=false,futu=false;
        if(cls.ToString()=="SDL_app" || cls.ToString().StartsWith("Qt")) {
            using(var p=Process.GetProcessById(pid)) {
                steam=p.ProcessName=="steamwebhelper"; futu=p.ProcessName=="FTNN";
            }
        }
        bool max=IsZoomed(h);
        if(max) {
            ShowWindowAsync(h,9);
            if(!Wait(()=>!IsZoomed(h))) {
                ShowWindowAsync(h,3);
                return;
            }
        }
        try {
            if(IsIconic(h)||!GetWindowRect(h,out r)) return;
            int w=Math.Min(r.W,dst.W),height=Math.Min(r.H,dst.H);
            int x=Map(r.L,src.L,src.W-r.W,dst.L,dst.W-w);
            int y=Map(r.T,src.T,src.H-r.H,dst.T,dst.H-height);
            Rect desired=new Rect();
            if(!max) {
                var visible=Frame(h,r);
                desired=ScaleFrame(visible,src,dst);
                var first=OuterForFrame(desired,r,visible);
                x=first.L;y=first.T;w=first.W;height=first.H;
            }
            int flags=20; // SWP_NOACTIVATE | SWP_NOZORDER
            if(!SetWindowPos(h,Zero,x,y,w,height,flags)) return;
            if(!Wait(()=>MonitorFromWindow(h,2)==target)) return;
            int dpi=0;
            if(!Wait(delegate {
                int now=GetDpiForWindow(h);
                if(now!=dpi){dpi=now;return false;}
                return now>0;
            }) || MonitorFromWindow(h,2)!=target) return;
            if(IsIconic(h)||IsZoomed(h)||!GetWindowRect(h,out r)) return;
            if(!max) {
                var adjusted=OuterForFrame(desired,r,Frame(h,r));
                x=adjusted.L;y=adjusted.T;w=adjusted.W;height=adjusted.H;
            }
            if(r.W!=w||r.H!=height||r.L!=x||r.T!=y)
                SetWindowPos(h,Zero,x,y,w,height,flags);
            if(GetWindowRect(h,out r) && Outside(Frame(h,r),dst,0)) {
                if(steam) SetWindowPos(h,Zero,x,y,w,height,SteamPosition);
                else {
                    // An application may enforce its own minimum size.
                    var f=Frame(h,r);
                    int left=Math.Max(dst.L,Math.Min(f.L,dst.R-f.W));
                    int top=Math.Max(dst.T,Math.Min(f.T,dst.B-f.H));
                    SetWindowPos(h,Zero,r.L+left-f.L,r.T+top-f.T,0,0,flags|NoSize);
                }
            }
        } finally {
            if(max && !IsIconic(h) && IsWindowVisible(h)) {
                ShowWindowAsync(h,3);
                if(Wait(()=>IsZoomed(h)) && MonitorFromWindow(h,2)==target) {
                    if(steam) AlignSteam(h,target,dst);
                    else if(futu) {
                        // Qt can leave a stale backing surface despite correct DWM bounds.
                        SetWindowPos(h,Zero,dst.L,dst.T,dst.W-2,dst.H,20);
                        if(IsZoomed(h) && MonitorFromWindow(h,2)==target)
                            SetWindowPos(h,Zero,dst.L,dst.T,dst.W,dst.H,20);
                    }
                }
            }
        }
    }

    static Icon TrayIcon() {
        using(var bmp=new Bitmap(32,32))
        using(var g=Graphics.FromImage(bmp)) {
            g.Clear(Color.FromArgb(26,51,90));
            using(var pen=new Pen(Color.Turquoise,3)) {
                g.DrawLines(pen,new[]{new Point(5,11),new Point(25,11),new Point(19,5)});
                g.DrawLines(pen,new[]{new Point(27,21),new Point(7,21),new Point(13,27)});
            }
            var raw=bmp.GetHicon();
            try {return (Icon)Icon.FromHandle(raw).Clone();} finally {DestroyIcon(raw);}
        }
    }
    static bool IsAdmin() {
        using(var identity=WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    static bool StartElevated() {
        var info=new ProcessStartInfo(Application.ExecutablePath,"--take-over") {
            UseShellExecute=true, Verb="runas", WorkingDirectory=Application.StartupPath
        };
        using(var child=Process.Start(info)) return child!=null;
    }

    [STAThread]
    static void Main(string[] args) {
        bool admin=IsAdmin();
        bool takeover=admin && Array.IndexOf(args,"--take-over")>=0;
        using(var gate=new Mutex(false,@"Local\MiddleClickMove")) {
            // The old instance owns this mutex until its hook has been removed.
            try { if(!gate.WaitOne(takeover ? 10000 : 0)) return; }
            catch(AbandonedMutexException) { /* The previous owner already exited. */ }
            try { Run(admin,Array.IndexOf(args,"--restart-as-admin")>=0); }
            finally {gate.ReleaseMutex();}
        }
    }

    static void Run(bool admin,bool requestAdmin) {
        string label=admin ? Name+"（管理员）" : Name;
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        using(var icon=TrayIcon())
        using(var tray=new NotifyIcon())
        using(var menu=new ContextMenuStrip()) {
            tray.Icon=icon; tray.Text=label;
            var pause=new ToolStripMenuItem("暂停中键跨屏"){CheckOnClick=true};
            pause.CheckedChanged+=delegate {paused=pause.Checked;tray.Text=label+(paused?"（已暂停）":"");};
            var startup=new ToolStripMenuItem("开机启动");
            menu.Opening+=delegate {
                startup.Checked=Command.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Name,null));
            };
            startup.Click+=delegate {
                try {
                    using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
                        if(Command.Equals(key.GetValue(Name))) key.DeleteValue(Name);
                        else if(key.GetValue(Name)==null) key.SetValue(Name,Command);
                        else MessageBox.Show("已有其他路径的启动项，未覆盖。",Name);
                    }
                } catch(Exception ex){MessageBox.Show(ex.Message,Name);}
            };
            var elevate=new ToolStripMenuItem(admin?"当前为管理员模式":"以管理员身份重新启动"){Enabled=!admin};
            elevate.Click+=async delegate {
                if(admin || !elevate.Enabled) return;
                elevate.Enabled=false;
                try {
                    // Keep the UI and mouse hook responsive while Windows shows UAC.
                    if(await Task.Run((Func<bool>)StartElevated)) Application.ExitThread();
                    else MessageBox.Show("未能启动管理员实例，当前实例继续运行。",Name);
                } catch(System.ComponentModel.Win32Exception ex) {
                    if(ex.NativeErrorCode!=1223) MessageBox.Show(ex.Message,Name);
                } catch(Exception ex) {MessageBox.Show(ex.Message,Name);}
                finally {elevate.Enabled=true;}
            };
            menu.Items.Add(pause);menu.Items.Add(startup);menu.Items.Add(elevate);
            menu.Items.Add(new ToolStripSeparator());
            if(requestAdmin && !admin) Application.Idle+=delegate {
                if(requestAdmin) {requestAdmin=false;elevate.PerformClick();}
            };
            menu.Items.Add("退出",null,delegate {Application.ExitThread();});
            tray.ContextMenuStrip=menu;
            hook=SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
            if(hook==Zero){MessageBox.Show("无法注册鼠标钩子",Name);return;}
            try {tray.Visible=true; Application.Run();}
            finally {UnhookWindowsHookEx(hook);tray.Visible=false;}
        }
    }
}
