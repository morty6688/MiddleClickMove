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

static partial class MiddleClickMove
{
    const string Name = "MiddleClickMove";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string Command = "\"" + Application.ExecutablePath + "\"";
    static readonly IntPtr Zero = IntPtr.Zero;
    static readonly Hook callback = Mouse;
    static IntPtr hook;
    static bool mouseSeen;
    static volatile bool paused;
    static bool captured;
    static int moveGeneration;
    static readonly Queue<IntPtr> queue = new Queue<IntPtr>();
    static bool running;
    static readonly bool trace=Environment.GetEnvironmentVariable("MCM_TRACE")=="1";
    static void Log(string msg) {
        if(trace && !IsAdmin()) try { System.IO.File.AppendAllText(Application.ExecutablePath+".log",DateTime.Now.ToString("HH:mm:ss.fff")+" "+msg+"\r\n"); } catch {}
    }

    delegate IntPtr Hook(int code, IntPtr msg, IntPtr data);
    delegate void WinEvent(IntPtr hook,int evt,IntPtr h,int obj,int child,int thread,int time);
    static readonly WinEvent shown=WindowShown;
    static readonly WinEvent restored=WindowRestored;
    [DllImport(U,SetLastError=true)] static extern IntPtr SetWinEventHook(int first,int last,IntPtr module,WinEvent proc,int pid,int tid,int flags);
    [DllImport(U)] static extern bool UnhookWinEvent(IntPtr hook);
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
    [DllImport(U,SetLastError=true)] static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr wp,IntPtr lp,int flags,int timeout,out IntPtr result);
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
    [DllImport(U,CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect r,int size);
    [DllImport(U)] static extern bool DestroyIcon(IntPtr icon);

    // Only the main windows below need a DPI-scaled client-area fallback.
    static bool AppCaption(IntPtr h,Point pt,string cls) {
        const int MaximizeBox=0x10000;
        bool tauri=cls=="Tauri Window";
        if((!tauri && !cls.StartsWith("Qt",StringComparison.Ordinal)) || GetAncestor(h,3)!=h) return false;
        Rect outer;
        int dpi=GetDpiForWindow(h);
        if(dpi<=0 || !GetWindowRect(h,out outer)) return false;
        var frame=Frame(h,outer);
        double unit=96.0/dpi;
        double y=(pt.Y-frame.T)*unit;
        double left=(pt.X-frame.L)*unit,right=(frame.R-pt.X)*unit;
        if(tauri) {
            if(y<6 || y>=40 || left<72 || right<204 || AppName(h)!="readest") return false;
            // Both WebViews report HTCLIENT. Readest names each window by its current role.
            var title=new StringBuilder(16);
            GetWindowText(h,title,title.Capacity);
            string name=title.ToString();
            if(name=="Readest")
                // The library lets users drag by the search input. Skip its trailing actions.
                return right>=416 || (right<=248 && left+right>=640);
            // The reader can have a pinned sidebar before the book toolbar.
            return name.StartsWith("Readest - ",StringComparison.Ordinal) &&
                   left>=240 && left>=0.45*(left+right) && right>=240;
        }
        if(y<0 || y>=32 || right<180 || left<64) return false;
        // HYP's main window has no maximize button. Exclude the game rail and
        // require the embedded Chromium surface, not a Qt dialog.
        if((GetWindowLong(h,-16)&MaximizeBox)==0)
            return y>=5 && left>=96 && cls.EndsWith("QWindowIcon",StringComparison.Ordinal) &&
                   HasLauncherSurface(h) && AppName(h)=="hyp";
        if(cls.EndsWith("QWindowIcon",StringComparison.Ordinal)) {
            switch(AppName(h)) {
                case "weixin": return true;
                case "eudic": return left>=212 && right>=192;
                // Qt 6 launchers draw their own title bars. Keep clear of the
                // resize edge, navigation and OneDragon's version/download links.
                case "mab":
                case "march7th launcher":
                    return y>=6 && left>=96;
                case "onedragon-runtimelauncher":
                    return y>=6 && left>=240 && right>=640;
            }
        }
        // Futu has search on the left, a centered logo and trade controls on the right.
        return cls.EndsWith("QWindow",StringComparison.Ordinal) && y>=5 &&
               left>=360 && right>=360 && Math.Abs(left-right)>=220 && AppName(h)=="ftnn";
    }

    const int HTCLIENT=1, HTCAPTION=2;
    [DllImport("kernel32.dll")] static extern void SetLastError(int error);
    static int HitTest(IntPtr window,IntPtr xy) {
        IntPtr result;
        long start=Stopwatch.GetTimestamp();
        SetLastError(0);
        if(SendMessageTimeout(window,0x84,Zero,xy,2,35,out result)!=Zero)
            return (int)result.ToInt64();
        Diagnose("hit-test-failed error="+Marshal.GetLastWin32Error()+" elapsedMs="+ElapsedMs(start),window);
        return 0;
    }

    // Some custom frames delegate dragging to a child HWND. Require an explicit
    // caption hit there too: a top strip alone could be a row of tabs.
    static bool ChildCaption(IntPtr child,IntPtr root,IntPtr xy) {
        return child!=root && GetAncestor(child,2)==root && HitTest(child,xy)==HTCAPTION;
    }

    static bool Caption(IntPtr data, out IntPtr h) {
        var pt=(Point)Marshal.PtrToStructure(data,typeof(Point));
        var child=WindowFromPoint(pt);
        h=GetAncestor(child,2);
        if(h==Zero || !IsWindowEnabled(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
        // Avoid synchronous hit tests against Explorer's taskbars.
        var name=new StringBuilder(64);
        GetClassName(h,name,name.Capacity);
        if(name.ToString()=="Shell_TrayWnd" || name.ToString()=="Shell_SecondaryTrayWnd") return false;
        var xy=new IntPtr((pt.X&65535)|(pt.Y<<16));
        int hit=HitTest(h,xy);
        if(hit==HTCAPTION) return true;
        if(hit!=HTCLIENT) return false;
        if(ChildCaption(child,h,xy)) return true;
        return AppCaption(h,pt,name.ToString());
    }

    [DllImport(U)] static extern bool GetCursorPos(out Point point);

    static IntPtr InstallMouseHook() {
        return SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
    }

    // The low-level callback and this timer share the dedicated mouse thread.
    // Windows can silently drop a timed-out hook without invalidating our field.
    static System.Windows.Forms.Timer WatchMouseHook() {
        Point last;
        bool sampled=GetCursorPos(out last);
        int missed=0;
        var retryDelay=new Stopwatch();
        var interval=Stopwatch.StartNew();
        var timer=new System.Windows.Forms.Timer {Interval=1000};
        timer.Tick+=delegate {
            long gap=interval.ElapsedMilliseconds;
            interval.Restart();
            if(gap>=1500) Diagnose("watchdog-delayed intervalMs="+gap);
            Point current;
            bool valid=GetCursorPos(out current);
            bool missedMove=!mouseSeen && valid && sampled && current!=last;
            sampled=valid;
            last=current;
            if(mouseSeen) retryDelay.Reset();
            if(mouseSeen || !valid) missed=0;
            mouseSeen=false;
            // Software can warp the pointer without producing low-level input.
            // Limit retries until the new hook receives its first event.
            if(retryDelay.IsRunning && retryDelay.ElapsedMilliseconds<30000) return;
            if(!missedMove || ++missed<2) return;

            missed=0;
            // Keep the existing hook if registration fails. Retry on further movement.
            var replacement=InstallMouseHook();
            if(replacement==Zero) {
                Diagnose("recovery-failed error="+Marshal.GetLastWin32Error());
                return;
            }
            var previous=hook;
            hook=replacement;
            UnhookWindowsHookEx(previous);
            retryDelay.Restart();
            captured=false;
            Diagnose("hook-reinstalled missedSamples=2");
        };
        timer.Start();
        return timer;
    }

    static IntPtr Mouse(int code,IntPtr msg,IntPtr data) {
        if(code<0) return CallNextHookEx(hook,code,msg,data);
        long start=Stopwatch.GetTimestamp();
        IntPtr target=Zero;
        bool consume=HandleMouse(msg,data,ref target);
        long local=ElapsedMs(start);
        var result=consume ? new IntPtr(1) : CallNextHookEx(hook,code,msg,data);
        long total=ElapsedMs(start);
        if(total>=50)
            Diagnose("slow-callback event=0x"+msg.ToInt64().ToString("X")+" localMs="+local+" totalMs="+total,target);
        return result;
    }

    static bool HandleMouse(IntPtr msg,IntPtr data,ref IntPtr h) {
        mouseSeen=true;
        if(msg.ToInt64()==0x208 && captured) {captured=false;return true;}
        if(msg.ToInt64()!=0x207 || paused || !Caption(data,out h) || Monitors().Count<2)
            return false;
        Interlocked.Increment(ref moveGeneration);
        bool background=GetForegroundWindow()!=h;
        lock(queue) {
            if(queue.Count<8) queue.Enqueue(h);
            if(!running) {running=true;ThreadPool.QueueUserWorkItem(Drain);}
        }
        // Let Windows activate a background caption through the real click.
        captured=!background;
        return captured;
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


    [DllImport(U)] static extern short GetAsyncKeyState(int key);

    // Weixin can resize itself once more after Qt finishes the DPI transition.
    // Watch only a confirmed placement. Yield to user input or a queued move.
    static void CheckWeixinSize(IntPtr h,IntPtr target,Rect desired,int dpi) {
        Rect outer;
        if(!GetWindowRect(h,out outer)) return;
        var initial=Frame(h,outer);
        if(!SameBounds(initial,desired)) return;
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<450) {
            Thread.Sleep(16);
            lock(queue) {if(queue.Count!=0) return;}
            if(GetAsyncKeyState(1)<0 || GetForegroundWindow()!=h || IsIconic(h) || IsZoomed(h) ||
               MonitorFromWindow(h,2)!=target || !GetWindowRect(h,out outer)) return;
            var visible=Frame(h,outer);
            if(visible.L!=desired.L || visible.T!=desired.T) return;
            if(SameBounds(visible,desired)) continue;
            int limit=16*dpi/96;
            if(Math.Abs(visible.W-desired.W)>limit || Math.Abs(visible.H-desired.H)>limit) return;
            var corrected=OuterForFrame(desired,outer,visible);
            SetWindowPos(h,Zero,0,0,corrected.W,corrected.H,0x16); // NOMOVE | NOACTIVATE | NOZORDER
            return;
        }
    }
    // Invalidate after scaling without forcing synchronous painting or resizing.
    [DllImport(U)] static extern bool RedrawWindow(IntPtr h,IntPtr rect,IntPtr region,int flags);
    static void RefreshLayout(IntPtr h) {
        RedrawWindow(h,Zero,Zero,0x81); // RDW_INVALIDATE | RDW_ALLCHILDREN
    }
    static string AppName(IntPtr h) {
        int pid;
        if(GetWindowThreadProcessId(h,out pid)==0) return null;
        try {
            using(var p=Process.GetProcessById(pid)) return p.ProcessName.ToLowerInvariant();
        } catch(ArgumentException) {return null;}
          catch(InvalidOperationException) {return null;}
          catch(System.ComponentModel.Win32Exception) {return null;}
    }

    // Keep minimum sizes intact. A window larger than the work area stays
    // anchored at the top/left on that axis.
    static bool ClampPosition(IntPtr h,Rect dst) {
        Rect r;
        if(!GetWindowRect(h,out r)) return false;
        var f=Frame(h,r);
        if(!Outside(f,dst,0)) return true;
        int left=Math.Max(dst.L,Math.Min(f.L,dst.R-f.W));
        int top=Math.Max(dst.T,Math.Min(f.T,dst.B-f.H));
        if(left!=f.L || top!=f.T)
            SetWindowPos(h,Zero,r.L+left-f.L,r.T+top-f.T,0,0,20|NoSize);
        return GetWindowRect(h,out r) && !Outside(Frame(h,r),dst,0);
    }

    static bool NormalOn(IntPtr h,IntPtr target) {
        return IsWindowVisible(h) && !IsIconic(h) && !IsZoomed(h) && MonitorFromWindow(h,2)==target;
    }

    [DllImport(U,CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    static bool HasLauncherSurface(IntPtr h) {
        var cls=new StringBuilder(64);
        GetClassName(h,cls,cls.Capacity);
        var surface=FindWindowEx(h,Zero,cls.ToString(),null);
        return surface!=Zero && FindWindowEx(surface,Zero,"CefBrowserWindow",null)!=Zero;
    }

    // EVENT_OBJECT_SHOW also fires when the launcher is reopened from its tray.
    static void WindowRestored(IntPtr eventHook,int evt,IntPtr h,int obj,int child,int thread,int time) {
        if(paused || obj!=0 || child!=0 || h==Zero || GetAncestor(h,3)!=h) return;
        var cls=new StringBuilder(64);
        GetClassName(h,cls,cls.Capacity);
        int pid;
        if(cls.ToString()!="SDL_app" || GetWindowThreadProcessId(h,out pid)==0) return;
        int generation=Volatile.Read(ref moveGeneration);
        Task.Run(async ()=>{
            try {
                if(AppName(h)!="steamwebhelper") return;
                // Steam can apply its normal size after Windows restores the maximized state.
                foreach(int delay in new[]{80,220}) {
                    await Task.Delay(delay).ConfigureAwait(false);
                    int current;
                    if(paused || generation!=Volatile.Read(ref moveGeneration) ||
                       GetWindowThreadProcessId(h,out current)==0 || current!=pid ||
                       !IsWindowVisible(h) || IsIconic(h) || !IsZoomed(h) || GetAsyncKeyState(1)<0) return;
                    var target=MonitorFromWindow(h,2);
                    AlignSteam(h,target,Work(target));
                }
            } catch(Exception ex) { Log(ex.ToString()); }
        });
    }

    // Filter on the tray thread and let the worker wait for the main UI.
    static void WindowShown(IntPtr eventHook,int evt,IntPtr h,int obj,int child,int thread,int time) {
        if(paused || obj!=0 || child!=0 || h==Zero || GetAncestor(h,3)!=h) return;
        var cls=new StringBuilder(64);
        GetClassName(h,cls,cls.Capacity);
        string name=cls.ToString();
        if(!name.StartsWith("Qt",StringComparison.Ordinal) ||
           !name.EndsWith("QWindowIcon",StringComparison.Ordinal)) return;
        int pid;
        if(GetWindowThreadProcessId(h,out pid)==0) return;
        int generation=Volatile.Read(ref moveGeneration);
        Task.Run(()=>CheckLauncherShown(h,pid,generation));
    }

    static bool IsMaa(string app) {
        return app=="mab" || app=="march7th launcher" || app=="onedragon-runtimelauncher";
    }

    static bool IsMaaMainWindow(IntPtr h) {
        const int MainStyle=0x00050000; // WS_THICKFRAME | WS_MAXIMIZEBOX
        return (GetWindowLong(h,-16)&MainStyle)==MainStyle && GetAncestor(h,3)==h;
    }

    static void MaximizeIfOversized(IntPtr h,IntPtr target,Rect dst) {
        Rect r;
        if(!NormalOn(h,target) || !IsMaaMainWindow(h) || !GetWindowRect(h,out r)) return;
        var frame=Frame(h,r);
        if(frame.W>dst.W || frame.H>dst.H) ShowWindowAsync(h,3);
    }

    static async Task CheckLauncherShown(IntPtr h,int pid,int generation) {
        try {
            string app=AppName(h);
            bool hyp=app=="hyp";
            if(!hyp && !IsMaa(app)) return;
            IntPtr target=Zero;
            bool triedFit=false;
            foreach(int delay in new[]{50,150,400,1000,2000}) {
                await Task.Delay(delay).ConfigureAwait(false);
                int current;
                if(paused || generation!=Volatile.Read(ref moveGeneration) || GetAsyncKeyState(1)<0 ||
                   GetWindowThreadProcessId(h,out current)==0 || current!=pid || !IsWindowVisible(h) ||
                   IsIconic(h) || IsZoomed(h)) return;
                if(hyp) {
                    if(!HasLauncherSurface(h)) continue;
                } else if(!IsMaaMainWindow(h)) continue;
                if(target==Zero) target=MonitorFromWindow(h,2);
                if(!NormalOn(h,target)) return;
                Rect outer;
                var dst=Work(target);
                if(dst.W<=0 || dst.H<=0 || !GetWindowRect(h,out outer)) return;
                if(!Outside(Frame(h,outer),dst,0)) continue;
                if(!ClampPosition(h,dst) && NormalOn(h,target) && GetWindowRect(h,out outer)) {
                    // Some Qt launchers enforce a minimum normal size larger than
                    // the work area. Allow the resize to settle before maximizing.
                    if(!hyp && triedFit) {
                        MaximizeIfOversized(h,target,dst);
                        return;
                    }
                    FitOversizedWindow(h,dst,outer);
                    triedFit=true;
                }
                if(!hyp) continue;
                int dpi=GetDpiForWindow(h);
                if(dpi>0 && NormalOn(h,target) && GetWindowRect(h,out outer))
                    RefreshExposedFrame(h,outer,dpi);
            }
        } catch(Exception ex) { Log(ex.ToString()); }
    }

    static void RefreshExposedFrame(IntPtr h,Rect outer,int dpi) {
        // Starward and HYP normally hide about 5 logical pixels on each side.
        var frame=Frame(h,outer);
        if(frame.L-outer.L>=dpi/32 || outer.R-frame.R>=dpi/32) return;
        const int WM_DWMCOMPOSITIONCHANGED=0x031E;
        IntPtr ignored;
        SendMessageTimeout(h,WM_DWMCOMPOSITIONCHANGED,Zero,Zero,2,100,out ignored);
    }

    // Opt in only for custom frames known to accept resizing. Leave other
    // fixed-size dialogs alone even when the work area is too small.
    static void FitOversizedWindow(IntPtr h,Rect dst,Rect outer) {
        double scale=Math.Min((double)dst.W/outer.W,(double)dst.H/outer.H);
        if(scale>=1) return;
        int w=Math.Max(1,(int)Math.Round(outer.W*scale));
        int height=Math.Max(1,(int)Math.Round(outer.H*scale));
        SetWindowPos(h,Zero,Map(outer.L,dst.L,dst.W-outer.W,dst.L,dst.W-w),
            Map(outer.T,dst.T,dst.H-outer.H,dst.T,dst.H-height),w,height,20);
    }

    // Fixed frames can change size asynchronously after the first placement.
    // Recheck briefly, yielding to user input or the next queued move.
    static void MoveFixed(IntPtr h,IntPtr target,Rect src,Rect dst,Rect original) {
        int before=GetDpiForWindow(h);
        Rect actual;
        const int flags=20|NoSize;
        if(!SetWindowPos(h,Zero,dst.L,dst.T,0,0,flags) ||
           !NormalOn(h,target) || !GetWindowRect(h,out actual)) return;
        int x=Map(original.L,src.L,src.W-original.W,dst.L,dst.W-actual.W);
        int y=Map(original.T,src.T,src.H-original.H,dst.T,dst.H-actual.H);
        if(!SetWindowPos(h,Zero,x,y,0,0,flags) || !NormalOn(h,target)) return;
        bool fits=ClampPosition(h,dst);
        int dpi=GetDpiForWindow(h);
        bool changed=before>0 && dpi>0 && before!=dpi;
        if(!changed && fits) return;
        var cls=new StringBuilder(64);
        GetClassName(h,cls,cls.Capacity);
        bool mayShrink=cls.ToString().StartsWith("Qt",StringComparison.Ordinal) &&
                       HasLauncherSurface(h) && AppName(h)=="hyp";
        bool refresh=mayShrink || (cls.ToString()=="WinUIDesktopWin32WindowClass" && AppName(h)=="starward");
        if(!changed && !mayShrink) return;
        RefreshLayout(h);
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<450) {
            Thread.Sleep(30);
            lock(queue) {if(queue.Count!=0) return;}
            if(GetAsyncKeyState(1)<0 || !NormalOn(h,target) || !GetWindowRect(h,out actual)) return;
            if(Outside(Frame(h,actual),dst,0)) {
                if(!ClampPosition(h,dst)) {
                    if(!mayShrink || !NormalOn(h,target) || !GetWindowRect(h,out actual)) return;
                    FitOversizedWindow(h,dst,actual);
                    mayShrink=false;
                }
                continue;
            }
            if(refresh && dpi>0) {
                RefreshExposedFrame(h,actual,dpi);
                refresh=false;
            }
        }
    }

    static void FinishMaximized(IntPtr h,IntPtr target,Rect dst) {
        ShowWindowAsync(h,3);
        if(!Wait(()=>IsZoomed(h)) || MonitorFromWindow(h,2)!=target) return;
        RefreshLayout(h);
        var cls=new StringBuilder(128);
        GetClassName(h,cls,cls.Capacity);
        Rect r;
        if(cls.ToString()=="SDL_app" && GetWindowRect(h,out r) &&
           !SameBounds(r,dst) && AppName(h)=="steamwebhelper") {
            AlignSteam(h,target,dst);
        } else if(cls.ToString().StartsWith("Qt",StringComparison.Ordinal) && AppName(h)=="ftnn") {
            // Futu can retain a stale backing surface even with correct bounds.
            SetWindowPos(h,Zero,dst.L,dst.T,dst.W-2,dst.H,20);
            if(IsZoomed(h) && MonitorFromWindow(h,2)==target)
                SetWindowPos(h,Zero,dst.L,dst.T,dst.W,dst.H,20);
        }
    }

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

        // Fixed-size windows own their layout. Reposition after any system scaling.
        const int GWL_STYLE=-16, WS_THICKFRAME=0x40000;
        if(!IsZoomed(h) && (GetWindowLong(h,GWL_STYLE)&WS_THICKFRAME)==0) {
            MoveFixed(h,target,src,dst,r);
            return;
        }
        int sourceDpi=GetDpiForWindow(h);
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
            // Recalculate the outer frame using the destination DPI.
            if(!max) {
                var adjusted=OuterForFrame(desired,r,Frame(h,r));
                x=adjusted.L;y=adjusted.T;w=adjusted.W;height=adjusted.H;
            }
            if(r.W!=w || r.H!=height || r.L!=x || r.T!=y)
                SetWindowPos(h,Zero,x,y,w,height,flags);
            if(!NormalOn(h,target)) return;
            bool fits=ClampPosition(h,dst);
            bool dpiChanged=sourceDpi>0 && sourceDpi!=dpi;
            if(dpiChanged) RefreshLayout(h);
            if(!fits) {
                var app=AppName(h);
                if(app=="steamwebhelper") SetWindowPos(h,Zero,x,y,w,height,SteamPosition);
                else if(!max && IsMaa(app)) {
                    Thread.Sleep(100);
                    if(GetAsyncKeyState(1)>=0) MaximizeIfOversized(h,target,dst);
                }
            }
            if(!max && dpiChanged && AppName(h)=="weixin")
                CheckWeixinSize(h,target,desired,dpi);
        } finally {
            if(max && !IsIconic(h) && IsWindowVisible(h)) FinishMaximized(h,target,dst);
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
        if(args.Length>0 && args[0]=="--startup") {ConfigureElevated(args);return;}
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
        using(var owner=new Form {ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None}) {
            tray.Icon=icon; tray.Text=label;
            BindMenu(owner,tray,label,admin,requestAdmin);
            var writer=new Thread(WriteReports) {IsBackground=true,Name="Hook diagnostics"};
            writer.Start();
            try {
                using(var mouse=new MousePump()) {
                    if(!mouse.Started){MessageBox.Show("无法注册鼠标钩子",Name);return;}
                    const int ObjectShow=0x8002, MinimizeEnd=0x0017, SkipOwnProcess=2;
                    var showHook=SetWinEventHook(ObjectShow,ObjectShow,Zero,shown,0,0,SkipOwnProcess);
                    if(showHook==Zero) Log("Window show hook failed: "+Marshal.GetLastWin32Error());
                    var restoreHook=SetWinEventHook(MinimizeEnd,MinimizeEnd,Zero,restored,0,0,SkipOwnProcess);
                    if(restoreHook==Zero) Log("Window restore hook failed: "+Marshal.GetLastWin32Error());
                    try {tray.Visible=true; Application.Run();}
                    finally {
                        if(restoreHook!=Zero) UnhookWinEvent(restoreHook);
                        if(showHook!=Zero) UnhookWinEvent(showHook);
                        tray.Visible=false;
                    }
                }
            } finally {
                reports.CompleteAdding();
                writer.Join(500);
            }
        }
    }
}
