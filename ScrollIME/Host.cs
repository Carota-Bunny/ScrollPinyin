using System;
using System.Runtime.InteropServices;
using System.Reflection;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Security.Principal;
using System.Threading;
[assembly:AssemblyTitle("卷轴拼音 · 候选窗口")]
[assembly:AssemblyVersion("1.4.0.0")]
[assembly:AssemblyFileVersion("1.4.0.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:ComVisible(false)]
namespace ScrollLab {
 [ComVisible(true), Guid("DA314EE8-9A88-4432-9FB6-E2C7FF0CE48F"),InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
 public interface IPort {
    [DispId(1)] [return: MarshalAs(UnmanagedType.BStr)] string Exchange(int key,int x,int top,int bottom,[MarshalAs(UnmanagedType.Struct)]object feedback);
 }
 [ComVisible(true),ClassInterface(ClassInterfaceType.None),ComDefaultInterface(typeof(IPort))]
 public sealed class Port:IPort {
    internal object Callback;
    internal static int Total;
    public Port(){Interlocked.Increment(ref Total);}
    ~Port(){Interlocked.Decrement(ref Total);}
    public string Exchange(int key,int x,int top,int bottom,object feedback){
        try{
            var ui=Server.UI;
            if(ui==null || ui.HasShutdownStarted)return "P";
            if(!ui.CheckAccess())return (string)ui.Invoke(DispatcherPriority.Send,new Func<string>(delegate{return Exchange(key,x,top,bottom,feedback);}));
            return Server.Controller.Process(this,key,x,top,bottom,feedback);
        }catch {if(Server.UI!=null && Server.UI.CheckAccess())try{Server.Controller.Cancel(this);}catch{} return "P";}
    }
 }
 [ComVisible(true),Guid("00000001-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 public interface IClassFactory {
    [PreserveSig]int CreateInstance(IntPtr outer,ref Guid iid,out IntPtr obj);
    [PreserveSig]int LockServer([MarshalAs(UnmanagedType.Bool)]bool bLock);
 }
 [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
 public sealed class Factory:IClassFactory {
    public int CreateInstance(IntPtr outer,ref Guid iid,out IntPtr obj){
        obj=IntPtr.Zero;if(outer!=IntPtr.Zero)return unchecked((int)0x80040110);
        IntPtr p=Marshal.GetIUnknownForObject(new Port());
        try{return Marshal.QueryInterface(p,ref iid,out obj);}
        finally{Marshal.Release(p);}
    }
    public int LockServer(bool bLock){return 0;}
 }
 internal sealed class Surface : Window {
    const int Ext=-20;
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int WinStyle(IntPtr h,int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] static extern int WinStyle(IntPtr h,int index,int value);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr h,ref Info info);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h,int type,out uint dpiX,out uint dpiY);
    [StructLayout(LayoutKind.Sequential)] struct POINT {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)] struct RECT {public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential)] struct Info {public int size; public RECT monitor,work;public uint flag;}
    readonly IntPtr hwnd;
    readonly long initialStyle;
    internal readonly Strip Bar;
    readonly Roll m;
    internal Surface(Roll model){
        m=model;
        Title="卷轴拼音"; ShowActivated=false;Focusable=false;ShowInTaskbar=false;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=Brushes.Transparent;Topmost=true;SizeToContent=SizeToContent.Manual;
        WindowStartupLocation=WindowStartupLocation.Manual;Left=0;Top=0;Width=1;Height=1;
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(this,TextHintingMode.Fixed);
        Bar=new Strip(m){HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
        Content=Bar;
        System.Windows.Input.InputMethod.SetIsInputMethodEnabled(this,false);
        hwnd=new WindowInteropHelper(this).EnsureHandle();
        initialStyle=WinStyle(hwnd,Ext);
        WinStyle(hwnd,Ext,(int)initialStyle|0x08000000|0x00000080);
        HwndSource.FromHwnd(hwnd).AddHook(Hook);
    }
    IntPtr Hook(IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x21){handled=true;return (IntPtr)3;} // WM_MOUSEACTIVATE, MA_NOACTIVATE
        return IntPtr.Zero;
    }
    static int Fit(int a,int min,int max){return Math.Max(min,Math.Min(max,a));}
    internal Prefs Options=new Prefs();
    IntPtr lastMonitor;
    int lastX,keepWidth;bool above;
    internal void ShowAt(int x,int y,int bottom){
        if(m.Rows.Count==0){Dismiss();return;}
        var mon=MonitorFromPoint(new POINT{X=x,Y=y},2);
        var info=new Info{size=Marshal.SizeOf(typeof(Info))};
        if(!GetMonitorInfoW(mon,ref info)){Hide();return;}
        uint dx=96,dy=96;if(GetDpiForMonitor(mon,0,out dx,out dy)!=0||dx<60)dx=96;
        var screen=info.work;double z=dx/96.0;
        double maxWidth=Math.Max(260,Math.Min(870,(screen.R-screen.L)/z-42));
        double below=(screen.B-bottom)/z,over=(y-screen.T)/z,room=Math.Max(over,below);
        double padding=Math.Max(0,2*(m.S.MarginY-m.S.PadY)-4);
        int rows=Math.Min(Options.Rows,Math.Max(2,(int)((room-8-padding)/m.Pitch)));
        m.Resize(maxWidth,rows,z);
        bool fresh=!IsVisible||lastMonitor!=mon;
        if(fresh){keepWidth=0;above=false;lastX=-1;}
        lastMonitor=mon;
        if(fresh||(!above&&below<m.Height+6)||(above&&over<m.Height+6)){
            double desired=Options.Steady&&m.More?Math.Max(m.Height,rows*m.Pitch+padding):m.Height;
            above=below<desired+6&&over>below;
        }
        Bar.Options=Options;
        Bar.Sync();
        double width=Bar.Width,height=Bar.Height;
        int cx=(int)Math.Ceiling(width*z-0.000001),cy=(int)Math.Ceiling(height*z-0.000001);
        if(Options.Steady&&!m.Expanded){
            // Limit blank space. The right edge stays put across modest shrinkage.
            if(keepWidth>cx && keepWidth-cx<=72*z && keepWidth<=maxWidth*z)cx=keepWidth;
            keepWidth=cx;
        }
        int gap=(int)Math.Round(5*z);
        int px=Fit(x-(int)Math.Round(4*z),screen.L,screen.R-cx);
        if(!fresh&&Options.Steady&&Math.Abs(lastX-px)<=3*z&&lastX>=screen.L&&lastX+cx<=screen.R)px=lastX;
        lastX=px;
        int py=above?y-gap-cy:bottom+gap;
        Bar.Width=cx/z;
        py=Fit(py,screen.T,screen.B-cy);
        SetWindowPos(hwnd,(IntPtr)(-1),px,py,cx,cy,0x0010|0x0200);
        Width=cx/z;Height=cy/z;
        if(!IsVisible)Show();
        SetWindowPos(hwnd,(IntPtr)(-1),px,py,cx,cy,0x0010|0x0200);
    }
    internal void Dismiss(){Bar.StopScroll();if(IsVisible)Hide();}
 }
 internal sealed class Controller:IDisposable {
    public readonly Engine R;
    public readonly Roll M;
    public Surface View;
    public Port Active;
    int x,y,bottom;
    long prefTick;
    public DateTime LastUse=DateTime.UtcNow;
    public Controller(bool gui,string testRoot=null) {
        R=new Engine(gui||testRoot!=null,testRoot);M=new Roll(R,new Skin(Path.Combine(R.Files.Build,"weasel.yaml")));
        M.Reset();
        if(gui){
            View=new Surface(M);View.Options=Prefs.Read();
            View.Bar.Changed+=Refresh;View.Bar.Pick+=ChooseByMouse;
        }
    }
    public void Dispose(){if(View!=null){View.Dismiss();View.Close();}R.Dispose();}
    public void Cancel(Port p){
        if(Active!=p)return;
        if(p!=null)p.Callback=null;Active=null;
        R.Clear();M.Reset();if(View!=null)View.Dismiss();
    }
    void Refresh(){
        if(View==null)return;
        if(R.Composing)View.ShowAt(x,y,bottom);else View.Dismiss();
    }
    string Result(Port p,string commit){
        Refresh();
        if(!R.Composing){p.Callback=null;Active=null;}
        // A composition and a committed prefix can coexist. Length is in UTF-16 code units.
        return R.Composing?"C"+commit.Length.ToString("X4")+R.PreeditCursor.ToString("X4")+commit+R.Preedit:"D"+commit;
    }
    internal void ChooseByMouse(int absolute){
        var p=Active;if(p==null||p.Callback==null||absolute<0||absolute>=R.List.Count)return;
        object cb=p.Callback;
        try{
            if(!R.Select(absolute)){Cancel(p);return;}
            M.Reset();
            string result=Result(p,R.LastCommit);
            object accepted=cb.GetType().InvokeMember("Accept",BindingFlags.InvokeMethod|BindingFlags.Public|BindingFlags.Instance,null,cb,new object[]{result});
            if(!(accepted is bool) || !(bool)accepted)Cancel(p);
        }catch{Cancel(p);}
    }
    public string Process(Port p,int k,int px,int py,int low,object feedback){
        LastUse=DateTime.UtcNow;
#if LAB
        if(k==351){ChooseByMouse(0);return "D";}
#endif
        if(k==350)return R.UserIsPrivate && R.Schema()=="rime_ice"?(px==140014?"D14":"D1"):"P";
        if(k==315){Cancel(p);return "D";}
        if(View!=null&&Active==p&&View.Bar.PopupOpen){
            View.Bar.ClosePopup();
            if(k==306)return Result(p,"");
        }
        if(View!=null&&Active==null&&DateTime.UtcNow.Ticks-prefTick>TimeSpan.TicksPerMillisecond*600){
            prefTick=DateTime.UtcNow.Ticks;
            View.Options=Prefs.Read();R.ReloadFavorites();
        }
        if(Active!=null && Active!=p)Cancel(Active);
        if(Active==null && feedback==null && View!=null)return "P";
        if(feedback!=null)p.Callback=feedback;
        Active=p;
        x=Math.Max(-50000,Math.Min(50000,px));y=Math.Max(-50000,Math.Min(50000,py));bottom=Math.Max(y,Math.Min(y+280,low));
        bool menu=M.Rows.Count>0;
        if(k==316||k==317){
            string text="";
            if(R.Composing){R.Send(0xff0d);text=R.LastCommit;}
            Cancel(p);
            return "D"+text;
        }
        if(k==306){
            if(M.Expanded)M.Close();else Cancel(p);
            return Result(p,"");
        }
        if(!M.Expanded && R.Composing && (k==303||k==304||k==312||k==313||k==318||k==319)){
            int nav=(k==303||k==318)?0xff51:(k==304||k==319)?0xff53:k==312?0xff50:0xff57;
            R.Send(nav,k>=318?1:0);M.Reset();
            return Result(p,R.LastCommit);
        }
        if(k==318||k==319)k-=15;
        // PageUp/PageDown keep their meanings. The physical minus/equals keys
        // have separate codes while composing, so an identifier can contain them.
        int literal=k==320?'-':k==321?'=':k;
        if(!M.Expanded&&M.Row==0&&R.Composing&&R.TryToken(literal)){
            M.Reset();return Result(p,"");
        }
        if(k==320||k==321)k=R.IsTerm?literal:(k==320?310:309);
        if(menu){
            int selected=-1;
            switch(k){
                case 301:M.Vertical(-1);break; case 302:M.Vertical(1);break;
                case 303:M.Horizontal(-1);break;case 304:M.Horizontal(1);break;
                case 305:selected=M.Active;break;
                case 309:M.Page(1);break;case 310:M.Page(-1);break;
                case 311:if(M.Expanded)M.Horizontal(1);else M.Open();break;
                case 312:M.Move(0,0,true);break;
                case 313:M.Move(M.Row,M.Rows[M.Row].Cells.Count-1,true);break;
                default:if(k>=49&&k<=55)selected=M.Number(k-48);else return Feed(p,k);break;
            }
            if(selected>=0){
                if(!R.Select(selected)){Cancel(p);return "P";}
                M.Reset();return Result(p,R.LastCommit);
            }
            return Result(p,"");
        }
        return Feed(p,k);
    }
    string Feed(Port p,int k){
        int key=k;
        switch(k){
            case 307:key=0xff08;break; case 308:key=0xff0d;break;
            case 314:key=0xffff;break; case 305:key=0x20;break;
            default: if(k<32||k>126){if(R.Composing)return Result(p,"");Cancel(p);return "P";}break;
        }
        bool consumed=R.Send(key); M.Reset();
        if(!consumed&&!R.Composing){Cancel(p);return "P";}
        return Result(p,R.LastCommit);
    }
 }
}
