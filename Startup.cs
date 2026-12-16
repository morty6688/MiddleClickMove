using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class MiddleClickMove
{
    enum Mode { Off, Normal, Admin }
    sealed class StartupPathConflictException : InvalidOperationException {
        public StartupPathConflictException(string message) : base(message) {}
    }
    static string Sid {
        get { using(var user=WindowsIdentity.GetCurrent()) return user.User.Value; }
    }
    static string TaskName { get { return Name+"-"+Sid; } }
    static bool Same(string a,string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }

    static dynamic Scheduler() {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service;
    }

    static bool HasTask(dynamic root) {
        dynamic task;
        try { task=root.GetTask(TaskName); }
        catch(FileNotFoundException) { return false; }
        catch(COMException ex) {
            if(ex.ErrorCode==unchecked((int)0x80070002)) return false;
            throw;
        }
        dynamic def=task.Definition;
        if(def.RegistrationInfo.Description!=Name+" logon "+Sid ||
           def.Actions.Count!=1 || def.Actions[1].Type!=0 ||
           !String.IsNullOrEmpty((string)def.Actions[1].Arguments))
            throw new InvalidOperationException("发现同名的其他计划任务，未修改。");
        string path=def.Actions[1].Path;
        if(!Same(path,Application.ExecutablePath))
            throw new StartupPathConflictException("管理员启动已绑定其他路径，请先从原程序关闭开机启动。\n\n"+path);
        return true;
    }

    static bool HasRun() {
        var value=Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Name,null);
        if(value==null) return false;
        if(!Same(value as string,Command))
            throw new StartupPathConflictException("已有其他路径的启动项，请先从原程序关闭开机启动。");
        return true;
    }

    static Mode ReadMode() {
        bool normal=HasRun();
        if(HasTask(Scheduler().GetFolder(@"\"))) return Mode.Admin;
        return normal ? Mode.Normal : Mode.Off;
    }

    static void SetRun(bool enabled) {
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
            if(HasRun()==enabled) return;
            if(enabled) key.SetValue(Name,Command);
            else key.DeleteValue(Name);
        }
    }

    static void Register(dynamic service,dynamic root) {
        dynamic def=service.NewTask(0);
        def.RegistrationInfo.Description=Name+" logon "+Sid;
        def.Principal.UserId=Sid;
        def.Principal.LogonType=3; // interactive token, no saved password
        def.Principal.RunLevel=1; // highest
        def.Triggers.Create(9).UserId=Sid; // logon
        def.Settings.DisallowStartIfOnBatteries=false;
        def.Settings.StopIfGoingOnBatteries=false;
        def.Settings.ExecutionTimeLimit="PT0S";
        def.Settings.MultipleInstances=2; // ignore new
        dynamic exec=def.Actions.Create(0);
        // Task Scheduler stores a path, so in-place updates need no re-registration.
        exec.Path=Application.ExecutablePath;
        exec.WorkingDirectory=Application.StartupPath;
        string access="D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FR;;;"+Sid+")";
        root.RegisterTaskDefinition(TaskName,def,2,Sid,null,3,access); // create only
    }

    static void ApplyMode(Mode mode) {
        bool normal=HasRun();
        dynamic service=Scheduler();
        dynamic root=service.GetFolder(@"\");
        bool admin=HasTask(root);
        if((admin || mode==Mode.Admin) && !IsAdmin()) throw new UnauthorizedAccessException();
        if(mode==Mode.Admin) {
            if(!admin) Register(service,root);
            try { SetRun(false); }
            catch { if(!admin) root.DeleteTask(TaskName,0); throw; }
        } else {
            SetRun(mode==Mode.Normal);
            try { if(admin) root.DeleteTask(TaskName,0); }
            catch { SetRun(normal); throw; }
        }
    }

    static void Configure(Mode mode) {
        Mode before=ReadMode();
        if(mode==before) return;
        if(mode==Mode.Admin) {
            string prompt="登录时以管理员权限运行以下程序？\n\n"+Application.ExecutablePath+
                "\n\n同路径替换的文件也会获得管理员权限。建议放在仅管理员可写的固定目录。";
            if(MessageBox.Show(prompt,Name,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
        }
        if(IsAdmin() || (before!=Mode.Admin && mode!=Mode.Admin)) { ApplyMode(mode); return; }
        var info=new ProcessStartInfo(Application.ExecutablePath,"--startup "+mode+" "+Sid) {
            UseShellExecute=true, Verb="runas", WorkingDirectory=Application.StartupPath
        };
        using(var child=Process.Start(info)) {
            if(child==null) throw new IOException("未能启动配置程序。");
            child.WaitForExit();
        }
    }

    static void ConfigureElevated(string[] args) {
        try {
            Mode mode;
            if(!IsAdmin() || args.Length!=3 || args[2]!=Sid || !Enum.TryParse(args[1],out mode) ||
               !Enum.IsDefined(typeof(Mode),mode))
                throw new UnauthorizedAccessException("请使用当前账户的管理员权限设置开机启动。");
            ApplyMode(mode);
        } catch(Exception ex) { Environment.ExitCode=1;MessageBox.Show(ex.Message,Name); }
    }
}
