using System;
using System.IO;
using System.Linq;
using System.Drawing;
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
 TextBox ctx=new TextBox();
 NumericUpDown gpu=new NumericUpDown(), experts=new NumericUpDown();
 TextBox extra=new TextBox();
 Label state,info,detail;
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
 Panel bar=new Panel(),filters=new Panel(),bottom=new Panel(),foot=new Panel();
 Button libraryTab,configTab;
 FlowLayoutPanel chips=new FlowLayoutPanel();
 DataGridView grid=new DataGridView();
 TextBox search=new TextBox(),events=new TextBox();
 Color bg=Color.FromArgb(49,49,49), dark=Color.FromArgb(32,32,32),ink=Color.FromArgb(239,239,239),accent=Color.FromArgb(142,172,186);
 Item selected{get{return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Item;}}
 void Run(Action a){try{a();}catch(Exception e){MessageBox.Show(this,e.Message,"LocalLLM");}}

 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int size);
 [System.Runtime.InteropServices.DllImport("uxtheme.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h,string app,string id);
 [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string s);
 static float scale=1;
 static int S(int x){return (int)Math.Round(x*scale);}
 static void TitleBar(Form f){int yes=1,shade=0x202020;DwmSetWindowAttribute(f.Handle,20,ref yes,4);DwmSetWindowAttribute(f.Handle,35,ref shade,4);}
 static void Theme(Control c){c.HandleCreated+=delegate{SetWindowTheme(c.Handle,"DarkMode_Explorer",null);};if(c.IsHandleCreated)SetWindowTheme(c.Handle,"DarkMode_Explorer",null);}
 class FlatButton:Button{
  public int mode;
  public string icon="";
  bool hover,down;
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=down=false;Invalidate();}
  protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
  protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;g.Clear(Parent.BackColor);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   var fill=down?ControlPaint.Dark(BackColor,0.06f):hover?ControlPaint.Light(BackColor,0.13f):BackColor;
   int w=Width-2,h=Height-2,r=mode==1?h:Math.Min(S(9),h);
   using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
    path.AddArc(1,1,r,r,180,90);path.AddArc(w-r+1,1,r,r,270,90);path.AddArc(w-r+1,h-r+1,r,r,0,90);path.AddArc(1,h-r+1,r,r,90,90);path.CloseFigure();
    using(var b=new SolidBrush(fill))g.FillPath(b,path);
    if(mode==1||Focused&&ShowFocusCues)using(var pen=new Pen(Focused&&ShowFocusCues?Color.LightBlue:Color.FromArgb(78,82,85)))g.DrawPath(pen,path);
   }
   var fmt=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
   int dx=0;
   if(icon.Length>0){
    int left=(Width-TextRenderer.MeasureText(g,Text,Font,new Size(1000,100),fmt).Width-S(22))/2;
    using(var ft=new Font("Segoe MDL2 Assets",9.4f))TextRenderer.DrawText(g,icon,ft,new Rectangle(left,0,S(17),Height),ForeColor,fmt);
    dx=S(22);
   }
   TextRenderer.DrawText(g,Text,Font,new Rectangle(dx,0,Width-dx,Height),ForeColor,fmt);
   if(mode==2&&ForeColor.B>ForeColor.R+20)using(var pen=new Pen(ForeColor,S(2)))g.DrawLine(pen,S(9),Height-2,Width-S(9),Height-2);
  }
 }
 Button Tool(string title,string icon,int x,int width,Action a){
  var b=(FlatButton)B(bar,title,x,9,width,a);b.mode=2;b.icon=icon;b.Height=S(32);return b;
 }
 class DarkRenderer:ToolStripProfessionalRenderer {
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
   using(var b=new SolidBrush(e.Item.Selected?Color.FromArgb(67,85,94):Color.FromArgb(49,49,49)))e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));
  }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=!e.Item.Enabled?Color.Gray:e.Text.StartsWith("删除")?Color.LightSalmon:Color.WhiteSmoke;base.OnRenderItemText(e);}
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){e.Graphics.DrawRectangle(Pens.DimGray,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
 }
 void Field(Control c,int x,int y,int w,int h,bool grow=false){
  var box=At(bottom,new Panel{BackColor=Color.FromArgb(41,41,41)},x,y,w,h);
  if(grow)box.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
  c.BackColor=box.BackColor;c.ForeColor=ink;
  At(box,c,7,3,w-14,h-6);c.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
  box.Paint+=(o,e)=>{using(var pen=new Pen(c.ContainsFocus?accent:Color.FromArgb(91,91,91)))e.Graphics.DrawLine(pen,0,box.Height-1,box.Width,box.Height-1);};
  c.Enter+=delegate{box.Invalidate();};c.Leave+=delegate{box.Invalidate();};Theme(c);
  if(c is NumericUpDown){
   c.Top=S(5);
   foreach(Control part in c.Controls)if(!(part is TextBox)){
    part.Paint+=(o,e)=>{
     var btn=(Control)o;var g=e.Graphics;g.Clear(box.BackColor);int cx=btn.Width/2,cy=btn.Height/2;
     using(var pen=new Pen(accent,1.5f)){
      g.DrawLines(pen,new[]{new Point(cx-3,cy-3),new Point(cx,cy-6),new Point(cx+3,cy-3)});
      g.DrawLines(pen,new[]{new Point(cx-3,cy+3),new Point(cx,cy+6),new Point(cx+3,cy+3)});
     }
    };
   }
  }
 }
 T At<T>(Control parent,T control,int x,int y,int w,int h) where T:Control{
  control.SetBounds(S(x),S(y),S(w),S(h));parent.Controls.Add(control);return control;
 }
 Label Caption(Control parent,string text,int x,int y,int w){
  return At(parent,new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=ink},x,y,w,28);
 }
 Button B(Control parent,string text,int x,int y,int w,Action action,bool lit=false){
  var b=At(parent,new FlatButton{Text=text,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,BackColor=lit?accent:parent.BackColor,ForeColor=lit?dark:ink},x,y,w,34);
  b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=lit?Color.LightBlue:Color.FromArgb(66,78,85);
  b.Click+=delegate{Run(action);};return b;
 }
 void Style(Control c){c.BackColor=Color.FromArgb(60,63,67);c.ForeColor=ink;}
 void Note(string s){events.AppendText(DateTime.Now.ToString("HH:mm:ss")+"    "+s+Environment.NewLine);}
 Manager(){
  Text="LocalLLM   /   本地模型管理";StartPosition=FormStartPosition.CenterScreen;
  AutoScaleMode=AutoScaleMode.None;HandleCreated+=delegate{TitleBar(this);};
  ClientSize=new Size(S(1016),S(686));MinimumSize=new Size(S(930),S(530));BackColor=bg;ForeColor=ink;
  Font=new Font("Microsoft YaHei UI",9);KeyPreview=true;
  grid.Dock=DockStyle.Fill;Controls.Add(grid);
  foreach(var panel in new[]{filters,bar,bottom,foot}){panel.Dock=(panel==bottom||panel==foot)?DockStyle.Bottom:DockStyle.Top;Controls.Add(panel);}
  bar.Height=S(50);filters.Height=S(48);bottom.Height=S(210);foot.Height=S(32);
  foot.BackColor=Color.FromArgb(40,40,40);bar.BackColor=dark;filters.BackColor=bottom.BackColor=bg;
  libraryTab=Tool("模型库","\uE8F1",9,90,()=>Switch(false));
  configTab=Tool("配置库","\uE8FD",103,90,()=>Switch(true));
  Tool("刷新","\uE72C",199,76,()=>{Reload();Note("已刷新模型和配置");});
  Tool("启动 / 应用","\uE768",282,113,()=>{Require();Apply();});
  Tool("停止","\uE71A",400,74,Stop);
  Tool("打开聊天","\uE8F2",479,96,()=>{if(Instance()==null)throw new Exception("请先启动模型");Process.Start(Url);});
  Tool("模型目录","\uE8B7",592,99,()=>Process.Start(Library));
  Tool("配置目录","\uE713",697,99,()=>Process.Start(Backups));
  Tool("日志目录","\uE9D5",802,99,()=>Process.Start(Logs));
  bar.Paint+=(o,e)=>{using(var pen=new Pen(Color.FromArgb(58,58,58)))foreach(int x in new[]{101,196,279,398,476,583,694,799})e.Graphics.DrawLine(pen,S(x),S(13),S(x),S(37));};
  At(filters,chips,6,3,370,44);chips.WrapContents=false;chips.AutoScroll=true;
  var add=(FlatButton)B(filters,"新建配置",385,9,106,NewPreset,true);add.icon="\uE710";add.Height=S(30);add.mode=1;
  var ren=(FlatButton)B(filters,"重命名",497,9,91,RenameItem);ren.icon="\uE70F";ren.Height=S(30);ren.mode=1;
  At(filters,search,616,15,383,26);search.BackColor=bg;search.ForeColor=ink;search.BorderStyle=BorderStyle.None;search.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
  SendMessage(search.Handle,0x1501,(IntPtr)1,"筛选模型或配置…");
  filters.Paint+=(o,e)=>{using(var pen=new Pen(search.Focused?accent:Color.FromArgb(125,125,125)))e.Graphics.DrawLine(pen,search.Left,S(38),search.Right,S(38));};
  search.Enter+=delegate{filters.Invalidate();};search.Leave+=delegate{filters.Invalidate();};
  Theme(grid);
  search.TextChanged+=delegate{DrawRows();};
  grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;
  grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;grid.RowHeadersVisible=false;
  grid.BorderStyle=BorderStyle.None;grid.BackgroundColor=bg;grid.GridColor=Color.FromArgb(71,71,71);
  grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.Single;grid.ColumnHeadersHeight=S(36);grid.RowTemplate.Height=S(21);
  grid.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Color.FromArgb(50,50,50),ForeColor=ink,SelectionBackColor=bg,Padding=new Padding(6,0,0,0)};
  grid.DefaultCellStyle=new DataGridViewCellStyle{BackColor=dark,ForeColor=ink,SelectionBackColor=accent,SelectionForeColor=Color.Black,Padding=new Padding(6,0,0,0)};
  grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(42,42,42);
  grid.SelectionChanged+=delegate{if(!rendering)SelectRow();};
  grid.CellDoubleClick+=(o,e)=>{if(e.RowIndex>=0)Run(()=>{if(!configs)Switch(true);else RenameItem();});};
  var menu=new ContextMenuStrip{ShowImageMargin=false,Renderer=new DarkRenderer(),BackColor=bg,ForeColor=ink,Font=Font};
  grid.MouseUp+=(o,e)=>{
   if(e.Button!=MouseButtons.Right)return;
   var hit=grid.HitTest(e.X,e.Y);
   while(menu.Items.Count>0)menu.Items[0].Dispose();
   if(hit.Type==DataGridViewHitTestType.Cell){
    if(grid.CurrentRow==null||grid.CurrentRow.Index!=hit.RowIndex)grid.CurrentCell=grid.Rows[hit.RowIndex].Cells[hit.ColumnIndex];
    menu.Items.Add("重命名   F2",null,(s,v)=>Run(RenameItem));
    menu.Items.Add("另存为新配置",null,(s,v)=>Run(NewPreset));
    if(configs){
     menu.Items.Add("恢复已删除配置…",null,(s,v)=>Run(RecoverProfile));
     menu.Items.Add(new ToolStripSeparator());
     var del=menu.Items.Add(selected.key=="active"?"删除当前配置并重置…":"删除"+selected.kind+"…",null,(s,v)=>Run(DeleteProfile));
     del.Enabled=selected.key!="active"||profiles.ContainsKey(current);
    }else{
     menu.Items.Add("查看模型文件",null,(s,v)=>Run(()=>{Require();Process.Start(Path.GetDirectoryName(current));}));
     menu.Items.Add(new ToolStripSeparator());
     menu.Items.Add("卸载模型（释放内存和显存）…",null,(s,v)=>Run(Unload));
     menu.Items.Add("删除模型文件…",null,(s,v)=>Run(DeleteFiles));
    }
    menu.Items.Add(new ToolStripSeparator());
   }
   menu.Items.Add("恢复默认布局",null,(s,v)=>ResetLayout());
   menu.Show(grid,e.Location);
  };
  grid.Disposed+=delegate{menu.Dispose();};
  KeyDown+=(o,e)=>{if(e.KeyCode==Keys.F2)Run(RenameItem);if(e.KeyCode==Keys.F5)Run(Reload);};

  detail=Caption(bottom,"",14,9,984);detail.ForeColor=accent;detail.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  Caption(bottom,"上下文",14,42,55);ctx.BorderStyle=BorderStyle.None;Field(ctx,76,41,117,27);
  var choices=new ContextMenuStrip{ShowImageMargin=false,Renderer=new DarkRenderer(),BackColor=bg,ForeColor=ink,Font=Font};
  foreach(int n in new[]{4096,8192,16384,32768,65536,131072,262144})
   choices.Items.Add(n/1024+"K      "+n,null,(o,e)=>ctx.Text=n.ToString());
  ctx.Width-=S(18);ctx.Top=S(5);
  Action drop=()=>choices.Show(ctx.Parent,new Point(0,ctx.Parent.Height));
  var arrow=B(ctx.Parent,"⌄",91,0,25,drop);arrow.Height=S(24);arrow.ForeColor=accent;
  ctx.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down||e.KeyCode==Keys.F4){e.SuppressKeyPress=true;drop();}};
  ctx.Disposed+=delegate{choices.Dispose();};
  gpu.Maximum=experts.Maximum=999;gpu.BorderStyle=experts.BorderStyle=BorderStyle.None;
  Caption(bottom,"GPU 层数",219,42,74);Field(gpu,296,41,72,27);
  Caption(bottom,"CPU 专家层数",395,42,105);Field(experts,504,41,76,27);
  var save=(FlatButton)B(bottom,"保存为当前配置",612,40,150,()=>{Require();SaveProfile();},true);save.icon="\uE74E";save.Height=S(29);
  var saveas=(FlatButton)B(bottom,"另存为…",771,40,102,NewPreset);saveas.icon="\uE792";saveas.Height=S(29);saveas.mode=1;
  Caption(bottom,"附加参数",14,83,67);
  extra.Multiline=true;extra.ScrollBars=ScrollBars.Vertical;extra.BorderStyle=BorderStyle.None;Field(extra,86,80,915,46,true);
  logLabel=Caption(bottom,"信息",14,138,63);logLabel.ForeColor=accent;
  At(bottom,events,91,138,906,62);events.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;events.Multiline=true;events.ReadOnly=true;events.ScrollBars=ScrollBars.Vertical;events.BorderStyle=BorderStyle.None;events.BackColor=bg;events.ForeColor=ink;Theme(events);
  Caption(foot,"●   127.0.0.1:8080",14,2,155).ForeColor=accent;
  state=Caption(foot,"正在检查服务…",174,2,825);state.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  state.TextChanged+=delegate{Note(state.Text);};
  info=new Label();info.TextChanged+=delegate{Note(info.Text);};
  if(File.Exists(Meta))names=new Dictionary<string,string>(json.Deserialize<Dictionary<string,string>>(File.ReadAllText(Meta)),StringComparer.OrdinalIgnoreCase);
  InitSizes();LoadDatabase();Reload();Note("双击模型查看配置。选择配置后可预览参数，保存或启动时才会应用。");
  Shown+=delegate{Poll();timer.Start();};timer.Interval=4000;timer.Tick+=delegate{Poll();};
 }

 class Sizes {
  public int Lower=210,Log=62;
  public int[] Models=new int[8],Configs=new int[8];
 }
 Sizes sizes=new Sizes();
 static string LayoutFile=Path.Combine(Home,@"data\layout.json");
 Panel topGrip=new Panel(),logGrip=new Panel();
 Label logLabel;
 bool sizing,layoutChanged;
 int[] Widths{get{return configs?sizes.Configs:sizes.Models;}}
 static int Clamp(int v,int min,int max){return Math.Max(min,Math.Min(v,max));}
 void PersistSizes(){
  try{
   File.WriteAllText(LayoutFile+".tmp",json.Serialize(sizes));
   if(File.Exists(LayoutFile))File.Replace(LayoutFile+".tmp",LayoutFile,null);else File.Move(LayoutFile+".tmp",LayoutFile);
  }catch(Exception e){Note("布局未保存："+e.Message);}
 }
 void Arrange(){
  if(sizing||WindowState==FormWindowState.Minimized||ClientSize.Height<S(350))return;
  sizing=true;bottom.SuspendLayout();
  try{
   int max=ClientSize.Height-bar.Height-filters.Height-foot.Height-S(110);
   int height=Clamp(S(sizes.Lower),S(166),max);
   bottom.Height=height;
   int logH=Clamp(S(sizes.Log),S(32),height-S(134));
   int y=height-logH-S(10);
   topGrip.SetBounds(0,0,bottom.Width,S(8));
   logGrip.SetBounds(0,y-S(11),bottom.Width,S(7));
   events.SetBounds(S(91),y,bottom.Width-S(110),logH);
   logLabel.Top=y;
   var box=extra.Parent;
   box.Height=logGrip.Top-S(3)-box.Top;
   extra.Height=box.Height-S(6);
  }finally{bottom.ResumeLayout();sizing=false;}
  FitName();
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
  int[] initial={33,57,310,74,67,86,83,configs?165:92};
  sizing=true;
  try{for(int i=0;i<8;i++)grid.Columns[i].Width=S(Widths[i]==0?initial[i]:Clamp(Widths[i],30,2500));}
  finally{sizing=false;}
  FitName();
 }
 void AddGrip(Panel grip,bool log){
  bottom.Controls.Add(grip);grip.BringToFront();grip.Cursor=Cursors.HSplit;
  grip.BackColor=Color.FromArgb(63,63,63);
  grip.Paint+=(o,e)=>{using(var pen=new Pen(grip.Capture?Color.White:accent,S(2)))e.Graphics.DrawLine(pen,grip.Width/2-S(20),grip.Height/2,grip.Width/2+S(20),grip.Height/2);};
  grip.MouseEnter+=delegate{grip.BackColor=Color.FromArgb(70,91,99);};
  grip.MouseLeave+=delegate{grip.BackColor=Color.FromArgb(63,63,63);};
  bool dragging=false;int start=0,origin=0;
  grip.MouseDown+=(o,e)=>{
   if(e.Button!=MouseButtons.Left)return;
   if(e.Clicks==2){ResetLayout();return;}
   start=Cursor.Position.Y;origin=log?events.Height:bottom.Height;dragging=true;grip.Capture=true;
  };
  grip.MouseMove+=delegate{
   if(!dragging||!grip.Capture)return;
   int value=origin+start-Cursor.Position.Y;
   if(log)sizes.Log=(int)Math.Round(Clamp(value,S(32),bottom.Height-S(134))/scale);
   else sizes.Lower=(int)Math.Round(Clamp(value,events.Height+S(134),ClientSize.Height-bar.Height-filters.Height-foot.Height-S(110))/scale);
   Arrange();
  };
  grip.MouseCaptureChanged+=delegate{if(dragging&&!grip.Capture){dragging=false;PersistSizes();grip.Invalidate();}};
  grip.MouseUp+=delegate{grip.Capture=false;};
  var menu=new ContextMenuStrip{ShowImageMargin=false,Renderer=new DarkRenderer(),BackColor=bg,ForeColor=ink,Font=Font};
  menu.Items.Add("恢复默认布局",null,(o,e)=>ResetLayout());grip.ContextMenuStrip=menu;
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
  libraryTab.BackColor=configs?dark:bg;configTab.BackColor=configs?bg:dark;
  libraryTab.ForeColor=configs?ink:accent;configTab.ForeColor=configs?accent:ink;
  if(!all.Any(a=>a.group==group))group="全部";
  Groups();DrawRows();
 }
 void Groups(){
  while(chips.Controls.Count>0)chips.Controls[0].Dispose();
  foreach(string g in new[]{"全部"}.Concat(all.Select(a=>a.group).Distinct())){
   var b=B(chips,g,0,0,Math.Max(46,(int)(TextRenderer.MeasureText(g,Font).Width/scale)+15),()=>{group=g;Groups();DrawRows();},g==group);
   ((FlatButton)b).mode=1;b.Height=S(31);b.Margin=new Padding(S(2),S(5),S(2),0);
   if(group==g){b.BackColor=Color.FromArgb(50,57,60);b.ForeColor=accent;}
  }
  chips.Width=Math.Min(S(370),chips.Controls.Cast<Control>().Sum(c=>c.Width+c.Margin.Horizontal)+S(4));
  int pos=chips.Right+S(8);
  foreach(Control c in filters.Controls)if(c is FlatButton){c.Left=pos;pos+=c.Width+S(7);}
  search.Left=pos+S(13);search.Width=Math.Min(S(378),filters.Width-search.Left-S(16));filters.Invalidate();
 }
 void DrawRows(){
  rendering=true;grid.SuspendLayout();
  try{
   grid.Rows.Clear();grid.Columns.Clear();
   string[] cols=configs?new[]{"#","类型","配置名称","上下文","GPU 层","CPU 专家","命名","保存时间"}:new[]{"#","类型","模型名称","上下文","GPU 层","CPU 专家","分组","大小"};
   int[] widths={33,57,310,74,67,86,83,configs?165:92};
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
  SetWidths();SelectRow();
 }
 void SelectRow(){
  var row=selected;
  if(row==null){detail.Text="没有符合条件的记录";ctx.Clear();extra.Clear();gpu.Value=experts.Value=0;return;}
  current=row.path;picked=row.key;Preview(row.profile);
  detail.Text=configs?LabelFor(current)+"     /     "+row.name:current;
 }

 string Prompt(string heading,string value,string fallback){
  using(var d=new Form{Text=heading,ClientSize=new Size(S(580),S(174)),BackColor=bg,ForeColor=ink,Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   d.HandleCreated+=delegate{TitleBar(d);};Caption(d,"留空使用自动名称    /    "+fallback,16,12,548);
   var t=At(d,new TextBox{Text=value,MaxLength=120},18,52,542,30);Style(t);
   var cancel=B(d,"取消",356,111,94,()=>{d.DialogResult=DialogResult.Cancel;});
   var ok=B(d,"确定",462,111,98,()=>{d.DialogResult=DialogResult.OK;},true);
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
 static string Status(){
  Running r=Instance();if(r==null)return Occupied()?"端口 8080 被其他服务占用":"服务已停止";
  string s="加载中";try{var req=WebRequest.Create(Url+"/health");req.Proxy=null;req.Timeout=1200;using(var resp=req.GetResponse())s="已就绪";}catch(WebException){}
  return s+"  ·  "+r.context+" tokens  ·  "+title(r.model);
 }
 async void Poll(){
  if(busy)return;busy=true;
  try{string s=await Task.Run(()=>Status());if(!IsDisposed)state.Text=s;}
  catch(Exception e){if(!IsDisposed)state.Text=e.Message;}finally{busy=false;}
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








