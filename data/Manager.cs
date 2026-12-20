using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;
using System.Management;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.NetworkInformation;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

class Profile {
 public int Context=8192, Gpu=99, Experts=0;
 public string Extra="";
}
class Manager : Form {
 static string Home=AppDomain.CurrentDomain.BaseDirectory, Db=Path.Combine(Home,@"data\profiles.json");
 const string Library=@"D:\ProgramData\AI\Models\LLM", Engine=@"D:\PortableApp\llama.cpp\llama-server.exe", Logs=@"D:\ProgramData\AI\Logs\llama.cpp", Url="http://127.0.0.1:8080";
 static JavaScriptSerializer json=new JavaScriptSerializer();
 Dictionary<string,Profile> profiles=new Dictionary<string,Profile>(StringComparer.OrdinalIgnoreCase);
 static Regex split=new Regex(@"-(\d{5})-of-(\d{5})\.gguf$",RegexOptions.IgnoreCase);
 static Regex quant=new Regex(@"(?i)(?<![A-Z0-9])(UD-)?(I?Q\d(_[A-Z0-9]+)*|BF16|F16|F32|MXFP4)(?![A-Z0-9])");
 TextBox ctx=new TextBox(),extra=new TextBox(),search=new TextBox(),events=new TextBox();
 Spin gpu=new Spin(),experts=new Spin();
 Label info;
 System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 bool busy;
 static string title(string path){return Path.GetFileNameWithoutExtension(split.Replace(path,".gguf"));}
 static IEnumerable<string> Scan(string folder){
  foreach(string f in Directory.GetFiles(folder,"*.gguf")){
   Match m=split.Match(f);
   if((!m.Success||m.Groups[1].Value=="00001")&&!Path.GetFileName(f).StartsWith("mmproj",StringComparison.OrdinalIgnoreCase))yield return f;
  }
  foreach(string d in Directory.GetDirectories(folder))
   if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0)foreach(string f in Scan(d))yield return f;
 }
 static long Bytes(string path){
  Match m=split.Match(path);
  if(!m.Success)return new FileInfo(path).Length;
  int count=int.Parse(m.Groups[2].Value);long size=0;
  for(int i=1;i<=count;i++)size+=new FileInfo(path.Substring(0,m.Index)+"-"+i.ToString("D5")+m.Value.Substring(6)).Length;
  return size;
 }

 string current,group="全部",pickedModel="",pickedPreset="active";
 static string Meta=Path.Combine(Home,@"data\names.json");
 Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 class Item { public string key,path,group,name,kind,stamp;public Profile profile; }
 List<Item> models=new List<Item>(),presets=new List<Item>();
 Dictionary<string,int> counts=new Dictionary<string,int>();
 bool rendering;
 void Run(Action a){try{a();}catch(Exception e){MessageBox.Show(this,e.Message,"LocalLLM");}}

 // 配色：三层深色底（侧边栏 < 内容区 < 面板），靛蓝强调色。
 static readonly Color sideC=Color.FromArgb(25,25,30),baseC=Color.FromArgb(31,31,37),panelC=Color.FromArgb(37,37,44),
  field=Color.FromArgb(45,45,54),hoverFill=Color.FromArgb(54,54,64),press=Color.FromArgb(62,62,74),
  line=Color.FromArgb(58,58,70),lineHot=Color.FromArgb(92,92,110),menuBg=Color.FromArgb(40,40,48),
  ink=Color.FromArgb(236,236,242),sub=Color.FromArgb(158,158,172),faint=Color.FromArgb(108,108,122),
  accent=Color.FromArgb(124,140,255),accentHot=Color.FromArgb(150,163,255),accentInk=Color.FromArgb(16,18,40),violet=Color.FromArgb(176,132,255),
  select=Color.FromArgb(48,51,78),green=Color.FromArgb(108,208,150),amber=Color.FromArgb(238,186,98),danger=Color.FromArgb(244,135,135);

 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int size);
 [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h,string app,string id);
 [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string s);
 static float scale=1;
 static int S(int x){return (int)Math.Round(x*scale);}
 static int Ref(Color c){return c.R|c.G<<8|c.B<<16;}
 static void TitleBar(Form f){int yes=1,shade=Ref(sideC),round=2;DwmSetWindowAttribute(f.Handle,20,ref yes,4);DwmSetWindowAttribute(f.Handle,35,ref shade,4);DwmSetWindowAttribute(f.Handle,33,ref round,4);}
 static void Theme(Control c){c.HandleCreated+=delegate{SetWindowTheme(c.Handle,"DarkMode_Explorer",null);};if(c.IsHandleCreated)SetWindowTheme(c.Handle,"DarkMode_Explorer",null);}
 static Font glyphs,bigGlyph;
 static Font Glyphs{get{if(glyphs==null)glyphs=new Font("Segoe MDL2 Assets",10.5f);return glyphs;}}
 const TextFormatFlags Flat=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
 static int Measure(Graphics g,string s,Font f){return s.Length==0?0:TextRenderer.MeasureText(g,s,f,new Size(4000,100),Flat).Width;}

 // 动画：一个共享的 60fps 时钟驱动所有过渡，任务返回 false 时移除，全部结束后时钟停止。
 static System.Windows.Forms.Timer clock;
 static List<Func<bool>> jobs=new List<Func<bool>>();
 static void Animate(Func<bool> job){
  if(!jobs.Contains(job))jobs.Add(job);
  if(clock==null){
   clock=new System.Windows.Forms.Timer{Interval=15};
   clock.Tick+=delegate{
    foreach(var j in jobs.ToArray()){bool more;try{more=j();}catch(ObjectDisposedException){more=false;}if(!more)jobs.Remove(j);}
    if(jobs.Count==0)clock.Stop();
   };
  }
  if(!clock.Enabled)clock.Start();
 }
 static float Ease(float now,float target){float d=target-now;return Math.Abs(d)<0.02f?target:now+d*0.28f;}
 static float Glide(float now,float target){float d=target-now;return Math.Abs(d)<0.5f?target:now+d*0.28f;}
 static Color Mix(Color a,Color b,float t){
  t=Math.Max(0,Math.Min(1,t));
  return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
 }
 static GraphicsPath Round(RectangleF r,float d){
  var p=new GraphicsPath();d=Math.Min(d,Math.Min(r.Width,r.Height));
  if(d<1){p.AddRectangle(r);return p;}
  p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 // d 是圆角直径
 static void Shape(Graphics g,RectangleF r,float d,Color fill,Color edge){
  if(r.Width<=0||r.Height<=0)return;
  var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var p=Round(r,d)){
   if(fill!=Color.Empty)using(var b=new SolidBrush(fill))g.FillPath(b,p);
   if(edge!=Color.Empty)using(var pen=new Pen(edge))g.DrawPath(pen,p);
  }
  g.SmoothingMode=mode;
 }
 static void Chevron(Graphics g,int cx,int cy,bool up,Color c){
  var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
  float w=S(4),h=S(2)*(up?-1:1);
  using(var pen=new Pen(c,Math.Max(1.2f,scale*1.3f)){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(pen,new[]{new PointF(cx-w,cy-h),new PointF(cx,cy+h),new PointF(cx+w,cy-h)});
  g.SmoothingMode=mode;
 }
 static void Dot(Graphics g,float cx,float cy,Color c,Color back,bool pulse){
  var mode=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
  if(pulse){
   float p=(Environment.TickCount%1400)/1400f,r=S(4)+S(6)*p;
   using(var b=new SolidBrush(Mix(back,c,(1-p)*0.55f)))g.FillEllipse(b,cx-r,cy-r,r*2,r*2);
  }else using(var b=new SolidBrush(Mix(back,c,0.22f)))g.FillEllipse(b,cx-S(7),cy-S(7),S(14),S(14));
  using(var b=new SolidBrush(c))g.FillEllipse(b,cx-S(4),cy-S(4),S(8),S(8));
  g.SmoothingMode=mode;
 }
 // 小标签，返回其后的 x
 static int Pill(Graphics g,string text,Font f,int x,int y,Color fill,Color fore){
  int w=Measure(g,text,f)+S(14),h=S(20);
  Shape(g,new Rectangle(x,y,w,h),h,fill,Color.Empty);
  TextRenderer.DrawText(g,text,f,new Rectangle(x,y,w,h),fore,Flat|TextFormatFlags.HorizontalCenter);
  return x+w+S(6);
 }

 // 圆角卡片
 class Card:Panel{
  public Color fill=panelC,edge=line;
  public int inset;
  public Card(){DoubleBuffered=true;ResizeRedraw=true;BackColor=panelC;}
  protected override void OnPaintBackground(PaintEventArgs e){
   BackColor=fill;e.Graphics.Clear(Parent==null?sideC:Parent.BackColor);
   Shape(e.Graphics,new RectangleF(0.5f,inset+0.5f,Width-1,Height-inset-1),S(20),fill,edge);
  }
 }

 // 按钮：0 透明，1 描边，2 主按钮。悬停状态带渐变。
 class FlatButton:Button{
  public int mode;
  public string icon="";
  public bool caret;
  bool hover,down;
  float hot;
  Func<bool> tick;
  public FlatButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint,true);tick=Tick;}
  bool Tick(){if(IsDisposed)return false;float h=hover?1:0;hot=Ease(hot,h);Invalidate();return hot!=h;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Animate(tick);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=down=false;Animate(tick);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
  int Content(){
   int w=Text.Length==0?0:TextRenderer.MeasureText(Text,Font,new Size(4000,100),Flat).Width;
   if(icon.Length>0)w+=S(16)+(Text.Length>0?S(8):0);
   if(caret)w+=S(14);
   return w;
  }
  public int Need(){return Text.Length==0?Math.Max(S(34),Content()+S(18)):Content()+S(30);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;var under=Parent.BackColor;g.Clear(under);
   Color fill=Color.Empty,edge=Color.Empty,fore=ink;
   if(mode==0){if(hot>0)fill=Mix(under,hoverFill,hot);if(down)fill=press;fore=Mix(sub,ink,hot);}
   else if(mode==1){edge=Mix(line,lineHot,hot);fill=Mix(Mix(under,field,0.5f),hoverFill,hot);if(down)fill=press;}
   else{fill=Mix(accent,accentHot,hot);if(down)fill=Mix(accent,accentInk,0.12f);fore=accentInk;}
   if(!Enabled){fore=faint;if(mode==2){fill=Mix(under,accent,0.25f);fore=Mix(under,accentInk,0.6f);}}
   if(fill!=Color.Empty||edge!=Color.Empty){
    var r=new RectangleF(0.5f,0.5f,Width-1,Height-1);
    if(mode==2&&Enabled){
     var m=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
     using(var p=Round(r,S(14)))using(var b=new LinearGradientBrush(r,fill,Mix(fill,violet,0.55f),0f))g.FillPath(b,p);
     g.SmoothingMode=m;
    }else Shape(g,r,S(14),fill,edge);
   }
   if(Focused&&ShowFocusCues)Shape(g,new RectangleF(1.5f,1.5f,Width-3,Height-3),S(13),Color.Empty,accent);
   int x=(Width-Content())/2;
   if(icon.Length>0){
    TextRenderer.DrawText(g,icon,Glyphs,new Rectangle(x,0,S(16),Height),fore,Flat|TextFormatFlags.HorizontalCenter);
    x+=S(16)+(Text.Length>0?S(8):0);
   }
   if(Text.Length>0){
    TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Math.Max(0,Width-x),Height),fore,Flat&~TextFormatFlags.EndEllipsis);
    x+=TextRenderer.MeasureText(Text,Font,new Size(4000,100),Flat).Width;
   }
   if(caret)Chevron(g,x+S(9),Height/2,false,fore);
  }
 }

 // 输入框外框：0 文本，2 数字，3 搜索。聚焦时边框渐变为强调色，底部下划线从中间展开。
 class Frame:Panel{
  public Control inner;
  public int glyph;
  bool hot;int part;float hotT,focT;
  Func<bool> tick;
  public Frame(){DoubleBuffered=true;ResizeRedraw=true;BackColor=field;tick=Tick;}
  bool HasFocus{get{return inner!=null&&inner.ContainsFocus;}}
  bool Tick(){
   if(IsDisposed)return false;
   float h=hot?1:0,f=HasFocus?1:0;hotT=Ease(hotT,h);focT=Ease(focT,f);Invalidate();
   return hotT!=h||focT!=f;
  }
  public void Hold(Control c){
   inner=c;c.BackColor=field;c.ForeColor=ink;Controls.Add(c);
   c.Enter+=delegate{Animate(tick);};c.Leave+=delegate{Animate(tick);};
   c.MouseEnter+=delegate{hot=true;Animate(tick);};c.MouseLeave+=delegate{hot=false;Animate(tick);};
   Theme(c);PerformLayout();
  }
  int Side{get{return glyph==2?S(28):0;}}
  protected override void OnLayout(LayoutEventArgs e){
   base.OnLayout(e);if(inner==null)return;
   int left=glyph==3?S(34):S(12);var t=inner as TextBox;
   if(t!=null&&t.Multiline)inner.SetBounds(left,S(8),Width-left-S(4),Height-S(16));
   else inner.SetBounds(left,(Height-inner.Height)/2,Width-left-Side-S(8),inner.Height);
  }
  int Part(Point p){if(Side==0||p.X<Width-Side)return 0;return p.Y<Height/2?1:2;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Animate(tick);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;part=0;Animate(tick);}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int p=Part(e.Location);if(p!=part){part=p;Cursor=p>0?Cursors.Hand:Cursors.IBeam;Invalidate();}}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||inner==null)return;
   int p=Part(e.Location);inner.Focus();
   if(p>0&&glyph==2)((Spin)this).Step(p==1?1:-1);
  }
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(glyph==2)((Spin)this).Step(e.Delta>0?1:-1);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(Parent.BackColor);
   Shape(g,new RectangleF(0.5f,0.5f,Width-1,Height-1),S(14),Mix(field,Color.FromArgb(50,50,60),hotT),Mix(Mix(line,lineHot,hotT),accent,focT));
   if(focT>0){float w=(Width-S(16))*focT;Shape(g,new RectangleF((Width-w)/2,Height-S(3),w,S(2)),S(2),accent,Color.Empty);}
   int x=Width-Side;
   if(glyph==3)TextRenderer.DrawText(g,"\uE721",Glyphs,new Rectangle(S(11),0,S(16),Height),Mix(sub,accent,focT),Flat|TextFormatFlags.HorizontalCenter);
   if(glyph==2){
    using(var pen=new Pen(line))g.DrawLine(pen,x,S(7),x,Height-S(8));
    if(part>0)Shape(g,new RectangleF(x+S(3),part==1?S(4):Height/2,Side-S(7),Height/2-S(5)),S(8),hoverFill,Color.Empty);
    Chevron(g,x+Side/2,Height/2-S(5),true,part==1?accent:sub);
    Chevron(g,x+Side/2,Height/2+S(5),false,part==2?accent:sub);
   }
  }
 }
 class Spin:Frame{
  public TextBox box=new TextBox{BorderStyle=BorderStyle.None,MaxLength=3};
  int value;
  public Spin(){
   glyph=2;Hold(box);
   box.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){Step(e.KeyCode==Keys.Up?1:-1);e.SuppressKeyPress=true;}};
   box.KeyPress+=(o,e)=>{if(!char.IsDigit(e.KeyChar)&&!char.IsControl(e.KeyChar))e.Handled=true;};
   box.MouseWheel+=(o,e)=>Step(e.Delta>0?1:-1);
   box.Leave+=delegate{Commit();};
  }
  void Commit(){int n;if(int.TryParse(box.Text.Trim(),out n))value=Math.Max(0,Math.Min(999,n));if(box.Text!=value.ToString())box.Text=value.ToString();}
  public void Step(int d){Commit();Value=Math.Max(0,Math.Min(999,value+d));box.SelectAll();}
  public decimal Value{get{Commit();return value;}set{this.value=(int)value;box.Text=this.value.ToString();}}
 }

 // 分段选择器：高亮块在选项间滑动
 class Segments:Control{
  public string[] items=new string[0];
  public int index=-1;
  public Action<int> picked;
  int hover=-1;float x,alpha;
  Func<bool> tick;
  public Segments(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;tick=Tick;}
  float W{get{return (Width-S(6))/(float)Math.Max(1,items.Length);}}
  bool Tick(){
   if(IsDisposed)return false;
   float tx=index<0?x:S(3)+index*W,ta=index<0?0:1;
   if(alpha==0&&index>=0)x=tx;
   x=Glide(x,tx);alpha=Ease(alpha,ta);Invalidate();return x!=tx||alpha!=ta;
  }
  public void Set(int i){if(i==index)return;index=i;Animate(tick);}
  int Hit(int px){int k=(int)((px-S(3))/W);return k>=0&&k<items.Length?k:-1;}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int k=Hit(e.X);if(k!=hover){hover=k;Invalidate();}}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);int k=Hit(e.X);if(k>=0&&picked!=null)picked(k);}
  protected override void OnResize(EventArgs e){base.OnResize(e);if(index>=0)x=S(3)+index*W;}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(Parent.BackColor);
   Shape(g,new RectangleF(0.5f,0.5f,Width-1,Height-1),S(14),field,line);
   float w=W;
   if(hover>=0&&hover!=index)Shape(g,new RectangleF(S(3)+hover*w,S(3),w,Height-S(6)),S(10),hoverFill,Color.Empty);
   if(alpha>0)Shape(g,new RectangleF(x,S(3),w,Height-S(6)),S(10),Mix(field,select,alpha),Mix(field,accent,alpha*0.9f));
   for(int k=0;k<items.Length;k++){
    var c=k==index?Mix(sub,accentHot,alpha):k==hover?ink:sub;
    TextRenderer.DrawText(g,items[k],Font,new Rectangle((int)(S(3)+k*w),0,(int)w,Height),c,Flat|TextFormatFlags.HorizontalCenter);
   }
  }
 }

 // 自绘列表：平滑滚动、悬停渐显、选中块滑动，右侧细滚动条可拖动
 class Rows:Control{
  public List<object> items=new List<object>();
  public int pitch=40,pad=8,gap=4,index=-1;
  public Color back=baseC,hot=hoverFill,mark=select;
  public Action<Graphics,Rectangle,int> paint;
  public Action<Graphics> overlay;
  public Action changed,activated;
  public Action<Point> menu;
  public string empty="";
  int hover=-1,fade=-1,dragStart;bool dragging;
  float selY,hoverT,fadeT,scroll,target,dragOrigin;
  Func<bool> tick;
  public Rows(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);TabStop=true;tick=Tick;}
  public object Selected{get{return index>=0&&index<items.Count?items[index]:null;}}
  int Max{get{return Math.Max(0,items.Count*pitch+pad*2-Height);}}
  float Clip(float v){return Math.Max(0,Math.Min(Max,v));}
  bool Tick(){
   if(IsDisposed)return false;
   float s=Math.Max(0,index)*pitch;selY=Glide(selY,s);hoverT=Ease(hoverT,1);fadeT=Ease(fadeT,0);if(fadeT==0)fade=-1;
   target=Clip(target);scroll=Glide(scroll,target);
   Invalidate();return selY!=s||hoverT<1||fade>=0||scroll!=target;
  }
  public void Set(List<object> list,int select){
   items=list;index=list.Count==0?-1:Math.Max(0,Math.Min(select,list.Count-1));
   hover=fade=-1;selY=Math.Max(0,index)*pitch;Reveal();scroll=target;Invalidate();
   if(changed!=null)changed();
  }
  public void Select(int i){
   if(i<0||i>=items.Count||i==index)return;
   index=i;Reveal();Animate(tick);if(changed!=null)changed();
  }
  void Reveal(){
   if(index>=0){
    float top=pad+index*pitch;
    if(top-pad<target)target=top-pad;else if(top+pitch+pad>target+Height)target=top+pitch+pad-Height;
   }
   target=Clip(target);Animate(tick);
  }
  int Hit(Point p){float y=p.Y+scroll-pad;if(y<0)return -1;int i=(int)(y/pitch);return i<items.Count&&y-i*pitch<pitch-gap?i:-1;}
  public Rectangle Row(int i,float y){return new Rectangle(pad,(int)(pad+y-scroll),Width-pad*2-(Max>0?S(8):0),pitch-gap);}
  bool OnBar(Point p){return Max>0&&p.X>=Width-S(12);}
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(dragging){target=Clip(dragOrigin+(e.Y-dragStart)*(items.Count*pitch+pad*2f)/Height);scroll=target;Invalidate();return;}
   int h=OnBar(e.Location)?-1:Hit(e.Location);
   if(h!=hover){if(hover>=0){fade=hover;fadeT=hoverT;}hover=h;hoverT=0;Animate(tick);}
  }
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(hover>=0){fade=hover;fadeT=hoverT;hover=-1;Animate(tick);}}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);Focus();
   if(e.Button==MouseButtons.Left&&OnBar(e.Location)){dragging=true;dragStart=e.Y;dragOrigin=target;Capture=true;return;}
   int i=Hit(e.Location);if(i>=0)Select(i);
  }
  protected override void OnMouseUp(MouseEventArgs e){
   base.OnMouseUp(e);
   if(dragging){dragging=false;Capture=false;Invalidate();return;}
   if(e.Button==MouseButtons.Right&&Hit(e.Location)>=0&&menu!=null)menu(e.Location);
  }
  protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);if(e.Button==MouseButtons.Left&&Hit(e.Location)>=0&&activated!=null)activated();}
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);target=Clip(target-e.Delta/120f*pitch*1.5f);Animate(tick);}
  protected override bool IsInputKey(Keys k){
   switch(k&Keys.KeyCode){case Keys.Up:case Keys.Down:case Keys.Home:case Keys.End:case Keys.PageUp:case Keys.PageDown:return true;}
   return base.IsInputKey(k);
  }
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);int page=Math.Max(1,Height/pitch-1);
   switch(e.KeyCode){
    case Keys.Up:Select(index-1);break;
    case Keys.Down:Select(index+1);break;
    case Keys.Home:Select(0);break;
    case Keys.End:Select(items.Count-1);break;
    case Keys.PageUp:Select(Math.Max(0,index-page));break;
    case Keys.PageDown:Select(Math.Min(items.Count-1,index+page));break;
    case Keys.Enter:if(activated!=null&&index>=0)activated();break;
    case Keys.Apps:if(menu!=null&&index>=0){var r=Row(index,index*pitch);menu(new Point(r.X+S(24),r.Bottom));}break;
   }
  }
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  protected override void OnResize(EventArgs e){base.OnResize(e);target=Clip(target);scroll=target;}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(back);
   if(items.Count==0){
    if(bigGlyph==null)bigGlyph=new Font(Glyphs.FontFamily,22f);
    TextRenderer.DrawText(g,"\uE721",bigGlyph,new Rectangle(0,0,Width,Height/2),Mix(back,faint,0.7f),TextFormatFlags.HorizontalCenter|TextFormatFlags.Bottom|TextFormatFlags.SingleLine);
    TextRenderer.DrawText(g,empty,Font,new Rectangle(0,Height/2+S(10),Width,S(24)),faint,Flat|TextFormatFlags.HorizontalCenter);
   }else{
    int first=Math.Max(0,(int)((scroll-pad)/pitch)),last=Math.Min(items.Count-1,(int)((scroll+Height)/pitch));
    foreach(int i in new[]{fade,hover})if(i>=first&&i<=last){float t=i==hover?hoverT:fadeT;if(t>0)Shape(g,Row(i,i*pitch),S(16),Mix(back,hot,t),Color.Empty);}
    if(index>=0){
     var r=Row(index,selY);
     Shape(g,r,S(16),mark,Mix(mark,accent,Focused?0.45f:0.2f));
     Shape(g,new RectangleF(r.X+S(4),r.Y+S(12),S(3),r.Height-S(24)),S(3),accent,Color.Empty);
    }
    for(int i=first;i<=last;i++)paint(g,Row(i,i*pitch),i);
    if(Max>0){
     float total=items.Count*pitch+pad*2f,h=Math.Max(S(28),Height*Height/total),y=(Height-h)*scroll/Max;
     Shape(g,new RectangleF(Width-S(7),y+S(3),S(4),h-S(6)),S(4),Mix(back,sub,dragging?0.6f:0.3f),Color.Empty);
    }
   }
   if(overlay!=null)overlay(g);
  }
 }

 static bool roundMenus;
 class DarkRenderer:ToolStripProfessionalRenderer {
  protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){using(var b=new SolidBrush(menuBg))e.Graphics.FillRectangle(b,e.AffectedBounds);}
  protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
   if(e.Item.Selected&&e.Item.Enabled)Shape(e.Graphics,new RectangleF(S(5),0.5f,e.Item.Width-S(10),e.Item.Height-1),S(12),select,Color.Empty);
  }
  protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){}
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
   bool hint=e.Text!=e.Item.Text;
   e.TextColor=!e.Item.Enabled?faint:hint?sub:e.Text.StartsWith("删除")?danger:ink;base.OnRenderItemText(e);
  }
  protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
   using(var pen=new Pen(line))e.Graphics.DrawLine(pen,S(12),e.Item.Height/2,e.Item.Width-S(12),e.Item.Height/2);
  }
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){if(!roundMenus)using(var pen=new Pen(line))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
 }
 // Windows 11 上菜单使用系统圆角和阴影；Windows 10 上调用失败，保留方角描边。
 ContextMenuStrip Popup(){
  var m=new ContextMenuStrip{ShowImageMargin=false,Renderer=new DarkRenderer(),BackColor=menuBg,ForeColor=ink,Font=Font,Padding=new Padding(0,S(5),0,S(5))};
  m.HandleCreated+=delegate{int round=3,edge=Ref(line);if(DwmSetWindowAttribute(m.Handle,33,ref round,4)==0){roundMenus=true;DwmSetWindowAttribute(m.Handle,34,ref edge,4);}};
  return m;
 }
 ToolStripMenuItem Entry(ToolStrip menu,string text,Action a){
  var item=new ToolStripMenuItem(text,null,(s,v)=>Run(a)){Padding=new Padding(S(10),S(5),S(10),S(5))};
  menu.Items.Add(item);return item;
 }
 T At<T>(Control parent,T control,int x,int y,int w,int h) where T:Control{
  control.SetBounds(S(x),S(y),S(w),S(h));parent.Controls.Add(control);return control;
 }
 Label Caption(Control parent,string text){
  var l=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=sub};parent.Controls.Add(l);return l;
 }
 Frame Field(Control parent,TextBox c,int glyph=0){
  c.BorderStyle=BorderStyle.None;
  var f=new Frame{glyph=glyph};f.Hold(c);parent.Controls.Add(f);return f;
 }
 FlatButton Btn(Control parent,string text,string icon,int mode,Action a){
  var b=new FlatButton{Text=text,icon=icon,mode=mode,Font=Font,ForeColor=ink};
  if(a!=null)b.Click+=delegate{Run(a);};
  parent.Controls.Add(b);return b;
 }

 // 布局：左侧边栏 | 中间模型列表 | 右侧详情面板；信息抽屉从底部展开
 Panel side=new Panel(),main=new Panel(),center=new Panel(),top=new Panel(),detail=new Panel(),divider=new Panel();
 Card drawer=new Card();
 Rows nav=new Rows(),list=new Rows(),sets=new Rows();
 Card service=new Card();
 Segments sizesBar=new Segments();
 FlatButton stop,chat,logBtn,refresh,open,copy,saveBtn,saveAsBtn,start,restore,clearBtn,closeBtn;
 Frame searchBox,ctxBox,extraBox;
 Label ctxLabel,gpuLabel,expertsLabel,extraLabel;
 Font bold,small,nameFont,titleFont;
 ToolTip tips=new ToolTip();
 static readonly int[] contexts={4096,8192,16384,32768,65536,131072,262144};
 string running,runCtx,stateText="",headName="",headPath="",toastText;
 int light=-1;
 float headT=1,drawerT,toastT;
 bool drawerOpen;
 DateTime toastUntil;
 Func<bool> headTick,drawerTick,toastTick,pulseTick;
 Item Model{get{return list.Selected as Item;}}
 Item Preset{get{return sets.Selected as Item;}}

 Manager(){
  Text="LocalLLM";StartPosition=FormStartPosition.CenterScreen;
  AutoScaleMode=AutoScaleMode.None;HandleCreated+=delegate{TitleBar(this);};
  ClientSize=new Size(S(1200),S(780));MinimumSize=new Size(S(1040),S(700));BackColor=baseC;ForeColor=ink;
  Font=new Font("Microsoft YaHei UI",9);bold=new Font(Font,FontStyle.Bold);small=new Font("Microsoft YaHei UI",8);
  nameFont=new Font("Microsoft YaHei UI",10,FontStyle.Bold);titleFont=new Font("Microsoft YaHei UI",15,FontStyle.Bold);
  KeyPreview=true;DoubleBuffered=true;
  main.Dock=DockStyle.Fill;Controls.Add(main);
  side.Dock=DockStyle.Left;side.Width=S(240);Controls.Add(side);
  center.Dock=DockStyle.Fill;main.Controls.Add(center);
  divider.Dock=DockStyle.Right;divider.Width=S(6);main.Controls.Add(divider);
  detail.Dock=DockStyle.Right;detail.Width=S(372);main.Controls.Add(detail);
  list.Dock=DockStyle.Fill;center.Controls.Add(list);
  top.Dock=DockStyle.Top;top.Height=S(84);center.Controls.Add(top);
  drawer.Dock=DockStyle.Bottom;drawer.Height=0;drawer.inset=S(10);drawer.fill=Color.FromArgb(27,27,33);drawer.edge=Color.FromArgb(46,46,56);center.Controls.Add(drawer);
  center.Padding=new Padding(S(16),0,S(10),S(10));
  side.BackColor=sideC;main.BackColor=center.BackColor=top.BackColor=divider.BackColor=baseC;detail.BackColor=panelC;
  foreach(var p in new Control[]{side,main,center,top,detail,divider})typeof(Control).GetProperty("DoubleBuffered",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(p,true,null);
  BuildSide();BuildCenter();BuildDetail();BuildDrawer();BuildDivider();
  KeyDown+=(o,e)=>{
   if(e.KeyCode==Keys.F2)Run(Rename);
   if(e.KeyCode==Keys.F5)Run(Reload);
   if(e.Control&&e.KeyCode==Keys.F){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}
   if(e.Control&&e.KeyCode==Keys.L){ToggleDrawer();e.SuppressKeyPress=true;}
   if(e.KeyCode==Keys.Escape&&search.Focused&&search.Text.Length>0){search.Clear();e.SuppressKeyPress=true;}
  };
  info=new Label();info.TextChanged+=delegate{Note(info.Text);};
  if(File.Exists(Meta))names=new Dictionary<string,string>(json.Deserialize<Dictionary<string,string>>(File.ReadAllText(Meta)),StringComparer.OrdinalIgnoreCase);
  InitSizes();LoadDatabase();Reload();Log("选择左侧分组和中间的模型，在右侧调整参数或切换配置。");
  // 窗口淡入
  Opacity=0;
  Shown+=delegate{LayoutAll();Poll();timer.Start();Animate(()=>{if(IsDisposed)return false;Opacity=Math.Min(1,Opacity+0.1);return Opacity<1;});};
  timer.Interval=4000;timer.Tick+=delegate{Poll();};
  FormClosing+=delegate{PersistSizes();};
 }
 void LayoutAll(){LayoutSide();LayoutTop();LayoutDetail();LayoutDrawer();}

 // ── 侧边栏：品牌、分组导航、服务卡片 ──
 void BuildSide(){
  side.Paint+=(o,e)=>{
   var g=e.Graphics;var tile=new Rectangle(S(20),S(22),S(36),S(36));
   var m=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var p=Round(tile,S(14)))using(var b=new LinearGradientBrush(tile,accent,violet,45f))g.FillPath(b,p);
   g.SmoothingMode=m;
   TextRenderer.DrawText(g,"L",nameFont,tile,Color.White,Flat|TextFormatFlags.HorizontalCenter);
   TextRenderer.DrawText(g,"LocalLLM",nameFont,new Rectangle(S(66),S(20),side.Width-S(76),S(22)),ink,Flat);
   TextRenderer.DrawText(g,"本地模型管理",small,new Rectangle(S(66),S(41),side.Width-S(76),S(18)),faint,Flat);
   TextRenderer.DrawText(g,"模型库",small,new Rectangle(S(24),S(82),S(120),S(20)),faint,Flat);
  };
  nav.back=sideC;nav.hot=Color.FromArgb(36,36,43);nav.mark=Color.FromArgb(40,42,64);nav.pitch=S(40);nav.pad=S(4);nav.gap=S(4);nav.Font=Font;
  nav.paint=(g,r,i)=>{
   string name=(string)nav.items[i];bool on=i==nav.index;var fore=on?ink:sub;
   TextRenderer.DrawText(g,name=="全部"?"\uE8F1":"\uE8B7",Glyphs,new Rectangle(r.X+S(16),r.Y,S(18),r.Height),on?accentHot:faint,Flat|TextFormatFlags.HorizontalCenter);
   int n;counts.TryGetValue(name,out n);string count=n.ToString();int cw=Measure(g,count,small);
   TextRenderer.DrawText(g,name=="全部"?"全部模型":name,on?bold:Font,new Rectangle(r.X+S(44),r.Y,r.Width-S(64)-cw,r.Height),fore,Flat);
   TextRenderer.DrawText(g,count,small,new Rectangle(r.Right-S(14)-cw,r.Y,cw+S(2),r.Height),on?accentHot:faint,Flat);
  };
  nav.changed=()=>{if(rendering||nav.index<0)return;group=(string)nav.items[nav.index];DrawModels();};
  side.Controls.Add(nav);
  service.fill=Color.FromArgb(33,33,40);service.edge=Color.FromArgb(46,46,56);side.Controls.Add(service);
  stop=Btn(service,"停止","\uE71A",1,Stop);
  chat=Btn(service,"打开聊天","\uE8F2",1,()=>{if(Instance()==null)throw new Exception("请先启动模型");Process.Start(Url);});
  logBtn=Btn(service,"信息日志","\uE8A5",0,ToggleDrawer);
  tips.SetToolTip(logBtn,"Ctrl+L");
  stop.Enabled=chat.Enabled=false;
  service.Paint+=(o,e)=>{
   var g=e.Graphics;int w=service.Width;
   var c=light==2?green:light==1?amber:light==3?danger:faint;
   Dot(g,S(24),S(27),c,service.fill,light==1);
   string head=light==2?"服务运行中":light==1?"正在加载模型":light==3?"服务不可用":light==0?"服务已停止":"正在检查服务…";
   TextRenderer.DrawText(g,head,bold,new Rectangle(S(38),S(16),w-S(52),S(22)),ink,Flat);
   string line2=running!=null?title(running):light==3?stateText:"选择模型后点击「启动 / 应用」";
   TextRenderer.DrawText(g,line2,Font,new Rectangle(S(16),S(46),w-S(32),S(20)),running!=null?ink:sub,Flat);
   string line3=(running!=null&&runCtx!=""?runCtx+" tokens  ·  ":"API  ")+"端口 8080";
   TextRenderer.DrawText(g,line3,small,new Rectangle(S(16),S(68),w-S(32),S(18)),faint,Flat);
  };
  pulseTick=()=>{service.Invalidate(new Rectangle(0,0,S(48),S(52)));list.Invalidate();return light==1;};
  side.Resize+=delegate{LayoutSide();};
 }
 void LayoutSide(){
  int w=side.Width,h=S(196);
  service.SetBounds(S(12),side.Height-S(12)-h,w-S(24),h);
  nav.SetBounds(S(8),S(104),w-S(16),Math.Max(0,service.Top-S(116)));
  int cw=service.Width-S(32),half=(cw-S(8))/2;
  stop.SetBounds(S(16),S(100),half,S(34));chat.SetBounds(S(16)+half+S(8),S(100),cw-half-S(8),S(34));
  logBtn.SetBounds(S(10),S(146),service.Width-S(20),S(36));
 }

 // ── 中间：标题、搜索、模型卡片列表 ──
 void BuildCenter(){
  top.Paint+=(o,e)=>{
   var g=e.Graphics;
   TextRenderer.DrawText(g,group=="全部"?"全部模型":group,titleFont,new Rectangle(0,S(14),searchBox.Left-S(16),S(34)),ink,Flat);
   int total=group=="全部"?models.Count:models.Count(a=>a.group==group);
   string line=total+" 个模型"+(search.Text.Trim().Length>0?"  ·  筛选出 "+list.items.Count+" 个":"");
   TextRenderer.DrawText(g,line,Font,new Rectangle(S(2),S(50),searchBox.Left-S(16),S(20)),faint,Flat);
  };
  searchBox=Field(top,search,3);
  SendMessage(search.Handle,0x1501,(IntPtr)1,"搜索模型  Ctrl+F");
  search.TextChanged+=delegate{DrawModels();};
  refresh=Btn(top,"","\uE72C",1,()=>{Reload();Note("已刷新模型和配置");});
  tips.SetToolTip(refresh,"刷新  F5");
  var folders=Popup();
  Entry(folders,"模型目录",()=>Process.Start(Library));
  Entry(folders,"配置目录",()=>Process.Start(Backups));
  Entry(folders,"日志目录",()=>Process.Start(Logs));
  open=Btn(top,"打开目录","\uE8B7",1,null);open.caret=true;
  open.Click+=delegate{folders.Show(open,new Point(0,open.Height+S(6)));};
  open.Disposed+=delegate{folders.Dispose();};
  top.Resize+=delegate{LayoutTop();};
  list.back=baseC;list.hot=Color.FromArgb(39,39,47);list.mark=Color.FromArgb(43,45,68);list.pitch=S(76);list.pad=S(2);list.gap=S(8);list.Font=Font;
  list.paint=PaintModel;list.overlay=PaintToast;
  list.changed=ModelChanged;
  list.activated=()=>ctx.Focus();
  var menu=Popup();list.Disposed+=delegate{menu.Dispose();};
  list.menu=p=>{
   while(menu.Items.Count>0)menu.Items[0].Dispose();
   Entry(menu,"重命名",RenameModel).ShortcutKeyDisplayString="F2";
   Entry(menu,"将当前参数另存为新配置",NewPreset);
   Entry(menu,"查看模型文件",()=>{Require();Process.Start(Path.GetDirectoryName(current));});
   menu.Items.Add(new ToolStripSeparator());
   Entry(menu,"卸载模型（释放内存和显存）…",Unload);
   Entry(menu,"删除模型文件…",DeleteFiles);
   menu.Show(list,p);
  };
  toastTick=()=>{float t=DateTime.Now<toastUntil?1:0;toastT=Ease(toastT,t);list.Invalidate();return toastT>0||t>0;};
 }
 void LayoutTop(){
  int y=S(24),h=S(36),x=top.Width;
  open.Text=top.Width<S(480)?"":"打开目录";
  open.SetBounds(x-open.Need(),y,open.Need(),h);x=open.Left-S(8);
  refresh.SetBounds(x-S(36),y,S(36),h);x=refresh.Left-S(8);
  int w=Math.Max(S(120),Math.Min(S(280),x-S(170)));
  searchBox.SetBounds(x-w,y,w,h);top.Invalidate();
 }
 static readonly Color[] hues={Color.FromArgb(124,140,255),Color.FromArgb(92,184,240),Color.FromArgb(108,208,150),Color.FromArgb(238,186,98),Color.FromArgb(240,136,178),Color.FromArgb(176,132,255)};
 void PaintModel(Graphics g,Rectangle r,int i){
  var a=(Item)list.items[i];bool live=running!=null&&SamePath(a.path,running);
  string family=Regex.Match(a.name,@"^[A-Za-z]+").Value;if(family.Length==0)family=a.name.Length>0?a.name.Substring(0,1):"?";
  var hue=hues[family.ToLowerInvariant().Sum(ch=>(int)ch)%hues.Length];
  var tile=new Rectangle(r.X+S(18),r.Y+(r.Height-S(42))/2,S(42),S(42));
  Shape(g,tile,S(16),Mix(baseC,hue,0.2f),Color.Empty);
  TextRenderer.DrawText(g,family.Substring(0,1).ToUpperInvariant(),nameFont,tile,hue,Flat|TextFormatFlags.HorizontalCenter);
  int x=tile.Right+S(16),right=r.Right-S(18);
  int sw=Measure(g,a.stamp,Font);
  TextRenderer.DrawText(g,a.stamp,Font,new Rectangle(right-sw-S(2),r.Y+S(14),sw+S(4),S(22)),sub,Flat|TextFormatFlags.Right);
  int nw=Math.Min(Measure(g,a.name,nameFont)+S(2),right-sw-S(110)-x);
  TextRenderer.DrawText(g,a.name,nameFont,new Rectangle(x,r.Y+S(12),Math.Max(0,nw),S(24)),ink,Flat);
  if(live){
   var c=light==2?green:amber;string tag=light==2?"运行中":"加载中";
   int px=x+nw+S(10),pw=Measure(g,tag,small)+S(28),py=r.Y+S(14);
   Shape(g,new Rectangle(px,py,pw,S(20)),S(20),Mix(baseC,c,0.16f),Color.Empty);
   var m=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   if(light==1){float p=(Environment.TickCount%1400)/1400f;using(var b=new SolidBrush(Mix(Mix(baseC,c,0.16f),c,1-p)))g.FillEllipse(b,px+S(8),py+S(6),S(8),S(8));}
   else using(var b=new SolidBrush(c))g.FillEllipse(b,px+S(8),py+S(6),S(8),S(8));
   g.SmoothingMode=m;
   TextRenderer.DrawText(g,tag,small,new Rectangle(px+S(20),py,pw-S(20),S(20)),c,Flat);
  }
  int y=r.Y+S(42);
  var q=quant.Match(title(a.path));
  if(q.Success)x=Pill(g,q.Value.ToUpperInvariant(),small,x,y,Color.FromArgb(44,47,74),accentHot);
  if(a.kind=="分片")x=Pill(g,"分片",small,x,y,Color.FromArgb(52,44,72),Color.FromArgb(196,170,250));
  string meta=Ctx(a.profile)+" 上下文  ·  GPU "+a.profile.Gpu+"  ·  CPU 专家 "+a.profile.Experts+(group=="全部"?"  ·  "+a.group:"");
  TextRenderer.DrawText(g,meta,small,new Rectangle(x+S(2),y,Math.Max(0,right-x),S(20)),faint,Flat);
 }
 void Toast(string text){toastText=text;toastUntil=DateTime.Now.AddMilliseconds(2800);Animate(toastTick);}
 void PaintToast(Graphics g){
  if(toastT<=0||string.IsNullOrEmpty(toastText))return;
  int tw=Math.Min(Measure(g,toastText,Font),list.Width-S(120)),w=tw+S(58),h=S(42);
  var r=new Rectangle(list.Width-w-S(14),(int)(list.Height-toastT*(h+S(14))),w,h);
  Shape(g,r,S(18),Color.FromArgb(52,52,64),Color.FromArgb(72,72,90));
  TextRenderer.DrawText(g,"\uE73E",Glyphs,new Rectangle(r.X+S(14),r.Y,S(18),h),green,Flat|TextFormatFlags.HorizontalCenter);
  TextRenderer.DrawText(g,toastText,Font,new Rectangle(r.X+S(42),r.Y,tw+S(4),h),ink,Flat);
 }

 // ── 右侧：模型详情、参数、配置列表 ──
 void BuildDetail(){
  headTick=()=>{headT=Ease(headT,1);detail.Invalidate(new Rectangle(0,0,detail.Width,S(84)));return headT<1;};
  detail.Paint+=(o,e)=>{
   var g=e.Graphics;int x0=S(22),w=detail.Width-S(44),dy=(int)((1-headT)*S(8));
   TextRenderer.DrawText(g,headName,nameFont,new Rectangle(x0,S(20)+dy,w,S(26)),Mix(panelC,ink,headT),Flat);
   TextRenderer.DrawText(g,headPath,small,new Rectangle(x0,S(48)+dy,w-S(36),S(20)),Mix(panelC,faint,headT),Flat&~TextFormatFlags.EndEllipsis|TextFormatFlags.PathEllipsis);
   using(var pen=new Pen(line)){g.DrawLine(pen,x0,S(84),x0+w,S(84));g.DrawLine(pen,x0,restore.Top-S(12),x0+w,restore.Top-S(12));}
   TextRenderer.DrawText(g,"参数",bold,new Rectangle(x0,S(96),w,S(24)),ink,Flat);
   TextRenderer.DrawText(g,"配置",bold,new Rectangle(x0,restore.Top,w,restore.Height),ink,Flat);
   int bw=Measure(g,"配置",bold);string n=presets.Count.ToString();
   Shape(g,new Rectangle(x0+bw+S(8),restore.Top+(restore.Height-S(18))/2,Measure(g,n,small)+S(12),S(18)),S(18),field,Color.Empty);
   TextRenderer.DrawText(g,n,small,new Rectangle(x0+bw+S(8),restore.Top+(restore.Height-S(18))/2,Measure(g,n,small)+S(12),S(18)),sub,Flat|TextFormatFlags.HorizontalCenter);
  };
  copy=Btn(detail,"","\uE8C8",0,()=>{if(Model==null)return;Clipboard.SetText(Model.path);Note("已复制模型路径");});
  tips.SetToolTip(copy,"复制路径");
  ctxLabel=Caption(detail,"上下文长度");
  sizesBar.items=contexts.Select(n=>n/1024+"K").ToArray();sizesBar.Font=small;detail.Controls.Add(sizesBar);
  sizesBar.picked=k=>{ctx.Text=contexts[k].ToString();};
  ctxBox=Field(detail,ctx);
  ctx.TextChanged+=delegate{int n;sizesBar.Set(int.TryParse(ctx.Text.Trim(),out n)?Array.IndexOf(contexts,n):-1);};
  ctx.KeyPress+=(o,e)=>{if(!char.IsDigit(e.KeyChar)&&!char.IsControl(e.KeyChar))e.Handled=true;};
  gpuLabel=Caption(detail,"GPU 层数");detail.Controls.Add(gpu);
  expertsLabel=Caption(detail,"CPU 专家层数");detail.Controls.Add(experts);
  extraLabel=Caption(detail,"附加参数");
  extra.Multiline=true;extra.ScrollBars=ScrollBars.Vertical;extraBox=Field(detail,extra);
  saveBtn=Btn(detail,"保存","\uE74E",1,()=>{Require();SaveProfile();});
  saveAsBtn=Btn(detail,"另存为…","\uE792",1,NewPreset);
  start=Btn(detail,"启动 / 应用","\uE768",2,()=>{Require();Apply();});
  restore=Btn(detail,"","\uE81C",0,RecoverProfile);
  tips.SetToolTip(restore,"恢复已删除的配置");
  sets.back=panelC;sets.hot=Color.FromArgb(45,45,54);sets.mark=Color.FromArgb(49,51,78);sets.pitch=S(60);sets.pad=S(2);sets.gap=S(6);sets.Font=Font;
  sets.empty="没有配置";
  sets.paint=PaintPreset;sets.changed=PresetChanged;sets.activated=()=>Run(RenamePreset);
  var menu=Popup();sets.Disposed+=delegate{menu.Dispose();};
  sets.menu=p=>{
   var a=Preset;if(a==null)return;
   while(menu.Items.Count>0)menu.Items[0].Dispose();
   Entry(menu,"重命名",RenamePreset).ShortcutKeyDisplayString="F2";
   Entry(menu,"将当前参数另存为新配置",NewPreset);
   Entry(menu,"恢复已删除配置…",RecoverProfile);
   menu.Items.Add(new ToolStripSeparator());
   var del=Entry(menu,a.key=="active"?"删除当前配置并重置…":"删除"+a.kind+"…",DeleteProfile);
   del.Enabled=a.key!="active"||profiles.ContainsKey(current);
   menu.Show(sets,p);
  };
  detail.Controls.Add(sets);
  detail.Resize+=delegate{LayoutDetail();};
 }
 void LayoutDetail(){
  int x0=S(22),w=detail.Width-S(44),half=(w-S(12))/2;
  copy.SetBounds(x0+w-S(32),S(42),S(32),S(30));
  ctxLabel.SetBounds(x0,S(126),w,S(22));
  sizesBar.SetBounds(x0,S(152),w,S(34));
  ctxBox.SetBounds(x0,S(194),w,S(34));
  gpuLabel.SetBounds(x0,S(238),half,S(22));expertsLabel.SetBounds(x0+half+S(12),S(238),half,S(22));
  gpu.SetBounds(x0,S(262),half,S(34));experts.SetBounds(x0+half+S(12),S(262),half,S(34));
  extraLabel.SetBounds(x0,S(306),w,S(22));
  extraBox.SetBounds(x0,S(330),w,S(68));
  saveBtn.SetBounds(x0,S(410),half,S(36));saveAsBtn.SetBounds(x0+half+S(12),S(410),half,S(36));
  start.SetBounds(x0,S(454),w,S(42));
  restore.SetBounds(x0+w-S(32),S(522),S(32),S(30));
  sets.SetBounds(x0-S(4),S(560),w+S(8),Math.Max(0,detail.Height-S(570)));
  detail.Invalidate();
 }
 void PaintPreset(Graphics g,Rectangle r,int i){
  var a=(Item)sets.items[i];
  Color fill,fore;TagColors(a.kind,out fill,out fore);
  int tw=Measure(g,a.kind,small)+S(14);
  Pill(g,a.kind,small,r.Right-S(14)-tw,r.Y+S(10),fill,fore);
  TextRenderer.DrawText(g,a.name,bold,new Rectangle(r.X+S(18),r.Y+S(9),r.Width-S(40)-tw,S(22)),ink,Flat);
  string auto=Auto(a.profile),meta=a.name==auto?(a.stamp=="—"?"正在使用的参数":"保存于 "+a.stamp):auto+(a.stamp=="—"?"":"  ·  "+a.stamp);
  if(a.profile.Extra.Length>0)meta+="  ·  "+a.profile.Extra;
  TextRenderer.DrawText(g,meta,small,new Rectangle(r.X+S(18),r.Y+S(31),r.Width-S(32),S(18)),faint,Flat);
 }
 static void TagColors(string kind,out Color fill,out Color fore){
  switch(kind){
   case "当前":fill=Color.FromArgb(44,47,78);fore=accentHot;break;
   case "预设":fill=Color.FromArgb(36,60,50);fore=Color.FromArgb(140,214,170);break;
   default:fill=Color.FromArgb(50,50,60);fore=Color.FromArgb(178,178,192);break;
  }
 }
 void Head(string name,string path){
  if(name==headName&&path==headPath)return;
  headName=name;headPath=path;headT=0;Animate(headTick);
 }

 // ── 信息抽屉 ──
 void BuildDrawer(){
  drawer.Paint+=(o,e)=>{
   TextRenderer.DrawText(e.Graphics,"信息",bold,new Rectangle(S(20),S(16),S(200),S(32)),ink,Flat);
  };
  clearBtn=Btn(drawer,"清除","\uE74D",0,()=>events.Clear());
  closeBtn=Btn(drawer,"","\uE70D",0,ToggleDrawer);tips.SetToolTip(closeBtn,"收起  Ctrl+L");
  events.Multiline=true;events.ReadOnly=true;events.ScrollBars=ScrollBars.Vertical;events.BorderStyle=BorderStyle.None;
  events.BackColor=drawer.fill;events.ForeColor=sub;drawer.Controls.Add(events);Theme(events);
  drawerTick=()=>{float t=drawerOpen?1:0;drawerT=Ease(drawerT,t);drawer.Height=(int)Math.Round((S(sizes.Log)+drawer.inset)*drawerT);return drawerT!=t;};
  drawer.Resize+=delegate{LayoutDrawer();};
 }
 void LayoutDrawer(){
  int w=drawer.Width,h=S(sizes.Log);
  closeBtn.SetBounds(w-S(12)-S(34),S(16),S(34),S(32));
  clearBtn.SetBounds(closeBtn.Left-S(6)-clearBtn.Need(),S(16),clearBtn.Need(),S(32));
  events.SetBounds(S(20),S(56),w-S(32),Math.Max(0,h-S(56)));
 }
 void ToggleDrawer(){drawerOpen=!drawerOpen;Animate(drawerTick);if(drawerOpen)events.ScrollToCaret();}

 // ── 中栏与详情面板之间的分隔条，可拖动 ──
 void BuildDivider(){
  divider.Cursor=Cursors.VSplit;bool hot=false,dragging=false;int start=0,origin=0;float glow=0;
  Func<bool> tick=()=>{float t=hot||dragging?1:0;glow=Ease(glow,t);divider.Invalidate();return glow!=t;};
  divider.Paint+=(o,e)=>{if(glow>0)Shape(e.Graphics,new RectangleF(S(1),divider.Height/2f-S(24),S(4),S(48)),S(4),Mix(baseC,dragging?Color.White:accent,glow),Color.Empty);};
  divider.MouseEnter+=delegate{hot=true;Animate(tick);};
  divider.MouseLeave+=delegate{hot=false;Animate(tick);};
  divider.MouseDown+=(o,e)=>{if(e.Button!=MouseButtons.Left)return;if(e.Clicks==2){sizes.Detail=372;detail.Width=S(372);PersistSizes();return;}start=Cursor.Position.X;origin=detail.Width;dragging=true;divider.Capture=true;Animate(tick);};
  divider.MouseMove+=delegate{
   if(!dragging||!divider.Capture)return;
   detail.Width=Clamp(origin-(Cursor.Position.X-start),S(340),Math.Max(S(340),main.Width-S(460)));
   sizes.Detail=(int)Math.Round(detail.Width/scale);
  };
  divider.MouseCaptureChanged+=delegate{if(dragging&&!divider.Capture){dragging=false;PersistSizes();Animate(tick);}};
  divider.MouseUp+=delegate{divider.Capture=false;};
 }

 class Sizes {public int Detail=372,Log=200;}
 Sizes sizes=new Sizes();
 static string LayoutFile=Path.Combine(Home,@"data\layout.json");
 static int Clamp(int v,int min,int max){return Math.Max(min,Math.Min(v,max));}
 void PersistSizes(){
  try{
   File.WriteAllText(LayoutFile+".tmp",json.Serialize(sizes));
   if(File.Exists(LayoutFile))File.Replace(LayoutFile+".tmp",LayoutFile,null);else File.Move(LayoutFile+".tmp",LayoutFile);
  }catch(Exception e){Log("布局未保存："+e.Message);}
 }
 void InitSizes(){
  if(File.Exists(LayoutFile)){
   try{var saved=json.Deserialize<Sizes>(File.ReadAllText(LayoutFile));if(saved!=null)sizes=saved;}
   catch(Exception){Log("无法读取布局，使用默认大小。");}
  }
  sizes.Detail=Clamp(sizes.Detail,340,900);sizes.Log=Clamp(sizes.Log,140,600);
  detail.Width=S(sizes.Detail);
 }
 void Log(string s){events.AppendText(DateTime.Now.ToString("HH:mm:ss")+"    "+s+Environment.NewLine);}
 void Note(string s){Log(s);Toast(s);}

 static string Deleted=Path.Combine(Home,@"data\Deleted");
 static bool SamePath(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 static bool Matches(Running r,string path){return r!=null&&SamePath(r.model,path);}
 bool Ask(string title,string text){
  return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
 }
 void Unload(){
  Require();var a=Model;
  if(!Matches(Instance(),a.path))throw new Exception("该模型当前没有在此管理器的端口运行。");
  if(Halt(a.path)){Note("已卸载 "+a.name+"，模型文件和配置均已保留。");Poll();}
 }
 static void SafePath(string folder,string file){
  string root=Path.GetFullPath(folder).TrimEnd('\\')+@"\";
  string full=Path.GetFullPath(file);
  if(!SamePath(file,full)||!full.StartsWith(root,StringComparison.OrdinalIgnoreCase)||full.IndexOf(':',2)>=0)
   throw new IOException("路径超出允许范围。");
  for(string p=full;p!=null;p=Path.GetDirectoryName(p)){
   if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("请在资源管理器中处理链接文件或链接目录。");
  }
 }
 static List<string> ModelFiles(string path){
  SafePath(Library,path);
  if(!SamePath(Path.GetExtension(path),".gguf"))throw new IOException("仅支持 GGUF 文件");
  Match m=split.Match(path);
  if(!m.Success)return new List<string>{path};
  if(m.Groups[1].Value!="00001"||m.Groups[2].Value=="00000")throw new IOException("分片编号无效");
  var paths=new List<string>();
  for(int i=1;i<=int.Parse(m.Groups[2].Value);i++){
   string part=path.Substring(0,m.Index)+"-"+i.ToString("D5")+m.Value.Substring(6);
   if(!File.Exists(part))continue;
   SafePath(Library,part);paths.Add(part);
  }
  if(paths.Count==0)throw new IOException("模型文件不存在。");
  return paths;
 }
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 struct ShellOp{
  public IntPtr owner;
  public uint op;
  public IntPtr from,to;
  public ushort flags;
  public int aborted;
  public IntPtr mappings,title;
 }
 [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern int SHFileOperationW(ref ShellOp operation);
 void SendToBin(List<string> files){
  // FOF_ALLOWUNDO | FOF_WANTNUKEWARNING. Keep the shell's confirmation UI.
  var op=new ShellOp{owner=Handle,op=3,flags=0x4040};
  op.from=System.Runtime.InteropServices.Marshal.StringToHGlobalUni(String.Join("\0",files)+"\0");
  try{
   int result=SHFileOperationW(ref op);
   if(result!=0||op.aborted!=0)Note("Windows 已取消或未完成文件操作，请检查模型目录。");
   else Note("已通过 Windows 删除所选模型文件，保留了配置。");
  }finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(op.from);}
 }
 void CheckIdle(List<string> files){
  if(Matches(Instance(),files[0]))throw new Exception("模型正在运行。请先右键卸载模型，再删除文件。");
  foreach(string f in files)using(File.Open(f,FileMode.Open,FileAccess.Read,FileShare.None)){}
 }
 void DeleteFiles(){
  Require();var a=Model;if(a.key!=a.path)return;
  var files=ModelFiles(a.path);CheckIdle(files);
  var original=files.Select(f=>new FileInfo(f)).Select(f=>new {f.Length,f.LastWriteTimeUtc}).ToList();
  string list=String.Join("\n",files.Take(6).Select(f=>Path.GetFileName(f)))+(files.Count>6?"\n…\n"+Path.GetFileName(files.Last()):"");
  if(!Ask("删除模型文件",a.name+"\n"+Path.GetDirectoryName(a.path)+"\n\n"+list+
    "\n\n共 "+files.Count+" 个文件，"+(original.Sum(f=>f.Length)/1073741824.0).ToString("0.00")+" GiB。配置将保留。\n将请求移入 Windows 回收站，超出容量时可能永久删除。\n是否继续？"))return;
  var now=ModelFiles(a.path);
  if(!now.SequenceEqual(files)||!now.Select(f=>new FileInfo(f)).Select(f=>new {f.Length,f.LastWriteTimeUtc}).SequenceEqual(original))
   throw new IOException("文件发生变化，已取消操作。");
  CheckIdle(now);
  try{SendToBin(now);}finally{Reload();}
 }
 string TrashProfile(Item a){
  Directory.CreateDirectory(Deleted);
  string file=Path.Combine(Deleted,"deleted-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
  File.WriteAllText(file+".tmp",json.Serialize(new Dictionary<string,Profile>{{a.path,a.profile}}));
  File.Move(file+".tmp",file);
  return file;
 }
 void RemoveProfile(Item a){
  if(!SamePath(current,a.path))throw new Exception("请选择当前模型的配置");
  string key=a.key=="active"?"active|"+a.path:a.key;
  if(a.key=="active"){
   if(!profiles.ContainsKey(a.path))throw new Exception("当前模型已使用默认值。");
   if(!File.Exists(Db)||json.Serialize(Parse(File.ReadAllText(Db)))!=json.Serialize(profiles))throw new Exception("配置已变化，请重新打开管理器。");
   TrashProfile(a);
   var next=new Dictionary<string,Profile>(profiles,StringComparer.OrdinalIgnoreCase);
   next.Remove(a.path);string raw=json.Serialize(next);Commit(raw);profiles=next;Snapshot(raw);
  }else{
   string file=a.key.Split('|')[0];
   if(file!=Path.GetFileName(file)||(!file.StartsWith("preset-")&&!file.StartsWith("profiles-"))||!file.EndsWith(".json"))throw new IOException("配置路径不正确。");
   string path=Path.Combine(Backups,file);
   SafePath(Backups,path);
   var map=Parse(File.ReadAllText(path));
   if(!map.ContainsKey(a.path)||json.Serialize(map[a.path])!=json.Serialize(a.profile))throw new IOException("配置文件已变化，请刷新。");
   TrashProfile(a);map.Remove(a.path);
   if(map.Count==0)File.Delete(path);
   else{
    string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    File.WriteAllText(tmp,json.Serialize(map));
    File.Replace(tmp,path,null);
   }
  }
  if(names.ContainsKey(key))SetName(key,"");
  pickedPreset="active";LoadPresets();
 }
 void DeleteProfile(){
  Item a=Preset;if(a==null)throw new Exception("请先选择配置");
  string consequence=a.key=="active"?"当前参数将重置为默认值，不影响正在运行的服务。":"仅删除这条"+a.kind+"，不影响其他配置。";
  if(!Ask("删除配置",LabelFor(a.path)+"\n"+a.name+"    "+a.stamp+"\n\n"+consequence+"\n可从右键菜单恢复为预设。确认删除？"))return;
  RemoveProfile(a);Note("已删除配置："+a.name+"。可右键恢复。");
 }
 void RecoverProfile(){
  Require();
  if(!Directory.Exists(Deleted))throw new Exception("还没有已删除的配置。");
  using(var dlg=new OpenFileDialog{Title="选择已删除的配置，恢复为新预设",InitialDirectory=Deleted,Filter="已删除的配置|deleted-*.json",RestoreDirectory=true}){
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   SafePath(Deleted,dlg.FileName);
   Profile p;if(!Parse(File.ReadAllText(dlg.FileName)).TryGetValue(current,out p))throw new Exception("此配置属于其他模型。");
   string name=Prompt("恢复配置为新预设", "",Auto(p));if(name==null)return;
   pickedPreset=StorePreset(p,name);LoadPresets();Note("已恢复为新预设，当前设置未改变。");
  }
 }
 void Require(){if(Model==null)throw new Exception("请先选择模型");}
 static string Ctx(Profile p){return p.Context%1024==0?p.Context/1024+"K":p.Context.ToString();}
 string Alias(string k,string fallback){return names.ContainsKey(k)?names[k]:fallback;}
 string Auto(Profile p){return Ctx(p)+" · GPU "+p.Gpu+" · CPU "+p.Experts;}
 string LabelFor(string path){return Alias(path,title(path));}
 // ── 列表数据与选择 ──
 void Reload(){
  models.Clear();
  foreach(string path in Scan(Library).OrderBy(f=>f)){
   Profile p;if(!profiles.TryGetValue(path,out p))p=new Profile();
   string size;try{size=(Bytes(path)/1073741824.0).ToString("0.00")+" GiB";}catch(IOException){size="分片缺失";}
   var parts=path.Substring(Library.Length+1).Split('\\');
   models.Add(new Item{key=path,path=path,group=parts.Length==1?"未分组":parts[0],name=LabelFor(path),kind=split.IsMatch(path)?"分片":"GGUF",stamp=size,profile=p});
  }
  if(pickedModel==""&&current!=null)pickedModel=current;
  Groups();DrawModels();
 }
 void Groups(){
  var names=new List<object>{"全部"};
  foreach(var g in models.Select(a=>a.group).Distinct())names.Add(g);
  counts=models.GroupBy(a=>a.group).ToDictionary(x=>x.Key,x=>x.Count());counts["全部"]=models.Count;
  if(!names.Contains(group))group="全部";
  rendering=true;
  try{
   if(!nav.items.SequenceEqual(names))nav.Set(names,names.IndexOf(group));
   else{nav.Select(names.IndexOf(group));nav.Invalidate();}
  }finally{rendering=false;}
 }
 void DrawModels(){
  string q=search.Text.Trim();
  var shown=models.Where(a=>(group=="全部"||group==a.group)&&(a.name+" "+a.path+" "+a.group+" "+a.stamp+" "+Auto(a.profile)).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).Cast<object>().ToList();
  list.empty=q.Length>0?"没有符合条件的模型":"这个分组里没有 GGUF 模型";
  list.Set(shown,Math.Max(0,shown.FindIndex(o=>((Item)o).key==pickedModel)));
  top.Invalidate();
 }
 void ModelChanged(){
  var a=Model;
  if(a==null){Head("没有选中模型","");ctx.Clear();extra.Clear();gpu.Value=experts.Value=0;presets.Clear();sets.Set(new List<object>(),0);detail.Invalidate();return;}
  if(!SamePath(a.path,current))pickedPreset="active";
  current=a.path;pickedModel=a.key;Head(a.name,a.path);LoadPresets();
 }
 void LoadPresets(){
  presets.Clear();int skipped=0;
  Profile p;if(!profiles.TryGetValue(current,out p))p=new Profile();
  presets.Add(new Item{key="active",path=current,name=Alias("active|"+current,Auto(p)),kind="当前",stamp="—",group="当前",profile=p});
  foreach(string f in Directory.GetFiles(Backups,"*.json").OrderByDescending(f=>File.GetLastWriteTime(f))){
   string file=Path.GetFileName(f);if(!file.StartsWith("profiles-")&&!file.StartsWith("preset-"))continue;
   try{if(!Parse(File.ReadAllText(f)).TryGetValue(current,out p))continue;}catch(Exception){skipped++;continue;}
   string k=file+"|"+current;bool named=names.ContainsKey(k);
   presets.Add(new Item{key=k,path=current,name=Alias(k,Auto(p)),kind=file.StartsWith("preset-")?"预设":"备份",stamp=File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm"),group=named?"手动命名":"自动命名",profile=p});
  }
  if(skipped>0)Log("跳过无法读取的备份 "+skipped+" 个");
  sets.Set(presets.Cast<object>().ToList(),Math.Max(0,presets.FindIndex(x=>x.key==pickedPreset)));
  detail.Invalidate();
 }
 void PresetChanged(){var p=Preset;if(p==null)return;pickedPreset=p.key;Preview(p.profile);}

 string Prompt(string heading,string value,string fallback){
  using(var d=new Form{Text=heading,ClientSize=new Size(S(520),S(176)),BackColor=sideC,ForeColor=ink,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   d.HandleCreated+=delegate{TitleBar(d);};
   var panel=At(d,new Card(),12,10,496,104);
   Caption(panel,"名称").SetBounds(S(16),S(8),S(460),S(24));
   var t=new TextBox{Text=value,MaxLength=120};Field(panel,t).SetBounds(S(16),S(36),S(464),S(34));
   var hint=Caption(panel,"留空则使用自动名称：  "+fallback);hint.ForeColor=faint;hint.SetBounds(S(16),S(74),S(464),S(22));
   var ok=Btn(d,"确定","",2,null);ok.DialogResult=DialogResult.OK;
   var cancel=Btn(d,"取消","",1,null);cancel.DialogResult=DialogResult.Cancel;
   ok.SetBounds(S(508)-S(96),S(128),S(96),S(36));cancel.SetBounds(ok.Left-S(8)-S(88),S(128),S(88),S(36));
   d.AcceptButton=ok;d.CancelButton=cancel;
   return d.ShowDialog(this)==DialogResult.OK?t.Text.Trim():null;
  }
 }
 void SetName(string key,string value){
  if(value.Length==0)names.Remove(key);else names[key]=value;
  File.WriteAllText(Meta+".tmp",json.Serialize(names));
  if(File.Exists(Meta))File.Replace(Meta+".tmp",Meta,Meta+".bak");else File.Move(Meta+".tmp",Meta);
 }
 void RenameModel(){
  Require();var a=Model;string k=a.key;
  string s=Prompt("模型别名",Alias(k,""),title(a.path));
  if(s==null)return;
  string draft=extra.Text,ct=ctx.Text;decimal gl=gpu.Value,ex=experts.Value;
  SetName(k,s);pickedModel=a.key;Reload();
  extra.Text=draft;ctx.Text=ct;gpu.Value=gl;experts.Value=ex;Note(s==""?"已恢复自动命名":"名称已保存："+s);
 }
 void RenamePreset(){
  var a=Preset;if(a==null)throw new Exception("请先选择配置");
  string k=a.key=="active"?"active|"+current:a.key;
  string s=Prompt("配置名称",Alias(k,""),Auto(a.profile));
  if(s==null)return;
  string draft=extra.Text,ct=ctx.Text;decimal gl=gpu.Value,ex=experts.Value;
  SetName(k,s);pickedPreset=a.key;LoadPresets();
  extra.Text=draft;ctx.Text=ct;gpu.Value=gl;experts.Value=ex;Note(s==""?"已恢复自动命名":"名称已保存："+s);
 }
 void Rename(){if(sets.ContainsFocus)RenamePreset();else RenameModel();}
 string StorePreset(Profile p,string s){
  string file="preset-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json";
  string path=Path.Combine(Backups,file);
  File.WriteAllText(path+".tmp",json.Serialize(new Dictionary<string,Profile>{{current,p}}));File.Move(path+".tmp",path);
  string key=file+"|"+current;if(s.Length>0)SetName(key,s);return key;
 }
 void NewPreset(){
  Require();var p=Read();string s=Prompt("将当前参数另存为新配置","",Auto(p));
  if(s==null)return;
  pickedPreset=StorePreset(p,s);LoadPresets();Note("已另存为预设，未更改当前配置。");
 }
 Profile Read(){
  int n;if(current==null)throw new Exception("请选择模型");
  if(!int.TryParse(ctx.Text,out n)||n<1)throw new Exception("请输入有效的上下文长度");
  if(Regex.IsMatch(extra.Text,@"[""\r\n]|(?:^|\s)(?:--(?:host|port|model|api-key|log-file|ctx-size|n-cpu-moe|gpu-layers)|-m|-c|-ngl)(?:\s|=|$)"))throw new Exception("请移除附加参数中的引号、地址、模型或重复配置项");
  return new Profile{Context=n,Gpu=(int)gpu.Value,Experts=(int)experts.Value,Extra=extra.Text.Trim()};
 }
 static string Backups=Path.Combine(Home,@"data\Backups");
 static Dictionary<string,Profile> Parse(string raw){
  var map=json.Deserialize<Dictionary<string,Profile>>(raw);
  if(map==null||map.Values.Any(p=>p==null||p.Context<1||p.Gpu<0||p.Gpu>999||p.Experts<0||p.Experts>999||p.Extra==null))
   throw new InvalidDataException("配置缺失或数值无效");
  return new Dictionary<string,Profile>(map,StringComparer.OrdinalIgnoreCase);
 }
 static void Snapshot(string raw){
  Directory.CreateDirectory(Backups);
  string latest=Directory.GetFiles(Backups,"profiles-*.json").OrderByDescending(s=>s).FirstOrDefault();
  if(latest!=null&&File.ReadAllText(latest)==raw)return;
  string name=Path.Combine(Backups,"profiles-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json");
  File.WriteAllText(name+".tmp",raw);File.Move(name+".tmp",name);
 }
 static void Commit(string raw){
  File.WriteAllText(Db+".tmp",raw);
  if(File.Exists(Db))File.Replace(Db+".tmp",Db,null);else File.Move(Db+".tmp",Db);
 }
 void LoadDatabase(){
  Directory.CreateDirectory(Backups);
  if(File.Exists(Db)){
   string raw=File.ReadAllText(Db);
   try{profiles=Parse(raw);return;}catch(Exception){profiles.Clear();}
  }
  foreach(string path in Directory.GetFiles(Backups,"profiles-*.json").OrderByDescending(s=>s)){
   string raw=File.ReadAllText(path);
   try{profiles=Parse(raw);}catch(Exception){continue;}
   if(File.Exists(Db))File.Copy(Db,Path.Combine(Backups,"invalid-"+Guid.NewGuid().ToString("N")+".bak"));
   Commit(raw);info.Text="主配置缺失或损坏，已从最近的有效备份恢复。";return;
  }
  info.Text="暂无配置，请设置参数或从配置库中选择预设。";
 }
 void Preview(Profile p){
  ctx.Text=p.Context.ToString();gpu.Value=p.Gpu;experts.Value=p.Experts;extra.Text=p.Extra;
 }
 void SaveProfile(){
  Profile p=Read();
  var next=new Dictionary<string,Profile>(profiles,StringComparer.OrdinalIgnoreCase);
  next[current]=p;
  if(File.Exists(Db)){
   string raw=File.ReadAllText(Db);
   if(profiles.Count>0 && raw!=json.Serialize(next))Snapshot(raw);
   else if(profiles.Count==0 && raw.Trim()!="{}")File.Copy(Db,Path.Combine(Backups,"invalid-"+Guid.NewGuid().ToString("N")+".bak"));
  }
  string updated=json.Serialize(next);Commit(updated);profiles=next;Snapshot(updated);
  pickedPreset="active";Reload();
  info.Text="配置已保存并备份。点击「启动 / 应用」生效。";
 }
 string ArgsFor(Profile p){
  return "-m \""+current+"\" -ngl "+p.Gpu+(p.Experts>0?" --n-cpu-moe "+p.Experts:"")+" -c "+p.Context+" "+p.Extra+" --host 127.0.0.1 --port 8080 --log-file \""+Path.Combine(Logs,DateTime.Now.ToString("yyyyMMdd-HHmmss")+".log")+"\"";
 }
 class Running {public int pid;public string model,context;}
 static Running Instance(){
  using(var q=new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='llama-server.exe'"))
  using(var rows=q.Get())foreach(ManagementObject row in rows){
   if(!String.Equals((string)row["ExecutablePath"],Engine,StringComparison.OrdinalIgnoreCase))continue;
   string line=(string)row["CommandLine"]??"";
   var m=Regex.Match(line,@"\s-m\s+""?([^""]+?\.gguf)""?(?=\s|$)",RegexOptions.IgnoreCase);
   if(m.Success && m.Groups[1].Value.StartsWith(Library+@"\",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(line,@" --host 127\.0\.0\.1 --port 8080(\s|$)"))
    return new Running{pid=Convert.ToInt32(row["ProcessId"]),model=m.Groups[1].Value,context=Regex.Match(line,@" -c (\d+)").Groups[1].Value};
  }return null;
 }
 static bool Occupied(){return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e=>e.Port==8080);}
 // light：0 已停止，1 加载中，2 已就绪，3 端口冲突或出错
 class Probe {public string text,model,context;public int light;}
 static Probe Check(){
  var p=new Probe();Running r=Instance();
  if(r==null){p.light=Occupied()?3:0;p.text=p.light==3?"端口 8080 被其他服务占用":"服务已停止";return p;}
  p.model=r.model;p.context=r.context;p.light=1;
  string s="加载中";try{var req=WebRequest.Create(Url+"/health");req.Proxy=null;req.Timeout=1200;using(var resp=req.GetResponse()){s="已就绪";p.light=2;}}catch(WebException){}
  p.text=s+"  ·  "+r.context+" tokens  ·  "+title(r.model);return p;
 }
 static string Status(){return Check().text;}
 async void Poll(){
  if(busy)return;busy=true;
  try{
   var p=await Task.Run(()=>Check());
   if(!IsDisposed){Light(p.light,p.model,p.context);if(p.text!=stateText){stateText=p.text;Log(p.text);}}
  }catch(Exception e){if(!IsDisposed){Light(3,null,null);if(e.Message!=stateText){stateText=e.Message;Log(e.Message);}}}
  finally{busy=false;}
 }
 void Light(int value,string model,string context){
  if(value==light&&model==running&&context==runCtx)return;
  light=value;running=model;runCtx=context??"";stop.Enabled=chat.Enabled=model!=null;
  service.Invalidate();list.Invalidate();
  if(light==1)Animate(pulseTick);
 }
 bool Halt(string expected=null){
  Running r=Instance();if(expected!=null&&!Matches(r,expected))throw new Exception("运行的模型已变化，操作已取消。");
  if(r==null)return true;
  if(MessageBox.Show("停止 "+title(r.model)+"？当前生成会中断。","确认操作",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return false;
  using(var proc=Process.GetProcessById(r.pid)){
   var handle=proc.Handle;var check=Instance();
   if(check==null||check.pid!=r.pid||check.model!=r.model||proc.HasExited)throw new Exception("进程已变化，请重试");
   proc.Kill();if(!proc.WaitForExit(10000))throw new Exception("进程仍在退出");
  }return true;
 }
 void Stop(){if(Halt()){info.Text="已停止管理范围内的模型";Poll();}}
 void Apply(){
  var p=Read();if(Bytes(current)==0||!File.Exists(Engine))throw new Exception("请检查模型和引擎文件");
  string args=ArgsFor(p);
  if(!Halt())return;
  if(Occupied())throw new Exception("8080 端口已被占用");
  SaveProfile();
  Process.Start(new ProcessStartInfo(Engine,args){WorkingDirectory=Path.GetDirectoryName(Engine),UseShellExecute=false,CreateNoWindow=true});
  info.Text="正在启动 "+title(current)+"。如启动失败请查看日志。";Poll();
 }
 [STAThread]static int Main(string[] args){
  try{
   SetProcessDPIAware();using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;Application.EnableVisualStyles();
   if(args.Length==1 && args[0]=="--check"){
    using(var f=new Manager()){var p=f.Read();Console.WriteLine(f.models.Count+" "+f.ArgsFor(p));Console.WriteLine(Status());return 0;}
   }
   using(var mutex=new System.Threading.Mutex(false,@"Local\LocalLLM_Manager")){
    if(!mutex.WaitOne(0)){MessageBox.Show("管理器已打开");return 0;}
    Application.Run(new Manager());
   }return 0;
  }catch(Exception e){if(args.Length>0)Console.Error.WriteLine(e);else MessageBox.Show(e.Message,"LocalLLM");return 1;}
 }
}
