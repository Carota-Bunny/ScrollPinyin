// Exercise the real Roll and Strip controls with invented test data. No IME activation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScrollLab {
    internal sealed class Choice {
        public readonly int Index;
        public readonly string Text;
        public readonly string Note="";
        public Choice(int index,string text){ Index=index;Text=text; }
    }
    internal sealed class Engine {
        readonly string[] words=("是 时 事 试 十 市 使 式 师 诗 史 室 实 食 " +
            "石 识 视 世 始 示 适 失 士 湿 拾 施 势 释 狮 柿 " +
            "饰 逝 驶 仕 势力 时代 世界 事情 时间 试验 实验 事实 " +
            "实施 实现 视频 适合 诗歌 设计 使用 石头 示范 食物").Split(' ');
        public readonly List<Choice> List=new List<Choice>();
        public int Limit=7;
        public bool Last {get{return List.Count==words.Length;}}
        public void Load(int needed){
            while(List.Count<needed&&!Last)List.Add(new Choice(List.Count,words[List.Count]));
        }
        public bool CanEdit(int n){return false;}
        public bool EditChoice(int n,bool forget){return false;}
        public bool Starred(int n){return false;}
    }
    internal static class Candidates {
        static void Check(bool ok,string message) {if(!ok)throw new Exception(message);}
        static void Capture(Strip view,string output){
            view.Measure(new Size(view.Width,view.Height));
            view.Arrange(new Rect(0,0,view.Width,view.Height));
            view.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(2*view.Width),(int)Math.Ceiling(2*view.Height),192,192,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(output))png.Save(file);
        }
        [STAThread] static void Main(string[] args) {
            var engine=new Engine();
            var model=new Roll(engine,new Skin(args[0]));
            model.Resize(630,5,2);
            var view=new Strip(model){Motion=false};
            view.Changed+=view.Sync;
            view.Sync();
            Check(model.Visible==1&&!model.Expanded,"initial row");
            view.Nudge(-120);
            Check(model.Visible==5&&model.Top==0&&model.Active==0&&!engine.Last,"expand without exhausting candidates");
            Capture(view,args[1]);
            for(int i=0;i<4;i++)view.Nudge(-30);
            Check(model.Top==1&&model.Active==model.Rows[1].First,"fractional wheel");
            model.Horizontal(1);view.Sync();
            int active=model.Active;
            Check(model.Number(2)==active,"numbers are row-relative");
            var cell=model.Rows[model.Row].Cells[1];
            int picked=-1;
            view.Pick+=i=>picked=i;
            view.ClickAt(new Point(cell.X+cell.Width/2,model.Pitch/2));
            Check(picked==active,"mouse selection");
            model.Close();model.Open();
            Check(model.Active==active&&model.Top==1,"restore bookmark");
            model.Resize(280,3,1.25);
            Check(model.Active==active&&model.Visible==3,"DPI and wrapping");
            model.ScrollTo(200);
            Check(model.AtEnd&&engine.Last,"end of candidates");
            model.ScrollTo(-5);
            Check(model.Top==0,"start of candidates");
            model.Reset();
            Check(!model.Expanded&&model.Active==0,"fresh composition");
            Check(Terms.Start("ph",'8')&&Terms.Display("ph8.3")=="pH 8.3","mixed text");
            Check(Terms.Display("CO2")=="CO₂"&&Terms.Display("H2O")=="H₂O","formulas");
            Check(!Terms.Start("ni",'1'),"pinyin selection");
            Console.WriteLine("OK: expand, scroll, selection, restore, DPI, edges, reset, mixed text");
        }
    }
}
