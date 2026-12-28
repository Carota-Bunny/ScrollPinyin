using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

class IndicatorPractice:Form {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandleW(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint GetModuleFileNameW(IntPtr mod,StringBuilder path,int n);
    readonly TextBox sample;
    readonly Label state,review;
    readonly System.Windows.Forms.Timer tick=new System.Windows.Forms.Timer{Interval=400};
    public IndicatorPractice(){
        Text="卷轴拼音 · 中英文试打";Font=new Font("Microsoft YaHei UI",10);
        BackColor=Color.White;ClientSize=new Size(570,312);AutoScaleMode=AutoScaleMode.Dpi;
        FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterScreen;
        MaximizeBox=false;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        state=Line("",24,20,523,32);
        Line("选中卷轴拼音，从中文模式开始。\n按左、右 Shift 时，观察任务栏是否从中变英再变中。\n每次切换后，输入 nihao 并按空格。",24,63,524,85);
        sample=new TextBox{Left=26,Top=157,Width=515,Height=45,Font=new Font("Microsoft YaHei UI",16),MaxLength=128};
        Controls.Add(sample);
        review=Line("",24,219,407,60);
        var reset=new Button{Text="清空",Left=444,Top=219,Width=97,Height=36};
        Controls.Add(reset);
        sample.TextChanged+=delegate{Result();};
        reset.Click+=delegate{sample.Clear();sample.Focus();};
        tick.Tick+=delegate{ShowVersion();};
        Shown+=delegate{sample.Focus();ShowVersion();tick.Start();};
        FormClosed+=delegate{tick.Dispose();};
        Result();
    }
    Label Line(string msg,int x,int y,int w,int h){
        var label=new Label{Text=msg,Left=x,Top=y,Width=w,Height=h,ForeColor=Color.FromArgb(42,51,64)};
        Controls.Add(label);return label;
    }
    // Read only the current practice thread. Do not activate TSF or change the user's selection.
    [DllImport("msctf.dll",ExactSpelling=true)]static extern int TF_GetThreadMgr(out IntPtr manager);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Item(IntPtr mgr,ref Guid guid,out IntPtr item);
    [StructLayout(LayoutKind.Sequential,Size=256)]struct BarInfo{public Guid Service,ItemId;}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Info(IntPtr item,out BarInfo data);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Status(IntPtr item,out uint flags);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Caption(IntPtr button,[MarshalAs(UnmanagedType.BStr)]out string text);
    static T Method<T>(IntPtr instance,int index){
        IntPtr address=Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),index*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    static string ReadMode(){
        IntPtr thread=IntPtr.Zero,manager=IntPtr.Zero,item=IntPtr.Zero,button=IntPtr.Zero;
        try{
            if(TF_GetThreadMgr(out thread)!=0||thread==IntPtr.Zero)return "";
            Guid iid=new Guid("BA468C55-9956-4FB1-A59D-52A7DD7CC6AA");
            if(Marshal.QueryInterface(thread,ref iid,out manager)!=0||manager==IntPtr.Zero)return "";
            Guid id=new Guid("2C77A81E-41CC-4178-A3A7-5F8A987568E6");
            if(Method<Item>(manager,4)(manager,ref id,out item)!=0||item==IntPtr.Zero)return "";
            BarInfo details;uint status;
            if(Method<Info>(item,3)(item,out details)!=0||details.ItemId!=id||
               details.Service!=new Guid("C47BD6F6-E75B-4ACC-9266-B086EF47230A"))return "";
            if(Method<Status>(item,4)(item,out status)!=0||(status&2)!=0)return "";
            Guid bid=new Guid("28C7F1D0-DE25-11D2-AFDD-00105A2799B5");
            if(Marshal.QueryInterface(item,ref bid,out button)!=0||button==IntPtr.Zero)return "";
            string value;
            if(Method<Caption>(button,11)(button,out value)==0&&(value=="中"||value=="英"))return value;
        }catch(Exception){}finally{
            if(button!=IntPtr.Zero)Marshal.Release(button);
            if(item!=IntPtr.Zero)Marshal.Release(item);
            if(manager!=IntPtr.Zero)Marshal.Release(manager);
            if(thread!=IntPtr.Zero)Marshal.Release(thread);
        }
        return "";
    }
    void ShowVersion(){
        var module=GetModuleHandleW("Scroll64.dll");var name=new StringBuilder(1024);
        bool loaded=module!=IntPtr.Zero&&GetModuleFileNameW(module,name,name.Capacity)!=0;
        bool patched=loaded&&String.Equals(name.ToString(),Package.LiveModule(),StringComparison.OrdinalIgnoreCase);
        string label=patched?"本窗口已加载卷轴拼音 1.4.0 输入组件":loaded?"此窗口加载了其他版本，请检查更新状态。":"此窗口尚未加载卷轴拼音，请先切换输入法。";
        if(patched&&sample.Focused){
            string current=ReadMode();
            label+=current.Length==1?"    语言栏「"+current+"」":"    暂未读取到语言栏状态";
        }
        if(label!=state.Text){
            state.Text=label;state.ForeColor=patched?Color.FromArgb(20,122,72):Color.FromArgb(23,99,180);
        }
    }
    internal static string Feedback(string value){
        if(value=="nihao 你好")return "已输入英文和中文，两次结果都符合预期。";
        if(value=="nihao ")return "英文已输入。试试右 Shift 切回中文。";
        return "预期结果为 nihao 你好\n系统输入法会按正常方式学习选词。";
    }
    void Result(){review.Text=Feedback(sample.Text);}
}


