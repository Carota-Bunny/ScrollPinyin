using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.InteropServices;
// This is a per-user deployment step. No Windows component is registered against a writable drive.
internal static class Home {
    public static readonly string Parent=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Folder=Parent+@"\ScrollPinyin-1.4.0";
    public static readonly string Exe=Folder+@"\卷轴拼音设置.exe";
    static string Current { get{return Assembly.GetExecutingAssembly().Location;} }
    public static bool IsInstalledCopy{get{return String.Equals(Path.GetFullPath(Current),Exe,StringComparison.OrdinalIgnoreCase);}}
    static bool Link(string p){return (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0;}
    static bool Same(string f){
        return File.Exists(f)&&!Link(f)&&new FileInfo(f).Length==new FileInfo(Current).Length&&
            (IsInstalledCopy&&String.Equals(f,Exe,StringComparison.OrdinalIgnoreCase)||File.ReadAllBytes(Current).SequenceEqual(File.ReadAllBytes(f)));
    }
    public static void Launch(string flag){
        if(Package.Elevated)throw new InvalidOperationException("请普通双击打开。");
        string path=Current;
        if(flag=="--settings"&&Same(Exe))path=Exe;
        using(var p=Process.Start(new ProcessStartInfo(path,flag){UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory})){}
    }
    static bool Stock(){
        if(!File.Exists(Exe)||Link(Exe))return false;
        using(var s=File.OpenRead(Exe))using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","")=="283B0FDB19D9EDFBFA6E079462D7982FD0E6BCD23FA8CCAE50ACD9C52E6AFFD0";
    }
    public static void CheckHome(){
        if(Package.Elevated||!Directory.Exists(Parent)||Link(Parent)||File.Exists(Folder)||
          Directory.Exists(Folder)&&Link(Folder)||Directory.Exists(Exe)||File.Exists(Exe)&&!Same(Exe)&&!Stock())
            throw new IOException("目标目录存在链接或同名文件，已保留原文件。请检查 "+Folder);
    }
    public static bool Remove(){
        if(Package.Elevated||!Directory.Exists(Parent)||Link(Parent)||Directory.Exists(Folder)&&Link(Folder))return false;
        try{
            string dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"卷轴拼音设置.lnk");
            if(File.Exists(dest)&&!Link(dest)){
                object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                object link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{dest});
                string target=(string)link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);
                Marshal.ReleaseComObject(link);Marshal.ReleaseComObject(shell);
                if(String.Equals(target,Exe,StringComparison.OrdinalIgnoreCase))File.Delete(dest);
            }
            if(File.Exists(Exe)){
                if(!Same(Exe)&&!Stock()||IsInstalledCopy)return false;
                File.Delete(Exe);
            }
            if(Directory.Exists(Folder)&&!Link(Folder)&&Directory.GetFileSystemEntries(Folder).Length==0)
                Directory.Delete(Folder,false);
            return !File.Exists(Exe);
        }catch{return false;}
    }
    public static string Deploy(){
        CheckHome();
        if(!Directory.Exists(Folder)){
            var acl=new DirectorySecurity();
            acl.SetAccessRuleProtection(true,false);
            foreach(var sid in new[]{WindowsIdentity.GetCurrent().User,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})
                acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            Directory.CreateDirectory(Folder,acl);
        }
        CheckHome();
        if(!Same(Exe)){
            string tmp=Path.Combine(Folder,"stage-"+Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.Copy(Current,tmp,false);
                if(Link(Folder)||!Same(tmp))throw new IOException("设置程序校验失败。");
                if(!File.Exists(Exe))File.Move(tmp,Exe);
                else {
                    if(!Stock())throw new IOException("已有其他版本，保留原设置程序。");
                    string copy=tmp+".bak";
                    File.Replace(tmp,Exe,copy);
                    if(!Same(Exe)){File.Replace(copy,Exe,null);throw new IOException("设置更新验证失败，已还原。");}
                    if(File.Exists(copy)&&!Link(copy))File.Delete(copy);
                }
            }finally{if(File.Exists(tmp)&&!Link(Folder)&&Same(tmp))File.Delete(tmp);}
        }
        if(!Same(Exe))throw new IOException("未能核实安装副本。");
        object shell=null,shortcut=null;
        try{
            string menu=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if(String.IsNullOrEmpty(menu)||!Directory.Exists(menu))throw new IOException();
            string dest=Path.Combine(menu,"卷轴拼音设置.lnk");
            if(File.Exists(dest)&&Link(dest))throw new IOException();
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            shortcut=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{dest});
            var t=shortcut.GetType();
            if(File.Exists(dest)){
                string another=(string)t.InvokeMember("TargetPath",BindingFlags.GetProperty,null,shortcut,null);
                if(!String.Equals(another,Exe,StringComparison.OrdinalIgnoreCase))throw new IOException();
            }else{
                t.InvokeMember("TargetPath",BindingFlags.SetProperty,null,shortcut,new object[]{Exe});
                t.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,shortcut,new object[]{Folder});
                t.InvokeMember("Save",BindingFlags.InvokeMethod,null,shortcut,null);
            }
            if(!File.Exists(dest))throw new IOException();
            return "";
        }catch{return "开始菜单未添加，请从安装目录打开设置。";}
        finally{
            if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.ReleaseComObject(shortcut);
            if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
        }
    }
}
