using System;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class LayoutNative {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct MonitorInfo {public int Size;public Rect Monitor,Work;public uint Flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Device;}
 [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr h,ref MonitorInfo info);
 public static string WindowMonitor(long handle){var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};return GetMonitorInfo(MonitorFromWindow(new IntPtr(handle),2),ref info)?info.Device:"";}
 [StructLayout(LayoutKind.Sequential)] struct Point { public int X,Y; }
 [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X,Y;public uint Data,Flags,Time;public UIntPtr Extra; }
 [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type;public MouseInput Mouse; }
 [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort Key,Scan;public uint Flags,Time;public UIntPtr Extra; }
 [StructLayout(LayoutKind.Explicit,Size=40)] struct KeyInput { [FieldOffset(0)]public uint Type;[FieldOffset(8)]public KeyboardInput Keyboard; }
 [DllImport("user32.dll",EntryPoint="SendInput",SetLastError=true)] static extern uint SendKeys(uint count,KeyInput[] inputs,int size);
 [DllImport("user32.dll")] public static extern bool IsWindowArranged(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
 [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
 [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,EnumProc p,IntPtr l);
 public static int RepairCompositionOffset(long handle){
   IntPtr h=new IntPtr(handle);Rect client;if(!GetClientRect(h,out client))throw new InvalidOperationException("Window no longer exists.");
   Point origin=new Point();if(!ClientToScreen(h,ref origin))throw new InvalidOperationException("Could not locate the window client area.");
   var surfaces=new List<IntPtr>();
   EnumChildWindows(h,delegate(IntPtr child,IntPtr ignored){
     if(GetParent(child)!=h)return true;
     var name=new StringBuilder(256);GetClassName(child,name,name.Capacity);
     if(name.ToString()!="Intermediate D3D Window")return true;
     Rect surface;if(!GetWindowRect(child,out surface))return true;
     // Only a full-client Chromium composition surface belongs at (0,0).
     // Chromium can retain a backing surface larger than the current client.
     // Do not reposition popups, web contents, or smaller embedded surfaces.
     if(surface.Right-surface.Left<client.Right||surface.Bottom-surface.Top<client.Bottom)return true;
     if(surface.Left!=origin.X||surface.Top!=origin.Y)surfaces.Add(child);
     return true;
   },IntPtr.Zero);
   foreach(IntPtr child in surfaces){
     // External restore/move/maximize can leave the D3D child at the old
     // relative origin even though the outer HWND and accessibility are correct.
     // Post the move to its owning thread; keep its size, focus and Z order.
     if(!SetWindowPos(child,IntPtr.Zero,0,0,0,0,0x4215))throw new InvalidOperationException("Could not realign the composition surface.");
     bool aligned=false;
     for(int attempt=0;attempt<20;attempt++){
       System.Threading.Thread.Sleep(100);Rect surface;Point current=new Point();
       if(ClientToScreen(h,ref current)&&GetWindowRect(child,out surface)&&surface.Left==current.X&&surface.Top==current.Y){aligned=true;break;}
     }
     if(!aligned)throw new InvalidOperationException("The composition surface is still offset after restoring the layout.");
   }
   return surfaces.Count;
 }
 public static void MaximizeOnMonitor(long handle,int left,int top,int width,int height){
   IntPtr h=new IntPtr(handle);int desktop=GetWindowDesktopNumber(h);
   if(desktop<0)throw new InvalidOperationException("Target window no longer exists.");
   if(GetCurrentDesktopNumber()!=desktop){GoToDesktopNumber(desktop);System.Threading.Thread.Sleep(350);}
   ShowWindow(h,9);
   if(!SetWindowPos(h,IntPtr.Zero,left+16,top+40,width-32,height-80,0x214))throw new InvalidOperationException("Could not move the window to its monitor.");
   ShowWindow(h,3);System.Threading.Thread.Sleep(500);
   if(!IsZoomed(h))throw new InvalidOperationException("Window did not maximize.");
   RepairCompositionOffset(handle);
 }
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a,uint b,bool attach);
 [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 public static void ActivateForSession(long handle){
   IntPtr h=new IntPtr(handle);int desktop=GetWindowDesktopNumber(h);
   if(desktop<0)throw new InvalidOperationException("Session window no longer exists.");
   if(GetCurrentDesktopNumber()!=desktop){GoToDesktopNumber(desktop);System.Threading.Thread.Sleep(350);}
   if(IsIconic(h))ShowWindow(h,9);
   ActivateSnapTarget(h);RefreshAccessibility(handle);
 }
 static void ActivateSnapTarget(IntPtr h){
   if(GetForegroundWindow()==h)return;
   uint ignored;uint foreground=GetWindowThreadProcessId(GetForegroundWindow(),out ignored),current=GetCurrentThreadId();
   bool attached=foreground!=0&&foreground!=current&&AttachThreadInput(current,foreground,true);
   try{SetForegroundWindow(h);}finally{if(attached)AttachThreadInput(current,foreground,false);}
   for(int i=0;i<10&&GetForegroundWindow()!=h;i++)System.Threading.Thread.Sleep(25);
   if(GetForegroundWindow()!=h){
     // Background logon workers may not own foreground permission. A verified
     // click on this window's title bar supplies ordinary user input to activate it.
     BringWindowToTop(h);SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x53);System.Threading.Thread.Sleep(150);
     Rect r;GetWindowRect(h,out r);
     foreach(int offset in new[]{(r.Right-r.Left)/2,(r.Right-r.Left)*2/3}){
       int x=r.Left+offset,y=r.Top+18;
       long hit=SendMessage(h,0x84,IntPtr.Zero,new IntPtr((y<<16)|(x&0xffff))).ToInt64();
       if(hit!=2)continue;
       try{ClickAt(h.ToInt64(),x,y);}catch{continue;}
       System.Threading.Thread.Sleep(200);if(GetForegroundWindow()==h)break;
     }
   }
   if(GetForegroundWindow()!=h)throw new InvalidOperationException("Windows did not activate the snap target; retry from the widget. Foreground="+GetForegroundWindow());
 }
 static KeyInput Key(ushort key,bool up){return new KeyInput{Type=1,Keyboard=new KeyboardInput{Key=key,Flags=(uint)(up?2:0)}};}
 static void SnapKey(long handle,ushort arrow) {
   if(GetForegroundWindow()!=new IntPtr(handle))throw new InvalidOperationException("Snap target is not in the foreground.");
   foreach(int modifier in new[]{0x10,0x11,0x12,0x5B,0x5C})if(GetAsyncKeyState(modifier)<0)throw new InvalidOperationException("Release modifier keys before restoring the layout.");
   var keys=new[]{Key(0x5B,false),Key(arrow,false),Key(arrow,true),Key(0x5B,true)};
   if(SendKeys(4,keys,40)!=4){SendKeys(2,new[]{Key(arrow,true),Key(0x5B,true)},40);throw new InvalidOperationException("Windows Snap input failed.");}
 }
 public static void SnapToHalf(long handle,int left,int top,int width,int height,bool right) {
   IntPtr h=new IntPtr(handle);int desktop=GetWindowDesktopNumber(h);
   if(desktop<0)throw new InvalidOperationException("Snap target no longer exists.");
   if(GetCurrentDesktopNumber()!=desktop){GoToDesktopNumber(desktop);System.Threading.Thread.Sleep(350);}
   if(IsIconic(h))ShowWindow(h,9);
   ActivateSnapTarget(h);
   if(IsWindowArranged(h)){SnapKey(handle,0x28);System.Threading.Thread.Sleep(350);}
   ShowWindow(h,9);
   // First put the restored window inside the intended monitor. The shell owns its final bounds.
   if(!SetWindowPos(h,IntPtr.Zero,left+16,top+40,Math.Max(360,width-32),Math.Max(300,height-80),0x214))throw new InvalidOperationException("Could not prepare the snap target.");
   ActivateSnapTarget(h);System.Threading.Thread.Sleep(80);SnapKey(handle,(ushort)(right?0x27:0x25));
   for(int i=0;i<24;i++){
     System.Threading.Thread.Sleep(50);
     Rect frame;
     if(IsWindowArranged(h)&&DwmGetWindowAttribute(h,9,out frame,16)==0&&
        Math.Abs(frame.Left-left)<=16&&Math.Abs(frame.Top-top)<=16&&
        Math.Abs(frame.Right-left-width)<=16&&Math.Abs(frame.Bottom-top-height)<=16){
       System.Threading.Thread.Sleep(100);break;
     }
   }
   if(!IsWindowArranged(h))throw new InvalidOperationException("Windows did not register the window as snapped.");
   RepairCompositionOffset(handle);
 }
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
 [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
 public static void ClickAt(long handle,int x,int y) {
   IntPtr root=GetAncestor(WindowFromPoint(new Point{X=x,Y=y}),2);
   if(root!=new IntPtr(handle))throw new InvalidOperationException("Target is covered by another window; retry after activation.");
   Point original;GetCursorPos(out original);
   if(!SetCursorPos(x,y))throw new InvalidOperationException("Could not position the pointer.");
   var inputs=new[]{new Input{Mouse=new MouseInput{Flags=2}},new Input{Mouse=new MouseInput{Flags=4}}};
   uint sent=SendInput(2,inputs,Marshal.SizeOf(typeof(Input)));
   Point now;GetCursorPos(out now);if(now.X==x&&now.Y==y)SetCursorPos(original.X,original.Y);
   if(sent!=2)throw new InvalidOperationException("Mouse input was not delivered.");
 }
 public static void RefreshAccessibility(long handle) {
   object old;if(AccessibilityClients.TryGetValue(handle,out old)){AccessibilityClients.Remove(handle);if(Marshal.IsComObject(old))Marshal.ReleaseComObject(old);}
   WarmAccessibility(handle);
 }
 [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out object obj);
 static readonly Dictionary<long,object> AccessibilityClients=new Dictionary<long,object>();
 public static int WarmAccessibility(long handle) {
   if(AccessibilityClients.ContainsKey(handle))return 0;
   Guid iid=new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");object accessible;
   int result=AccessibleObjectFromWindow(new IntPtr(handle),0xFFFFFFFC,ref iid,out accessible);
   if(accessible!=null)AccessibilityClients[handle]=accessible;
   // The first lookup may fail while Electron attaches its provider. Callers retry on demand.
   System.Threading.Thread.Sleep(35);
   return result;
 }
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 public class WindowInfo { public long Handle; public int ProcessId,Desktop; public string Title,Class,Path; public Rect Bounds,Frame; public bool Minimized,Snapped,Maximized; }
 public class MenuInfo { public uint Id; public string Text; }
 public delegate bool EnumProc(IntPtr hwnd,IntPtr param);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern IntPtr LoadLibrary(string path);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p,IntPtr l);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int c);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int c);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int a,out Rect r,int size);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll",SetLastError=true)] public static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int z,uint flags);
 [DllImport("user32.dll")] static extern IntPtr GetMenu(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr h,int p);
 [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr h);
 [DllImport("user32.dll")] static extern uint GetMenuItemID(IntPtr h,int p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetMenuString(IntPtr h,uint p,StringBuilder b,int c,uint f);
 [DllImport("user32.dll",SetLastError=true)] public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int GetDesktopCount();
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int GetCurrentDesktopNumber();
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int GetWindowDesktopNumber(IntPtr h);
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int MoveWindowToDesktopNumber(IntPtr h,int n);
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int GoToDesktopNumber(int n);
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int CreateDesktop();
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int IsPinnedWindow(IntPtr h);
 [DllImport("VirtualDesktopAccessor.dll",CallingConvention=CallingConvention.Cdecl)] public static extern int IsPinnedApp(IntPtr h);
 public static WindowInfo[] Windows() {
   var list=new List<WindowInfo>();
   EnumWindows(delegate(IntPtr h,IntPtr p) {
    if(!IsWindowVisible(h)) return true;
    var c=new StringBuilder(256); GetClassName(h,c,c.Capacity);
    if(c.ToString()!="Chrome_WidgetWin_1")return true;
    uint pid;GetWindowThreadProcessId(h,out pid);string path;
    try{path=Process.GetProcessById((int)pid).MainModule.FileName;}catch{return true;}
    if(path.IndexOf("\\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)<0)return true;
    var t=new StringBuilder(1024);GetWindowText(h,t,t.Capacity);
    Rect r,f;GetWindowRect(h,out r);if(DwmGetWindowAttribute(h,9,out f,16)!=0)f=r;
    list.Add(new WindowInfo{Handle=h.ToInt64(),ProcessId=(int)pid,Desktop=GetWindowDesktopNumber(h)+1,Title=t.ToString(),Class=c.ToString(),Path=path,Bounds=r,Frame=f,Minimized=IsIconic(h),Snapped=IsWindowArranged(h),Maximized=IsZoomed(h)});return true;
   },IntPtr.Zero);return list.ToArray();
 }
 static void ReadMenu(IntPtr m,List<MenuInfo> r){for(int i=0;i<GetMenuItemCount(m);i++){var s=new StringBuilder(1024);GetMenuString(m,(uint)i,s,s.Capacity,0x400);IntPtr sub=GetSubMenu(m,i);if(sub!=IntPtr.Zero)ReadMenu(sub,r);else r.Add(new MenuInfo{Id=GetMenuItemID(m,i),Text=s.ToString()});}}
 public static MenuInfo[] Menu(long h){var r=new List<MenuInfo>();ReadMenu(GetMenu(new IntPtr(h)),r);return r.ToArray();}
}
