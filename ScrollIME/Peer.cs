using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Security.Principal;
class Peer {
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file,IntPtr reserved,uint mode);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr p,uint f);
    [DllImport("ole32.dll")]static extern void CoUninitialize();
    [DllImport("ole32.dll")]static extern int CoCreateInstance(ref Guid cls,IntPtr outer,uint kind,ref Guid iid,out IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Native(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Profile(int op, IntPtr icon);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetClass(ref Guid id,ref Guid iid,out IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int CreateInstance(IntPtr factory,IntPtr outer,ref Guid iid,out IntPtr p);
    static T Proc<T>(IntPtr h,string name){return (T)(object)Marshal.GetDelegateForFunctionPointer(GetProcAddress(h,name),typeof(T));}
    static int CheckFactory(IntPtr dll,Guid cls,Guid tipId){
        Guid factoryId=new Guid("00000001-0000-0000-C000-000000000046");IntPtr fac;
        if(Proc<GetClass>(dll,"DllGetClassObject")(ref cls,ref factoryId,out fac)!=0||fac==IntPtr.Zero)return 5;
        try{
            // IClassFactory::CreateInstance follows the three IUnknown entries.
            IntPtr ptr=Marshal.ReadIntPtr(Marshal.ReadIntPtr(fac),3*IntPtr.Size);
            var create=(CreateInstance)Marshal.GetDelegateForFunctionPointer(ptr,typeof(CreateInstance));
            IntPtr item;int hr=create(fac,IntPtr.Zero,ref tipId,out item);
            if(hr!=0||item==IntPtr.Zero){Console.WriteLine("factory "+hr.ToString("X8"));return 20;}
            Marshal.Release(item);
        }finally{Marshal.Release(fac);}
        Guid profiles=new Guid("33C53A50-F456-4884-B049-85FD643ECFED");
        Guid profilesIid=new Guid("1F02B6C5-7842-4EE6-8A0B-9A24183A95CA");IntPtr obj;
        int result=CoCreateInstance(ref profiles,IntPtr.Zero,1,ref profilesIid,out obj);
        if(result!=0||obj==IntPtr.Zero){Console.WriteLine("TSF "+result.ToString("X8"));return 21;}
        Marshal.Release(obj);return 0;
    }
    static int CheckActivation(Guid cls,Guid tipId){
        IntPtr tip;int rc=CoCreateInstance(ref cls,IntPtr.Zero,1,ref tipId,out tip);
        if(rc!=0||tip==IntPtr.Zero){Console.WriteLine("activation "+rc.ToString("X8"));return 8;}
        Marshal.Release(tip);return 0;
    }
#if LAB
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Sim(IntPtr p);
#endif
    [STAThread] public static int Main(string[] args){
        if(args.Length==0)return 2;
        if(CoInitializeEx(IntPtr.Zero,2)<0)return 3;
        try{
           string name=IntPtr.Size==4?"Scroll32.dll":"Scroll64.dll";
           IntPtr dll=LoadLibraryExW(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name),IntPtr.Zero,0x900);
           if(dll==IntPtr.Zero)return 4;
           Guid cls=new Guid("C47BD6F6-E75B-4ACC-9266-B086EF47230A");
           // IID_ITfTextInputProcessor from msctf.h. Test the identical IID before and after registration.
           Guid tipId=new Guid("AA80E7F7-2021-11D2-93E0-0060B067B86E");
           int factory=CheckFactory(dll,cls,tipId);
           if(factory!=0)return factory;
           var probe=Proc<Native>(dll,"ScrollProbe");
           if(args[0]=="--load")return 0;
           if(args[0]=="--profile" || args[0]=="--enrolled"){
              return Proc<Profile>(dll,"ScrollProfile")(args[0]=="--profile"?0:2,IntPtr.Zero)==0 ? 0:18;
           }
           if(args[0]=="--link"){
              int hr=probe(IntPtr.Zero);
              if(hr!=0&&hr!=1){Console.WriteLine("link "+hr.ToString("X8"));return 6;}
              var check=Proc<Profile>(dll,"ScrollProfile");
              if(check(0,IntPtr.Zero)!=0)return 7;
              int ok=CheckActivation(cls,tipId);return ok==0&&hr==1?23:ok;
           }
#if LAB
           if(args[0]=="--activate")return CheckActivation(cls,tipId);
           if(args[0]=="--synthetic"&&args.Length==2){
               Guid id=Guid.Parse(args[1]),disp=new Guid("00020400-0000-0000-C000-000000000046");
               IntPtr p;int hr=CoCreateInstance(ref id,IntPtr.Zero,4,ref disp,out p);
               if(hr<0){Console.WriteLine("activation "+hr.ToString("X8"));return 16;}
               try{
                   hr=probe(p);Console.WriteLine("COM roundtrip "+IntPtr.Size*8+" "+hr.ToString("X8"));
                   if(hr!=0)return 17;
                   IntPtr mock=LoadLibraryExW(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Mock"+(IntPtr.Size*8)+".dll"),IntPtr.Zero,0x900);
                   if(mock==IntPtr.Zero)return 19;
                   int val=Proc<Sim>(mock,"Drive")(p);Console.WriteLine("Mock TSF store "+IntPtr.Size*8+" result "+val);
                   return val;
               }finally{Marshal.Release(p);}
           }
#endif
           return 9;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 10;}
        finally{CoUninitialize();}
    }
}
