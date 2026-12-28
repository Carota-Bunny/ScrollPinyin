using System;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.IO;
using System.Reflection;

namespace ScrollLab {
 internal static class Server {
    public static Guid HostId=new Guid("C2A773D9-E0AB-44C6-B5A5-B07D385A2811");
    public static Controller Controller;
    public static Dispatcher UI;
    static uint cookie;
    [DllImport("ole32.dll")] static extern int CoRegisterClassObject(ref Guid id,IntPtr factory,uint kind,uint flags,out uint token);
    [DllImport("ole32.dll")] static extern int CoRevokeClassObject(uint token);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr unused,uint flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("Scroll64.dll",ExactSpelling=true,CallingConvention=CallingConvention.StdCall)] static extern int ScrollProbe(IntPtr supplied);
    static void Assert(bool value,string msg){if(!value)throw new ApplicationException(msg);}
    static void RunTests(){
        Assert(SystemArgs(new[]{"--system","-Embedding"})&&SystemArgs(new[]{"--system","/EMBEDDING"})&&
               SystemArgs(new[]{"--system"})&&SystemArgs(new[]{"-Embedding","--system"})&&
               !SystemArgs(new[]{"-Embedding"})&&!SystemArgs(new[]{"--system","--verify"})&&
               !SystemArgs(new[]{"--preview","-Embedding"})&&!SystemArgs(new[]{"--system","-Embedding","extra"}),"COM launch arguments");
        Port p=new Port();var c=Controller;
        Func<int,string> key=k=>p.Exchange(k,40,40,60,null);
        Action<string> type=text=>{foreach(char ch in text)Assert(key(ch).StartsWith("C"),"input "+ch);};
        type("yi");Assert(c.M.Visible==1,"one row");key(302);
        Assert(c.M.Expanded && c.M.Visible>1 && c.M.Active==c.M.Rows[1].First,"expanded");
        for(int i=0;i<13;i++)key(302);
        int choice=Math.Min(3,c.M.Rows[c.M.Row].Cells.Count);
        var wanted=c.R.List[c.M.Number(choice)].Text;Assert(key('0'+choice)=="D"+wanted,"row-relative selection");
        type("nihao");
        int end=c.R.PreeditCursor;Assert(end==c.R.Preedit.Length&&end>=5,"initial inline caret");
        key(303);Assert(c.R.PreeditCursor<end&&!c.M.Expanded,"cursor left");key(304);
        Assert(c.R.PreeditCursor==end,"cursor right");
        var first=c.R.List[c.M.Active].Text;Assert(first.Length>0&&key(305)=="D"+first,"Chinese commit");
        type("pH8.3");Assert(key(305)=="DpH 8.3","decimal input");
        type("Gaussian16");Assert(key(305)=="DGaussian 16","version input");
        type("CO2");Assert(key(305)=="DCO₂","formula");
        type("nihao");key(302);Assert(key(306).StartsWith("C0000") && key(306)=="D","fold / cancel");
        type("nihao");Assert(key(308)=="Dnihao","return raw");
        type("shi");var q=new Port();q.Exchange('a',40,40,60,null);
        Assert(c.R.Preedit=="a","independent contexts");key(315);
        Assert(c.R.Preedit=="a","ignore stale focus loss");q.Exchange(315,0,0,0,null);
        Assert(!c.R.Composing,"switch focus");
        IntPtr ptr=Marshal.GetIDispatchForObject(p);
        try{int rc=ScrollProbe(ptr);Assert(rc==0,"native IDispatch "+rc.ToString("X8"));}
        finally{Marshal.Release(ptr);}
    }
#if LAB
    static void RunClients(Guid cls){
                                foreach(var bits in new[]{"32","64"}){
                                    var name=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Sim"+bits+".exe");
                                    var start=new System.Diagnostics.ProcessStartInfo(name,"--synthetic "+cls.ToString("D")){
                                       UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                                    using(var child=System.Diagnostics.Process.Start(start)){
                                        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
                                        var frame=new DispatcherFrame();
                                        var startTime=DateTime.UtcNow;
                                        timer.Tick+=delegate{if(child.HasExited || (DateTime.UtcNow-startTime).TotalSeconds>12)frame.Continue=false;};
                                        timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
                                        Assert(child.HasExited,"timeout "+bits);
                                        Console.WriteLine(child.StandardOutput.ReadToEnd()+child.StandardError.ReadToEnd());
                                        Assert(child.ExitCode==0,"broker bitness "+bits+" code="+child.ExitCode);
                                    }
                                }
    }
#endif
    // COM adds -Embedding to LocalServer32. Never treat an arbitrary argument
    // or a preview / test invocation as the live server.
    static bool SystemArgs(string[] args){
        if(args.Length==1)return args[0]=="--system";
        if(args.Length!=2)return false;
        int index=args[0]=="--system"?1:args[1]=="--system"?0:-1;
        return index!=-1&&(String.Equals(args[index],"-Embedding",StringComparison.OrdinalIgnoreCase)||
                            String.Equals(args[index],"/Embedding",StringComparison.OrdinalIgnoreCase));
    }
    [STAThread]public static int Main(string[] args){
#if LAB
        if(args.Length==1&&args[0]=="--view"){
            var app=new Application();using(var c=new Controller(false))
                new Preview(c).TestView(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Trial.png"));
            return 0;
        }
        if(args.Length==2&&args[0]=="--learning")return Checks.Learning(args[1]);
        if(args.Length==1&&args[0]=="--terms")return Checks.TermsTest();
#endif
        bool verify=args.Length==1&&args[0]=="--verify";
        bool server=SystemArgs(args);
        bool preview=args.Length==1&&args[0]=="--preview";
        if(!verify&&!server&&!preview)return 9;
        if(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 11;
        int co=CoInitializeEx(IntPtr.Zero,2);
        if(co<0)return 12;
        string root=null;
        try {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            UI=app.Dispatcher;
#if LAB
            // Exercise the production server branch with a private CLSID and isolated
            // profile. This process never registers the user's installed CLSID.
            if(server)HostId=Guid.NewGuid();
            using(Controller=new Controller(false)){
#else
            using(Controller=new Controller(server)){
#endif
                root=Controller.R.Files.Home;
                if(preview){app.Run(new Preview(Controller));}
                else if(verify){
                    RunTests();
                    var popup=new Surface(Controller.M);
                    popup.Close();
                    #if LAB
                    var cf=new Factory();
                    var fc=Marshal.GetComInterfaceForObject(cf,typeof(IClassFactory));
                    try{
                        var cls=Guid.NewGuid();uint tok;
                        int result=CoRegisterClassObject(ref cls,fc,4,1,out tok);
                        Console.WriteLine("Ephemeral COM check "+result.ToString("X8"));
                        if(result>=0){
                            try{
                                var typ=Type.GetTypeFromCLSID(cls);
                                var created=Activator.CreateInstance(typ);
                                Assert(created!=null,"factory");
                                Console.WriteLine("Class factory OK");
#if LAB
                                RunClients(cls);
#endif

                            }finally{CoRevokeClassObject(tok);}
                        }
                    }finally{Marshal.Release(fc);}
#endif
                    Console.WriteLine("Native bridge and Rime tests OK");
                }
                else {
                    var factory=new Factory();
                    var ptr=Marshal.GetComInterfaceForObject(factory,typeof(IClassFactory));
                    int hr;
                    try {hr=CoRegisterClassObject(ref HostId,ptr,4,1,out cookie);}
                    finally {Marshal.Release(ptr);}
                    if(hr<0)return 13;
                    var idle=new DispatcherTimer{Interval=TimeSpan.FromSeconds(45)};
                    idle.Tick+=delegate{
                        if(Controller.Active!=null || (DateTime.UtcNow-Controller.LastUse).TotalSeconds<85)return;
                        GC.Collect(0,GCCollectionMode.Optimized);
                        if(Port.Total<=0)app.Shutdown();
                    };
                    idle.Start();
                    try {
#if LAB
                        Exception failure=null;
                        UI.BeginInvoke(new Action(delegate{
                            try {RunClients(HostId);}
                            catch(Exception e){failure=e;}
                            finally{app.Shutdown();}
                        }));
#endif
                        app.Run();
#if LAB
                        if(failure!=null)throw failure;
                        Console.WriteLine("System COM launch and 32/64 clients OK");
#endif
                    }finally{idle.Stop();CoRevokeClassObject(cookie);GC.KeepAlive(factory);}
                }
            }
            return verify && Directory.Exists(root)?14:0;
        }catch(Exception e){
#if LAB
            Console.Error.WriteLine(e.ToString());
#else
            if(verify)Console.Error.WriteLine(e.ToString());
            if(preview)MessageBox.Show(e.Message,"卷轴拼音");
#endif
            return 15;
        }
        finally{CoUninitialize();}
    }
 }
}