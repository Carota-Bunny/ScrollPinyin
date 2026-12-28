using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Input;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace ScrollLab {
internal sealed class Dashboard : Window {
    static Brush Hex(string s){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+s));b.Freeze();return b;}
    static readonly Brush black=Hex("1A1B1D"), gray=Hex("63666E"), line=Hex("E9E9EC"), soft=Hex("F2F3F5"), white=Brushes.White;
    readonly StackPanel body=new StackPanel();
    readonly StackPanel nav=new StackPanel();
    readonly TextBlock info=Text("更改自动保存",12,gray);
    readonly Prefs opts=Prefs.Read();
    readonly string[] tabs={"卷轴与候选","语言记忆","置顶词","安装与维护"};
    readonly string[] symbols={"\uE8FD","\uE774","\uE718","\uE713"};
    int current;
    static readonly ControlTemplate template=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
          <Grid><Border CornerRadius='7' Background='{TemplateBinding Background}'/>
          <Border x:Name='Shade' CornerRadius='7' Background='#15000000' Opacity='0'/>
          <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Grid>
          <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Shade' Property='Opacity' Value='0.6'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='Shade' Property='Opacity' Value='1'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static TextBlock Text(string s,double size=14,Brush ink=null,bool bold=false){
        return new TextBlock{Text=s,FontSize=size,Foreground=ink??black,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    }
    static Button Btn(string title,Action fn,bool dark=false,double width=0,double height=34){
        var b=new Button{Content=title,Template=template,Background=dark?black:soft,Foreground=dark?white:black,Cursor=Cursors.Hand,FontSize=13,
          Padding=new Thickness(13,0,13,0),Height=height,VerticalContentAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        if(width>0)b.Width=width;
        b.Click+=delegate{try{fn();}catch(Exception ex){MessageBox.Show(Window.GetWindow(b),ex.Message,"卷轴拼音",MessageBoxButton.OK,MessageBoxImage.Information);}};
        return b;
    }
    static Border Box(UIElement child,Brush background,int pad=0,int radius=12){
        return new Border{CornerRadius=new CornerRadius(radius),Padding=new Thickness(pad),Background=background,Child=child};
    }
    static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    static DockPanel Ends(UIElement left,UIElement right,int h){
        var d=new DockPanel{Height=h,LastChildFill=true};
        DockPanel.SetDock(right,Dock.Right);d.Children.Add(right);d.Children.Add(left);return d;
    }
    static Border Rule(){return new Border{Height=1,Background=line,VerticalAlignment=VerticalAlignment.Center};}
    static StackPanel Pair(string title,string desc){
        var pair=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        pair.Children.Add(Text(title,14,black,true));
        if(desc!=""){var caption=Text(desc,12,gray);caption.Margin=new Thickness(0,4,0,0);pair.Children.Add(caption);}
        return pair;
    }
    static UIElement Switch(bool state,Action<bool> fn,string title){
        var b=Btn("",delegate{state=!state;fn(state);},false,46,30);
        b.Padding=new Thickness(0);b.Background=Brushes.Transparent;
        var dot=new Border{Width=18,Height=18,CornerRadius=new CornerRadius(9),Background=white,Margin=new Thickness(3,0,3,0)};
        var rail=Box(dot,soft,0,12);rail.Width=43;rail.Height=24;b.Content=rail;
        Action draw=delegate{
            dot.HorizontalAlignment=state?HorizontalAlignment.Right:HorizontalAlignment.Left;
            rail.Background=state?black:Hex("C6C8CE");
            System.Windows.Automation.AutomationProperties.SetName(b,title+(state?"，已开启":"，已关闭"));};
        draw();b.Click+=delegate{draw();};return b;
    }
    static UIElement Segments(string[] names,int selected,Action<int> set,int total){
        var r=Row();int n=names.Length;var buttons=new List<Button>();
        Action render=delegate{for(int j=0;j<n;j++){
            buttons[j].Foreground=j==selected?white:gray;buttons[j].Background=j==selected?black:Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(buttons[j],names[j]+(j==selected?"，已选":""));
        }};
        for(int j=0;j<n;j++){
            int i=j;
            var b=Btn(names[j],delegate{selected=i;set(i);render();},false,(total-6)*1.0/n,31);
            b.Padding=new Thickness(2,0,2,0);buttons.Add(b);r.Children.Add(b);
        }
        render();var holder=Box(r,soft,3,10);holder.VerticalAlignment=VerticalAlignment.Center;return holder;
    }
    public Dashboard(){
        Title="卷轴拼音设置";Width=836;Height=578;Background=white;FontFamily=new FontFamily("Microsoft YaHei UI");
        WindowStartupLocation=WindowStartupLocation.CenterScreen;ResizeMode=ResizeMode.CanMinimize;
        UseLayoutRounding=true;SnapsToDevicePixels=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var root=new DockPanel{Width=820,Height=539,Background=white};
        var sides=new DockPanel{Width=197,Background=Hex("F6F6F7")};DockPanel.SetDock(sides,Dock.Left);
        var brand=Row();brand.Margin=new Thickness(22,27,0,37);
        var logo=new Image{Height=43,Width=43};
        using(var s=typeof(Dashboard).Assembly.GetManifestResourceStream("logo.png")){
            Icon=BitmapFrame.Create(s,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);logo.Source=Icon;
        }
        brand.Children.Add(logo);
        var name=new StackPanel{Margin=new Thickness(12,0,0,0)};
        name.Children.Add(Text("卷轴拼音",17,black,true));name.Children.Add(Text("1.4.1",12,gray));
        brand.Children.Add(name);DockPanel.SetDock(brand,Dock.Top);sides.Children.Add(brand);
        var leftBottom=new StackPanel{Margin=new Thickness(18,0,18,20)};
        var tryIt=Btn("独立试用  ↗",delegate{Home.Launch("--preview");},false,161,37);
        tryIt.Background=white;
        leftBottom.Children.Add(tryIt);
        DockPanel.SetDock(leftBottom,Dock.Bottom);sides.Children.Add(leftBottom);
        nav.Margin=new Thickness(13,0,13,0);sides.Children.Add(nav);root.Children.Add(sides);
        var right=new DockPanel{Margin=new Thickness(33,25,33,18)};
        var reset=Btn("恢复默认设置",Defaults,false,110,31);reset.Foreground=gray;reset.Background=Brushes.Transparent;
        var foot=Ends(info,reset,33);DockPanel.SetDock(foot,Dock.Bottom);right.Children.Add(foot);
        right.Children.Add(body);root.Children.Add(right);
        var v=new Viewbox{Child=root,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
        Content=v;Width=Math.Min(Width,SystemParameters.WorkArea.Width-4);Height=Math.Min(Height,SystemParameters.WorkArea.Height-6);
        Navigate(0);
    }
    void Defaults(){
        if(MessageBox.Show(this,"恢复默认卷轴手感和语言策略？已记住的应用和置顶词都会保留。","卷轴拼音",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        opts.Memory=1;opts.Rows=5;opts.Speed=1;opts.Glide=opts.Steady=opts.Hover=true;Save();Navigate(current);
    }
    void Save(){
        opts.Save();info.Text=current==1?"已保存，切回应用后生效":"已保存，下次输入时生效";
    }
    internal void Navigate(int index){
        current=index;body.Children.Clear();nav.Children.Clear();
        for(int j=0;j<tabs.Length;j++){
            int i=j;var b=Btn("",delegate{Navigate(i);},i==index,171,42);
            if(i!=index)b.Background=Brushes.Transparent;
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Margin=new Thickness(0,0,0,6);var r=Row();
            var symbol=Text(symbols[i],16,i==index?white:gray);symbol.FontFamily=new FontFamily("Segoe MDL2 Assets");symbol.Width=30;
            r.Children.Add(symbol);r.Children.Add(Text(tabs[i],14,i==index?white:black,i==index));b.Content=r;
            System.Windows.Automation.AutomationProperties.SetName(b,tabs[i]);nav.Children.Add(b);
        }
        body.Children.Add(Text(tabs[index],23,black,true));
        string[] help={"保留小狼毫的主题与字号，调整展开和选词手感。","按应用保存中英文状态，只记录程序名和手动切换的模式。",
          "在候选词上单击右键即可置顶。每组拼音保留一个首选词。","检查连接、修复输入组件或清理旧版文件。"};
        var note=Text(help[index],13,gray);note.Margin=new Thickness(0,6,0,18);body.Children.Add(note);
        if(index==0)ScrollPage();else if(index==1)Languages();else if(index==2)Pins();else Maintenance();
    }
    void Item(string label,string hint,UIElement widget,int h=68){
        body.Children.Add(Ends(Pair(label,hint),widget,h));body.Children.Add(Rule());
    }
    void ScrollPage(){
        Item("展开行数","空间不足时自动减少",Segments(new[]{"3","4","5","6","7"},opts.Rows-3,i=>{opts.Rows=i+3;Save();},208));
        Item("滚动速度","调节滚轮手感和触控板移动距离",Segments(new[]{"舒缓","标准","快速"},opts.Speed,i=>{opts.Speed=i;Save();},208));
        Item("惯性与回弹","跟随系统动画设置，关闭后直接按行停靠",Switch(opts.Glide,x=>{opts.Glide=x;Save();},"惯性与回弹"));
        Item("悬停高亮","指针移过时轻微提亮，空格仍选中蓝色候选",Switch(opts.Hover,x=>{opts.Hover=x;Save();},"悬停高亮"));
        Item("稳定候选框","减少短距离宽度变化和屏幕边缘跳动",Switch(opts.Steady,x=>{opts.Steady=x;Save();},"稳定候选框"));
        var tip=Text("Tab 展开     ·     Esc 收起     ·     右键可置顶或忘记学习记录",12,gray);
        tip.Margin=new Thickness(0,16,0,0);body.Children.Add(tip);
    }
    static Dictionary<string,string> Records(string key){
        var list=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using(var k=Registry.CurrentUser.OpenSubKey(Prefs.Base+key)){
            if(k!=null)foreach(string name in k.GetValueNames()){
                object value=k.GetValue(name);
                if(key=="Pins"&&value is string)list[name]=(string)value;
                if(key=="Modes"&&value is int&&((int)value==0||(int)value==1))list[name]=(int)value==1?"英文":"中文";
            }
        }
        return list;
    }
    static Dictionary<string,string> Weasel(){
        var list=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Rime\build\weasel.yaml");
        string name=null;bool read=false;
        foreach(string row in File.ReadLines(path)){
            if(row.TrimEnd()=="app_options:"){read=true;continue;}
            if(!read||row.Trim()==""||row.StartsWith("#"))continue;
            if(row[0]!=' ')break;
            var app=Regex.Match(row,"^  [\"']?([^ ]+?\\.exe)[\"']?:\\s*$",RegexOptions.IgnoreCase);
            if(row.StartsWith("  ")&&!row.StartsWith("   "))name=app.Success?app.Groups[1].Value:null;
            if(name!=null&&(row.TrimEnd()=="    ascii_mode: true"||row.TrimEnd()=="    ascii_mode: false"))
                list[name]=row.TrimEnd().EndsWith("true")?"英文":"中文";
        }
        return list;
    }
    void Forget(string key,string word){
        using(var k=Registry.CurrentUser.OpenSubKey(Prefs.Base+key,true))if(k!=null)k.DeleteValue(word,false);
        Save();Navigate(current);
    }
    static UIElement Scroller(StackPanel panel,int height){
        return new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=height,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
    void Languages(){
        string[] note={"仅使用小狼毫的规则，未指定的应用启动时使用中文。","小狼毫指定的应用按原设置启动，其他应用记住上次选择。","手动切换过的应用使用上次选择，首次启动仍沿用小狼毫。"};
        body.Children.Add(Segments(new[]{"关闭记忆","小狼毫优先","全部记忆"},opts.Memory,i=>{opts.Memory=i;Save();Navigate(1);},557));
        var desc=Text(note[opts.Memory],13,gray);desc.Margin=new Thickness(0,10,0,12);body.Children.Add(desc);
        Dictionary<string,string> rules;
        try{rules=Weasel();}catch{rules=new Dictionary<string,string>();}
        var memory=Records("Modes");
        var panel=new StackPanel();
        var head=Text("小狼毫规则  "+rules.Count+"      ·      本机记忆  "+memory.Count,13,black,true);
        body.Children.Add(Ends(head,Btn("刷新",delegate{Save();Navigate(1);},false,63,28),39));
        body.Children.Add(Rule());
        foreach(string entry in rules.Keys.Union(memory.Keys,StringComparer.OrdinalIgnoreCase).OrderByDescending(k=>memory.ContainsKey(k)).ThenBy(k=>k)){
            string id=entry;bool saved=memory.ContainsKey(id),given=rules.ContainsKey(id);
            bool use=saved&&(opts.Memory==2||opts.Memory==1&&!given);
            var r=Row();var mode=Text(use?memory[id]:given?rules[id]:"中文",13,black,true);mode.Width=57;
            string origin=use?"上次选择":given?"小狼毫":"默认";
            var title=Text(id,13);title.Width=212;title.TextTrimming=TextTrimming.CharacterEllipsis;
            r.Children.Add(title);r.Children.Add(mode);r.Children.Add(Text(origin,12,gray));
            if(saved)panel.Children.Add(Ends(r,Btn("清除此条",delegate{Forget("Modes",id);},false,91,29),39));
            else{r.Height=39;panel.Children.Add(r);}
            panel.Children.Add(Rule());
        }
        if(!rules.Any()&&!memory.Any())panel.Children.Add(Text("尚无可显示的应用规则。",13,gray));
        body.Children.Add(Scroller(panel,267));
    }
    void Pins(){
        var pins=Records("Pins");var panel=new StackPanel();
        if(pins.Count==0){
            var b=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
            b.Children.Add(Text("还没有置顶的词",17,black,true));
            var desc=Text("试试输入 shiyan，右键点选「试验」，再选「置顶」。",13,gray);
            desc.Margin=new Thickness(0,9,0,0);b.Children.Add(desc);
            var card=Box(b,Hex("F6F6F7"),32);card.Margin=new Thickness(0,44,0,0);panel.Children.Add(card);
        }
        foreach(var pair in pins.OrderBy(p=>p.Key)){
            string name=pair.Key;var v=Pair(pair.Value,name);
            v.MaxWidth=400;v.HorizontalAlignment=HorizontalAlignment.Left;
            panel.Children.Add(Ends(v,Btn("取消置顶",delegate{Forget("Pins",name);},false,94,32),58));panel.Children.Add(Rule());
        }
        body.Children.Add(Scroller(panel,337));
        body.Children.Add(Text("取消置顶会恢复原有排序。右键「忘记」仅针对个人学习记录。",12,gray));
    }
    void Maintenance(){
        string status;
        try{int s=Package.State();status=s==2?"输入组件 1.4.0":s==0?"尚未安装":"需要修复";}
        catch{status="需要检查当前安装";}
        Item(status,"安装、修复、清理旧版或卸载",Btn("安装与维护",delegate{Home.Launch("--manage");},true,120),77);
        Item("真实试打","切换到卷轴拼音，查看本窗口加载的版本",Btn("打开试打",delegate{Home.Launch("--practice");},false,120),77);
        var open=Btn("打开目录",delegate{System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+Home.Folder+"\"");},false,120);
        open.IsEnabled=Directory.Exists(Home.Folder);
        Item("应用目录",Home.Folder,open,77);
        var help=new TextBlock{FontSize=12,LineHeight=22,TextWrapping=TextWrapping.Wrap,Foreground=gray,Margin=new Thickness(0,19,0,0),
            Text="Windows 输入组件保存在 Program Files。卷轴拼音依赖小狼毫内核，请保留 weasel-0.18.0 及原词库。个人词频单独保存在本机，整理及卸载均会保留。"};
        body.Children.Add(help);
    }
}
}
