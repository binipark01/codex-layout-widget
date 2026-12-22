using System;using System.IO;using System.Collections;using System.Collections.Generic;using System.Threading;using System.Windows.Forms;using System.Web.Script.Serialization;
public class SessionRecord {public string Title;public string Project;public bool ProjectKnown;public string Mode;public string CapturedAt;public long Handle;}
public static class SessionTracker {
 static string folder=AppDomain.CurrentDomain.BaseDirectory;static JavaScriptSerializer json=new JavaScriptSerializer();
 static EventWaitHandle requested;static readonly Dictionary<long,IDisposable> watches=new Dictionary<long,IDisposable>();
 static void Watch(LayoutNative.WindowInfo[] windows){
  var live=new HashSet<long>();foreach(var w in windows){live.Add(w.Handle);if(!watches.ContainsKey(w.Handle)){try{var watch=SessionAccess.Watch(w.Handle,()=>{try{requested.Set();}catch{}});if(watch!=null)watches[w.Handle]=watch;}catch{}}}
  foreach(var h in new List<long>(watches.Keys))if(!live.Contains(h)){watches[h].Dispose();watches.Remove(h);}
 }
 static string Key(IDictionary<string,object> t) {
  int left=Convert.ToInt32(t["Left"]),top=Convert.ToInt32(t["Top"]);Screen screen=Screen.FromPoint(new System.Drawing.Point(left+20,top+20));
  int monitor=t.ContainsKey("Monitor")?Convert.ToInt32(t["Monitor"]):MonitorMap.NumberOf(screen);
  int slot=t.ContainsKey("Slot")?Convert.ToInt32(t["Slot"]):(left<screen.Bounds.Left+screen.Bounds.Width/2?0:1);
  return t["Desktop"]+"/"+monitor+"/"+slot+"/"+t["Mode"];
 }
 public static int Capture() {
  string path=Path.Combine(folder,"last-sessions.json");var records=File.Exists(path)?json.Deserialize<Dictionary<string,SessionRecord>>(File.ReadAllText(path)):new Dictionary<string,SessionRecord>();
  var profile=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(folder,"saved-layout.json")));
  var windows=LayoutNative.Windows();if(requested!=null)Watch(windows);var used=new HashSet<long>();int changes=0;
  foreach(IDictionary<string,object> target in (IEnumerable)profile["Windows"]) {
   int desktop=Convert.ToInt32(target["Desktop"]),left=Convert.ToInt32(target["Left"]),top=Convert.ToInt32(target["Top"]);
   Screen screen;try{screen=target.ContainsKey("Monitor")?MonitorMap.ForNumber(Convert.ToInt32(target["Monitor"])):Screen.FromPoint(new System.Drawing.Point(left+20,top+20));}catch(InvalidOperationException){continue;}
   left=screen.WorkingArea.Left+(target.ContainsKey("Slot")?Convert.ToInt32(target["Slot"]):0)*screen.WorkingArea.Width/2;top=screen.WorkingArea.Top;LayoutNative.WindowInfo best=null;long distance=long.MaxValue;
   var layouts=profile.ContainsKey("Layouts")?profile["Layouts"] as IDictionary<string,object>:null;
   object layout;
   bool single=layouts!=null&&target.ContainsKey("Monitor")&&layouts.TryGetValue(desktop+"/"+target["Monitor"],out layout)?Convert.ToString(layout)=="Single":MonitorMap.Portrait(screen);
   foreach(var w in windows) {
    if(w.Desktop!=desktop||used.Contains(w.Handle))continue;
    // During launch or a manual move, a nearby window does not yet occupy this slot.
    if(w.Minimized||single!=w.Maximized)continue;
    if(w.Snapped){
     int desiredSide=target.ContainsKey("Slot")?Convert.ToInt32(target["Slot"]):(left<screen.Bounds.Left+screen.Bounds.Width/2?0:1);
     int actualSide=(w.Frame.Left+w.Frame.Right)/2<screen.Bounds.Left+screen.Bounds.Width/2?0:1;
     if(desiredSide!=actualSide||Math.Abs(w.Frame.Top-screen.WorkingArea.Top)>16||Math.Abs(w.Frame.Bottom-screen.WorkingArea.Bottom)>16)continue;
    }else{
     if(Math.Abs(w.Frame.Left-left)>64||Math.Abs(w.Frame.Top-top)>64)continue;
     if(Math.Abs((w.Frame.Right-w.Frame.Left)-(single?screen.WorkingArea.Width:screen.WorkingArea.Width/2))>64||Math.Abs((w.Frame.Bottom-w.Frame.Top)-screen.WorkingArea.Height)>64)continue;
    }
    if(Screen.FromRectangle(new System.Drawing.Rectangle(w.Frame.Left,w.Frame.Top,w.Frame.Right-w.Frame.Left,w.Frame.Bottom-w.Frame.Top)).DeviceName!=screen.DeviceName)continue;
    long d=Math.Abs(w.Frame.Left-left)+Math.Abs(w.Frame.Top-top);if(d<distance){distance=d;best=w;}
   }
   if(best==null)continue;used.Add(best.Handle);
   SessionSnapshot state;try{state=SessionAccess.Read(best.Handle);}catch{continue;}
   if(state.Kind!="Chat"||String.IsNullOrWhiteSpace(state.Title)||state.Mode!=(string)target["Mode"])continue;
   string key=Key(target);SessionRecord old;
   records.TryGetValue(key,out old);
   // A collapsed sidebar can temporarily hide the project. Keep the verified
   // selector for the same window/chat instead of erasing it with a null value.
   if(!state.ProjectKnown&&old!=null&&old.Title==state.Title&&old.Handle==best.Handle&&old.ProjectKnown){state.Project=old.Project;state.ProjectKnown=true;}
   if(old!=null&&old.Title==state.Title&&old.Project==state.Project&&old.ProjectKnown==state.ProjectKnown&&old.Handle==best.Handle)continue;
   records[key]=new SessionRecord{Title=state.Title,Project=state.Project,ProjectKnown=state.ProjectKnown,Mode=state.Mode,Handle=best.Handle,CapturedAt=DateTime.Now.ToString("o")};changes++;
  }
  if(changes>0){string temp=path+".tmp";File.WriteAllText(temp,json.Serialize(records),new System.Text.UTF8Encoding(true));if(File.Exists(path))File.Replace(temp,path,path+".previous");else File.Move(temp,path);}
  return changes;
 }
 [MTAThread] public static void Main(string[] args) {
  if(Array.IndexOf(args,"--stop")>=0){try{using(var e=EventWaitHandle.OpenExisting("Local\\LayoutWidgetSessionTrackerStop"))e.Set();}catch{}return;}
  bool once=Array.IndexOf(args,"--once")>=0;
  if(Array.IndexOf(args,"--capture")>=0){try{using(var done=EventWaitHandle.OpenExisting("Local\\LayoutWidgetSessionTrackerCaptured"))using(var e=EventWaitHandle.OpenExisting("Local\\LayoutWidgetSessionTrackerCapture")){done.Reset();e.Set();done.WaitOne(4000);return;}}catch{once=true;}}
  bool created;using(var singleton=new Mutex(true,"Local\\LayoutWidgetSessionTracker",out created)) {
   if(!created)return;
   LayoutNative.LoadLibrary(Path.Combine(folder,"VirtualDesktopAccessor.dll"));LayoutNative.SetThreadDpiAwarenessContext(new IntPtr(-4));
   using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\LayoutWidgetSessionTrackerStop"))
   using(requested=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\LayoutWidgetSessionTrackerCapture"))
   using(var ack=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\LayoutWidgetSessionTrackerCaptured"))
   using(var guard=new Mutex(false,"Local\\CodexLayoutWidget-Restore")){
   Microsoft.Win32.SessionEndingEventHandler ending=(s,e)=>{ack.Reset();requested.Set();ack.WaitOne(3500);};
   Microsoft.Win32.SystemEvents.SessionEnding+=ending;
   bool stopping=false;try{do {
    bool owns=false;try{try{owns=guard.WaitOne(0);}catch(AbandonedMutexException){owns=true;}if(owns)Capture();}
    catch(Exception ex){try{File.WriteAllText(Path.Combine(folder,"session-tracker-error.txt"),DateTime.Now.ToString("o")+" "+ex.Message);}catch{}}
    finally{if(owns){guard.ReleaseMutex();ack.Set();}}
    if(once||stopping)return;
    // Document-name changes wake capture immediately; a one-second poll covers
    // provider reconnects and newly created windows. Stop includes a final save.
    stopping=WaitHandle.WaitAny(new WaitHandle[]{stop,requested},1000)==0;
   }while(true);}finally{Microsoft.Win32.SystemEvents.SessionEnding-=ending;foreach(var watch in watches.Values)watch.Dispose();watches.Clear();}
   }
  }
 }
}
