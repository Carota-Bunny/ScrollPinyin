#if LAB
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Diagnostics;
namespace ScrollLab {
 internal static class Checks {
    static string Key(this Controller c,Port p,int k){return c.Process(p,k,40,40,60,null);}
    static string Type(Controller c,Port p,string raw){
        c.Key(p,315);
        string result="";
        foreach(char ch in raw){
            int k=ch=='-'&&c.R.Composing?320:ch=='='&&c.R.Composing?321:ch;
            string x=c.Key(p,k);
            if(x=="P")result+=ch;
            else if(x[0]=='D')result+=x.Substring(1);
            else result+=x.Substring(9,Convert.ToInt32(x.Substring(1,4),16));
        }
        return result;
    }
    public static int Learning(string tag){
        if(!System.Text.RegularExpressions.Regex.IsMatch(tag,@"^[a-f0-9]{32}$"))return 9;
        string root=Path.Combine(Path.GetTempPath(),"ScrollTest-"+tag);
        var app=new Application();
        bool prior=Directory.Exists(Path.Combine(root,"UserData"));
        var timer=Stopwatch.StartNew();
        using(var c=new Controller(false,root)){
            if(!c.R.Files.Persistent||!c.R.UserIsPrivate)return 17;
            long init=timer.ElapsedMilliseconds;
            bool locked=false;
            try{using(var d=new Profile(true,root)){} }catch(IOException){locked=true;}
            if(!locked)return 18;
            var p=new Port();Type(c,p,"shiyan");
            int before=c.R.List.FindIndex(x=>x.Text=="试验");
            if(before<0||before>6)return 19;
            for(int i=0;i<4;i++){
                int index=c.R.List.FindIndex(x=>x.Text=="试验");
                if(index<0||c.Key(p,49+index)!="D试验")return 20;
                Type(c,p,"shiyan");
            }
            int after=c.R.List.FindIndex(x=>x.Text=="试验");
            Console.WriteLine("Learning {0}, rank {1} -> {2}, lock OK, init {3} ms",prior?"reopen":"new",before+1,after+1,init);
            if(after!=0||(prior&&before!=0))return 21;
        }
        return 0;
    }
    static void Need(bool result,string name){if(!result)throw new InvalidOperationException(name);}
    static void Pump(int ms){
        var f=new System.Windows.Threading.DispatcherFrame();
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate{timer.Stop();f.Continue=false;};timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(f);
    }
    static void Motion(Controller c,Port p) {
        var m=c.M;var view=new Strip(m);
        view.Changed+=view.Sync;
        int clicked=-1;view.Pick+=i=>clicked=i;
        Type(c,p,"yi");view.Sync();view.Nudge(-120);
        Need(m.Expanded&&m.Top==0&&m.Active==0&&m.Visible==5,"wheel skipped first row");
        view.Nudge(-30);
        if(SystemParameters.ClientAreaAnimation)Need(Math.Abs(view.Position-.25)<.001,"quarter wheel");
        var cell=m.Rows[1].Cells[1];
        var pt=new Point(cell.X+cell.Width/2,m.S.MarginY-m.S.PadY-2+(1.5-view.Position)*m.Pitch);
        view.ClickAt(pt);Need(clicked==cell.Word.Index,"fractional click");
        view.Sync();view.Nudge(-120);Pump(270);
        Need(m.Top==1&&m.Active==m.Rows[1].First&&Math.Abs(view.Position-1)<.05,"detent / settle");
        view.Nudge(-120);view.Nudge(-120);Pump(300);
        Need(m.Top==3&&m.Active==m.Rows[3].First,"under scroll");
        c.Key(p,304);view.Sync();int active=m.Active,top=m.Top;
        c.Key(p,306);view.Sync();Need(!m.Expanded&&m.Active==0,"fold");
        c.Key(p,311);view.Sync();Need(m.Active==active&&m.Top==top,"lost bookmark");
        string chosen=c.R.List[active].Text;
        Need(c.Key(p,305)=="D"+chosen,"space mismatch");view.Sync();
        Type(c,p,"yi");c.Key(p,311);view.Sync();Need(m.Active==0,"stale bookmark");
        for(int i=0;i<7;i++){view.Nudge(-24);Pump(12);}
        Pump(480);Need(Math.Abs(view.Position-m.Top)<.01&&m.Top>=1,"glide and snap");
        view.Nudge(600);Pump(450);Need(view.Position==0&&m.Top==0,"edge settle");
        view.Nudge(-120);c.Key(p,315);view.Sync();Pump(140);
        Need(!c.R.Composing&&m.Top==0&&view.Position==0,"old timer");
        Console.WriteLine("Scroll OK: open, precision, click, detents, fold, selection, inertia, boundary, cancel");
    }
    public static int TermsTest(){
        var app=new Application();
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        using(var c=new Controller(false)){
            var p=new Port();
            string[] pairs={"pH8.3|pH 8.3","ph8.3|pH 8.3","pH=8.3|pH = 8.3","Gaussian16|Gaussian 16",
              "gaussian16|Gaussian 16","PBE0|PBE0","DFT-D3|DFT-D3","CP2K|CP2K",
              "CO2|CO₂","H2O|H₂O","D2O|D₂O","FT-IR|FT-IR","ni1|你","nihao1|你好","nihao|你好"};
            foreach(var item in pairs){
                string[] bits=item.Split('|');
                string committed=Type(c,p,bits[0]);
                if(c.R.Composing)committed+=c.Key(p,305).Substring(1);
                Need(committed==bits[1],bits[0]+" gave "+committed);
            }
            Type(c,p,"Gaussian16");Need(c.Key(p,308)=="DGaussian16","raw");
            Type(c,p,"CO2");Need(c.Key(p,316)=="DCO2","Shift raw");
            Type(c,p,"pH8.3");c.Key(p,307);c.Key(p,'5');Need(c.Key(p,305)=="DpH 8.5","edit");
            Type(c,p,"FT-IR");c.Key(p,306);Need(!c.R.Composing,"cancel");
            Type(c,p,"shi");var second=c.R.List[1].Text;Need(c.Key(p,'2')=="D"+second,"pinyin 2");
            Console.WriteLine("Mixed input: "+pairs.Length+" cases plus raw/edit/cancel/selection OK");
            Type(c,p,"shiyan");
            int alt=c.R.List.FindIndex(x=>x.Text=="试验");
            Need(alt>=0,"alternative");
            if(alt==0)alt=1;
            string desired=c.R.List[alt].Text;
            int native=c.R.List[alt].Native;
            var bar=new Strip(c.M);bar.Sync();
            var cell=c.M.Rows[0].Cells[alt];
            bar.OpenPopup(new Point(cell.X+4,c.M.Pitch/2));Need(bar.PopupOpen,"right-click");
            bar.ActionAt(new Point(16,c.M.Pitch/2));
            Need(c.R.List[0].Text==desired&&c.R.List[0].Native==native&&c.R.Starred(0),"favorite order");
            Need(c.Key(p,49)=="D"+desired,"favorite native commit");
            Type(c,p,"shiyan");
            Need(c.R.Starred(0)&&c.R.EditChoice(0,false)&&!c.R.Starred(0),"favorite removal");
            c.M.Reset();bar.Sync();
            bar.OpenPopup(new Point(c.M.Rows[0].Cells[0].X+3,c.M.Pitch/2));
            bar.ActionAt(new Point((bar.Width-28)*.75,c.M.Pitch/2));
            Need(bar.PopupOpen,"forget confirmation");bar.ClosePopup();
            int n=c.R.List.FindIndex(x=>x.Text==desired);
            bool removed=c.R.EditChoice(n,true);
            Console.WriteLine("Pin, selection, unpin and confirmation OK, Rime delete result "+removed);
            Type(c,p,"yi");c.M.Resize(870,7,1.25);c.M.Open();Need(c.M.Visible==7,"7-row display");
            c.M.Resize(460,3,1.5);Need(c.M.Visible==3,"3-row display");
            c.M.Resize(760,5,1);bar.Options.Glide=false;bar.Sync();bar.Nudge(-120);Need(bar.Position==c.M.Top,"instant");
            int pos=c.M.Top;for(int j=0;j<4;j++)bar.Nudge(-30);
            Need(c.M.Top==pos+1&&bar.Position==c.M.Top,"precision with animations disabled");
            bar.Nudge(120);Need(c.M.Top==pos,"wheel reversal");
            c.Key(p,315);
            Motion(c,p);
        }
        return 0;
    }
 }
}
#endif
