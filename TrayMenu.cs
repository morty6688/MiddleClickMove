using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

static partial class MiddleClickMove
{
    [DllImport(U,SetLastError=true)] static extern IntPtr CreatePopupMenu();
    [DllImport(U,CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool AppendMenu(IntPtr menu,int flags,IntPtr id,string text);
    [DllImport(U)] static extern bool DestroyMenu(IntPtr menu);
    [DllImport(U)] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport(U)] static extern int TrackPopupMenuEx(IntPtr menu,int flags,int x,int y,IntPtr owner,IntPtr options);
    [DllImport(U)] static extern bool PostMessageW(IntPtr window,int msg,IntPtr w,IntPtr l);

    const int PauseId=1,ElevateId=2,ExitId=3,AboutId=4,ModeId=10;
    static readonly string[] Modes={"关闭","普通权限","管理员权限"};

    static void AddItem(IntPtr menu,int id,string text,int flags=0) {
        if(!AppendMenu(menu,flags,new IntPtr(id),text))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    static string StartupTitle(Mode? mode,bool otherPath) {
        if(otherPath) return "开机启动 · 已绑定其他路径";
        return mode.HasValue?"开机启动 · "+Modes[(int)mode.Value]:"开机启动（无法读取）";
    }

    static int ShowMenu(IntPtr owner,Point position,bool admin,Mode? mode,bool otherPath) {
        const int Checked=8,Disabled=1,Popup=16,Separator=0x800;
        const int ReturnCommand=0x100,RightButton=2,NoNotify=0x80;
        IntPtr root=CreatePopupMenu();
        if(root==Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try {
            AddItem(root,PauseId,"暂停中键跨屏",paused?Checked:0);
            IntPtr sub=CreatePopupMenu();
            if(sub==Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            string title=StartupTitle(mode,otherPath);
            if(!AppendMenu(root,Popup,sub,title)) {
                int error=Marshal.GetLastWin32Error();
                DestroyMenu(sub);
                throw new Win32Exception(error);
            }
            for(int i=0;i<Modes.Length;i++)
                AddItem(sub,ModeId+i,Modes[i],mode==(Mode)i?Checked:0);
            AddItem(root,ElevateId,admin?"当前为管理员模式":"以管理员身份重新启动",admin?Disabled:0);
            AddItem(root,0,null,Separator);
            AddItem(root,AboutId,"关于");
            AddItem(root,ExitId,"退出");
            // A tray popup needs a foreground owner to dismiss on an outside click.
            SetForegroundWindow(owner);
            int id=TrackPopupMenuEx(root,ReturnCommand|RightButton|NoNotify,position.X,position.Y,owner,Zero);
            PostMessageW(owner,0,Zero,Zero);
            return id;
        } finally { DestroyMenu(root); } // Also destroys its attached submenu.
    }

    static void ShowAbout(Form owner) {
        const string project="https://github.com/morty6688/MiddleClickMove";
        var version=typeof(MiddleClickMove).Assembly.GetName().Version;
        using(var dialog=new Form {
            Text="关于 "+Name,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,ShowIcon=false,
            StartPosition=FormStartPosition.CenterScreen,Font=SystemFonts.MessageBoxFont,
            AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink
        })
        using(var bold=new Font(dialog.Font,FontStyle.Bold)) {
            int gap=dialog.Font.Height;
            var panel=new TableLayoutPanel {AutoSize=true,ColumnCount=1,Padding=new Padding(gap)};
            dialog.Controls.Add(panel);
            panel.Controls.Add(new Label {AutoSize=true,Font=bold,
                Text=Name+" v"+version.ToString(version.Revision==0?3:4)});
            var link=new LinkLabel {AutoSize=true,Text=project,AccessibleName="GitHub 项目地址",
                Margin=new Padding(3,gap/2,3,gap)};
            link.LinkClicked+=delegate {
                try {
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(project) {
                        UseShellExecute=true
                    })) {}
                } catch(Win32Exception ex) {MessageBox.Show(dialog,ex.Message,Name);}
            };
            panel.Controls.Add(link);
            var close=new Button {Text="确定",AutoSize=true,DialogResult=DialogResult.OK,
                Anchor=AnchorStyles.Right,Padding=new Padding(gap,0,gap,0)};
            panel.Controls.Add(close);
            dialog.AcceptButton=dialog.CancelButton=close;
            dialog.ShowDialog(owner);
        }
    }

    static void BindMenu(Form owner,NotifyIcon tray,string label,bool admin,bool requestAdmin) {
        bool busy=false;
        Func<bool,Task> open=async elevate => {
            if(busy) return;
            busy=true;
            try {
                int id=ElevateId;
                if(!elevate) {
                    var point=Cursor.Position;
                    Mode? mode=null;
                    bool otherPath=false;
                    try {mode=await Task.Run((Func<Mode>)ReadMode);}
                    catch(StartupPathConflictException) {otherPath=true;}
                    catch(Exception ex) {Log(ex.ToString());}
                    id=ShowMenu(owner.Handle,point,admin,mode,otherPath);
                }
                if(id==PauseId) {
                    paused=!paused;
                    tray.Text=label+(paused?"（已暂停）":"");
                } else if(id==AboutId) ShowAbout(owner);
                else if(id==ExitId) Application.ExitThread();
                else if(id==ElevateId && !admin) {
                    if(await Task.Run((Func<bool>)StartElevated)) Application.ExitThread();
                    else MessageBox.Show("未能启动管理员实例，当前实例继续运行。",Name);
                } else if(id>=ModeId && id<ModeId+Modes.Length) {
                    await Task.Run(()=>Configure((Mode)(id-ModeId)));
                }
            } catch(Win32Exception ex) {
                if(ex.NativeErrorCode!=1223) MessageBox.Show(ex.Message,Name);
            } catch(Exception ex) {MessageBox.Show(ex.Message,Name);}
            finally {busy=false;}
        };
        tray.MouseUp+=async delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Right) await open(false);
        };
        if(requestAdmin && !admin) Application.Idle+=async delegate {
            if(requestAdmin) {requestAdmin=false;await open(true);}
        };
    }
}
