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
 TextBox ctx=new TextBox(),extra=new TextBox();
 Spin gpu=new Spin(),experts=new Spin();
 Label state,info,api,gpuLabel,expertsLabel,extraLabel;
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

 string current,group="全部",picked="";
 static string Meta=Path.Combine(Home,@"data\names.json");
 Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 class Item { public string key,path,group,name,kind,stamp;public Profile profile; }
 List<Item> all=new List<Item>();
 bool configs,rendering;
 Panel bar=new Panel(),filters=new Panel(),content=new Panel(),bottom=new Panel(),foot=new Panel(),head=new Panel();
 Card gridCard=new Card(),editor=new Card(),logCard=new Card();
 FlatButton libraryTab,configTab,add,ren,more,save,saveAs,clear;
 List<FlatButton> chips=new List<FlatButton>(),folded=new List<FlatButton>();
 List<FlatButton> tools=new List<FlatButton>();
 List<int> breaks=new List<int>();
 Frame ctxBox,extraBox;
 DataGridView grid=new DataGridView();
 TextBox search=new TextBox(),events=new TextBox();
 Font bold;
 string headName="",headPath="",running;
 int hoverRow=-1,fadeRow=-1,light=-1;
 float hoverT,fadeT,selPos,headT=1,indX,indW;
 Func<bool> hoverTick,selTick,headTick,barTick,pulseTick;
 Item selected{get{return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Item;}}
 void Run(Action a){try{a();}catch(Exception e){MessageBox.Show(this,e.Message,"LocalLLM");}}

 // 配色：深色 Material 风格，与 v2rayN 暗色主题一致。chrome 与 Windows 深色标题栏同色，内容放在圆角卡片上。
 static readonly Color chrome=Color.FromArgb(32,32,32),card=Color.FromArgb(40,40,40),cardEdge=Color.FromArgb(51,51,51),
  field=Color.FromArgb(49,49,49),hoverFill=Color.FromArgb(56,56,56),press=Color.FromArgb(66,66,66),rowHot=Color.FromArgb(47,47,47),
  line=Color.FromArgb(64,64,64),lineHot=Color.FromArgb(98,98,98),rowLine=Color.FromArgb(52,52,52),menuBg=Color.FromArgb(43,43,43),
  ink=Color.FromArgb(232,232,232),sub=Color.FromArgb(158,158,158),faint=Color.FromArgb(112,112,112),
  accent=Color.FromArgb(142,172,186),accentHot=Color.FromArgb(168,196,208),accentInk=Color.FromArgb(20,28,32),select=Color.FromArgb(54,65,71),
  green=Color.FromArgb(108,199,138),amber=Color.FromArgb(226,180,102),danger=Color.FromArgb(240,140,128);

 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int size);
 [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h,string app,string id);
 [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string s);
 static float scale=1;
 static int S(int x){return (int)Math.Round(x*scale);}
 static void TitleBar(Form f){int yes=1,shade=0x202020,round=2;DwmSetWindowAttribute(f.Handle,20,ref yes,4);DwmSetWindowAttribute(f.Handle,35,ref shade,4);DwmSetWindowAttribute(f.Handle,33,ref round,4);}
 static void Theme(Control c){c.HandleCreated+=delegate{SetWindowTheme(c.Handle,"DarkMode_Explorer",null);};if(c.IsHandleCreated)SetWindowTheme(c.Handle,"DarkMode_Explorer",null);}
 static Font glyphs,bigGlyph;
 static Font Glyphs{get{if(glyphs==null)glyphs=new Font("Segoe MDL2 Assets",10.5f);return glyphs;}}
 const TextFormatFlags Flat=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;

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
 static float Ease(float now,float target){float d=target-now;return Math.Abs(d)<0.02f?target:now+d*0.3f;}
 static float Glide(float now,float target){float d=target-now;return Math.Abs(d)<0.5f?target:now+d*0.3f;}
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

 // 圆角卡片
 class Card:Panel{
  public Card(){DoubleBuffered=true;ResizeRedraw=true;BackColor=card;}
  protected override void OnPaintBackground(PaintEventArgs e){
   e.Graphics.Clear(Parent==null?chrome:Parent.BackColor);
   Shape(e.Graphics,new RectangleF(0.5f,0.5f,Width-1,Height-1),S(16),card,cardEdge);
  }
 }

 // 按钮：0 工具栏，1 描边，2 主按钮，3 分组标签，4 视图切换。悬停和选中状态带渐变。
 class FlatButton:Button{
  public int mode;
  public string icon="",badge="";
  public bool on,caret;
  bool hover,down;
  float hot,sel;
  Func<bool> tick;
  public FlatButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint,true);tick=Tick;}
  bool Tick(){
   if(IsDisposed)return false;
   float h=hover?1:0,s=on?1:0;hot=Ease(hot,h);sel=Ease(sel,s);Invalidate();
   return hot!=h||sel!=s;
  }
  public void Snap(){sel=on?1:0;Invalidate();}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Animate(tick);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=down=false;Animate(tick);}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
  protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
  protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  int Measure(string s){return s.Length==0?0:TextRenderer.MeasureText(s,Font,new Size(4000,100),Flat).Width;}
  int Content(){
   int w=Measure(Text);
   if(icon.Length>0)w+=S(16)+(Text.Length>0?S(7):0);
   if(badge.Length>0)w+=S(6)+Measure(badge);
   if(caret)w+=S(14);
   return w;
  }
  public int Need(){return Content()+(mode==3?S(26):mode==0||mode==4?S(24):S(30));}
  protected override void OnPaint(PaintEventArgs e){
   if(sel!=(on?1:0)||hot!=(hover?1:0))Animate(tick);
   var g=e.Graphics;var under=Parent.BackColor;g.Clear(under);
   Color fill=Color.Empty,edge=Color.Empty,fore=ink,mark=ink;
   int top=0,h=Height;float d=S(12);
   if(mode==0||mode==4){
    h=Math.Min(Height,S(32));top=(Height-h)/2;
    if(hot>0)fill=Mix(under,hoverFill,hot);if(down)fill=press;
    if(mode==4)fore=mark=Mix(Mix(sub,ink,hot),accent,sel);
   }else if(mode==1){
    edge=Mix(line,lineHot,hot);fill=Mix(under,hoverFill,hot);if(down)fill=press;
   }else if(mode==2){
    fill=Mix(accent,accentHot,hot);if(down)fill=Mix(accent,accentInk,0.12f);fore=mark=accentInk;
   }else{
    d=Height;
    fill=Mix(Mix(under,hoverFill,hot),select,sel);edge=Mix(Mix(line,lineHot,hot),accent,sel);fore=mark=Mix(ink,accent,sel);
    if(down)fill=Mix(fill,press,0.6f);
   }
   if(!Enabled)fore=mark=faint;
   if(fill!=Color.Empty||edge!=Color.Empty)Shape(g,new RectangleF(0.5f,top+0.5f,Width-1,h-1),d,fill,edge);
   if(Focused&&ShowFocusCues)Shape(g,new RectangleF(1.5f,top+1.5f,Width-3,h-3),d,Color.Empty,accent);
   int x=(Width-Content())/2;
   if(icon.Length>0){
    TextRenderer.DrawText(g,icon,Glyphs,new Rectangle(x,top,S(16),h),mark,Flat|TextFormatFlags.HorizontalCenter);
    x+=S(16)+(Text.Length>0?S(7):0);
   }
   int tw=Measure(Text);
   TextRenderer.DrawText(g,Text,Font,new Rectangle(x,top,Math.Max(0,Width-x),h),fore,Flat&~TextFormatFlags.EndEllipsis);x+=tw;
   if(badge.Length>0){int bw=Measure(badge);TextRenderer.DrawText(g,badge,Font,new Rectangle(x+S(6),top,Math.Max(0,Width-x-S(6)),h),Mix(faint,accent,sel),Flat&~TextFormatFlags.EndEllipsis);x+=S(6)+bw;}
   if(caret)Chevron(g,x+S(9),top+h/2,false,mark);
  }
 }

 // 输入框外框：0 文本，1 下拉，2 数字，3 搜索。聚焦时边框渐变为强调色，底部下划线从中间展开。
 class Frame:Panel{
  public Control inner;
  public int glyph;
  public Action drop;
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
  int Side{get{return glyph==1||glyph==2?S(26):0;}}
  protected override void OnLayout(LayoutEventArgs e){
   base.OnLayout(e);if(inner==null)return;
   int left=glyph==3?S(32):S(11);var t=inner as TextBox;
   if(t!=null&&t.Multiline)inner.SetBounds(left,S(7),Width-left-S(4),Height-S(14));
   else inner.SetBounds(left,(Height-inner.Height)/2,Width-left-Side-S(8),inner.Height);
  }
  int Part(Point p){if(Side==0||p.X<Width-Side)return 0;return glyph==1||p.Y<Height/2?1:2;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hot=true;Animate(tick);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=false;part=0;Animate(tick);}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int p=Part(e.Location);if(p!=part){part=p;Cursor=p>0?Cursors.Hand:Cursors.IBeam;Invalidate();}}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);if(e.Button!=MouseButtons.Left||inner==null)return;
   int p=Part(e.Location);inner.Focus();
   if(p>0&&glyph==1&&drop!=null)drop();
   if(p>0&&glyph==2)((Spin)this).Step(p==1?1:-1);
  }
  protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(glyph==2)((Spin)this).Step(e.Delta>0?1:-1);}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(Parent.BackColor);
   Shape(g,new RectangleF(0.5f,0.5f,Width-1,Height-1),S(12),Mix(field,Color.FromArgb(53,53,53),hotT),Mix(Mix(line,lineHot,hotT),accent,focT));
   if(focT>0){float w=(Width-S(12))*focT;Shape(g,new RectangleF((Width-w)/2,Height-S(3),w,S(2)),S(2),accent,Color.Empty);}
   int x=Width-Side;
   if(glyph==3)TextRenderer.DrawText(g,"\uE721",Glyphs,new Rectangle(S(10),0,S(16),Height),Mix(sub,accent,focT),Flat|TextFormatFlags.HorizontalCenter);
   if(Side>0)using(var pen=new Pen(line))g.DrawLine(pen,x,S(7),x,Height-S(8));
   if(glyph==1){
    if(part==1)Shape(g,new RectangleF(x+S(3),S(4),Side-S(7),Height-S(9)),S(8),hoverFill,Color.Empty);
    Chevron(g,x+Side/2,Height/2,false,part==1?accent:sub);
   }
   if(glyph==2){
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
 static bool roundMenus;
 class DarkRenderer:ToolStripProfessionalRenderer {
  protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){using(var b=new SolidBrush(menuBg))e.Graphics.FillRectangle(b,e.AffectedBounds);}
  protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
   if(e.Item.Selected&&e.Item.Enabled)Shape(e.Graphics,new RectangleF(S(5),0.5f,e.Item.Width-S(10),e.Item.Height-1),S(10),select,Color.Empty);
  }
  protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){}
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
   bool hint=e.Text!=e.Item.Text;var item=e.Item as ToolStripMenuItem;
   e.TextColor=!e.Item.Enabled?faint:hint?sub:e.Text.StartsWith("删除")?danger:item!=null&&item.Checked?accent:ink;base.OnRenderItemText(e);
  }
  protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
   using(var pen=new Pen(line))e.Graphics.DrawLine(pen,S(12),e.Item.Height/2,e.Item.Width-S(12),e.Item.Height/2);
  }
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){if(!roundMenus)using(var pen=new Pen(line))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
 }
 // Windows 11 上菜单使用系统圆角和阴影；Windows 10 上调用失败，保留方角描边。
 ContextMenuStrip Popup(){
  var m=new ContextMenuStrip{ShowImageMargin=false,Renderer=new DarkRenderer(),BackColor=menuBg,ForeColor=ink,Font=Font,Padding=new Padding(0,S(5),0,S(5))};
  m.HandleCreated+=delegate{int round=3,edge=0x404040;if(DwmSetWindowAttribute(m.Handle,33,ref round,4)==0){roundMenus=true;DwmSetWindowAttribute(m.Handle,34,ref edge,4);}};
  return m;
 }
 ToolStripMenuItem Entry(ToolStrip menu,string text,Action a){
  var item=new ToolStripMenuItem(text,null,(s,v)=>Run(a)){Padding=new Padding(S(10),S(5),S(10),S(5))};
  menu.Items.Add(item);return item;
 }
 T At<T>(Control parent,T control,int x,int y,int w,int h) where T:Control{
  control.SetBounds(S(x),S(y),S(w),S(h));parent.Controls.Add(control);return control;
 }
 Label Caption(Control parent,string text,int x,int y,int w){
  return At(parent,new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=sub},x,y,w,28);
 }
 Frame Field(Control parent,TextBox c,int x,int y,int w,int h,int glyph=0){
  c.BorderStyle=BorderStyle.None;
  var f=new Frame{glyph=glyph};f.Hold(c);return At(parent,f,x,y,w,h);
 }
 FlatButton Btn(Control parent,string text,string icon,int mode,Action a){
  var b=new FlatButton{Text=text,icon=icon,mode=mode,Font=Font,ForeColor=ink};
  if(a!=null)b.Click+=delegate{Run(a);};
  parent.Controls.Add(b);return b;
 }
 FlatButton Tool(string text,string icon,Action a){var b=Btn(bar,text,icon,0,a);tools.Add(b);return b;}
 void Gap(){tools.Add(null);}
 void LayoutBar(){
  int x=S(8);breaks.Clear();
  foreach(var b in tools){
   if(b==null){breaks.Add(x+S(5));x+=S(11);continue;}
   b.SetBounds(x,0,b.Need(),bar.Height-S(4));x+=b.Width+S(1);
  }
  bar.Invalidate();
 }
 // 视图切换下方的指示条滑动到当前视图
 void Indicator(bool snap){
  if(snap){var t=configs?configTab:libraryTab;indX=t.Left+S(14);indW=t.Width-S(28);bar.Invalidate();}
  else Animate(barTick);
 }
 void Note(string s){events.AppendText(DateTime.Now.ToString("HH:mm:ss")+"    "+s+Environment.NewLine);}
 Manager(){
  Text="LocalLLM  ·  本地模型管理";StartPosition=FormStartPosition.CenterScreen;
  AutoScaleMode=AutoScaleMode.None;HandleCreated+=delegate{TitleBar(this);};
  ClientSize=new Size(S(1060),S(740));MinimumSize=new Size(S(960),S(600));BackColor=chrome;ForeColor=ink;
  Font=new Font("Microsoft YaHei UI",9);bold=new Font(Font,FontStyle.Bold);KeyPreview=true;DoubleBuffered=true;
  content.Dock=DockStyle.Fill;Controls.Add(content);
  foreach(var panel in new[]{filters,bar,bottom,foot}){panel.Dock=(panel==bottom||panel==foot)?DockStyle.Bottom:DockStyle.Top;Controls.Add(panel);}
  bar.Height=S(48);filters.Height=S(48);bottom.Height=S(270);foot.Height=S(30);
  foreach(var panel in new[]{bar,filters,content,bottom,foot})panel.BackColor=chrome;
  content.Padding=new Padding(S(12),S(2),S(12),0);
  gridCard.Dock=DockStyle.Fill;gridCard.Padding=new Padding(S(6),S(6),S(6),S(8));content.Controls.Add(gridCard);
  grid.Dock=DockStyle.Fill;gridCard.Controls.Add(grid);
  bottom.Controls.Add(editor);bottom.Controls.Add(logCard);

  // 工具栏：视图 | 刷新 | 服务 | 目录
  libraryTab=Tool("模型库","\uE8F1",()=>Switch(false));libraryTab.mode=4;
  configTab=Tool("配置库","\uE8FD",()=>Switch(true));configTab.mode=4;
  Gap();Tool("刷新","\uE72C",()=>{Reload();Note("已刷新模型和配置");});
  Gap();Tool("启动 / 应用","\uE768",()=>{Require();Apply();});
  Tool("停止","\uE71A",Stop);
  Tool("打开聊天","\uE8F2",()=>{if(Instance()==null)throw new Exception("请先启动模型");Process.Start(Url);});
  Gap();
  var folders=Popup();
  Entry(folders,"模型目录",()=>Process.Start(Library));
  Entry(folders,"配置目录",()=>Process.Start(Backups));
  Entry(folders,"日志目录",()=>Process.Start(Logs));
  FlatButton open=null;open=Tool("打开目录","\uE8B7",()=>folders.Show(open,new Point(0,open.Height)));open.caret=true;
  open.Disposed+=delegate{folders.Dispose();};
  LayoutBar();Indicator(true);
  barTick=()=>{
   var t=configs?configTab:libraryTab;float x=t.Left+S(14),w=t.Width-S(28);
   indX=Glide(indX,x);indW=Glide(indW,w);bar.Invalidate();return indX!=x||indW!=w;
  };
  bar.Paint+=(o,e)=>{
   using(var pen=new Pen(line))foreach(int x in breaks)e.Graphics.DrawLine(pen,x,S(16),x,bar.Height-S(20));
   Shape(e.Graphics,new RectangleF(indX,bar.Height-S(5),indW,S(3)),S(3),accent,Color.Empty);
  };

  // 分组标签、配置按钮与筛选
  add=Btn(filters,"新建配置","\uE710",2,NewPreset);
  ren=Btn(filters,"重命名","\uE70F",1,RenameItem);
  more=Btn(filters,"更多","",3,null);more.caret=true;
  var hidden=Popup();more.Disposed+=delegate{hidden.Dispose();};
  more.Click+=delegate{
   while(hidden.Items.Count>0)hidden.Items[0].Dispose();
   foreach(var c in folded){string g=c.Text;var item=Entry(hidden,g,()=>{group=g;Groups();DrawRows();});item.ShortcutKeyDisplayString=c.badge;item.Checked=g==group;}
   hidden.Show(more,new Point(0,more.Height+S(4)));
  };
  Field(filters,search,0,10,250,30,3);
  SendMessage(search.Handle,0x1501,(IntPtr)1,"筛选模型或配置…");
  filters.Resize+=delegate{LayoutFilters();};
  search.TextChanged+=delegate{DrawRows();};

  // 列表：圆角行，选中高亮在行间滑动，悬停渐显
  Theme(grid);
  typeof(Control).GetProperty("DoubleBuffered",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(grid,true,null);
  grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;
  grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;grid.RowHeadersVisible=false;
  grid.BorderStyle=BorderStyle.None;grid.BackgroundColor=card;grid.GridColor=card;grid.CellBorderStyle=DataGridViewCellBorderStyle.None;
  grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
  grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=S(36);grid.RowTemplate.Height=S(34);
  grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=card,ForeColor=sub,SelectionBackColor=card,SelectionForeColor=sub};
  grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=card,ForeColor=ink,SelectionBackColor=select,SelectionForeColor=ink};
  grid.CellPainting+=PaintCell;
  grid.Paint+=(o,e)=>{
   if(grid.Rows.Count>0)return;
   string empty=search.Text.Trim().Length>0||group!="全部"?"没有符合条件的记录":configs?"这个模型还没有配置":"模型库中没有 GGUF 模型";
   var r=new Rectangle(0,grid.ColumnHeadersHeight,grid.Width,grid.Height-grid.ColumnHeadersHeight);
   if(bigGlyph==null)bigGlyph=new Font(Glyphs.FontFamily,22f);
   TextRenderer.DrawText(e.Graphics,"\uE721",bigGlyph,new Rectangle(r.X,r.Y,r.Width,r.Height/2+S(6)),Mix(card,faint,0.7f),TextFormatFlags.HorizontalCenter|TextFormatFlags.Bottom|TextFormatFlags.SingleLine);
   TextRenderer.DrawText(e.Graphics,empty,Font,new Rectangle(r.X,r.Y+r.Height/2+S(14),r.Width,S(24)),faint,Flat|TextFormatFlags.HorizontalCenter);
  };
  hoverTick=()=>{
   hoverT=Ease(hoverT,1);fadeT=Ease(fadeT,0);
   foreach(int r in new[]{hoverRow,fadeRow})if(r>=0&&r<grid.Rows.Count)grid.InvalidateRow(r);
   if(fadeT==0)fadeRow=-1;
   return hoverT<1||fadeRow>=0;
  };
  selTick=()=>{
   float target=grid.CurrentRow==null?0:grid.CurrentRow.Index;
   selPos=Glide(selPos*grid.RowTemplate.Height,target*grid.RowTemplate.Height)/grid.RowTemplate.Height;
   grid.Invalidate();return selPos!=target;
  };
  grid.CellMouseEnter+=(o,e)=>Hover(e.RowIndex);
  grid.MouseLeave+=delegate{Hover(-1);};
  grid.Scroll+=delegate{selPos=grid.CurrentRow==null?0:grid.CurrentRow.Index;grid.Invalidate();};
  grid.SelectionChanged+=delegate{if(!rendering){SelectRow();Animate(selTick);}};
  grid.CellDoubleClick+=(o,e)=>{if(e.RowIndex>=0)Run(()=>{if(!configs)Switch(true);else RenameItem();});};
  var menu=Popup();
  grid.MouseUp+=(o,e)=>{
   if(e.Button!=MouseButtons.Right)return;
   var hit=grid.HitTest(e.X,e.Y);
   while(menu.Items.Count>0)menu.Items[0].Dispose();
   if(hit.Type==DataGridViewHitTestType.Cell){
    if(grid.CurrentRow==null||grid.CurrentRow.Index!=hit.RowIndex)grid.CurrentCell=grid.Rows[hit.RowIndex].Cells[hit.ColumnIndex];
    Entry(menu,"重命名",RenameItem).ShortcutKeyDisplayString="F2";
    Entry(menu,"另存为新配置",NewPreset);
    if(configs){
     Entry(menu,"恢复已删除配置…",RecoverProfile);
     menu.Items.Add(new ToolStripSeparator());
     var del=Entry(menu,selected.key=="active"?"删除当前配置并重置…":"删除"+selected.kind+"…",DeleteProfile);
     del.Enabled=selected.key!="active"||profiles.ContainsKey(current);
    }else{
     Entry(menu,"查看模型文件",()=>{Require();Process.Start(Path.GetDirectoryName(current));});
     menu.Items.Add(new ToolStripSeparator());
     Entry(menu,"卸载模型（释放内存和显存）…",Unload);
     Entry(menu,"删除模型文件…",DeleteFiles);
    }
    menu.Items.Add(new ToolStripSeparator());
   }
   Entry(menu,"恢复默认布局",ResetLayout);
   menu.Show(grid,e.Location);
  };
  grid.Disposed+=delegate{menu.Dispose();};
  KeyDown+=(o,e)=>{if(e.KeyCode==Keys.F2)Run(RenameItem);if(e.KeyCode==Keys.F5)Run(Reload);};

  // 参数卡片：切换选择时标题淡入上移
  editor.Controls.Add(head);
  headTick=()=>{headT=Ease(headT,1);head.Invalidate();return headT<1;};
  head.Paint+=(o,e)=>{
   var g=e.Graphics;int x=0,dy=(int)((1-headT)*S(6));
   var r=new Rectangle(0,dy,head.Width,head.Height);
   if(headName.Length>0){
    int w=Math.Min(TextRenderer.MeasureText(g,headName,bold,new Size(4000,100),Flat).Width+2,head.Width*2/3);
    TextRenderer.DrawText(g,headName,bold,new Rectangle(0,dy,w,head.Height),Mix(card,ink,headT),Flat);x=w+S(12);
   }
   TextRenderer.DrawText(g,headPath,Font,new Rectangle(x,dy,Math.Max(0,head.Width-x),head.Height),Mix(card,sub,headT),Flat&~TextFormatFlags.EndEllipsis|TextFormatFlags.PathEllipsis);
  };
  Caption(editor,"上下文",16,42,76);
  ctxBox=Field(editor,ctx,96,41,128,30,1);
  var choices=Popup();
  foreach(int n in new[]{4096,8192,16384,32768,65536,131072,262144})
   Entry(choices,n/1024+"K",()=>ctx.Text=n.ToString()).ShortcutKeyDisplayString=n.ToString();
  ctxBox.drop=()=>choices.Show(ctxBox,new Point(0,ctxBox.Height+S(4)));
  ctx.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down||e.KeyCode==Keys.F4){e.SuppressKeyPress=true;ctxBox.drop();}};
  ctx.Disposed+=delegate{choices.Dispose();};
  gpuLabel=Caption(editor,"GPU 层数",0,42,64);At(editor,gpu,0,41,84,30);
  expertsLabel=Caption(editor,"CPU 专家层数",0,42,92);At(editor,experts,0,41,84,30);
  save=Btn(editor,"保存为当前配置","\uE74E",2,()=>{Require();SaveProfile();});
  saveAs=Btn(editor,"另存为…","\uE792",1,NewPreset);
  extraLabel=Caption(editor,"附加参数",16,84,76);
  extra.Multiline=true;extra.ScrollBars=ScrollBars.Vertical;extraBox=Field(editor,extra,96,82,600,44);

  // 信息卡片
  logLabel=Caption(logCard,"信息",16,6,120);logLabel.ForeColor=ink;logLabel.Font=bold;
  clear=Btn(logCard,"清除","\uE74D",0,()=>events.Clear());
  events.Multiline=true;events.ReadOnly=true;events.ScrollBars=ScrollBars.Vertical;events.BorderStyle=BorderStyle.None;
  events.BackColor=card;events.ForeColor=sub;logCard.Controls.Add(events);Theme(events);

  // 状态栏：加载中时状态点呈脉冲
  foot.Paint+=(o,e)=>{
   var c=light==2?green:light==1?amber:light==3?danger:faint;
   Dot(e.Graphics,S(22),foot.Height/2f,c,chrome,light==1);
  };
  pulseTick=()=>{
   foot.Invalidate(new Rectangle(0,0,S(40),foot.Height));
   if(running!=null&&!configs)foreach(DataGridViewRow row in grid.Rows){var a=row.Tag as Item;if(a!=null&&SamePath(a.path,running)&&row.Displayed)grid.InvalidateCell(0,row.Index);}
   return light==1;
  };
  state=At(foot,new Label{Text="正在检查服务…",TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=ink,BackColor=chrome},38,0,600,30);
  api=At(foot,new Label{Text="API   "+Url+"/v1",TextAlign=ContentAlignment.MiddleRight,ForeColor=sub,BackColor=chrome},0,0,240,30);
  state.TextChanged+=delegate{Note(state.Text);};
  info=new Label();info.TextChanged+=delegate{Note(info.Text);};
  if(File.Exists(Meta))names=new Dictionary<string,string>(json.Deserialize<Dictionary<string,string>>(File.ReadAllText(Meta)),StringComparer.OrdinalIgnoreCase);
  InitSizes();LoadDatabase();Reload();Note("双击模型查看配置。选择配置后可预览参数，保存或启动时才会应用。");
  // 窗口淡入
  Opacity=0;
  Shown+=delegate{Arrange();Poll();timer.Start();Animate(()=>{if(IsDisposed)return false;Opacity=Math.Min(1,Opacity+0.1);return Opacity<1;});};
  timer.Interval=4000;timer.Tick+=delegate{Poll();};
 }
 void Hover(int row){
  if(row==hoverRow)return;
  if(hoverRow>=0){fadeRow=hoverRow;fadeT=hoverT;}
  hoverRow=row;hoverT=0;Animate(hoverTick);
 }
 static void TagColors(string kind,out Color fill,out Color fore){
  switch(kind){
   case "当前":fill=Color.FromArgb(50,67,76);fore=accentHot;break;
   case "预设":fill=Color.FromArgb(44,64,52);fore=Color.FromArgb(150,206,168);break;
   case "分片":fill=Color.FromArgb(60,54,76);fore=Color.FromArgb(196,178,232);break;
   default:fill=Color.FromArgb(54,54,54);fore=Color.FromArgb(186,186,186);break;
  }
 }
 // 每个单元格绘制它所在那一段的行背景：悬停圆角块和滑动中的选中块都按整行计算，再裁剪到单元格
 void PaintBack(Graphics g,Rectangle cell,int index){
  using(var b=new SolidBrush(card))g.FillRectangle(b,cell);
  int rh=grid.RowTemplate.Height,first=grid.FirstDisplayedScrollingRowIndex;
  if(first<0)first=0;
  float left=0.5f-grid.HorizontalScrollingOffset,width=0;
  foreach(DataGridViewColumn c in grid.Columns)if(c.Visible)width+=c.Width;
  width-=1;
  float top=grid.ColumnHeadersHeight+(index-first)*rh;
  var clip=g.Clip;g.SetClip(cell,CombineMode.Intersect);
  float t=index==hoverRow?hoverT:index==fadeRow?fadeT:0;
  if(t>0)Shape(g,new RectangleF(left,top+S(2)+0.5f,width,rh-S(4)-1),S(12),Mix(card,rowHot,t),Color.Empty);
  if(grid.CurrentRow!=null){
   var sel=new RectangleF(left,grid.ColumnHeadersHeight+(selPos-first)*rh+S(2)+0.5f,width,rh-S(4)-1);
   if(sel.IntersectsWith(cell)){
    Shape(g,sel,S(12),select,Color.Empty);
    Shape(g,new RectangleF(sel.X+S(5),sel.Y+S(8),S(3),sel.Height-S(16)),S(3),accent,Color.Empty);
   }
  }
  g.Clip=clip;
 }
 void PaintCell(object o,DataGridViewCellPaintingEventArgs e){
  if(e.ColumnIndex<0)return;
  var g=e.Graphics;var r=e.CellBounds;int col=e.ColumnIndex;
  var align=col==0||col==3||col==4||col==5?TextFormatFlags.HorizontalCenter:col==7&&!configs?TextFormatFlags.Right:TextFormatFlags.Left;
  int pad=align==TextFormatFlags.HorizontalCenter?S(4):S(12);
  if(e.RowIndex<0){
   using(var b=new SolidBrush(card))g.FillRectangle(b,r);
   using(var pen=new Pen(rowLine))g.DrawLine(pen,r.Left,r.Bottom-1,r.Right,r.Bottom-1);
   TextRenderer.DrawText(g,Convert.ToString(e.Value),Font,new Rectangle(r.X+pad,r.Y,r.Width-pad*2,r.Height-1),sub,Flat|align);
   e.Handled=true;return;
  }
  int rh=grid.RowTemplate.Height;
  PaintBack(g,r,e.RowIndex);
  var text=new Rectangle(r.X+pad,r.Y,r.Width-pad*2,rh);
  var a=grid.Rows[e.RowIndex].Tag as Item;
  string value=Convert.ToString(e.Value);
  bool live=!configs&&a!=null&&running!=null&&SamePath(a.path,running);
  if(col==0&&live){
   bool sel=e.RowIndex==(grid.CurrentRow==null?-1:grid.CurrentRow.Index);
   Dot(g,r.X+r.Width/2f+S(3),r.Y+rh/2f,light==2?green:amber,sel?select:card,light==1);
  }else if(col==1&&value.Length>0){
   Color fill,fore;TagColors(value,out fill,out fore);
   int w=TextRenderer.MeasureText(g,value,Font,new Size(400,100),Flat).Width+S(16),h=S(22);
   var pill=new Rectangle(r.X+S(8),r.Y+(rh-h)/2,Math.Min(w,r.Width-S(12)),h);
   Shape(g,pill,h,fill,Color.Empty);
   TextRenderer.DrawText(g,value,Font,pill,fore,Flat|TextFormatFlags.HorizontalCenter);
  }else{
   var c=col==0||col>=6?sub:ink;
   if(col==2&&live)c=light==2?green:amber;
   TextRenderer.DrawText(g,value,col==2&&live?bold:Font,text,c,Flat|align);
  }
  e.Handled=true;
 }

 class Sizes {
  public int Lower=270,Log=104;
  public int[] Models=new int[8],Configs=new int[8];
 }
 Sizes sizes=new Sizes();
 static string LayoutFile=Path.Combine(Home,@"data\layout.json");
 Panel topGrip=new Panel(),logGrip=new Panel();
 Label logLabel;
 bool sizing,layoutChanged;
 int[] Widths{get{return configs?sizes.Configs:sizes.Models;}}
 int[] Initial{get{return new[]{46,74,300,76,76,88,100,configs?166:104};}}
 static int Clamp(int v,int min,int max){return Math.Max(min,Math.Min(v,max));}
 void PersistSizes(){
  try{
   File.WriteAllText(LayoutFile+".tmp",json.Serialize(sizes));
   if(File.Exists(LayoutFile))File.Replace(LayoutFile+".tmp",LayoutFile,null);else File.Move(LayoutFile+".tmp",LayoutFile);
  }catch(Exception e){Note("布局未保存："+e.Message);}
 }
 // 下方区域：参数卡片、信息卡片，卡片间的空隙可拖动调整
 int MaxLower{get{return ClientSize.Height-bar.Height-filters.Height-foot.Height-S(150);}}
 void Arrange(){
  if(sizing||WindowState==FormWindowState.Minimized||ClientSize.Height<S(400))return;
  sizing=true;bottom.SuspendLayout();
  try{
   int height=Clamp(S(sizes.Lower),S(224),MaxLower);
   bottom.Height=height;int w=bottom.Width;
   int logH=Clamp(S(sizes.Log),S(70),height-S(154));
   int edH=height-logH-S(30);
   topGrip.SetBounds(S(12),0,w-S(24),S(10));
   editor.SetBounds(S(12),S(10),w-S(24),edH);
   logGrip.SetBounds(S(12),S(10)+edH,w-S(24),S(10));
   logCard.SetBounds(S(12),S(20)+edH,w-S(24),logH);
   int cw=editor.Width;
   head.SetBounds(S(16),S(12),cw-S(32),S(24));
   int x=ctxBox.Right+S(20);
   foreach(var pair in new[]{Tuple.Create(gpuLabel,(Control)gpu),Tuple.Create(expertsLabel,(Control)experts)}){
    pair.Item1.SetBounds(x,S(42),TextRenderer.MeasureText(pair.Item1.Text,Font).Width+S(4),S(28));x=pair.Item1.Right+S(6);
    pair.Item2.Left=x;x=pair.Item2.Right+S(20);
   }
   saveAs.SetBounds(cw-S(16)-saveAs.Need(),S(41),saveAs.Need(),S(30));
   save.SetBounds(saveAs.Left-S(8)-save.Need(),S(41),save.Need(),S(30));
   extraBox.SetBounds(S(96),S(82),cw-S(112),Math.Max(S(30),edH-S(82)-S(14)));
   int lw=logCard.Width;
   clear.SetBounds(lw-S(10)-clear.Need(),S(4),clear.Need(),S(32));
   events.SetBounds(S(16),S(38),lw-S(24),Math.Max(0,logH-S(46)));
   api.SetBounds(foot.Width-S(14)-api.PreferredWidth,0,api.PreferredWidth,foot.Height);
   state.SetBounds(S(38),0,Math.Max(0,api.Left-S(50)),foot.Height);
  }finally{bottom.ResumeLayout();sizing=false;}
  LayoutFilters();FitName();
 }
 void FitName(){
  if(sizing||rendering||grid.Columns.Count!=8||Widths[2]!=0)return;
  sizing=true;
  try{
   int room=grid.ClientSize.Width-grid.Columns.Cast<DataGridViewColumn>().Where(c=>c.Index!=2).Sum(c=>c.Width);
   if(grid.Controls.OfType<VScrollBar>().Any(v=>v.Visible))room-=SystemInformation.VerticalScrollBarWidth;
   grid.Columns[2].Width=Math.Max(S(125),room-1);
  }finally{sizing=false;}
 }
 void ResetLayout(){
  sizes=new Sizes();Arrange();SetWidths();PersistSizes();Note("已恢复默认分区和列宽。");
 }
 void SetWidths(){
  int[] initial=Initial;
  sizing=true;
  try{for(int i=0;i<8;i++)grid.Columns[i].Width=S(Widths[i]==0?initial[i]:Clamp(Widths[i],30,2500));}
  finally{sizing=false;}
  FitName();
 }
 void AddGrip(Panel grip,bool log){
  bottom.Controls.Add(grip);grip.BringToFront();grip.Cursor=Cursors.HSplit;grip.BackColor=chrome;
  bool hot=false,dragging=false;int start=0,origin=0;float glow=0;
  Func<bool> tick=()=>{float t=hot||dragging?1:0;glow=Ease(glow,t);grip.Invalidate();return glow!=t;};
  grip.Paint+=(o,e)=>{
   if(glow<=0)return;
   float w=S(48)*(0.5f+glow/2);
   Shape(e.Graphics,new RectangleF(grip.Width/2f-w/2,grip.Height/2f-S(2),w,S(4)),S(4),Mix(chrome,dragging?Color.White:accent,glow),Color.Empty);
  };
  grip.MouseEnter+=delegate{hot=true;Animate(tick);};
  grip.MouseLeave+=delegate{hot=false;Animate(tick);};
  grip.MouseDown+=(o,e)=>{
   if(e.Button!=MouseButtons.Left)return;
   if(e.Clicks==2){ResetLayout();return;}
   start=Cursor.Position.Y;origin=log?logCard.Height:bottom.Height;dragging=true;grip.Capture=true;Animate(tick);
  };
  grip.MouseMove+=delegate{
   if(!dragging||!grip.Capture)return;
   int value=origin+start-Cursor.Position.Y;
   if(log)sizes.Log=(int)Math.Round(Clamp(value,S(70),bottom.Height-S(154))/scale);
   else sizes.Lower=(int)Math.Round(Clamp(value,logCard.Height+S(154),MaxLower)/scale);
   Arrange();
  };
  grip.MouseCaptureChanged+=delegate{if(dragging&&!grip.Capture){dragging=false;PersistSizes();Animate(tick);}};
  grip.MouseUp+=delegate{grip.Capture=false;};
  var menu=Popup();
  Entry(menu,"恢复默认布局",ResetLayout);grip.ContextMenuStrip=menu;
 }
 void InitSizes(){
  if(File.Exists(LayoutFile)){
   try{
    var saved=json.Deserialize<Sizes>(File.ReadAllText(LayoutFile));
    if(saved.Models.Length==8&&saved.Configs.Length==8)sizes=saved;
   }catch(Exception){Note("无法读取布局，使用默认大小。");}
  }
  AddGrip(topGrip,false);AddGrip(logGrip,true);
  ClientSizeChanged+=delegate{Arrange();};
  bottom.Resize+=delegate{Arrange();};
  grid.AllowUserToResizeColumns=true;
  grid.ColumnWidthChanged+=(o,e)=>{
   if(sizing||rendering||grid.Columns.Count!=8||e.Column.Index<0)return;
   layoutChanged=true;Widths[e.Column.Index]=(int)Math.Round(e.Column.Width/scale);
   FitName();
  };
  grid.MouseUp+=(o,e)=>{if(layoutChanged&&e.Button==MouseButtons.Left){PersistSizes();layoutChanged=false;}};
  FormClosing+=delegate{PersistSizes();};
  Arrange();
 }

 static string Deleted=Path.Combine(Home,@"data\Deleted");
 static bool SamePath(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
 static bool Matches(Running r,string path){return r!=null&&SamePath(r.model,path);}
 bool Ask(string title,string text){
  return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
 }
 void Unload(){
  Require();var a=selected;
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
  Require();var a=selected;if(configs||a.key!=a.path)return;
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
  if(!configs||!SamePath(current,a.path))throw new Exception("请选择当前模型的配置");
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
  group="全部";search.Clear();picked="active";Reload();
 }
 void DeleteProfile(){
  Require();Item a=selected;if(!configs)return;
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
   string key=StorePreset(p,name);group="全部";search.Clear();picked=key;Reload();Note("已恢复为新预设，当前设置未改变。");
  }
 }
 void Require(){if(selected==null)throw new Exception("请先选择一行");}
 static string Ctx(Profile p){return p.Context%1024==0?p.Context/1024+"K":p.Context.ToString();}
 string Alias(string k,string fallback){return names.ContainsKey(k)?names[k]:fallback;}
 string Auto(Profile p){return Ctx(p)+" · GPU "+p.Gpu+" · CPU "+p.Experts;}
 string LabelFor(string path){return Alias(path,title(path));}
 void Switch(bool config){
  if(configs==config)return;
  if(config)Require();
  string path=current;search.Clear();current=path;configs=config;group="全部";picked=config?"active":current;Reload();
 }
 void Reload(){
  if(!configs&&picked=="")picked=current;
  all.Clear();int skipped=0;
  if(!configs){
   foreach(string path in Scan(Library).OrderBy(f=>f)){
    Profile p;if(!profiles.TryGetValue(path,out p))p=new Profile();
    string size;try{size=(Bytes(path)/1073741824.0).ToString("0.00")+" GiB";}catch(IOException){size="分片缺失";}
    var parts=path.Substring(Library.Length+1).Split('\\');
    all.Add(new Item{key=path,path=path,group=parts.Length==1?"未分组":parts[0],name=LabelFor(path),kind=split.IsMatch(path)?"分片":"GGUF",stamp=size,profile=p});
   }
  }else{
   Profile p;if(!profiles.TryGetValue(current,out p))p=new Profile();
   all.Add(new Item{key="active",path=current,name=Alias("active|"+current,Auto(p)),kind="当前",stamp="—",group="当前",profile=p});
   foreach(string f in Directory.GetFiles(Backups,"*.json").OrderByDescending(f=>File.GetLastWriteTime(f))){
    string file=Path.GetFileName(f);if(!file.StartsWith("profiles-")&&!file.StartsWith("preset-"))continue;
    try{if(!Parse(File.ReadAllText(f)).TryGetValue(current,out p))continue;}catch(Exception){skipped++;continue;}
    string k=file+"|"+current;bool named=names.ContainsKey(k);
    all.Add(new Item{key=k,path=current,name=Alias(k,Auto(p)),kind=file.StartsWith("preset-")?"预设":"备份",stamp=File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss"),group=named?"手动命名":"自动命名",profile=p});
   }
  }
  if(skipped>0)Note("跳过无法读取的备份 "+skipped+" 个");
  libraryTab.on=!configs;configTab.on=configs;libraryTab.Invalidate();configTab.Invalidate();Indicator(false);
  if(!all.Any(a=>a.group==group))group="全部";
  Groups();DrawRows();
 }
 // 分组不变时复用标签，选中状态以渐变切换
 void Groups(){
  var list=new[]{"全部"}.Concat(all.Select(a=>a.group).Distinct()).ToList();
  if(!chips.Select(c=>c.Text).SequenceEqual(list)){
   foreach(var c in chips)c.Dispose();
   chips.Clear();
   foreach(string g in list){string name=g;var b=Btn(filters,g,"",3,()=>{group=name;Groups();DrawRows();});chips.Add(b);}
   foreach(var c in chips){c.on=c.Text==group;c.Snap();}
  }
  foreach(var c in chips){
   c.badge=(c.Text=="全部"?all.Count:all.Count(a=>a.group==c.Text)).ToString();
   c.on=c.Text==group;c.Invalidate();
  }
  LayoutFilters();
 }
 void LayoutFilters(){
  if(chips.Count==0)return;
  int h=S(30),top=(filters.Height-h)/2,gap=S(6);
  var box=search.Parent;box.SetBounds(filters.Width-S(12)-S(250),top,S(250),h);
  int room=box.Left-S(24)-add.Need()-ren.Need()-S(8)-S(12);
  foreach(var c in chips){c.Width=c.Need();c.Height=h;c.Top=top;}
  folded.Clear();more.on=false;more.Text="更多";more.badge="";
  int x=S(12);
  if(chips.Sum(c=>c.Width+gap)>room){
   int keep=room-more.Need()-gap;
   foreach(var c in chips){
    if(folded.Count==0&&x+c.Width<=keep){c.Left=x;x+=c.Width+gap;c.Visible=true;}
    else{folded.Add(c);c.Visible=false;}
   }
   var pick=folded.FirstOrDefault(c=>c.on);
   if(pick!=null){more.Text=pick.Text;more.badge=pick.badge;more.on=true;}
   more.SetBounds(x,top,more.Need(),h);more.Visible=true;more.Invalidate();x+=more.Width+gap;
  }else{
   more.Visible=false;
   foreach(var c in chips){c.Left=x;x+=c.Width+gap;c.Visible=true;}
  }
  x+=S(10)-gap;
  add.SetBounds(x,top,add.Need(),h);
  ren.SetBounds(add.Right+S(8),top,ren.Need(),h);
 }
 void DrawRows(){
  rendering=true;grid.SuspendLayout();hoverRow=fadeRow=-1;
  try{
   grid.Rows.Clear();grid.Columns.Clear();
   string[] cols=configs?new[]{"#","类型","配置名称","上下文","GPU 层","CPU 专家","命名","保存时间"}:new[]{"#","类型","模型名称","上下文","GPU 层","CPU 专家","分组","大小"};
   int[] widths=Initial;
   for(int i=0;i<cols.Length;i++){
    var c=new DataGridViewTextBoxColumn{HeaderText=cols[i],Width=S(widths[i]),SortMode=DataGridViewColumnSortMode.NotSortable};
    c.MinimumWidth=S(30);grid.Columns.Add(c);
   }
   int focus=0;
   foreach(var a in all){
    if(group!="全部"&&group!=a.group)continue;
    if((a.name+" "+a.path+" "+a.group+" "+a.stamp+" "+Auto(a.profile)).IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
    int i=grid.Rows.Add(grid.Rows.Count+1,a.kind,a.name,Ctx(a.profile),a.profile.Gpu,a.profile.Experts,configs?(names.ContainsKey(a.key=="active"?"active|"+current:a.key)?"手动":"自动"):a.group,a.stamp);
    grid.Rows[i].Tag=a;grid.Rows[i].Cells[2].ToolTipText=a.name+"\n"+a.path;
    if(a.key==picked)focus=i;
   }
   if(grid.Rows.Count>0)grid.CurrentCell=grid.Rows[focus].Cells[2];
  }finally{grid.ResumeLayout();rendering=false;}
  selPos=grid.CurrentRow==null?0:grid.CurrentRow.Index;
  SetWidths();SelectRow();grid.Invalidate();
 }
 void SelectRow(){
  var row=selected;
  string name,path;
  if(row==null){name="没有符合条件的记录";path="";ctx.Clear();extra.Clear();gpu.Value=experts.Value=0;}
  else{
   current=row.path;picked=row.key;Preview(row.profile);
   if(configs){name=LabelFor(current);path=row.kind+"  ·  "+row.name;}
   else{name=row.name;path=current;}
  }
  if(name!=headName||path!=headPath){headName=name;headPath=path;headT=0;Animate(headTick);}
  head.Invalidate();
 }

 string Prompt(string heading,string value,string fallback){
  using(var d=new Form{Text=heading,ClientSize=new Size(S(520),S(172)),BackColor=chrome,ForeColor=ink,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   d.HandleCreated+=delegate{TitleBar(d);};
   var panel=At(d,new Card(),12,8,496,100);
   Caption(panel,"名称",14,6,460);
   var t=new TextBox{Text=value,MaxLength=120};Field(panel,t,14,36,468,32);
   Caption(panel,"留空则使用自动名称：  "+fallback,14,70,468).ForeColor=faint;
   var ok=Btn(d,"确定","",2,null);ok.DialogResult=DialogResult.OK;
   var cancel=Btn(d,"取消","",1,null);cancel.DialogResult=DialogResult.Cancel;
   ok.SetBounds(S(508)-S(92),S(124),S(92),S(32));cancel.SetBounds(ok.Left-S(8)-S(84),S(124),S(84),S(32));
   d.AcceptButton=ok;d.CancelButton=cancel;
   return d.ShowDialog(this)==DialogResult.OK?t.Text.Trim():null;
  }
 }
 void SetName(string key,string value){
  if(value.Length==0)names.Remove(key);else names[key]=value;
  File.WriteAllText(Meta+".tmp",json.Serialize(names));
  if(File.Exists(Meta))File.Replace(Meta+".tmp",Meta,Meta+".bak");else File.Move(Meta+".tmp",Meta);
 }
 void RenameItem(){
  Require();var a=selected;string k=configs&&a.key=="active"?"active|"+current:a.key;
  string s=Prompt(configs?"配置名称":"模型别名",Alias(k,""),configs?Auto(a.profile):title(current));
  if(s==null)return;
  string draft=extra.Text,ct=ctx.Text;decimal gl=gpu.Value,ex=experts.Value;
  SetName(k,s);group="全部";search.Clear();picked=a.key;Reload();
  extra.Text=draft;ctx.Text=ct;gpu.Value=gl;experts.Value=ex;Note(s==""?"已恢复自动命名":"名称已保存："+s);
 }
 string StorePreset(Profile p,string s){
  string file="preset-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json";
  string path=Path.Combine(Backups,file);
  File.WriteAllText(path+".tmp",json.Serialize(new Dictionary<string,Profile>{{current,p}}));File.Move(path+".tmp",path);
  string key=file+"|"+current;if(s.Length>0)SetName(key,s);return key;
 }
 void NewPreset(){
  Require();var p=Read();string s=Prompt("将下方参数另存为新配置", "",Auto(p));
  if(s==null)return;
  string key=StorePreset(p,s);string path=current;search.Clear();current=path;
  configs=true;group="全部";picked=key;Reload();Note("已另存为预设，未更改当前配置。");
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
  if(configs){group="全部";search.Clear();picked="active";}Reload();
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
 class Probe {public string text,model;public int light;}
 static Probe Check(){
  var p=new Probe();Running r=Instance();
  if(r==null){p.light=Occupied()?3:0;p.text=p.light==3?"端口 8080 被其他服务占用":"服务已停止";return p;}
  p.model=r.model;p.light=1;
  string s="加载中";try{var req=WebRequest.Create(Url+"/health");req.Proxy=null;req.Timeout=1200;using(var resp=req.GetResponse()){s="已就绪";p.light=2;}}catch(WebException){}
  p.text=s+"  ·  "+r.context+" tokens  ·  "+title(r.model);return p;
 }
 static string Status(){return Check().text;}
 async void Poll(){
  if(busy)return;busy=true;
  try{var p=await Task.Run(()=>Check());if(!IsDisposed){Light(p.light,p.model);state.Text=p.text;}}
  catch(Exception e){if(!IsDisposed){Light(3,null);state.Text=e.Message;}}finally{busy=false;}
 }
 void Light(int value,string model){
  if(value==light&&model==running)return;
  light=value;running=model;foot.Invalidate();grid.Invalidate();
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
    using(var f=new Manager()){var p=f.Read();Console.WriteLine(f.all.Count+" "+f.ArgsFor(p));Console.WriteLine(Status());return 0;}
   }
   using(var mutex=new System.Threading.Mutex(false,@"Local\LocalLLM_Manager")){
    if(!mutex.WaitOne(0)){MessageBox.Show("管理器已打开");return 0;}
    Application.Run(new Manager());
   }return 0;
  }catch(Exception e){if(args.Length>0)Console.Error.WriteLine(e);else MessageBox.Show(e.Message,"LocalLLM");return 1;}
 }
}








