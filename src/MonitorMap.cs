using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Web.Script.Serialization;

// The widget labels are physical left-to-right slots. Device IDs are a fallback for partial topologies.
public static class MonitorMap {
 public class Entry {public int Number;public string Identity;public int Left,Top,Width,Height;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Device {
  public int Size;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Description;
  public uint Flags;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Id;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Key;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool EnumDisplayDevices(string device,uint index,ref Device result,uint flags);
 static readonly string Folder=Path.GetDirectoryName(typeof(MonitorMap).Assembly.Location);
 static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
 static readonly object Gate=new object();
 static string lastSnapshot;
 static readonly string MapPath=Path.Combine(Folder,"monitor-map.json");
 public static string Identity(Screen screen){var d=new Device{Size=Marshal.SizeOf(typeof(Device))};return EnumDisplayDevices(screen.DeviceName,0,ref d,1)?d.Id:null;}

 public static int[] Resolve(Entry[] current,Entry[] saved){
  int[] result=new int[current.Length];
  // Keep vacant slots on a temporary disconnect. On a new PC / full topology,
  // use physical order. A stacked display sorts by height within the column.
  if(current.Length<saved.Length && saved.Length<=3) {
   var used=new HashSet<int>();
   for(int i=0;i<current.Length;i++){
    string id=current[i].Identity;
    if(String.IsNullOrWhiteSpace(id)||current.Count(x=>String.Equals(x.Identity,id,StringComparison.OrdinalIgnoreCase))!=1)continue;
    var hits=saved.Where(x=>x!=null && x.Number>=1 && x.Number<=3 && String.Equals(x.Identity,id,StringComparison.OrdinalIgnoreCase)).ToArray();
    if(hits.Length==1 && used.Add(hits[0].Number))result[i]=hits[0].Number;
   }
   if(used.Count>0){
    foreach(int i in Ordered(current))if(result[i]==0){
     int free=Enumerable.Range(1,3).FirstOrDefault(x=>!used.Contains(x));
     result[i]=free;used.Add(free);
    }
    return result;
   }
  }
  int number=1;
  foreach(int i in Ordered(current).Take(3))result[i]=number++;
  return result;
 }
 static IEnumerable<int> Ordered(Entry[] entries){
  return Enumerable.Range(0,entries.Length).OrderBy(i=>entries[i].Left).ThenBy(i=>entries[i].Top).ThenBy(i=>entries[i].Identity,StringComparer.OrdinalIgnoreCase);
 }
 public static bool Portrait(Screen s){return s!=null && s.Bounds.Height>s.Bounds.Width;}
 static Entry[] LoadMap(){
  try{if(File.Exists(MapPath))return Json.Deserialize<Entry[]>(File.ReadAllText(MapPath))??new Entry[0];}
  catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
  return new Entry[0];
 }
 static void SaveFullMap(Entry[] current){
  if(current.Any(e=>String.IsNullOrWhiteSpace(e.Identity)) || current.Select(e=>e.Identity).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=current.Length)return;
  string json=Json.Serialize(current.OrderBy(e=>e.Number).ToArray());
  if(json==lastSnapshot)return;
  string temp=MapPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   if(Json.Serialize(LoadMap())!=json){
    File.WriteAllText(temp,json,new System.Text.UTF8Encoding(true));
    if(File.Exists(MapPath))File.Replace(temp,MapPath,MapPath+".previous");else File.Move(temp,MapPath);
   }
   lastSnapshot=json;
  }catch(IOException){}catch(UnauthorizedAccessException){}
  finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
 static Dictionary<int,Screen> Snapshot(){
  lock(Gate){
   var screens=Screen.AllScreens;
   var current=screens.Select(s=>new Entry{Identity=Identity(s),Left=s.Bounds.Left,Top=s.Bounds.Top,Width=s.Bounds.Width,Height=s.Bounds.Height}).ToArray();
   var saved=LoadMap();
   var numbers=Resolve(current,saved);
   var result=new Dictionary<int,Screen>();
   for(int i=0;i<screens.Length;i++){
    current[i].Number=numbers[i];
    if(numbers[i]>0)result.Add(numbers[i],screens[i]);
   }
   if(current.Length>=saved.Length && current.Length<=3)SaveFullMap(current);else lastSnapshot=null;
   return result;
  }
 }
 public static void Initialize(){Snapshot();}
 public static Screen TryForNumber(int number){
  Screen screen;
  return Snapshot().TryGetValue(number,out screen)?screen:null;
 }
 public static Screen ForNumber(int number){
  var screen=TryForNumber(number);
  if(screen==null)throw new InvalidOperationException("모니터 "+number+"을(를) 찾지 못했어요. Windows 디스플레이 설정에서 연결과 배치를 확인해 주세요.");
  return screen;
 }
 public static int NumberOf(Screen screen){
  foreach(var item in Snapshot())if(item.Value.DeviceName==screen.DeviceName)return item.Key;
  throw new InvalidOperationException("Unmapped monitor "+screen.DeviceName);
 }
}
