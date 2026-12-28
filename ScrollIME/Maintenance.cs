using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using Microsoft.Win32;
using System.Threading;
using System.Windows.Forms;
internal static partial class Package {
    static void ProfileOperation(RegistryView v,int op){
#if FIXTURE
        MockRegistry.Profile(v,op);
#else
        if(v==RegistryView.Registry64){
            int hr=ProfileCall(op);
            Require(hr>=0,"文本服务处理失败，错误 "+Code(hr));
        }else{
            // Never launch an elevated helper from a user profile or the working directory.
            string dir=Root(true);Guard(dir);
            string path=Path.Combine(dir,"Setup32-"+Guid.NewGuid().ToString("N")+".exe");
            WriteKnown("Bridge32.exe",path);
            try{
                int rc=Run(path,op.ToString(),20000);
                Require(rc==0,"32 位文本服务处理失败，代码 "+rc);
            }finally{if(Same("Bridge32.exe",path))DeleteFile(path);}
        }
#endif
    }
    static void ProfileSetup(RegistryKey h,RegistryView view,bool remove){
        if(remove){
            if(Category(h,Tray))ProfileOperation(view,-3);
            if(HasProfile(h))ProfileOperation(view,-1);
            Require(!HasProfile(h)&&!Category(h,Tray),"语言条目仍被占用。");
        }else{
            if(!HasProfile(h))ProfileOperation(view,1);
            if(!Category(h,Tray))ProfileOperation(view,3);
            Require(HasProfile(h)&&Category(h,Tray)&&Category(h,Keyboard),"未确认语言条目或任务栏图标。");
        }
    }
    static int Install(){
        int prior=State();
        if(prior==2)return 0;
        var rollback=new Stack<Action>();
        try{
            Prepare();
            foreach(var each in Views){
                var v=each;
                using(var h=Local(v))foreach(string key in new[]{Broker,Tip}){
                    string id=key;
                    if(Current(h,v,id))continue;
                    AddCom(h,v,id);
                    rollback.Push(delegate{using(var unit=Local(v))DropCom(unit,v,id);});
                }
            }
            foreach(var each in Views){
                var v=each;
                using(var h=Local(v)){
                    bool had=HasProfile(h),tray=Category(h,Tray);
                    rollback.Push(delegate{
                        using(var k=Local(v)){
                            if(!tray&&Category(k,Tray))ProfileOperation(v,-3);
                            if(!had&&HasProfile(k))ProfileOperation(v,-1);
                        }
                    });
                    ProfileSetup(h,v,false);
                }
            }
            Require(State()==2,"安装未完成。");
            return 0;
        }catch{
            while(rollback.Count>0){try{rollback.Pop()();}catch{}}
            // Stage files remain in their own protected directory for repair.
            throw;
        }
    }
    static int Uninstall(){
        int before=State();
        if(before==0)return RemoveCurrent()?0:22;
        Prepare();
        try{
            foreach(var view in Views)using(var h=Local(view))ProfileSetup(h,view,true);
            foreach(var view in Views)using(var h=Local(view)){
                DropCom(h,view,Tip);DropCom(h,view,Broker);
            }
            Require(State()==0,"卸载检查未完成。");
        }catch{
            if(before==2)Install();
            throw;
        }
        return RemoveCurrent()?0:22;
    }
    static int Apply(string op){
        switch(op){
            case "tidy":return Clean();
            case "install":return Install();
            case "remove":return Uninstall();
            default:throw new ArgumentException("操作无效。");
        }
    }
    internal static int Machine(string op){
        Require(Elevated&&Environment.Is64BitProcess,"需要 Windows 管理员确认。");
        using(var mutex=new Mutex(false,@"Local\ScrollPinyin_Upgrade_120")){
            bool taken=false;
            try{
                try{taken=mutex.WaitOne(0);}catch(AbandonedMutexException){taken=true;}
                Require(taken,"已有更新正在进行。");
                return Apply(op);
            }finally{if(taken)mutex.ReleaseMutex();}
        }
    }
    internal static int AskWindows(string op){
        var start=new ProcessStartInfo(Application.ExecutablePath,"--machine-"+op){
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory
        };
        using(var proc=Process.Start(start)){
            proc.WaitForExit();
            Require(proc.ExitCode==0||proc.ExitCode==22,"Windows 操作未完成。请检查提示后重试。");
            return proc.ExitCode;
        }
    }
}
