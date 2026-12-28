using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.ComponentModel;

class Manage:Form {
    Button main,verify,options,remove;
    Label status,description;
    bool busy;
    int state;
    string[] old=new string[0];
    public Manage(){
        Text="卷轴拼音  ·  安装与整理";Font=new Font("Microsoft YaHei UI",10);
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;ClientSize=new Size(608,387);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var logo=new PictureBox{Location=new Point(30,27),Size=new Size(55,55),SizeMode=PictureBoxSizeMode.Zoom};
        using(var stream=typeof(Manage).Assembly.GetManifestResourceStream("logo.png"))
        using(var img=Image.FromStream(stream))logo.Image=new Bitmap(img);
        Controls.Add(logo);
        Line("卷轴拼音",99,21,264,35).Font=new Font(Font.FontFamily,17,FontStyle.Bold);
        Line("管理器 1.4.1    /    输入组件 1.4.0",101,60,320,29).ForeColor=Color.FromArgb(90,93,100);
        options=ButtonFor("输入法设置",444,34,134,false);
        options.Click+=delegate{try{Home.Launch("--settings");}catch(Exception ex){MessageBox.Show(this,ex.Message);}};
        Controls.Add(new Panel{Left=30,Top=104,Width=548,Height=1,BackColor=Color.FromArgb(228,230,233)});
        description=Line("",28,120,552,56);
        Line("请先用 Win + 空格切到小狼毫，关闭旧设置窗口。\n保留小狼毫、用户词库、个人词频及中英文偏好。",28,180,551,56).ForeColor=Color.FromArgb(82,87,94);
        status=Line("",28,240,554,72);status.ForeColor=Color.FromArgb(49,69,87);
        remove=ButtonFor("卸载",30,320,98,false);
        remove.ForeColor=Color.FromArgb(143,64,59);
        verify=ButtonFor("检查连接",140,320,161,false);
        main=ButtonFor("",320,320,258,true);
        main.Click+=delegate{Run("setup");};
        verify.Click+=delegate{Run("verify");};
        remove.Click+=delegate{Run("remove");};
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(busy)e.Cancel=true;};
        RefreshState(true);
    }
    Label Line(string caption,int x,int y,int w,int h){
        var l=new Label{Text=caption,Left=x,Top=y,Width=w,Height=h,ForeColor=Color.FromArgb(29,32,39)};
        Controls.Add(l);return l;
    }
    Button ButtonFor(string text,int x,int y,int width,bool primary){
        var b=new Button{Text=text,Left=x,Top=y,Height=40,Width=width,FlatStyle=FlatStyle.Flat,
           BackColor=primary?Color.FromArgb(21,22,25):Color.FromArgb(240,241,243),
           ForeColor=primary?Color.White:Color.FromArgb(49,60,75),Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
    }
    void RefreshState(bool prompt){
        try{
            state=Package.State();old=Package.Leftovers();
            main.Text=state==2?(old.Length==0?"修复与更新设置":"更新设置并清理旧版"):state==1?"修复并整理":"安装卷轴拼音";
            verify.Text=state==2?"检查连接":"独立试用";
            options.Enabled=main.Enabled=verify.Enabled=remove.Enabled=!busy;
            remove.Visible=state!=0||Package.Exists||System.IO.File.Exists(Home.Exe);
            description.Text=state==2?"现用输入组件已通过文件和注册检查。\n"+(old.Length==0?"没有发现旧版系统组件。":"待整理的版本    "+String.Join("   /   ",old)):
              "安装包已包含 32 位和 64 位组件，无需安装旧版卷轴拼音。\n使用本机小狼毫 0.18.0 及已部署的词库。";
            if(prompt)status.Text=state==2?"保留当前输入法入口和目录。只清理校验通过的文件，\n其他文件或仍在使用的组件将保留。":"安装将请求 Windows 管理员确认。操作前可以独立试用。";
        }catch(Exception ex){state=-1;main.Enabled=remove.Enabled=verify.Enabled=false;options.Enabled=!busy;status.Text=ex.Message;}
    }
    async void Run(string op){
        if(busy||state<0)return;
        if(op=="remove"&&MessageBox.Show(this,"确认卸载卷轴拼音？将移除本机输入法注册和当前组件，不删除个人数据。请先切换到小狼毫。","卸载确认",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        busy=true;main.Enabled=remove.Enabled=verify.Enabled=options.Enabled=false;
        try{
            state=Package.State();
            if(op=="remove"){
                status.Text="正在卸载卷轴拼音…";
                bool was=state==2&&await Package.Sta<bool>(()=>Package.Enabled());
                if(was)await Package.RunSta(()=>Package.Layout(false));
                int rc;
                try{rc=await Task.Run(()=>Package.AskWindows("remove"));}
                catch{if(was&&Package.State()==2)Package.Layout(true);throw;}
                bool removed=Home.Remove();
                status.Text=rc==22||!removed?"已移除输入法注册。若文件仍被占用，请保存后注销重登，\n从外部安装包再卸载一次。":"卷轴拼音已卸载，个人词频和偏好已保留。";
                return;
            }
            if(op=="verify"&&state!=2){status.Text="正在独立试用…";await Task.Run(new Action(Package.Preview));status.Text="试用已结束。";return;}
            string extra="";
            if(op=="setup"){
                status.Text="正在自检、核对输入法入口和本机词库…";
                await Package.RunSta(Package.ValidatePackage);
                Home.CheckHome();
                if(state!=2){
                    status.Text="正在安装组件，请确认 Windows 权限提示。";
                    await Task.Run(()=>Package.AskWindows("install"));
                }
                if(!await Package.Sta<bool>(()=>Package.Enabled()))await Package.RunSta(Package.Enroll);
                extra=Home.Deploy();
            }
            status.Text="正在验证系统的 32 位和 64 位连接…";
            await Package.RunSta(Package.VerifyLink);
            if(Package.Pending){
                status.Text="旧候选服务仍在使用，未清理。请保存后注销 Windows 并重新登录，\n从开始菜单打开卷轴拼音设置，再点「安装与维护」继续整理。";return;
            }
            if(op=="verify"){status.Text="两种位数的输入组件均已连接当前候选服务。";return;}
            if(Package.Leftovers().Length!=0){
                status.Text="正在清理已核验的旧版文件及注册。请确认 Windows 权限提示。";
                await Task.Run(()=>Package.AskWindows("tidy"));
                await Package.RunSta(Package.VerifyLink);
            }
            var left=Package.Leftovers();
            status.Text=left.Length==0?"整理完成。已验证输入连接，现用组件和个人设置已保留。\n"+(extra==""?"可在开始菜单打开「卷轴拼音设置」。":extra):
              "已保留占用或无法确认的版本  "+String.Join("、",left)+"。\n保存后注销 Windows 并重新登录，再运行一次整理。";
        }catch(Exception ex){
            var err=ex as Win32Exception;
            status.Text=err!=null&&err.NativeErrorCode==1223?"已取消管理员操作。其余文件已保留。":ex.Message;
            MessageBox.Show(this,status.Text,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{busy=false;RefreshState(false);}
    }
    [STAThread] static int Main(string[] args){
        bool test=args.Length==1&&args[0]=="--check";
        try{
            if(test){
                Task.Run(new Action(Package.TestTextServices)).GetAwaiter().GetResult();
                Package.RunSta(Package.ValidatePackage).GetAwaiter().GetResult();
                Package.RunSta(Package.CheckExisting).GetAwaiter().GetResult();
                Console.WriteLine("Legacy: "+String.Join(",",Package.Leftovers()));Console.WriteLine("Maintenance preflight OK");return 0;
            }
            if(args.Length==1&&args[0].StartsWith("--machine-",StringComparison.Ordinal))return Package.Machine(args[0].Substring(10));
            if(args.Length==1&&args[0]=="--preview"){Package.Preview();return 0;}
            bool practice=args.Length==1&&args[0]=="--practice";
            bool settings=args.Length==1&&args[0]=="--settings";
            bool manager=args.Length==1&&args[0]=="--manage";
            if(args.Length!=0&&!practice&&!settings&&!manager)return 2;
            if(Package.Elevated)throw new InvalidOperationException("请普通双击打开更新器，需要管理员确认时 Windows 会单独提示。");
            if(settings||(args.Length==0&&Home.IsInstalledCopy)){
                var app=new System.Windows.Application();
                return app.Run(new ScrollLab.Dashboard());
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(practice?(Form)new IndicatorPractice():new Manage());return 0;
        }catch(Exception e){
            if(test)Console.WriteLine(e);
            else MessageBox.Show(e.Message,"卷轴拼音",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}

