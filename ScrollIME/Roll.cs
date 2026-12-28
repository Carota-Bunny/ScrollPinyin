using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Globalization;
using System.Text.RegularExpressions;
using System.IO;

namespace ScrollLab {
    // Read only the known scalar style keys from the already compiled theme.
    internal sealed class Skin {
        public double Font,Label,Note,PadX,PadY,MarginX,MarginY,Gap,Radius,Rounding,Space;
        public Brush Ink,Paper,Blue,Muted,Gray,White,Light,LightLabel;
        public string Family,SmallFamily,NoteFamily;
        readonly string style,colors;
        static string Block(string input,string key,int indent){
            var lines=input.Split('\n');string lead=new string(' ',indent);int pos=Array.FindIndex(lines,x=>x.TrimEnd()==lead+key+":");
            if(pos<0)return "";
            return string.Join("\n",lines.Skip(pos+1).TakeWhile(x=>x.StartsWith(lead+"  ")||x.Trim().Length==0));
        }
        static string Value(string s,string name,string fallback){
            var m=Regex.Match(s,@"(?m)^ +"+Regex.Escape(name)+@": +([^\r\n]+)");
            return m.Success ? m.Groups[1].Value.Trim().Trim('"') : fallback;
        }
        double Number(string key,double fallback,double min=0,double max=64){
            double n;
            if(!double.TryParse(Value(style,key,""),NumberStyles.Number,CultureInfo.InvariantCulture,out n))return fallback;
            return Math.Max(min,Math.Min(max,n));
        }
        static public SolidColorBrush BrushOf(string hex){
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        Brush ColorOf(string key,string fallback){
            string hex=Value(colors,key,"0x"+fallback);
            if(!Regex.IsMatch(hex,@"^0x[A-Fa-f0-9]{1,6}$"))return BrushOf("#"+fallback);
            return BrushOf("#"+hex.Substring(2).PadLeft(6,'0'));
        }
        public Skin(string path) {
            var yaml=File.ReadAllText(path);
            style=Block(yaml,"style",0);colors=Block(yaml,"macOS",2);
            Font=Number("font_point",15,10,25)*4/3;Label=Number("label_font_point",12,8,20)*4/3;Note=Number("comment_font_point",14,8,21)*4/3;
            PadX=Number("hilite_padding_x",10);PadY=Number("hilite_padding_y",6);
            MarginX=Number("margin_x",12);MarginY=Number("margin_y",8);Gap=Number("candidate_spacing",22);
            Radius=Number("corner_radius",10);Rounding=Number("round_corner",12);Space=Number("hilite_spacing",6);
            Ink=ColorOf("candidate_text_color","1D1D1F");Paper=ColorOf("back_color","F7F7F8");
            Blue=ColorOf("hilited_candidate_back_color","007AFF");Muted=ColorOf("comment_text_color","6E7781");
            Gray=ColorOf("label_color","8E8E93");White=ColorOf("hilited_candidate_text_color","FFFFFF");
            Light=ColorOf("hilited_comment_text_color","EAF4FF");LightLabel=ColorOf("hilited_label_color","FFFFFF");
            Family=String.Join(", ",Value(style,"font_face","Segoe UI, Microsoft YaHei").Split(',').Where(x=>!x.Contains(":")).Select(x=>x.Trim()));
            SmallFamily=Value(style,"label_font_face","Microsoft YaHei");NoteFamily=Value(style,"comment_font_face","Microsoft YaHei");
        }
    }
    internal sealed class Cell {
        public Choice Word;public double X,Width;public FormattedText Text,Note,Label;
    }
    internal sealed class Line {
        public List<Cell> Cells=new List<Cell>();
        public double Width;
        public int First { get{return Cells[0].Word.Index;} }
    }
    internal sealed class Roll {
        public readonly Engine R;
        public readonly Skin S;
        public readonly List<Line> Rows=new List<Line>();
        public int Row,Col,Top,Capacity=5;
        public bool Expanded;
        public int CountBuilt;
        public const double Tail=32;
        public double MaxWidth=760;
        // All distances stay in DIPs. Quantize layout and glyph origins only once, on the target monitor.
        public double Scale {get;private set;}
        public double Pixel(double v){return Math.Round(v*Scale,MidpointRounding.AwayFromZero)/Scale;}
        public double Cover(double v){return Math.Ceiling(v*Scale-0.000001)/Scale;}
        public double Pitch {get{return Pixel(Math.Ceiling(S.Font*1.29)+2*S.PadY+4);}}
        public int Visible {get{return Expanded?Math.Min(Capacity,Rows.Count):Math.Min(1,Rows.Count);}}
        public int Active {get{return Rows.Count==0?-1:Rows[Row].First+Col;}}
        public int Serial;
        public double Width {get;private set;}
        public double Height {get {return Visible*Pitch+S.MarginY*2-2*S.PadY-4;}}
        public bool More {get{return Rows.Count>1 || CountBuilt<R.List.Count || !R.Last;}}
        public bool AtEnd {get{return R.Last && CountBuilt==R.List.Count && Top+Visible>=Rows.Count;}}
        int desired,folded=-1,foldTop;
        static readonly CultureInfo Zh = CultureInfo.GetCultureInfo("zh-CN");
        readonly Typeface face,labelFace,noteFace,emoji;
        public Roll(Engine engine,Skin skin) {
            R=engine;S=skin;Scale=1;
            face=TypefaceFor(S.Family);labelFace=TypefaceFor(S.SmallFamily);noteFace=TypefaceFor(S.NoteFamily);
            emoji=TypefaceFor("Segoe UI Emoji, Segoe UI Symbol, Microsoft YaHei");
        }
        static Typeface TypefaceFor(string family){
            return new Typeface(new FontFamily(family),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        }
        FormattedText Make(string text,Typeface tf,double pt,Brush ink,double limit){
            var f=new FormattedText(text,Zh,FlowDirection.LeftToRight,tf,pt,ink,null,TextFormattingMode.Display,Scale);
            f.MaxLineCount=1;
            if(f.WidthIncludingTrailingWhitespace>limit){
                f.MaxTextWidth=Math.Max(limit,12);f.Trimming=TextTrimming.CharacterEllipsis;
            }
            return f;
        }
        bool AddLine() {
            var line=new Line();
            double available=MaxWidth-Tail-2*S.MarginX;
            for(int k=0;k<R.Limit;k++) {
                if(CountBuilt==R.List.Count)R.Load(CountBuilt+R.Limit);
                if(CountBuilt>=R.List.Count)break;
                Choice item=R.List[CountBuilt];
                var c=new Cell{Word=item};
                c.Label=Make((k+1).ToString(),labelFace,S.Label,S.Gray,28);
                double left=Cover(c.Label.WidthIncludingTrailingWhitespace)+Pixel(S.Space);
                bool useEmoji=item.Text.Length>0 && (Char.IsSurrogate(item.Text[0]) || item.Text.Contains("\uFE0F") || item.Text.Contains("\u20E3"));
                c.Text=Make(item.Text,useEmoji?emoji:face,S.Font,S.Ink,available-left);
                double main=Cover(c.Text.WidthIncludingTrailingWhitespace);
                c.Width=Math.Min(available,left+main);
                if(item.Note.Length>0 && available-c.Width>22) {
                    c.Note=Make(item.Note,noteFace,S.Note,S.Muted,available-c.Width-S.Space);
                    c.Width=Math.Min(available,c.Width+Pixel(S.Space)+Cover(c.Note.WidthIncludingTrailingWhitespace));
                }
                double next=k==0?0:line.Width+Pixel(Math.Max(S.Gap,2*S.PadX+2));
                if(k>0 && next+c.Width>available)break;
                c.X=Pixel(next+S.MarginX);
                line.Width=next+c.Width;
                line.Cells.Add(c);CountBuilt++;
            }
            if(line.Cells.Count==0)return false;
            line.Width+=2*S.MarginX;
            Rows.Add(line);return true;
        }
        void Ensure(int upto){while(Rows.Count<=upto && AddLine()){}}
        public void Reset(){
            Serial++;Rows.Clear();CountBuilt=0;folded=-1;
            Row=Top=Col=desired=0;Expanded=false;Width=0;
            Ensure(0);Fit();
        }
        public void Resize(double width,int capacity,double scale) {
            width=Math.Max(260,Math.Floor(width));capacity=Math.Max(2,Math.Min(7,capacity));
            if(!(scale>=0.625 && scale<=8))scale=1.0;
            if(width==MaxWidth && capacity==Capacity && Math.Abs(Scale-scale)<0.00001)return;
            int index=Active,screenRow=Row-Top,remember=folded,priorTop=foldTop;bool open=Expanded;Capacity=capacity;MaxWidth=width;Scale=scale;
            Reset();
            if(index<0)return;
            folded=remember;foldTop=priorTop;
            while(CountBuilt<=index && AddLine()){}
            int target=Rows.FindIndex(r=>r.First<=index && index<r.First+r.Cells.Count);
            if(target<0)return;
            Expanded=open && More;
            Row=target;Col=desired=index-Rows[target].First;
            if(Expanded)Top=Math.Max(0,Row-Math.Min(screenRow,Capacity-1));
            Fit();
        }
        void Fit(){
            if(Rows.Count==0)return;
            if(!Expanded)Top=Row;
            else {
                if(Row<Top)Top=Row;
                if(Row>=Top+Capacity)Top=Row-Capacity+1;
                Ensure(Top+Capacity+1);
                Top=Math.Max(0,Math.Min(Top,Rows.Count-Capacity));
            }
            double w=0;
            for(int i=Expanded?Math.Max(0,Top-1):Top;i<Math.Min(Rows.Count,Top+Visible+(Expanded?1:0));i++)w=Math.Max(w,Rows[i].Width);
            w+=Expanded&&More?Tail:0;
            Width=Math.Min(MaxWidth,Cover(Expanded?Math.Max(w,Math.Max(Width,360)):w));
        }
        public bool Open(){
            if(!More||Expanded)return false;
            Ensure(Row+1);
            if(Rows.Count<2){Fit();return false;}
            Expanded=true;
            if(folded>=0){
                while(CountBuilt<=folded&&AddLine()){}
                int found=Rows.FindIndex(r=>r.First<=folded&&r.First+r.Cells.Count>folded);
                if(found>=0){
                    Top=foldTop;Row=found;Col=desired=folded-Rows[Row].First;
                    folded=-1;Fit();return true;
                }
                folded=-1;
            }
            Fit();return false;
        }
        public void Close(){
            if(Expanded){folded=Active;foldTop=Top;}
            Expanded=false;Top=Row=Col=desired=0;Fit();
        }
        public void Vertical(int delta) {
            if(Rows.Count==0)return;
            if(!Expanded&&Open())return;
            Move(Row+delta,desired,false);
        }
        public void Horizontal(int delta) {
            if(Rows.Count==0)return;
            int col=Col+delta, row=Row;
            if(col<0) {
                if(row==0)return;
                col=Rows[--row].Cells.Count-1;
            } else if(col>=Rows[row].Cells.Count){
                Ensure(row+1);if(row+1>=Rows.Count)return;
                if(!Expanded)Open();
                row++;col=0;
            }
            Move(row,col,true);
        }
        public void Page(int dir){
            if(Rows.Count==0)return;
            Move(Row+dir*(Expanded?Capacity:1),0,true);
        }
        // Keep the model anchored to the nearest row while the view moves by pixels.
        // Load a small buffer ahead, never the whole Rime menu.
        public double ScrollTo(double target){
            if(!Expanded||Rows.Count==0)return Top;
            int anchor=Row-Top;
            target=Math.Max(0,target);
            Ensure((int)Math.Ceiling(target)+Capacity+1);
            double reached=Math.Min(target,Math.Max(0,Rows.Count-Capacity));
            int rounded=(int)Math.Floor(reached+0.5);
            if(rounded!=Top){
                Top=rounded;
                Row=Math.Min(Rows.Count-1,Top+anchor);
                Col=Math.Min(desired,Rows[Row].Cells.Count-1);
                Fit();
            }
            return reached;
        }
        public void Move(int row,int col,bool remember){
            if(Rows.Count==0)return;
            folded=-1;
            Ensure(row);
            Row=Math.Max(0,Math.Min(row,Rows.Count-1));
            Col=Math.Max(0,Math.Min(col,Rows[Row].Cells.Count-1));
            if(remember)desired=Col;Fit();
        }
        public int Number(int number) {
            return Rows.Count>0 && number>=1 && number<=Rows[Row].Cells.Count ? Rows[Row].First+number-1:-1;
        }
    }
}
