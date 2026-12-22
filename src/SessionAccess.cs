using System;using System.Runtime.InteropServices;using System.Collections.Generic;
[ComImport,Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface UIA {
 void CompareElements();void CompareRuntimeIds();void GetRootElement(); E ElementFromHandle(IntPtr h);void ElementFromPoint();void GetFocusedElement();void GetRootElementBuildCache();void ElementFromHandleBuildCache();void ElementFromPointBuildCache();void GetFocusedElementBuildCache();void CreateTreeWalker(); W ControlViewWalker();void ContentViewWalker();void RawViewWalker();void RawViewCondition();void ControlViewCondition();void ContentViewCondition();void CreateCacheRequest(); [return:MarshalAs(UnmanagedType.Interface)] object CreateTrueCondition(); void CreateFalseCondition(); [return:MarshalAs(UnmanagedType.Interface)] object CreatePropertyCondition(int id,[MarshalAs(UnmanagedType.Struct)]object value);
}
[ComImport,Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface E {
 void SetFocus();void GetRuntimeId();void FindFirst(); A FindAll(int scope,[MarshalAs(UnmanagedType.Interface)]object cond);void FindFirstBuildCache();void FindAllBuildCache();void BuildUpdatedCache();[return:MarshalAs(UnmanagedType.Struct)]object GetCurrentPropertyValue(int id);
}
[ComImport,Guid("14314595-B4BC-4055-95F2-58F2E42C9855"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface A {int Length{get;}E GetElement(int i);}
[ComImport,Guid("4042c624-389c-4afc-a630-9df854a541fc"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface W {E GetParentElement(E e);}
public class SessionSnapshot {public string Mode;public string Title;public string Project;public bool ProjectKnown;public string Kind;public int Matches;}
public static class SessionAccess {
 sealed class DocumentWatch:IDisposable {
  internal System.Windows.Automation.AutomationElement Document;internal System.Windows.Automation.AutomationPropertyChangedEventHandler Handler;
  public void Dispose(){try{System.Windows.Automation.Automation.RemoveAutomationPropertyChangedEventHandler(Document,Handler);}catch{}}
 }
 public static IDisposable Watch(long handle,Action changed){
  LayoutNative.WarmAccessibility(handle);var root=System.Windows.Automation.AutomationElement.FromHandle(new IntPtr(handle));
  var doc=root.FindFirst(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty,"RootWebArea"));
  if(doc==null)return null;var watch=new DocumentWatch{Document=doc,Handler=(s,e)=>changed()};
  System.Windows.Automation.Automation.AddAutomationPropertyChangedEventHandler(doc,System.Windows.Automation.TreeScope.Element,watch.Handler,System.Windows.Automation.AutomationElement.NameProperty);return watch;
 }
 public static SessionSnapshot Read(long handle) {
  for(int attempt=0;attempt<4;attempt++){try{return ReadOnce(handle);}catch{System.Threading.Thread.Sleep(200);}}
  return new SessionSnapshot();
 }
 static SessionSnapshot ReadOnce(long handle) {
  var state=new SessionSnapshot();string header=null;bool gptComposer=false;UIA u=null;E root=null;A nodes=null;object condition=null;W walker=null;
  var selected=new List<SessionSnapshot>();
  try {
   LayoutNative.WarmAccessibility(handle);
   u=(UIA)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")));
   root=u.ElementFromHandle(new IntPtr(handle));walker=u.ControlViewWalker();condition=u.CreatePropertyCondition(30003,50000);nodes=root.FindAll(4,condition);
   for(int i=0;i<nodes.Length;i++) {E e=nodes.GetElement(i);try {
    string name=e.GetCurrentPropertyValue(30005) as string;
    if(name==null)continue; if(name.StartsWith("프로젝트: "))state.Project=name.Substring(6);if(name.StartsWith("Project: "))state.Project=name.Substring(9); if(name=="ChatGPT 모델 선택"||name=="Select ChatGPT model"||name=="ChatGPT model selector")gptComposer=true;
    if(name=="모드 전환, 현재 모드: Codex"||name=="Switch mode, current mode: Codex")state.Mode="Codex";
    if(name=="모드 전환, 현재 모드: ChatGPT"||name=="Switch mode, current mode: ChatGPT")state.Mode="ChatGPT";
    string cls=e.GetCurrentPropertyValue(30012) as string;
    if(cls!=null&&cls.Contains("no-drag")&&cls.Contains("text-start")&&cls.Contains("font-medium")&&cls.Contains("truncate"))header=name; if(cls==null||!cls.Contains("sidebar-item"))continue;
    string aria=e.GetCurrentPropertyValue(30102) as string;
    if(aria!=null&&aria.Contains("current=page")){
     string project=ParentProject(e,walker);
     selected.Add(new SessionSnapshot{Title=SidebarTitle(name),Project=project,ProjectKnown=true,Kind=cls.Contains("group/folder-row")?"Project":"Chat"});state.Matches++;
    }
   }catch{}finally{Marshal.ReleaseComObject(e);}}
   // The root document is the current page; a header-style button can instead
   // belong to a project picker or a side panel. Never let it overwrite a chat.
   string document=null;object dc=u.CreatePropertyCondition(30011,"RootWebArea");A docs=null;
   try{docs=root.FindAll(4,dc);if(docs.Length>0){E d=docs.GetElement(0);try{document=d.GetCurrentPropertyValue(30005) as string;}finally{Marshal.ReleaseComObject(d);}}}finally{if(docs!=null)Marshal.ReleaseComObject(docs);Marshal.ReleaseComObject(dc);}
   SessionSnapshot chosen=null;
   foreach(var row in selected){if(row.Kind!="Chat")continue;if(!String.IsNullOrEmpty(document)&&row.Title!=document)continue;
    if(chosen==null||(!String.IsNullOrEmpty(row.Project)&&String.IsNullOrEmpty(chosen.Project)))chosen=row;
    else if(chosen.Title!=row.Title||(!String.IsNullOrEmpty(chosen.Project)&&!String.IsNullOrEmpty(row.Project)&&chosen.Project!=row.Project)){chosen=null;break;}
   }
   bool chatComposer=false;
   if(chosen==null){object ec=u.CreatePropertyCondition(30003,50004);A editors=null;
    try{editors=root.FindAll(4,ec);for(int i=0;i<editors.Length;i++){E editor=editors.GetElement(i);try{string cls=editor.GetCurrentPropertyValue(30012) as string;string name=editor.GetCurrentPropertyValue(30005) as string;if(cls!=null&&cls.Contains("ProseMirror")&&(name=="Codex와 함께 작업하세요"||name=="Work with Codex"||name=="무엇이든 요청하세요"||name=="Ask for anything"))chatComposer=true;}finally{Marshal.ReleaseComObject(editor);}}}finally{if(editors!=null)Marshal.ReleaseComObject(editors);Marshal.ReleaseComObject(ec);}
   }
   // A selected row under Recents does not prove the chat is projectless:
   // its project may be collapsed elsewhere in the sidebar.
   if(chosen!=null){state.Title=chosen.Title;state.Project=chosen.Project;state.ProjectKnown=!String.IsNullOrEmpty(chosen.Project);state.Kind="Chat";}
   else if(!selected.Exists(row=>row.Kind=="Project")&&!String.IsNullOrWhiteSpace(document)&&(document==header||gptComposer||chatComposer)&&document!="Codex"&&document!="ChatGPT"&&document!="새 채팅"&&document!="New chat"){
    state.Title=document;state.Kind="Chat";state.ProjectKnown=!String.IsNullOrEmpty(state.Project);
   }
   // Legacy versions do not expose a document title.
   else if(String.IsNullOrWhiteSpace(document)&&!String.IsNullOrWhiteSpace(header)){state.Title=header;state.Kind="Chat";state.ProjectKnown=!String.IsNullOrEmpty(state.Project);}
   if(state.Mode==null&&state.Title!=null)state.Mode=gptComposer?"ChatGPT":"Codex";
   return state;
  }finally {if(walker!=null)Marshal.ReleaseComObject(walker);if(nodes!=null)Marshal.ReleaseComObject(nodes);if(condition!=null)Marshal.ReleaseComObject(condition);if(root!=null)Marshal.ReleaseComObject(root);if(u!=null)Marshal.ReleaseComObject(u);}
 }
 static string SidebarTitle(string name){
  // Dot's unread counter changes independently of its document title.
  if(name!=null&&System.Text.RegularExpressions.Regex.IsMatch(name,@"^Dot\s+(?:읽지 않은 메시지 \d+개|\d+ unread messages?)$"))return "Dot";
  return name;
 }
 static string ProjectFromList(string name){
  foreach(string suffix in new[]{"에서 진행된 채팅","에 있는 예약된 작업","의 채팅"," threads"," chats"})if(name.EndsWith(suffix,StringComparison.Ordinal))return name.Substring(0,name.Length-suffix.Length).TrimEnd();
  foreach(string prefix in new[]{"Threads in ","Chats in ","Chats from "})if(name.StartsWith(prefix,StringComparison.Ordinal))return name.Substring(prefix.Length);
  return "";
 }
 static string ParentProject(E row,W walker){E p=walker.GetParentElement(row);try{for(int depth=0;depth<8&&p!=null;depth++){if(Convert.ToInt32(p.GetCurrentPropertyValue(30003))==50008)return ProjectFromList(p.GetCurrentPropertyValue(30005) as string??"");E next=walker.GetParentElement(p);Marshal.ReleaseComObject(p);p=next;}return "";}finally{if(p!=null)Marshal.ReleaseComObject(p);}}
 static string ParentProject(System.Windows.Automation.AutomationElement row){var p=row;for(int depth=0;depth<8;depth++){p=System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(p);if(p==null)break;if(p.Current.ControlType==System.Windows.Automation.ControlType.List)return ProjectFromList(p.Current.Name??"");}return "";}
 static bool IsRequested(SessionSnapshot state,string title,string project){return state.Kind=="Chat"&&state.Title==title&&(project==null||(project==""&&String.IsNullOrEmpty(state.Project))||(state.ProjectKnown&&state.Project==project));}
 static System.Windows.Automation.AutomationElement Root(long h){return System.Windows.Automation.AutomationElement.FromHandle(new IntPtr(h));}
 static System.Windows.Automation.AutomationElementCollection Buttons(System.Windows.Automation.AutomationElement root){return root.FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,System.Windows.Automation.ControlType.Button));}
 static bool Expand(System.Windows.Automation.AutomationElement e,List<System.Windows.Automation.AutomationElement> expanded){
  object value;if(!e.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern,out value))return false;
  var pattern=(System.Windows.Automation.ExpandCollapsePattern)value;
  if(pattern.Current.ExpandCollapseState!=System.Windows.Automation.ExpandCollapseState.Collapsed)return false;
  pattern.Expand();expanded.Add(e);System.Threading.Thread.Sleep(350);return true;
 }
 static void Reveal(long handle,string project,List<System.Windows.Automation.AutomationElement> expanded){
  foreach(System.Windows.Automation.AutomationElement e in Buttons(Root(handle))){string n=e.Current.Name;
   if(n=="사이드바 보기"||n=="Show sidebar"||n=="Open sidebar")Expand(e,expanded);
  }
  foreach(System.Windows.Automation.AutomationElement e in Buttons(Root(handle))){
   if(!e.Current.ClassName.Contains("group/section-toggle"))continue;string n=e.Current.Name;
   if(n=="고정된 스레드"||n=="Pinned"||(!String.IsNullOrEmpty(project)?n=="프로젝트"||n=="Projects":n=="최근"||n=="채팅"||n=="Recent"||n=="Chats"||n=="Tasks"))Expand(e,expanded);
  }
  if(!String.IsNullOrEmpty(project)){
   // Chromium defers content-visibility:auto project rows in background windows
   // and outside the sidebar viewport. Materialize the actual project row first.
   foreach(System.Windows.Automation.AutomationElement e in Root(handle).FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty,project))){
    if(!e.Current.ClassName.Contains("group/cwd"))continue;object scroll;if(e.TryGetCurrentPattern(System.Windows.Automation.ScrollItemPattern.Pattern,out scroll)){((System.Windows.Automation.ScrollItemPattern)scroll).ScrollIntoView();System.Threading.Thread.Sleep(200);}break;
   }
   foreach(System.Windows.Automation.AutomationElement e in Buttons(Root(handle)))if(e.Current.Name==project&&e.Current.ClassName.Contains("group/folder-row"))Expand(e,expanded);
  }
 }
 static bool LoadMore(long handle,string project){
  foreach(System.Windows.Automation.AutomationElement e in Buttons(Root(handle))){
   if(e.Current.Name!="더 보기"&&e.Current.Name!="Show more"&&e.Current.Name!="See more"&&e.Current.Name!="Load more")continue;
   // Only paginate the requested project's chat list, or the unscoped lists.
   if(!String.IsNullOrEmpty(project)&&ParentProject(e)!=project)continue;
   if(String.IsNullOrEmpty(project)&&!String.IsNullOrEmpty(ParentProject(e)))continue;
   object value;if(e.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern,out value)){((System.Windows.Automation.InvokePattern)value).Invoke();System.Threading.Thread.Sleep(400);return true;}
  }return false;
 }
 public static string Open(long handle,string title){return Open(handle,title,null);} public static string Open(long handle,string title,string project) {
  string result="unavailable";
  if(IsRequested(Read(handle),title,project))return "already";
  LayoutNative.ActivateForSession(handle);
  var expanded=new List<System.Windows.Automation.AutomationElement>();var deadline=DateTime.UtcNow.AddSeconds(6);
  int misses=0;
  try{for(int attempt=0;attempt<8&&DateTime.UtcNow<deadline;attempt++) {
   try {
    if(attempt==1||attempt==4)Reveal(handle,project,expanded);
    result=OpenOnce(handle,title,project);
    if(result!="missing")return result;
    if(attempt>0){
     if(LoadMore(handle,project))misses=0;
     else if(++misses>=2)return "missing";
    }
   }catch(Exception ex){
    result="unavailable-"+ex.GetType().Name;
    if(attempt>=2)return result;
   }
   System.Threading.Thread.Sleep(160);
  }}finally{for(int i=expanded.Count-1;i>=0;i--)try{((System.Windows.Automation.ExpandCollapsePattern)expanded[i].GetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern)).Collapse();}catch{}}
  return result;
 }
 static string OpenOnce(long handle,string title,string project) {
  var current=Read(handle);if(IsRequested(current,title,project))return "already";
  // Only select an exact, unique sidebar row. Never guess between duplicate titles.
  LayoutNative.WarmAccessibility(handle);
  var root=System.Windows.Automation.AutomationElement.FromHandle(new IntPtr(handle));
  var condition=new System.Windows.Automation.AndCondition(new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,System.Windows.Automation.ControlType.Button),new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty,title));
  var show=root.FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty,System.Windows.Automation.ControlType.Button));
  foreach(System.Windows.Automation.AutomationElement e in show)if(e.Current.Name=="사이드바 보기"||e.Current.Name=="Show sidebar"||e.Current.Name=="Open sidebar") {((System.Windows.Automation.ExpandCollapsePattern)e.GetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern)).Expand();System.Threading.Thread.Sleep(300);break;}
  root=System.Windows.Automation.AutomationElement.FromHandle(new IntPtr(handle)); var nodes=root.FindAll(System.Windows.Automation.TreeScope.Descendants,condition);
  var matches=new List<System.Windows.Automation.AutomationElement>();
  if(title=="Dot")nodes=Buttons(root);
  foreach(System.Windows.Automation.AutomationElement e in nodes){
   if(SidebarTitle(e.Current.Name)!=title)continue;
   if(!e.Current.ClassName.Contains("sidebar-item")||e.Current.ClassName.Contains("group/folder-row"))continue;
   if(project!=null&&ParentProject(e)!=project)continue;
   matches.Add(e);
  }
  if(matches.Count==0)return "missing";
  if(matches.Count!=1)return "ambiguous";
  var match=matches[0];
  var before=Read(handle);if(IsRequested(before,title,project))return "already";
  // Newer builds expose the thread text as an expandable preview. The action
  // that opens the conversation lives on the enclosing sidebar row.
  var action=FindAction(match,title);
  if(action==null)return "no-action";
  try{action.Invoke();}catch(System.Runtime.InteropServices.COMException){/* Verify after navigation. */}
  for(int attempt=0;attempt<20;attempt++){System.Threading.Thread.Sleep(attempt<5?100:250);try{var after=Read(handle);if(IsRequested(after,title,project))return "opened";}catch{}}
  return "unverified";
 }
 static System.Windows.Automation.InvokePattern FindAction(System.Windows.Automation.AutomationElement row,string title){
  object p;
  if(row.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern,out p))return (System.Windows.Automation.InvokePattern)p;
  var parent=System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(row);
  if(parent==null||parent.Current.ControlType!=System.Windows.Automation.ControlType.Group||
     parent.Current.Name!=title||!parent.Current.ClassName.Contains("sidebar-item"))return null;
  return parent.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern,out p)?(System.Windows.Automation.InvokePattern)p:null;
 }
}
