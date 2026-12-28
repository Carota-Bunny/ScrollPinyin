using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace ScrollLab {
    // Private simulator. Only the focused sample field sends its own events to the controller.
    internal sealed class Preview : Window {
        readonly Controller controller;
        readonly Port port=new Port();
        readonly TextBox line;
        readonly Strip strip;
        readonly Button mode;
        string confirmed="";
        bool english,solo;
        Key shift;
        int pressed;
        public Preview(Controller c){
            controller=c;
            Title="卷轴拼音   ·   本地试用";Width=880;Height=610;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            ResizeMode=ResizeMode.CanMinimize;Background=Brushes.White;
            UseLayoutRounding=true;FontFamily=new FontFamily("Microsoft YaHei UI");
            var body=new StackPanel{Margin=new Thickness(32,25,32,18)};
            Content=body;
            var head=new DockPanel();
            var logo=new Image{Width=46,Height=46};
            using(var stream=typeof(Preview).Assembly.GetManifestResourceStream("logo.png"))
                logo.Source=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            head.Children.Add(logo);
            var captions=new StackPanel{Margin=new Thickness(14,0,0,0)};
            captions.Children.Add(Note("卷轴拼音    /    1.4",22,true));
            captions.Children.Add(Note("独立试用窗口    ·    关闭后丢弃本次学习记录，系统输入法保持不变",13,false));
            head.Children.Add(captions);body.Children.Add(head);
            var examples=new WrapPanel{Margin=new Thickness(0,22,0,18)};
            body.Children.Add(examples);
            foreach(string code in new[]{"yi","pH8.3","Gaussian16","H2O","CO2","FT-IR"}){
                string chosen=code;
                examples.Children.Add(Btn(code,delegate{Reset();foreach(char ch in chosen)TextKey(ch);}));
            }
            var editor=new DockPanel{LastChildFill=true};
            mode=Btn("中",delegate{Toggle();line.Focus();});
            var clear=Btn("清空",delegate{Reset();});
            DockPanel.SetDock(clear,Dock.Right);DockPanel.SetDock(mode,Dock.Right);
            editor.Children.Add(clear);editor.Children.Add(mode);
            line=new TextBox{FontSize=20,Height=48,Padding=new Thickness(12,4,10,4),VerticalContentAlignment=VerticalAlignment.Center,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,BorderBrush=Brushes.Silver,
                Margin=new Thickness(0,0,12,0),IsUndoEnabled=false,IsReadOnly=false,ContextMenu=null,AllowDrop=false};
            InputMethod.SetIsInputMethodEnabled(line,false);
            line.PreviewTextInput+=delegate(object sender,TextCompositionEventArgs e){
                e.Handled=true;solo=false;
                foreach(char ch in e.Text)if(ch>=32&&ch<127)TextKey(ch);
            };
            line.PreviewKeyDown+=Down;line.PreviewKeyUp+=Up;
            line.LostKeyboardFocus+=delegate{solo=false;};
            line.TextChanged+=delegate{if(!updating)ShowLine();};
            line.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){line.Focus();e.Handled=true;};
            editor.Children.Add(line);body.Children.Add(editor);
            var tip=Note("点击上方示例或直接输入。用 ↓ 或滚轮展开，Esc 收起，空格选词，回车保留原文。",14,false);
            tip.Margin=new Thickness(0,12,0,18);body.Children.Add(tip);
            controller.M.Resize(790,5,1);
            strip=new Strip(controller.M){Options=Prefs.Read(),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
            strip.Changed+=strip.Sync;
            strip.Pick+=delegate(int index){
                if(!controller.R.Select(index))return;
                confirmed+=controller.R.LastCommit;controller.M.Reset();ShowLine();line.Focus();
            };
            body.Children.Add(strip);
            Loaded+=delegate{
                var matrix=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
                controller.M.Resize(790,Math.Min(5,strip.Options.Rows),matrix.M11);Reset();TextKey('y');TextKey('i');
            };
            Closed+=delegate{strip.StopScroll();};
        }
#if LAB
        public void TestView(string path){
            TextKey('y');TextKey('i');strip.Nudge(-120);
            var body=(FrameworkElement)Content;
            body.Measure(new Size(860,560));body.Arrange(new Rect(0,0,860,560));body.UpdateLayout();
            var bmp=new RenderTargetBitmap(860,560,96,96,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();using(var dc=dv.RenderOpen()){dc.DrawRectangle(Brushes.White,null,new Rect(0,0,860,560));}
            bmp.Render(dv);bmp.Render(body);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var dst=File.Create(path))png.Save(dst);
            if(strip.ActualHeight+strip.TranslatePoint(new Point(0,0),body).Y>body.ActualHeight)
                throw new InvalidOperationException("Trial area too short");
            Close();
        }
#endif
        static TextBlock Note(string s,double pt,bool bold){
            return new TextBlock{Text=s,FontSize=pt,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=bold?Brushes.Black:Brushes.DimGray};
        }
        static Button Btn(string text,Action a) {
            var b=new Button{Content=text,Focusable=false,FontSize=14,Cursor=Cursors.Hand,Height=36,Padding=new Thickness(12,0,12,0),
                BorderThickness=new Thickness(0),Margin=new Thickness(0,0,8,0),Background=new SolidColorBrush(Color.FromRgb(241,242,244))};
            b.Click+=delegate{a();};return b;
        }
        bool updating;
        void ShowLine(){
            updating=true;
            try{
                if(confirmed.Length>2048)confirmed=confirmed.Substring(confirmed.Length-1536);
                line.Text=confirmed+controller.R.Preedit;
                line.CaretIndex=confirmed.Length+controller.R.PreeditCursor;
                line.ScrollToEnd();mode.Content=english?"英":"中";
                strip.Sync();strip.Visibility=controller.M.Rows.Count>0?Visibility.Visible:Visibility.Hidden;
            }finally{updating=false;}
        }
        void Reset(){controller.Cancel(port);confirmed="";english=solo=false;ShowLine();line.Focus();}
        void Process(int k,char original){
            string s=controller.Process(port,k,0,0,0,null);
            if(s=="P"){if(original!='\0')confirmed+=original;}
            else if(s[0]=='D')confirmed+=s.Substring(1);
            else if(s[0]=='C')confirmed+=s.Substring(9,Convert.ToInt32(s.Substring(1,4),16));
            ShowLine();
        }
        void TextKey(char ch){
            if(english||(!controller.R.Composing&&Char.IsDigit(ch))){confirmed+=ch;ShowLine();return;}
            int k=controller.R.Composing&&ch=='-'?320:controller.R.Composing&&ch=='='?321:ch==' '?305:ch;
            Process(k,ch);
        }
        void Toggle(){if(controller.R.Composing)Process(316,'\0');english=!english;ShowLine();}
        void Up(object sender,KeyEventArgs e){
            if(e.Key!=Key.LeftShift&&e.Key!=Key.RightShift)return;
            bool tap=solo&&shift==e.Key&&unchecked(Environment.TickCount-pressed)<900;solo=false;
            if(tap)Toggle();
        }
        void Down(object sender,KeyEventArgs e){
            if(strip.PopupOpen){strip.ClosePopup();if(e.Key==Key.Escape){e.Handled=true;return;}}
            if(e.Key==Key.LeftShift||e.Key==Key.RightShift){
                bool was=solo;solo=!was&&!e.IsRepeat&&(Keyboard.Modifiers&~ModifierKeys.Shift)==0;
                shift=e.Key;pressed=Environment.TickCount;return;
            }
            solo=false;
            if((Keyboard.Modifiers&~ModifierKeys.Shift)!=0)return;
            int k=0;
            switch(e.Key){
                case Key.Back:k=307;break;case Key.Return:k=308;break;case Key.Delete:k=314;break;
                case Key.Left:k=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?318:303;break;
                case Key.Right:k=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?319:304;break;
                case Key.Down:k=302;break;case Key.Up:k=301;break;case Key.Space:k=305;break;
                case Key.Home:k=312;break;case Key.End:k=313;break;case Key.Escape:k=306;break;
                case Key.PageUp:k=310;break;case Key.PageDown:k=309;break;case Key.Tab:k=311;break;
            }
            if(k==0)return;e.Handled=true;
            if(controller.R.Composing)Process(k,'\0');
            else{
                if(k==307&&confirmed.Length>0){
                    int count=confirmed.Length>=2&&Char.IsSurrogatePair(confirmed,confirmed.Length-2)?2:1;
                    confirmed=confirmed.Substring(0,confirmed.Length-count);
                }
                if(k==305)confirmed+=" ";ShowLine();
            }
        }
    }
}
