using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
[assembly:System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly:System.Reflection.AssemblyTitle("Codex 배치 복원")]
[assembly:System.Reflection.AssemblyProduct("Codex 배치 복원")]
class WidgetButton:Button {
 public Color Fill=Color.FromArgb(34,40,50),Tint=Color.White,Stroke=Color.FromArgb(49,57,70);bool hover;
 public WidgetButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;AccessibleRole=AccessibleRole.PushButton;}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
 protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
 protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
  var r=new Rectangle(0,0,Width-1,Height-1);int d=10;
  using(var p=new GraphicsPath()){
   p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();
   Color fill=hover&&Enabled?ControlPaint.Light(Fill,.18f):Fill;
   using(var brush=new SolidBrush(fill))g.FillPath(brush,p);
   using(var pen=new Pen((hover||(Focused&&ShowFocusCues))&&Enabled?Tint:Stroke))g.DrawPath(pen,p);
  }
  TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?Tint:Color.FromArgb(105,115,130),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
 }
}
class WidgetMenuRenderer:ToolStripProfessionalRenderer {
 protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Color.FromArgb(24,28,35));}
 protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var p=new Pen(Color.FromArgb(63,73,89)))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
 protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){if(e.Item.Selected)using(var b=new SolidBrush(Color.FromArgb(46,55,70)))e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));}
}
class CodexWidget : Form {
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
 [DllImport("user32.dll")] static extern bool ReleaseCapture();
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 readonly string dir=AppDomain.CurrentDomain.BaseDirectory;
 readonly Color bg=Color.FromArgb(24,28,35),muted=Color.FromArgb(157,167,183),blue=Color.FromArgb(152,186,255),mint=Color.FromArgb(70,210,185);
 ToolTip tips; Process worker; bool closingAfterWork,restoring,failed,sessionWarning;
 System.Windows.Forms.Timer saveTimer;
 SortedDictionary<int,string[,]> desktops=new SortedDictionary<int,string[,]>();
 Dictionary<string,Dictionary<string,object>> targets=new Dictionary<string,Dictionary<string,object>>();
 Dictionary<string,Button> slotButtons=new Dictionary<string,Button>();
 Dictionary<string,object> profile;
 Dictionary<string,object> layouts=new Dictionary<string,object>(),splitModes=new Dictionary<string,object>();
 const int Columns=MonitorMap.Capacity;
 Screen[] mapped;
 int visibleColumns;
 void MapScreens(){mapped=MonitorMap.MappedScreens();}
 void ResizeGrid(){
  // Keep the narrow three-column layout until the fourth display is needed.
  visibleColumns=mapped[Columns-1]!=null || targets.Values.Any(w=>Convert.ToInt32(w["Monitor"])==Columns)?Columns:Columns-1;
  ClientSize=new Size(64+visibleColumns*72,126);
  using(var path=Round(new Rectangle(0,0,Width,Height),12)){Region=new Region(path);}
 }
 bool Single(int d,int m){object value;return layouts.TryGetValue(d+"/"+(m+1),out value)?Convert.ToString(value)=="Single":MonitorMap.Portrait(mapped[m]);}
 ContextMenuStrip choices;
 [STAThread] static void Main(string[] args) {
  if(Array.IndexOf(args,"--restore")>=0 || Array.IndexOf(args,"--logon")>=0){
   bool logon=Array.IndexOf(args,"--logon")>=0;
   if(logon)Thread.Sleep(4000);
   RestoreDirect(logon);return;
  }
  bool created;using(var mutex=new Mutex(true,"Local\\LayoutWidgetLauncher",out created)) {
   if(!created){IntPtr h=FindWindow(null,"Codex 배치 복원");if(h!=IntPtr.Zero){ShowWindow(h,9);SetForegroundWindow(h);}return;}
   SetCurrentProcessExplicitAppUserModelID("CodexLayoutWidget.Desktop");
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new CodexWidget());
  }
 }
 static void RestoreDirect(bool logon) {
  bool created;using(var mutex=new Mutex(true,"Local\\LayoutWidgetDirect",out created)) {
   if(!created)return;
   string folder=AppDomain.CurrentDomain.BaseDirectory;
   try {
    var info=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -MTA -WindowStyle Hidden -ExecutionPolicy Bypass -File \""+Path.Combine(folder,"Restore-SavedLayout.ps1")+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder};
    if(logon)info.Arguments+=" -AtLogon";
    info.EnvironmentVariables["PSModulePath"]=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\Modules")+";"+Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"WindowsPowerShell\Modules")+";"+Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),@"WindowsPowerShell\Modules");
    using(var process=Process.Start(info)) {
     AllowSetForegroundWindow(process.Id);
     process.WaitForExit();
     File.WriteAllText(Path.Combine(folder,"launcher-last-result.txt"),DateTime.Now.ToString("o")+" Mode=TaskbarDirect ExitCode="+process.ExitCode);
     if(process.ExitCode!=0&&process.ExitCode!=3)MessageBox.Show("창 배치를 복원하지 못했습니다. 작업표시줄 버튼을 눌러 다시 시도해 주세요.\n\n실행 기록: "+Path.Combine(folder,"saved-layout.log"),"Codex 배치 복원",MessageBoxButtons.OK,MessageBoxIcon.Error);
    }
   }catch(Exception ex){MessageBox.Show("복원을 실행하지 못했습니다.\n"+ex.Message,"Codex 배치 복원",MessageBoxButtons.OK,MessageBoxIcon.Error);}
  }
 }
 CodexWidget() {
  try{Process.Start(new ProcessStartInfo(Path.Combine(dir,"SessionTracker.exe")){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});}catch{}
  Text="Codex 배치 복원";AutoScaleMode=AutoScaleMode.None;
  FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;BackColor=bg;ForeColor=Color.White;
  Font=new Font("맑은 고딕",9);TopMost=true;DoubleBuffered=true;
  Icon=new Icon(Path.Combine(dir,"CodexLayout.ico"));MapScreens();ReadProfile();ResizeGrid();
  var apply=SmallButton("↻",7,5,24);apply.Font=new Font("Segoe UI Symbol",12);apply.AccessibleName="선택한 배치 복원";apply.Click+=(s,e)=>RunRestore();Controls.Add(apply);
  var close=SmallButton("×",33,5,22);close.AccessibleName="위젯 닫기";close.Click+=(s,e)=>Close();Controls.Add(close);
  tips=new ToolTip();tips.SetToolTip(this,"상단을 드래그해서 이동");tips.SetToolTip(close,"위젯 닫기");tips.SetToolTip(apply,"선택한 배치 복원");
  for(int d=1;d<=3;d++)for(int m=0;m<Columns;m++)for(int s=0;s<2;s++){
   int desktop=d,monitor=m,slot=s;
   var b=new WidgetButton{Left=66+m*72+s*31,Top=34+(d-1)*29,Width=28,Height=22,BackColor=Color.FromArgb(29,34,43),Font=new Font("Segoe UI",8,FontStyle.Bold),TabStop=true,Cursor=Cursors.Hand};
   b.FlatAppearance.BorderSize=0;b.Click+=(sender,e)=>ShowChoices(desktop,monitor,slot,b);Controls.Add(b);slotButtons[Key(d,m,s)]=b;
  }
  RefreshSlots();
  saveTimer=new System.Windows.Forms.Timer{Interval=350};saveTimer.Tick+=(s,e)=>{saveTimer.Stop();SavePosition();};
  LoadPosition();
  Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplaysChanged;
  FormClosed+=(s,e)=>Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplaysChanged;
  FormClosing+=(s,e)=>{SavePosition();if(worker!=null&&!worker.HasExited){e.Cancel=true;closingAfterWork=true;Hide();}else{try{using(var capture=Process.Start(new ProcessStartInfo(Path.Combine(dir,"SessionTracker.exe"),"--capture"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))capture.WaitForExit(4500);}catch{}}};
 }
 void DisplaysChanged(object sender,EventArgs e){
  if(IsDisposed || !IsHandleCreated)return;
  BeginInvoke((Action)(()=>{MapScreens();ReadProfile();ResizeGrid();RefreshSlots();LoadPosition();Invalidate();}));
 }
 Button SmallButton(string text,int x,int y,int width) {
  return new WidgetButton{Text=text,Left=x,Top=y,Width=width,Height=22,BackColor=bg,Fill=bg,Tint=muted,Stroke=bg,TabStop=true,Cursor=Cursors.Hand};
 }
 protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ClassStyle|=0x20000;return p;}}
 void DragWidget(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);SavePosition();}}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Y<30)DragWidget(this,e);}
 protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);if(saveTimer!=null){saveTimer.Stop();saveTimer.Start();}}
 GraphicsPath Round(Rectangle r,int radius){var p=new GraphicsPath();int d=radius*2;p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
 protected override void OnPaint(PaintEventArgs e) {
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var p=Round(new Rectangle(0,0,Width-1,Height-1),12))using(var pen=new Pen(failed?Color.Salmon:sessionWarning?Color.Goldenrod:Color.FromArgb(65,74,88))){g.DrawPath(pen,p);}
  using(var font=new Font("맑은 고딕",8))using(var brush=new SolidBrush(muted)){
   for(int monitor=0;monitor<visibleColumns;monitor++){
    using(var panel=Round(new Rectangle(62+monitor*72,30,66,90),7))using(var fill=new SolidBrush(Color.FromArgb(29,34,43)))g.FillPath(fill,panel);
    TextRenderer.DrawText(g,mapped[monitor]==null?"미연결":"모니터 "+(monitor+1),font,new Rectangle(62+monitor*72,5,66,22),Color.FromArgb(192,200,213),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
   }
  }
  for(int d=1;d<=3;d++){
   using(var font=new Font("맑은 고딕",8))TextRenderer.DrawText(g,"데스크톱 "+d,font,new Rectangle(7,34+(d-1)*29,54,22),muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
  }
 }
 void ReadProfile(){
  targets.Clear();layouts.Clear();splitModes.Clear();
  for(int d=1;d<=3;d++)desktops[d]=new string[Columns,2];
  try{profile=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(dir,"saved-layout.json")));if(profile.ContainsKey("Layouts"))layouts=(Dictionary<string,object>)profile["Layouts"];if(profile.ContainsKey("SplitModes"))splitModes=(Dictionary<string,object>)profile["SplitModes"];foreach(var raw in (System.Collections.IEnumerable)profile["Windows"]){
   var w=(Dictionary<string,object>)raw;int d=Convert.ToInt32(w["Desktop"]);
   if(!desktops.ContainsKey(d))desktops[d]=new string[Columns,2];
   int cx=Convert.ToInt32(w["Left"])+Convert.ToInt32(w["Width"])/2,cy=Convert.ToInt32(w["Top"])+Convert.ToInt32(w["Height"])/2;
   var screen=Screen.FromPoint(new Point(cx,cy));
   int monitor=w.ContainsKey("Monitor")?Convert.ToInt32(w["Monitor"])-1:(MonitorMap.NumberOf(screen)-1);
   if(monitor>=0&&monitor<Columns){screen=mapped[monitor]??screen;int slot=w.ContainsKey("Slot")?Convert.ToInt32(w["Slot"]):(cx<screen.Bounds.Left+screen.Bounds.Width/2?0:1);if(Single(d,monitor)){slot=0;w["Slot"]=0;}w["Monitor"]=monitor+1;w["Slot"]=slot;if(slot>=0&&slot<(Single(d,monitor)?1:2)){desktops[d][monitor,slot]=Convert.ToString(w["Mode"]);targets[Key(d,monitor,slot)]=w;}}
  }}
  catch{failed=true;}
 }
 static string Key(int d,int m,int s){return d+":"+m+":"+s;}
 void RefreshSlots(){foreach(var d in desktops)for(int m=0;m<Columns;m++)for(int s=0;s<2;s++){
  Button b;if(!slotButtons.TryGetValue(Key(d.Key,m,s),out b))continue;string mode=d.Value[m,s];
  bool single=Single(d.Key,m);b.Visible=m<visibleColumns&&(!single||s==0);b.Width=single&&s==0?59:28;
  b.Enabled=!restoring&&mapped[m]!=null;b.Text=mode==null?"–":(mode=="Codex"?"C":"G");
  var tile=(WidgetButton)b;
  tile.Fill=mode==null?Color.FromArgb(34,40,50):(mode=="Codex"?Color.FromArgb(38,56,81):Color.FromArgb(27,61,57));
  tile.Tint=mode==null?Color.FromArgb(102,114,133):(mode=="Codex"?blue:mint);
  tile.Stroke=mode==null?Color.FromArgb(49,57,70):(mode=="Codex"?Color.FromArgb(66,91,126):Color.FromArgb(44,99,89));tile.Invalidate();
  b.AccessibleName="데스크톱 "+d.Key+" 모니터 "+(m+1)+" "+(single?"전체":s==0?"왼쪽":"오른쪽")+" · "+(mode??"빈칸");tips.SetToolTip(b,b.AccessibleName);
 }}
 void ShowChoices(int d,int m,int s,Button anchor){
  if(restoring)return;if(choices!=null)choices.Dispose();choices=new ContextMenuStrip{BackColor=bg,ForeColor=Color.White,ShowImageMargin=false,ShowCheckMargin=false,Padding=new Padding(4),Renderer=new WidgetMenuRenderer()};
  foreach(string value in new[]{"Codex","ChatGPT","빈칸"}){string mode=value=="빈칸"?null:value;bool selected=desktops[d][m,s]==mode;var item=new ToolStripMenuItem((selected?"✓  ":"    ")+value){AutoSize=false,Size=new Size(116,27),ForeColor=mode=="Codex"?blue:(mode=="ChatGPT"?mint:muted)};item.Click+=(sender,e)=>ChooseSlot(d,m,s,mode);choices.Items.Add(item);}
  choices.Items.Add(new ToolStripSeparator());
  foreach(bool single in new[]{true,false}){bool value=single;var item=new ToolStripMenuItem((Single(d,m)==value?"✓  ":"    ")+(value?"창 1개 · 전체":"창 2개 · 반반")){AutoSize=false,Size=new Size(156,29),ForeColor=Color.White};item.Click+=(sender,e)=>ChooseLayout(d,m,value);choices.Items.Add(item);}
  choices.Show(anchor,new Point(0,anchor.Height+3));
 }
 void ChooseLayout(int d,int m,bool single){
  if(restoring||Single(d,m)==single)return;
  try{
   Screen screen=MonitorMap.ForNumber(m+1);
   if(screen==null)throw new InvalidOperationException("선택한 모니터가 연결되어 있지 않습니다.");
   string id=d+"/"+(m+1),first=desktops[d][m,0]??desktops[d][m,1]??"Codex",second=desktops[d][m,1];
   if(single)splitModes[id]=second;else{object old;second=splitModes.TryGetValue(id,out old)?Convert.ToString(old):first;if(String.IsNullOrEmpty(second))second=first;}
   layouts[id]=single?"Single":"Split";var area=screen.WorkingArea;int width=single?area.Width:area.Width/2;
   targets.Remove(Key(d,m,0));targets.Remove(Key(d,m,1));desktops[d][m,0]=first;desktops[d][m,1]=single?null:second;
   for(int s=0;s<(single?1:2);s++)targets[Key(d,m,s)]=new Dictionary<string,object>{{"Desktop",d},{"Monitor",m+1},{"Slot",s},{"Mode",s==0?first:second},{"Left",area.Left+s*width},{"Top",area.Top},{"Width",s==0?width:area.Width-width},{"Height",area.Height}};
   profile["Layouts"]=layouts;profile["SplitModes"]=splitModes;profile["Windows"]=new List<Dictionary<string,object>>(targets.Values);profile["UpdatedAt"]=DateTime.Now.ToString("o");
   string path=Path.Combine(dir,"saved-layout.json"),temp=path+".tmp";File.WriteAllText(temp,new JavaScriptSerializer().Serialize(profile));File.Replace(temp,path,path+".previous");RefreshSlots();Invalidate();RunRestore(d,m+1,-1);
  }catch(Exception ex){ReadProfile();RefreshSlots();failed=true;Invalidate();MessageBox.Show(ex.Message,"배치 선택 실패");}
 }
 void ChooseSlot(int d,int m,int s,string mode){
  if(profile==null||restoring)return;string key=Key(d,m,s);Dictionary<string,object> previous;targets.TryGetValue(key,out previous);string previousMode=desktops[d][m,s];
  try{
   if(mode==null)targets.Remove(key);else{
    var screen=MonitorMap.ForNumber(m+1);
    var area=screen.WorkingArea;int half=Single(d,m)?area.Width:area.Width/2;
    var target=previous==null?new Dictionary<string,object>():new Dictionary<string,object>(previous);
    target["Desktop"]=d;target["Left"]=area.Left+s*half;target["Top"]=area.Top;
    target["Width"]=s==0?half:area.Width-half;target["Height"]=area.Height;
    layouts[d+"/"+(m+1)]=Single(d,m)?"Single":"Split";profile["Layouts"]=layouts;
    target["Mode"]=mode;target["Monitor"]=m+1;target["Slot"]=s;targets[key]=target;
   }
   profile["Windows"]=new List<Dictionary<string,object>>(targets.Values);profile["UpdatedAt"]=DateTime.Now.ToString("o");
   string path=Path.Combine(dir,"saved-layout.json"),temp=path+".tmp";
   File.WriteAllText(temp,new JavaScriptSerializer().Serialize(profile));File.Replace(temp,path,path+".previous");
   desktops[d][m,s]=mode;failed=false;RefreshSlots();Invalidate();
   if(mode!=null)RunRestore(d,m+1,s);
  }catch(Exception ex){if(previous==null)targets.Remove(key);else targets[key]=previous;desktops[d][m,s]=previousMode;profile["Windows"]=new List<Dictionary<string,object>>(targets.Values);failed=true;Invalidate();MessageBox.Show(ex.Message,"선택 저장 실패");}
 }
 void LoadPosition(){
  var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Right-Width-20,area.Bottom-Height-20);
  try{var v=File.ReadAllLines(Path.Combine(dir,"widget-position.txt"));var p=new Point(int.Parse(v[0]),int.Parse(v[1]));bool visible=false;foreach(var screen in Screen.AllScreens)if(screen.WorkingArea.Contains(new Rectangle(p,Size)))visible=true;if(visible)Location=p;if(v.Length>2)TopMost=bool.Parse(v[2]);}catch{}
 }
 void SavePosition(){try{File.WriteAllLines(Path.Combine(dir,"widget-position.txt"),new[]{Left.ToString(),Top.ToString(),TopMost.ToString()});}catch{}}
 void RunRestore(int desktop=0,int monitor=0,int slot=-1){
  if(restoring)return;
  if(targets.Count==0){tips.SetToolTip(this,"선택한 창이 없습니다");return;}
  restoring=true;failed=false;sessionWarning=false;tips.SetToolTip(this,"복원 중");RefreshSlots();Invalidate();
  try{
   worker=new Process();worker.StartInfo=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -MTA -WindowStyle Hidden -ExecutionPolicy Bypass -File \""+Path.Combine(dir,"Restore-SavedLayout.ps1")+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir};worker.EnableRaisingEvents=true;
   if(desktop>0)worker.StartInfo.Arguments+=" -TargetDesktop "+desktop+" -TargetMonitor "+monitor+" -TargetSlot "+slot;
   worker.StartInfo.EnvironmentVariables["PSModulePath"]=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"System32\WindowsPowerShell\v1.0\Modules")+";"+Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"WindowsPowerShell\Modules")+";"+Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),@"WindowsPowerShell\Modules");
   worker.Exited+=(s,e)=>{if(!IsDisposed&&IsHandleCreated)BeginInvoke((Action)(()=>{restoring=false;int code=worker.ExitCode;failed=code!=0&&code!=3;sessionWarning=code==3;RefreshSlots();Invalidate();File.WriteAllText(Path.Combine(dir,"launcher-last-result.txt"),DateTime.Now.ToString("o")+" ExitCode="+code);tips.SetToolTip(this,code==0?"복원 완료":code==3?"일부 모니터나 채팅을 복원하지 못했어요 (saved-last-result.json)":code==2?"다른 복원이 진행 중입니다 · 잠시 후 ↻":"복원 실패 · ↻ 버튼으로 다시 시도 (saved-last-result.json)");if(closingAfterWork)Close();}));};worker.Start();AllowSetForegroundWindow(worker.Id);
  }catch(Exception){restoring=false;failed=true;RefreshSlots();Invalidate();tips.SetToolTip(this,"실행하지 못했어요 · ↻ 버튼으로 다시 시도");}
 }
}
