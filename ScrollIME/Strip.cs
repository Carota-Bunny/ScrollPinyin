using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Diagnostics;

namespace ScrollLab {
    internal sealed class Strip : FrameworkElement {
        readonly Roll m;
        readonly Skin s;
        public event Action Changed;
        public event Action<int> Pick;
        public bool Motion=true;
        internal Prefs Options=new Prefs();
        int hover=-1,menu=-1,version=-1;
        int itemHover=-1;
        string feedback="";
        double menuY;
        bool confirm;
        public bool PopupOpen {get{return menu>=0;}}
        public int Hover {get{return hover;}}
        Brush faint=Skin.BrushOf("#14000000");
        Brush warn=Skin.BrushOf("#B42725");
        readonly Typeface uiFace=new Typeface("Microsoft YaHei UI");
        static readonly System.Globalization.CultureInfo locale=System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
        public void ClosePopup(){
            if(PopupOpen&&m.Expanded&&version==m.Serial)Start=m.Top;
            menu=-1;hover=-1;itemHover=-1;confirm=false;feedback="";ToolTip=null;InvalidateVisual();
        }
        public void OpenPopup(Point at){
            ClosePopup();
            int i=Hit(at);
            if(!m.R.CanEdit(i))return;
            StopScroll();
            double position=Start;BeginAnimation(StartProperty,null);Start=position;
            menu=i;
            menuY=Math.Max(0,Math.Min(Height-m.Pitch,at.Y-m.Pitch/2));
            InvalidateVisual();
        }
        int HitAction(Point at){
            if(!PopupOpen||at.Y<menuY||at.Y>=menuY+m.Pitch||at.X<0||at.X>=Width)return -1;
            if(at.X>=Width-28)return 2;
            return at.X<(Width-28)/2?0:1;
        }
        public void ActionAt(Point at){
            int k=HitAction(at);
            if(k!=0&&k!=1||feedback!=""){ClosePopup();return;}
            if(k==1&&!confirm){confirm=true;InvalidateVisual();return;}
            bool ok=false;
            try{ok=m.R.EditChoice(menu,k==1);}catch{feedback="操作失败";}
            if(!ok){
                if(feedback.Length==0)feedback=k==1?"非学习词":"暂不能置顶";
                InvalidateVisual();return;
            }
            ClosePopup();m.Reset();if(Changed!=null)Changed();else Sync();
        }
        void MenuText(DrawingContext dc,string caption,Brush color,double center,double width){
            var text=new FormattedText(caption,locale,FlowDirection.LeftToRight,uiFace,14,color,null,TextFormattingMode.Display,m.Scale);
            text.MaxLineCount=1;text.MaxTextWidth=Math.Max(1,width-4);text.TextAlignment=TextAlignment.Center;
            text.Trimming=TextTrimming.CharacterEllipsis;
            dc.DrawText(text,new Point(m.Pixel(center-text.MaxTextWidth/2),m.Pixel(menuY+(m.Pitch-text.Height)/2)));
        }
        void DrawMenu(DrawingContext dc){
            if(!PopupOpen)return;
            double part=(Width-28)/2;
            dc.DrawRoundedRectangle(s.Paper,new Pen(faint,1),new Rect(.5,menuY,Width-1,m.Pitch),s.Radius,s.Radius);
            if(itemHover>=0&&itemHover<2&&feedback=="")
                dc.DrawRoundedRectangle(faint,null,new Rect(itemHover*part+2,menuY+3,Math.Max(1,part-4),m.Pitch-6),s.Radius,s.Radius);
            if(feedback==""){
                bool pinned=m.R.Starred(menu);
                MenuText(dc,pinned?(part<64?"取消":"取消置顶"):"置顶",s.Ink,part*.5,part);
                MenuText(dc,confirm?(part<67?"确认":"确认忘记"):"忘记",confirm?warn:s.Ink,part*1.5,part);
            }else MenuText(dc,feedback,s.Muted,part,part*2);
            MenuText(dc,"×",s.Muted,Width-14,28);
        }
        readonly DispatcherTimer settle=new DispatcherTimer(DispatcherPriority.Render);
        static readonly Stopwatch time=Stopwatch.StartNew();
        double travel,speed,edge,partial;
        long partialTime;
        long lastInput,lastFrame;
        bool notifying,precise;
        public double Position {get{return Start;}}
        bool wasOpen=false;
        Brush inactive=Skin.BrushOf("#EBEDF0");
        static readonly DependencyProperty StartProperty=DependencyProperty.Register("Start",typeof(double),typeof(Strip),
            new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender));
        double Start {get{return (double)GetValue(StartProperty);}set{SetValue(StartProperty,value);}}
        public Strip(Roll model) {
            m=model;s=m.S;Focusable=false;
            SnapsToDevicePixels=true;UseLayoutRounding=true;
            // Keep glyphs on the opaque fill. A visual-wide effect would rasterize the text too.
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this,TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this,TextHintingMode.Fixed);
            RenderOptions.SetClearTypeHint(this,ClearTypeHint.Enabled);
            Cursor=Cursors.Hand;
            ToolTipService.SetInitialShowDelay(this,460);
            ToolTipService.SetShowDuration(this,7000);
            settle.Interval=TimeSpan.FromMilliseconds(16);
            settle.Tick+=delegate{Tick(time.ElapsedMilliseconds);};
            MouseWheel+=OnWheel;
            MouseLeftButtonDown+=OnPress;
            MouseMove+=Inspect;
            MouseLeave+=delegate{hover=itemHover=-1;ToolTip=null;InvalidateVisual();};
            MouseRightButtonDown+=delegate(object o,MouseButtonEventArgs e){
                e.Handled=true;if(PopupOpen)ClosePopup();else OpenPopup(e.GetPosition(this));
            };
        }
        public void Sync(){
            if(notifying&&version==m.Serial&&m.Expanded){
                Width=m.Cover(m.Width);Height=Math.Max(1,m.Cover(m.Height));InvalidateVisual();return;
            }
            StopScroll();
            partial=0;partialTime=0;
            double old=Start;ClosePopup();
            bool anim=Animate && wasOpen && m.Expanded &&
                version==m.Serial && Math.Abs(old-m.Top)>0.01 && Math.Abs(old-m.Top)<=m.Capacity+1;
            if(version!=m.Serial){ToolTip=null;}
            version=m.Serial;wasOpen=m.Expanded;
            Width=m.Cover(m.Width);Height=Math.Max(1,m.Cover(m.Height));
            BeginAnimation(StartProperty,null);Start=m.Top;
            if(anim) {
                var step=new DoubleAnimation(old,(double)m.Top,TimeSpan.FromMilliseconds(108));
                step.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut};
                step.FillBehavior=FillBehavior.Stop; BeginAnimation(StartProperty,step);
            }
            InvalidateVisual();
        }
        public void StopScroll(){
            settle.Stop();speed=edge=0;lastInput=lastFrame=0;precise=false;
        }
        void NotifySize(){
            if(Changed==null||Width==m.Cover(m.Width)&&Height==m.Cover(m.Height))return;
            notifying=true;try{Changed();}finally{notifying=false;}
        }
        bool Animate {get{return Motion&&Options.Glide&&SystemParameters.ClientAreaAnimation;}}
        void ShiftViewport(double next) {
            double actual=m.ScrollTo(next);
            edge=Animate?Math.Sign(next-actual)*Math.Min(.18,Math.Abs(next-actual)*.18):0;
            if(edge!=0)speed=0;
            travel=actual;NotifySize();
        }
        void Tick(long now){
            if(!m.Expanded||m.Serial!=version){StopScroll();return;}
            long idle=now-lastInput;
            double dt=Math.Min(34,Math.Max(1,now-lastFrame));lastFrame=now;
            if(idle>=55&&idle<185&&precise&&Math.Abs(speed)>.001){
                ShiftViewport(travel+speed*dt);
                speed*=Math.Exp(-dt/43);
            }
            if(idle>=55)edge*=Math.Exp(-dt/34);
            bool snap=idle>=185||idle>=74&&Math.Abs(speed)<=.001;
            double target=snap?m.Top:travel+edge;
            if(Animate)Start+= (target-Start)*(1-Math.Exp(-dt/(snap?32:Options.Speed==0?42:Options.Speed==2?19:25)));
            else Start=m.Top;
            if(snap&&Math.Abs(Start-m.Top)<.009||idle>350){Start=m.Top;StopScroll();}
        }
        public void Nudge(int delta){
            if(PopupOpen)ClosePopup();
            hover=-1;ToolTip=null;
            if(delta==0||!m.More)return;
            if(!m.Expanded){
                // The first gesture reveals the whole first page, including row 1.
                m.Open();if(Changed!=null)Changed();else Sync();
                return;
            }
            long now=time.ElapsedMilliseconds;
            double gain=Options.Speed==0?.72:Options.Speed==2?1.5:1.0;
            double amount=Math.Max(-5,Math.Min(5,-delta/120.0));
            if(delta%120!=0)amount*=gain;else if(Options.Speed==2)amount*=2;
            bool fine=delta%120!=0;
            if(!Animate){
                // Keep precision-wheel fractions even when Windows animation is off.
                BeginAnimation(StartProperty,null);StopScroll();
                if(!fine||now-partialTime>240||partial*amount<0)partial=0;
                partialTime=now;partial+=amount;
                double step=Math.Truncate(partial);partial-=step;
                if(step!=0)ShiftViewport(m.Top+step);
                Start=m.Top;InvalidateVisual();return;
            }
            if(!settle.IsEnabled||version!=m.Serial){
                double seen=Start;BeginAnimation(StartProperty,null);
                Start=seen;travel=m.Top;speed=0;lastFrame=now;
            }
            long since=now-lastInput;
            if(fine&&precise&&since>0&&since<=54&&Animate) {
                if(speed*amount<0)speed=0;
                speed=Math.Max(-.022,Math.Min(.022,speed*.58+amount/Math.Max(10,since)*.42));
            }else speed=0;
            if(!fine){
                // Do not queue stale wheel motion when the direction changes.
                if((travel-Start)*amount<0||Math.Abs(travel-Start)>1.5)Start=m.Top;
                travel=m.Top;
            }
            lastInput=now;precise=fine;
            ShiftViewport(travel+amount);
            if(fine)Start=travel+edge;
            if(!settle.IsEnabled)settle.Start();
            InvalidateVisual();
        }
        void OnWheel(object sender,MouseWheelEventArgs e){e.Handled=true;Nudge(e.Delta);}
        public int Hit(Point p) {
            if(p.X<0 || p.Y<0 || p.X>=Width || p.Y>=Height)return -1;
            if(m.Expanded && m.More && p.X>=Width-Roll.Tail && p.Y<m.Pitch+2)return -2;
            int r=(int)Math.Floor((p.Y-s.MarginY+s.PadY+2)/m.Pitch+Start);
            if(Start<0&&r<0)return -1;
            if(r<0 || r>=m.Rows.Count)return -1;
            foreach(Cell c in m.Rows[r].Cells)if(p.X>=c.X-s.PadX && p.X<=c.X+c.Width+s.PadX)return c.Word.Index;
            return -1;
        }
        void Inspect(object sender,MouseEventArgs e){
            var pt=e.GetPosition(this);
            if(PopupOpen){
                int action=HitAction(pt);Cursor=Cursors.Hand;
                if(action!=itemHover){itemHover=action;InvalidateVisual();}return;
            }
            int k=Hit(pt);
            int visual=Options.Hover&&!settle.IsEnabled?k:-1;
            if(visual!=hover){hover=visual;InvalidateVisual();}
            Cursor=k==-1?Cursors.Arrow:Cursors.Hand;
            string note=null;
            if(k==-2)note=m.Expanded?"收起候选  Esc":"展开候选  ↓";
            if(k>=0 && k<m.R.List.Count) {
                var item=m.R.List[k];
                if(item.Text.Length>10 || item.Note.Length>6)note=(item.Text+"  "+item.Note).Trim();
            }
            if((string)ToolTip!=note)ToolTip=note;
        }
        public void ClickAt(Point p){
            if(PopupOpen){ActionAt(p);return;}
            int k=Hit(p);
            if(k!=-1)StopScroll();
            if(k==-2){
                if(m.Expanded)m.Close();else m.Open();
                if(Changed!=null)Changed();
            } else if(k>=0 && Pick!=null)Pick(k);
        }
        void OnPress(object sender,MouseButtonEventArgs e){e.Handled=true;ClickAt(e.GetPosition(this));}
        void DrawText(DrawingContext dc,FormattedText text,Brush brush,double x,double y){
            text.SetForegroundBrush(brush);
            double baseline=m.Pixel(y-text.Height/2+text.Baseline);
            dc.DrawText(text,new Point(m.Pixel(x),baseline-text.Baseline));
        }
        protected override void OnRender(DrawingContext dc){
            if(m.Rows.Count==0||Width<1)return;
            var outer=new Rect(0,0,Width,Height);
            dc.DrawRoundedRectangle(s.Paper,null,outer,s.Rounding,s.Rounding);
            dc.PushClip(new RectangleGeometry(outer,s.Rounding,s.Rounding));
            double top=Start;
            for(int r=Math.Max(0,(int)Math.Floor(top));r<Math.Min(m.Rows.Count,(int)Math.Ceiling(top+m.Visible));r++) {
                double y=m.Pixel(s.MarginY-s.PadY-2+(r-top)*m.Pitch);
                Line line=m.Rows[r];
                for(int j=0;j<line.Cells.Count;j++) {
                    Cell c=line.Cells[j];
                    bool on=r==m.Row && j==m.Col;
                    if(on||hover==c.Word.Index)dc.DrawRoundedRectangle(on?s.Blue:faint,null,new Rect(m.Pixel(c.X-s.PadX),y+m.Pixel(2),m.Pixel(c.Width+2*s.PadX),m.Pitch-2*m.Pixel(2)),s.Radius,s.Radius);
                    double cx=c.X,cy=y+m.Pitch/2;
                    DrawText(dc,c.Label,on?s.LightLabel:s.Gray,cx,cy+0.5);
                    cx+=m.Cover(c.Label.WidthIncludingTrailingWhitespace)+m.Pixel(s.Space);
                    DrawText(dc,c.Text,on?s.White:s.Ink,cx,cy);
                    if(c.Note!=null)DrawText(dc,c.Note,on?s.Light:s.Muted,cx+m.Cover(c.Text.WidthIncludingTrailingWhitespace)+m.Pixel(s.Space),cy);
                }
            }
            if(m.Expanded && m.More) {
                double x=Width-Roll.Tail/2,y=m.Pitch/2+s.MarginY-s.PadY-2;
                Pen pen=new Pen(s.Muted,1.7){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                double dy=m.Expanded?-2.25:2.25;
                dc.DrawEllipse(inactive,null,new Point(x,y),10,10);
                dc.DrawLine(pen,new Point(x-4,y-dy),new Point(x,y+dy-0.3));
                dc.DrawLine(pen,new Point(x,y+dy-0.3),new Point(x+4,y-dy));
                if(m.Expanded && m.Top>0)dc.DrawEllipse(s.Gray,null,new Point(x,Height-19),1.7,1.7);
                if(m.Expanded && !m.AtEnd)dc.DrawEllipse(s.Gray,null,new Point(x,Height-12),1.7,1.7);
            }
            DrawMenu(dc);
            dc.Pop();
        }
    }
}
