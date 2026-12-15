using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using B=System.Windows.Controls.Button;
using P=System.Windows.Controls.StackPanel;

partial class Kehua
{
    static bool Styled {get{return s.skin!=0;}}
    static bool Notebook {get{return s.skin==4;}}
    static string EventPaper(int tone){
        switch(s.skin){
            case 1:return tone%2==0?"#C3E6F2":"#DCEEF5";
            case 3:return tone%2==0?"#EBD7CE":"#E5E1D9";
            case 4:return tone%2==0?"#CBE6DA":"#EBEFE4";
            case 5:return tone%2==0?"#CDE6E1":"#F5DDC6";
            default:return JournalColors[tone];
        }
    }
    static Border Spiral(){
        var metal=new LinearGradientBrush();
        foreach(var stop in new[]{new GradientStop(Colors.DarkSlateGray,0),new GradientStop(Colors.WhiteSmoke,.35),new GradientStop(Colors.SeaGreen,.62),new GradientStop(Colors.Black,1)})
            metal.GradientStops.Add(stop);
        metal.EndPoint=new Point(1,0);
        var tile=new DrawingGroup();
        using(var dc=tile.Open()){
            dc.DrawEllipse(C(Ink),null,new Point(16,19),4,2.6);
            dc.DrawRoundedRectangle(metal,new Pen(C(Mut),.7),new Rect(13.6,1,4.8,18),2,2);
        }
        var brush=new DrawingBrush(tile){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,34,26),ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,34,26)};
        var binding=new Border{Height=26,Background=brush,IsHitTestVisible=false};
        binding.SizeChanged+=(o,e)=>{
            double pitch=binding.ActualWidth/Math.Max(1,Math.Round(binding.ActualWidth/34));
            brush.Viewport=new Rect(0,0,pitch,26);
        };
        return binding;
    }
    static void BindPage(DockPanel root){
        DockTo(root,new Border{Height=2,Background=C(A),Margin=new Thickness(0,3,0,0)},Dock.Bottom);
    }
    static bool Journal {get{return s.skin==2;}}
    static readonly string[] JournalColors={"#FFE09A","#DCECE0","#FBD1C1","#D9D4FC"};
    static DropShadowEffect InkShadow(){
        return new DropShadowEffect{Color=Color.FromRgb(41,39,35),BlurRadius=0,Direction=310,ShadowDepth=3.6};
    }
    static Border Sticker(UIElement child,Brush fill,double radius){
        return new Border{Child=child,Background=fill,CornerRadius=new CornerRadius(radius),
            BorderBrush=C(Ink),BorderThickness=new Thickness(1.6),Effect=InkShadow()};
    }
    static Viewbox Flower(){
        var art=new Canvas{Width=190,Height=125,IsHitTestVisible=false};
        Action<string,Brush> draw=(path,fill)=>Add(art,new System.Windows.Shapes.Path{
            Data=Geometry.Parse(path),Fill=fill,Stroke=C(Ink),StrokeThickness=3.5,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        draw("M44 85C12 68 39 55 45 52 19 24 62 22 69 38 72 2 110 8 106 36 136 11 155 49 131 60 165 72 140 107 117 91 108 121 77 113 75 94 58 118 32 103 44 85Z",C("#FFB634"));
        draw("M76 54v6m22-9v6m-21 14q14 14 25-3M28 43 13 36m18-4-6-11m130 53 19-8m-16 17 14 5",null);
        draw("M127 87l28-34 15 12-29 34-19 7Z",Brushes.White);
        draw("m127 87 14 12m8-38 14 12",null);
        return new Viewbox{Child=art,Width=150,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,-9,0,0)};
    }
    static void JournalHeader(DockPanel root,Action<int> step){
        if(!Journal){PaperHeader(root,step);return;}
        var g=new Grid{Height=98};
        DockTo(root,g,Dock.Top);
        var left=Add(g,Row());left.HorizontalAlignment=HorizontalAlignment.Left;
        var title=Add(left,T(focus.ToString(period==0?"yyyy年":period==3?"M月d日":"M月"),44,Ink,true));
        if(period!=0)Add(left,T(focus.ToString("yyyy"),17,Mut)).Margin=new Thickness(10,20,14,0);
        Add(left,Round("上一页",Icon("chevron-left",Ink),()=>step(-1)));
        Add(left,Round("下一页",Icon("chevron-right",Ink),()=>step(1)));
        var right=Add(g,Row());right.HorizontalAlignment=HorizontalAlignment.Right;
        Add(right,MeetingButton());
        Add(right,Round("今天",T("今",17),()=>{focus=DateTime.Today;RenderLarge();}));
        Add(right,Round("新增事件",Icon("plus",Ink,22),()=>Edit(null,focus)));
        B menu=null;
        menu=Add(right,Round("菜单",Icon("layout-grid",Ink,20),()=>Fly(menu,new Dictionary<string,Action>{{"周期提醒",Rules},{"设置",Settings}})));
        var flower=Add(g,Flower());flower.HorizontalAlignment=HorizontalAlignment.Right;
        flower.Margin=new Thickness(0,-8,247,0);
        var layer=new Grid{Margin=new Thickness(4)};
        var tracks=Add(layer,new UniformGrid{Columns=4,IsHitTestVisible=false});
        var tabs=Add(layer,new UniformGrid{Columns=4});
        for(int i=0;i<4;i++){
            int choice=i;string name="年月周日"[i].ToString();
            var bg=Add(tracks,new Border{CornerRadius=new CornerRadius(20),Background=i==period?C(A):Brushes.Transparent});
            if(i==period)parts["tab"]=bg;
            var label=T(name,16,Ink,i==period);label.HorizontalAlignment=HorizontalAlignment.Center;
            var b=Add(tabs,Tap(name,label,()=>{period=choice;RenderLarge();}));
            b.MouseEnter+=(o,e)=>b.Background=Brushes.Transparent;
        }
        var bar=Add(g,Sticker(layer,Brushes.White,26));bar.Height=46;
        bar.HorizontalAlignment=HorizontalAlignment.Center;
        left.VerticalAlignment=right.VerticalAlignment=VerticalAlignment.Top;
        g.SizeChanged+=(o,e)=>{
            double width=g.ActualWidth;
            bool narrow=width<(period==3?1090:935);
            g.Height=narrow?126:98;
            title.FontSize=width<820?32:44;
            left.Height=right.Height=narrow?60:94;
            bar.Width=Math.Min(310,width*.35);
            if(narrow)bar.Width=Math.Min(310,width-12);
            bar.VerticalAlignment=narrow?VerticalAlignment.Bottom:VerticalAlignment.Center;
            flower.Width=Math.Min(150,Math.Max(0,(width-bar.Width)/2-250));
            flower.Visibility=narrow||flower.Width<62?Visibility.Collapsed:Visibility.Visible;
        };
    }

    static void PaperHeader(DockPanel root,Action<int> step){
        var g=new Grid{Height=78};DockTo(root,g,Dock.Top);
        var left=Add(g,Row());left.HorizontalAlignment=HorizontalAlignment.Left;
        var title=Row();
        Add(title,T(focus.ToString(period==0?"yyyy年":period==3?"M月d日":"M月"),30,Ink,true));
        if(period!=0)Add(title,T(focus.ToString("yyyy"),13,Mut)).Margin=new Thickness(7,10,12,0);
        if(!Notebook)Add(left,title);
        Add(left,Round("上一页",Icon("chevron-left",Ink),()=>step(-1)));
        Add(left,Round("下一页",Icon("chevron-right",Ink),()=>step(1)));
        var right=Add(g,Row());right.HorizontalAlignment=HorizontalAlignment.Right;
        Add(right,MeetingButton());
        Add(right,Round("今天",T("今",16),()=>{focus=DateTime.Today;RenderLarge();}));
        Add(right,Round("新增事件",Icon("plus",Ink),()=>Edit(null,focus)));
        B menu=null;
        menu=Add(right,Round("菜单",Icon("layout-grid",Ink),()=>Fly(menu,new Dictionary<string,Action>{{"周期提醒",Rules},{"设置",Settings}})));
        var center=Add(g,Row());
        if(Notebook)Add(center,title);
        bool illustrated=s.skin==3||s.skin==5||s.skin==6;
        var tabs=new UniformGrid{Columns=4};
        var tracks=new UniformGrid{Columns=4,IsHitTestVisible=false};
        var strip=new Grid{Margin=new Thickness(3)};
        Add(strip,tracks);
        Add(strip,tabs);
        Add(center,new Border{Background=illustrated?Brushes.Transparent:C(Soft),CornerRadius=new CornerRadius(22),Child=strip,Height=39,Width=illustrated?188:224});
        for(int i=0;i<4;i++){
            int choice=i;string name="年月周日"[i].ToString();
            var label=T(name,15,i==period?On:Ink,i==period);label.HorizontalAlignment=HorizontalAlignment.Center;
            var mark=Add(tracks,new Border{CornerRadius=new CornerRadius(16),Background=i==period?C(A):Brushes.Transparent});
            if(s.skin==3 && i==period){
                mark.Height=2;
                mark.Margin=new Thickness(10,0,10,1);
                mark.VerticalAlignment=VerticalAlignment.Bottom;
                label.Foreground=C(TextAccent);
            }
            if(i==period){parts["tab"]=mark;parts["tabLabel"]=label;}
            var tab=Add(tabs,Tap(name,label,()=>{if(period!=choice){period=choice;RenderLarge();}}));
            tab.MouseEnter+=(o,e)=>tab.Background=Brushes.Transparent;
        }
        g.SizeChanged+=(o,e)=>{
            bool stacked=illustrated||g.ActualWidth<(period==3?1040:965);
            g.Height=stacked?102:66;
            left.Height=right.Height=54;
            left.VerticalAlignment=right.VerticalAlignment=stacked?VerticalAlignment.Top:VerticalAlignment.Center;
            center.HorizontalAlignment=illustrated?HorizontalAlignment.Right:HorizontalAlignment.Center;
            center.VerticalAlignment=stacked?VerticalAlignment.Bottom:VerticalAlignment.Center;
        };
    }
    static void JournalAgenda(DockPanel root,List<Job> jobs){
        var head=Row();head.Margin=new Thickness(0,6,0,17);
        string h,r;
        Add(head,T(focus==day?"今天":focus.ToString("M月d日"),21,Ink,true));
        var sub=Add(head,T((focus==day?focus.ToString("M月d日")+"　":"")+"星期"+"日一二三四五六"[(int)focus.DayOfWeek]+"　农历"+Lunar(focus,out h,out r,true),14,Mut));
        sub.Margin=new Thickness(16,0,0,0);
        parts["agendaHead"]=head;DockTo(root,head,Dock.Top);
        var grid=new UniformGrid{Columns=3};
        var list=jobs.Where(j=>j.Includes(focus)).OrderBy(j=>j.status).ThenBy(j=>j.clock==""?"99":j.clock).ToList();
        var paper=new[]{"#FFE6A9","#E4F2E9","#EEE7FF","#FBD1C1"};
        foreach(var j in list){
            var line=new DockPanel{Margin=new Thickness(18,10,18,10)};
            var mark=new Grid{Width=19,Height=19,Margin=new Thickness(0,0,15,0)};
            Add(mark,new System.Windows.Shapes.Ellipse{Stroke=C(Journal&&j.clock!=""?"#DE910D":A),StrokeThickness=1.45});
            if(j.status==1)Add(mark,Icon("check",Ink,15));
            DockTo(line,mark,Dock.Left);
            DockTo(line,Icon("chevron-right",Mut,16),Dock.Right);
            var text=Add(line,new P{VerticalAlignment=VerticalAlignment.Center});
            var name=Add(text,T(j.name,17,Ink));
            if(j.status==1)name.TextDecorations=TextDecorations.Strikethrough;
            Add(text,T(j.clock==""?"全天":j.clock,13,Mut)).Margin=new Thickness(0,4,0,0);
            var fill=C(paper[grid.Children.Count%paper.Length]);
            var card=Journal?Sticker(line,fill,19):Card(line,s.skin==6?fill:s.skin==3?Brushes.Transparent:Notebook?C(Soft):C(White),15);
            card.Height=84;
            var b=Add(grid,AgendaButton(j,card));b.ToolTip=j.name;
            b.Margin=new Thickness(2,2,14,12);
        }
        var sc=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(-1,0,-9,0)};
        if(list.Count==0)sc.Content=T("暂无日程",15,Mut);
        else sc.Content=grid;
        sc.SizeChanged+=(o,e)=>grid.Columns=sc.ActualWidth>=750?3:sc.ActualWidth>=495?2:1;
        parts["agenda"]=Add(root,sc);
    }
}
