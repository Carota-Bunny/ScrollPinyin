using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows.Forms;
[assembly:AssemblyTitle("卷轴拼音 · 安装与整理")]
[assembly:AssemblyProduct("卷轴拼音")]
[assembly:AssemblyDescription("卷轴拼音 1.4.1 安装与整理")]
[assembly:AssemblyVersion("1.4.1.0")]
[assembly:AssemblyFileVersion("1.4.1.0")]

internal static partial class Package {
    internal const string Tip="{C47BD6F6-E75B-4ACC-9266-B086EF47230A}";
    internal const string Profile="{549AB75F-2D80-4BE6-8028-48769C60E992}";
    const string Broker="{C2A773D9-E0AB-44C6-B5A5-B07D385A2811}";
    const string Com=@"Software\Classes\CLSID\";
    const string AppName="卷轴拼音";
    internal const string Mark="ScrollPinyin.1.4.0";
    static readonly string[] Items={"ScrollHost.exe","Scroll64.dll","Probe64.exe","Scroll32.dll","Probe32.exe"};
    static readonly RegistryView[] Views={RegistryView.Registry64,RegistryView.Registry32};

    static string Base(bool x86){
        string dir=Environment.GetFolderPath(x86?Environment.SpecialFolder.ProgramFilesX86:Environment.SpecialFolder.ProgramFiles);
        Require(Path.IsPathRooted(dir)&&Directory.Exists(dir)&&!Reparse(dir),"未找到系统程序目录。");
        return dir;
    }
    internal static string Root(bool x86){return Path.Combine(Base(x86),"ScrollPinyin-1.4.0");}
    static string Target(string file){return Path.Combine(Root(file.Contains("32.")),file);}
    static RegistryKey Local(RegistryView v){return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,v);}
    internal static bool Elevated {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
    internal static bool Exists {get{return Directory.Exists(Root(false))||Directory.Exists(Root(true));}}
    static void Require(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    static byte[] Image(string file){
        using(Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(file)){
            Require(s!=null,"内置组件缺失。");
            using(var stream=new MemoryStream()){s.CopyTo(stream);return stream.ToArray();}
        }
    }
    static bool Reparse(string p){return (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0;}
    static bool Same(string file,string path){
        return File.Exists(path) && !Reparse(path) && File.ReadAllBytes(path).SequenceEqual(Image(file));
    }

    internal static string LiveModule(){return Target("Scroll64.dll");}
    const string TipRoot=@"SOFTWARE\Microsoft\CTF\TIP\"+Tip;
    const string Language=TipRoot+@"\LanguageProfile\0x00000804\"+Profile;
    const string Tray="{25504FB4-7BAB-4BC1-9C69-CF81890F0EF5}";
    const string Keyboard="{34745C63-B2F0-4784-8B67-5E12C8701A31}";
    static string Host {get{return Target("ScrollHost.exe");}}
    static string Server(string host){return "\""+host+"\" --system";}
    static bool Matches(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static string Module(RegistryView view){return Target(view==RegistryView.Registry32?"Scroll32.dll":"Scroll64.dll");}
    static bool KeyExists(RegistryKey h,string path){using(var k=h.OpenSubKey(path))return k!=null;}
    static bool HasProfile(RegistryKey h){
        using(var key=h.OpenSubKey(Language)){
            if(key==null)return false;
            Require((string)key.GetValue("Description","")==AppName&&Matches((string)key.GetValue("IconFile",""),Host)
                    && Convert.ToInt32(key.GetValue("IconIndex",-1))==0,"保留了其他来源的语言配置，操作已停止。");
            return true;
        }
    }
    static bool Category(RegistryKey h,string id){
        return KeyExists(h,TipRoot+@"\Category\Category\"+id+@"\"+Tip)&&KeyExists(h,TipRoot+@"\Category\Item\"+Tip+@"\"+id);
    }
    static bool ComEntry(RegistryKey h,RegistryView v,string id,string owner,string host){
        bool tip=id==Tip;string node=tip?"InprocServer32":"LocalServer32";
        using(var k=h.OpenSubKey(Com+id)){
            if(k==null)return false;
            using(var sub=k.OpenSubKey(node)){
                Require((string)k.GetValue("ScrollOwner","")==owner && k.SubKeyCount==1&&k.ValueCount==2&&sub!=null&&
                  sub.ValueCount==2&&sub.SubKeyCount==0&&Matches((string)sub.GetValue("",""),tip?Module(v):Server(host))&&
                  Matches((string)sub.GetValue(tip?"ThreadingModel":"ServerExecutable",""),tip?"Apartment":host),
                  "系统注册与已知版本不符，已保留原项。"+owner);
            }
            return true;
        }
    }
    static bool Current(RegistryKey h,RegistryView view,string id){return ComEntry(h,view,id,Mark,Host);}
    static void AddCom(RegistryKey h,RegistryView v,string id){
        if(Current(h,v,id))return;
        bool tip=id==Tip;
        using(var k=h.CreateSubKey(Com+id)){
            Require(k.ValueCount==0&&k.SubKeyCount==0,"已存在其他注册。");
            try{
                k.SetValue("ScrollOwner",Mark);k.SetValue("",tip?AppName:"卷轴拼音 · 1.4 候选服务");
                using(var sub=k.CreateSubKey(tip?"InprocServer32":"LocalServer32")){
                    sub.SetValue("",tip?Module(v):Server(Host));
                    sub.SetValue(tip?"ThreadingModel":"ServerExecutable",tip?"Apartment":Host);
                }
                Require(Current(h,v,id),"组件注册未完成。");
            }catch{h.DeleteSubKeyTree(Com+id,false);throw;}
        }
    }
    static void DropCom(RegistryKey h,RegistryView v,string id){
        if(Current(h,v,id))h.DeleteSubKeyTree(Com+id,false);
    }
    static void Guard(string path){
        if(Directory.Exists(path))Require(!Reparse(path),"检测到目录链接，停止。");
        else Require(!File.Exists(path),"目标不是程序目录。");
    }
    static bool FilesReady(){
        Guard(Root(false));Guard(Root(true));bool ready=true;
        foreach(string name in Items){
            string p=Target(name);
            if(File.Exists(p))Require(Same(name,p),"现有文件不是此版本，已保留。\n"+p);
            else ready=false;
        }
        return ready;
    }
    // No reads of legacy directories in the current installation or health check.
    internal static int State(){
        bool ready=FilesReady(),some=false;
        foreach(var view in Views)using(var h=Local(view)){
            bool a=Current(h,view,Tip),b=Current(h,view,Broker),c=HasProfile(h);
            some|=a||b||c;
            ready&=a&&b&&c&&Category(h,Keyboard)&&Category(h,Tray);
        }
        return ready?2:some?1:0;
    }
    static void WriteKnown(string file,string path){
        if(!File.Exists(path)){
            byte[] data=Image(file);bool started=false;
            try{
                using(var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    started=true;s.Write(data,0,data.Length);s.Flush(true);
                }
            }catch{if(started&&File.Exists(path)&&!Reparse(path))File.Delete(path);throw;}
        }
        Require(Same(file,path),"文件写入后校验不一致。\n"+path);
    }
    static void Prepare(){
        FilesReady();
        foreach(bool x in new[]{false,true}){Directory.CreateDirectory(Root(x));Guard(Root(x));}
        foreach(string name in Items)WriteKnown(name,Target(name));
    }
    static bool DeleteFile(string path){
        try{File.Delete(path);return !File.Exists(path);}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static bool Empty(string path){
        if(!Directory.Exists(path))return true;
        Guard(path);
        if(Directory.GetFileSystemEntries(path).Length!=0)return false;
        try{Directory.Delete(path,false);return true;}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static bool RemoveCurrent(){
        bool ok=true;
        foreach(string file in Items){
            string p=Target(file);if(!File.Exists(p))continue;
            Require(Same(file,p),"遇到未知文件，保留原样。");
            ok&=DeleteFile(p);
        }
        foreach(bool x in new[]{false,true})ok&=Empty(Root(x));
        return ok;
    }
    [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr p,uint mask);
    [DllImport("ole32.dll")]static extern void CoUninitialize();
    [DllImport("ole32.dll")]static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint context,ref Guid iid,out IntPtr obj);
    internal static Task<T> Sta<T>(Func<T> fn){
        var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(new ThreadStart(delegate {
            try{result.SetResult(fn());}
            catch(Exception ex){result.SetException(ex);}
        }));
        worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);
        worker.Start();return result.Task;
    }
    internal static Task RunSta(Action fn){
        return Sta<int>(delegate {fn();return 0;});
    }
    static string Code(int hr){return "0x"+hr.ToString("X8");}
    static int WithTsf(Func<int> fn){
        // A pool thread may already be MTA. Never attempt to change its apartment.
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)
            return Sta<int>(()=>WithTsf(fn)).GetAwaiter().GetResult();
        int init=CoInitializeEx(IntPtr.Zero,2);
        Require(init>=0,"Windows 文本服务初始化失败，代码 "+Code(init)+"。");
        try{return fn();}finally{CoUninitialize();}
    }
    internal static void TestTextServices(){
        WithTsf(delegate{
            Guid profiles=new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
            Guid iid=new Guid("1F02B6C5-7842-4EE6-8A0B-9A24183A95CA");IntPtr p;
            int hr=CoCreateInstance(ref profiles,IntPtr.Zero,1,ref iid,out p);
            Require(hr==0&&p!=IntPtr.Zero,"无法打开 Windows 输入法配置，代码 "+Code(hr)+"。");
            Marshal.Release(p);

            return 0;
        });
    }
    internal static int Run(string exe,string arg,int wait){
        var start=new ProcessStartInfo(exe,arg){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(exe)};
        using(var proc=Process.Start(start)){
            if(!proc.WaitForExit(wait)){
                try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}
                throw new TimeoutException("连接检查超时，请稍后点「检查连接」。");
            }
            return proc.ExitCode;
        }
    }
    static void InBundle(Action<string> test){
        string dir=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"ScrollPreflight-"+Guid.NewGuid().ToString("N")));
        Require(!Directory.Exists(dir),"无法创建独立检查目录。");Directory.CreateDirectory(dir);
        try {
            foreach(var f in Items){
                string p=Path.Combine(dir,f);File.WriteAllBytes(p,Image(f));Require(Same(f,p),"解包自检失败。");
            }
            test(dir);
        }finally{
            if(Directory.Exists(dir)&&!Reparse(dir)){
                foreach(var f in Items) {
                    string path=Path.Combine(dir,f);
                    try{if(Same(f,path))File.Delete(path);}catch(IOException){}
                }
                if(Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir,false);
            }
        }
    }
    internal static bool Pending;
    static void Probe(string path,string bit,bool link){
        int rc=Run(path,link?"--link":"--load",link?35000:15000);
        if(rc==0)return;
        if(rc==23&&link){Pending=true;return;}
        string stage;
        switch(rc){
            case 3:stage="初始化文本服务";break;
            case 4:stage="加载输入组件";break;
            case 5:stage="获取输入组件工厂";break;
            case 6:stage="连接候选窗口和词库";break;
            case 7:stage="确认中文输入法条目";break;
            case 8:stage="通过系统激活输入组件";break;
            case 20:stage="创建输入组件";break;
            case 21:stage="打开文本服务配置";break;
            default:stage=link?"验证系统连接":"检查输入组件";break;
        }
        throw new InvalidOperationException(bit+" 位程序未能"+stage+"，代码 "+rc+"。");
    }
    internal static void Preview(){
        Require(!Elevated,"请普通双击管理器。");
        InBundle(delegate(string dir){
            int rc=Run(Path.Combine(dir,"ScrollHost.exe"),"--preview",-1);
            Require(rc==0,"试用窗口未能启动，请检查本机词库。");
        });
    }
    internal static void ValidatePackage(){
        Require(Environment.Is64BitOperatingSystem&&Environment.Is64BitProcess,"此版本需要 64 位 Windows。");
        Require(!Elevated,"请正常双击管理器，不要以管理员身份打开。");
        TestTextServices();
        InBundle(delegate(string dir){
            foreach(string bit in new[]{"32","64"})Probe(Path.Combine(dir,"Probe"+bit+".exe"),bit,false);
            int rc=Run(Path.Combine(dir,"ScrollHost.exe"),"--verify",40000);
            Require(rc==0,"词库或卷轴引擎自检失败，代码 "+rc+"。请确认本机小狼毫 0.18.0 和已部署的雾凇拼音可用。");
        });
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr LoadLibraryExW(string path,IntPtr reserved,uint mode);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr h,string name);
    [DllImport("kernel32.dll")]static extern bool FreeLibrary(IntPtr h);
    [UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Unicode)]
    delegate int ProfileOp(int action,[MarshalAs(UnmanagedType.LPWStr)]string file);
    [UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Unicode)]
    delegate bool LayoutOp([MarshalAs(UnmanagedType.LPWStr)]string profiles,uint flags);
    static int ProfileCall(int action){
        Require(Same("Scroll64.dll",Target("Scroll64.dll")),"无法确认本版本的系统组件。");
        return WithTsf(delegate{
            var dll=LoadLibraryExW(Target("Scroll64.dll"),IntPtr.Zero,0x900);
            Require(dll!=IntPtr.Zero,"无法加载 64 位组件。");
            try{
                var f=(ProfileOp)Marshal.GetDelegateForFunctionPointer(GetProcAddress(dll,"ScrollProfile"),typeof(ProfileOp));
                return f(action,Target("ScrollHost.exe"));
            }finally{FreeLibrary(dll);}
        });
    }
    static bool UseLayout(bool? add){
        var dll=LoadLibraryExW(Path.Combine(Environment.SystemDirectory,"input.dll"),IntPtr.Zero,0x800);
        Require(dll!=IntPtr.Zero,"Windows 未能打开输入法配置服务。");
        try{
            var proc=GetProcAddress(dll,"InstallLayoutOrTip");
            Require(proc!=IntPtr.Zero,"Windows 缺少输入法启用接口。");
            if(!add.HasValue)return true;
            var install=(LayoutOp)Marshal.GetDelegateForFunctionPointer(proc,typeof(LayoutOp));
            return install("0x0804:"+Tip+Profile,add.Value?0u:1u);
        }finally{FreeLibrary(dll);}
    }
    internal static bool Layout(bool add){return WithTsf(()=>UseLayout(add)?1:0)==1;}
    internal static bool Enabled(){return ProfileCall(2)==0;}
    internal static void Enroll(){
        Require(Layout(true),"Windows 尚未启用卷轴拼音。");
        for(int i=0;i<5;i++){
            if(i>0)Thread.Sleep(250);
            int hr=ProfileCall(2);if(hr==0)return;
            Require(i<4,"未确认卷轴拼音已在当前账户启用，代码 "+Code(hr)+"。");
        }
    }

    internal static void VerifyLink(){
        Pending=false;
        Require(State()==2,"系统组件未就绪，请运行安装或修复。");
        foreach(string bits in new[]{"64","32"})Probe(Target("Probe"+bits+".exe"),bits,true);
    }
    internal static void CheckExisting(){
        int state=State();
        if(state==2){
            foreach(string bit in new[]{"64","32"}){
                string path=Target("Probe"+bit+".exe");
                Require(Run(path,"--profile",15000)==0,"无法读取中文条目。");
            }
        }
        Console.WriteLine("Runtime 1.4.0 state="+state);
    }
}
