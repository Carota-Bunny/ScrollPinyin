using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
class Bridge32 {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibraryExW(string path,IntPtr zero,uint flags);
    [DllImport("kernel32.dll",ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr dll,string name);
    [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr zero,uint flags);
    [DllImport("ole32.dll")]static extern void CoUninitialize();
    [UnmanagedFunctionPointer(CallingConvention.StdCall,CharSet=CharSet.Unicode)]
    delegate int Registration(int op,[MarshalAs(UnmanagedType.LPWStr)]string icon);
    [STAThread]static int Main(string[] args){
        try{
            int op=0;
            if(IntPtr.Size!=4||args.Length!=1||!int.TryParse(args[0],out op)||(op!=1&&op!=-1&&op!=3&&op!=-3))return 8;
            if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 9;
            string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"ScrollPinyin-1.4.0","Scroll32.dll");
            if(((File.GetAttributes(file)|File.GetAttributes(Path.GetDirectoryName(file)))&FileAttributes.ReparsePoint)!=0)return 10;
            using(var s=File.OpenRead(file))using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(s)).Replace("-","")!="__SCROLL32_SHA256__")return 11;
                if(CoInitializeEx(IntPtr.Zero,2)<0)return 12;
                try{
                    IntPtr dll=LoadLibraryExW(file,IntPtr.Zero,0x900);
                    if(dll==IntPtr.Zero)return 13;
                    var call=(Registration)Marshal.GetDelegateForFunctionPointer(GetProcAddress(dll,"ScrollProfile"),typeof(Registration));
                    string root=Environment.GetEnvironmentVariable("ProgramW6432");
                    if(String.IsNullOrEmpty(root))return 14;
                    return call(op,Path.Combine(root,"ScrollPinyin-1.4.0","ScrollHost.exe"))<0?15:0;
                }finally{CoUninitialize();}
            }
        }catch{return 16;}
    }
}
