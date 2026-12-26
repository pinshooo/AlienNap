using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace AlienNap {
static class Native {
 static readonly Guid MonitorInterface=new Guid("E6F07B5F-EE97-4A90-B076-33F57BF4EAA7");
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 struct InterfaceNotification {
  public int Size, Type, Reserved;
  public Guid Class;
  public char Name;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr RegisterDeviceNotification(IntPtr hwnd,ref InterfaceNotification filter,uint flags);
 [DllImport("user32.dll",SetLastError=true)]
 public static extern bool UnregisterDeviceNotification(IntPtr watch);
 public static IntPtr WatchMonitors(IntPtr hwnd){
  var filter=new InterfaceNotification{Size=Marshal.SizeOf(typeof(InterfaceNotification)),Type=5,Class=MonitorInterface};
  return RegisterDeviceNotification(hwnd,ref filter,0);
 }
 internal static bool IsMonitorNotification(int eventCode,IntPtr data){
  if((eventCode!=0x8000&&eventCode!=0x8004)||data==IntPtr.Zero)return false;
  if(Marshal.ReadInt32(data)<28||Marshal.ReadInt32(data,4)!=5)return false;
  return (Guid)Marshal.PtrToStructure(IntPtr.Add(data,12),typeof(Guid))==MonitorInterface;
 }
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct Device { public int cb; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Id; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Key; }
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct Info { public int cb; public int l,t,r,b,wl,wt,wr,wb; public uint flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name; }
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] public struct Physical { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description; }
 public delegate bool EnumProc(IntPtr h,IntPtr dc,IntPtr rect,IntPtr data);
 [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,EnumProc callback,IntPtr data);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr h,ref Info info);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool EnumDisplayDevices(string name,uint number,ref Device d,uint flags);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h,out uint count);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h,uint count,[Out] Physical[] monitors);
 [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitor(IntPtr h);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h,byte code,out uint type,out uint current,out uint maximum);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool SetVCPFeature(IntPtr h,byte code,uint value);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool GetCapabilitiesStringLength(IntPtr h,out uint size);
 [DllImport("dxva2.dll",SetLastError=true)] public static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr h,StringBuilder value,uint size);
 [DllImport("user32.dll",SetLastError=true)] public static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
 [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
 [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint paths,IntPtr path,ref uint modes,IntPtr mode,IntPtr topology);
 [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr packet);
 static string MonitorId(string devicePath){
  if(string.IsNullOrEmpty(devicePath))return null;
  string[] parts=devicePath.Split('#');
  return parts.Length>=3&&parts[0].EndsWith("DISPLAY",StringComparison.OrdinalIgnoreCase)&&
   parts[1].Length>0&&parts[2].Length>0?"DISPLAY\\"+parts[1]+"\\"+parts[2]:null;
 }
 static void Header(IntPtr p,int type,int size,IntPtr path,int adapterOffset,int idOffset) { for(int i=0;i<size;i++) Marshal.WriteByte(p,i,0); Marshal.WriteInt32(p,0,type); Marshal.WriteInt32(p,4,size); Marshal.WriteInt64(p,8,Marshal.ReadInt64(path,adapterOffset)); Marshal.WriteInt32(p,16,Marshal.ReadInt32(path,idOffset)); }
 [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
 [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
 static List<DisplayRoute> ActiveRoutes() {
  for(int attempt=0;attempt<3;attempt++){
   uint pc,mc; if(GetDisplayConfigBufferSizes(2,out pc,out mc)!=0)return null;
   if(pc==0||mc==0||pc>int.MaxValue/DisplayModes.PathSize||mc>int.MaxValue/DisplayModes.ModeSize)return null;
   uint pathCapacity=pc,modeCapacity=mc;
   IntPtr paths=IntPtr.Zero,modes=IntPtr.Zero,packet=IntPtr.Zero;
   try {
    paths=Marshal.AllocHGlobal((int)pc*DisplayModes.PathSize);
    modes=Marshal.AllocHGlobal((int)mc*DisplayModes.ModeSize);
    packet=Marshal.AllocHGlobal(420);
    int status=QueryDisplayConfig(2,ref pc,paths,ref mc,modes,IntPtr.Zero);
    if(status==122)continue;
    if(status!=0||pc>pathCapacity||mc>modeCapacity)return null;
    var result=new List<DisplayRoute>();
    for(int i=0;i<pc;i++){
     IntPtr p=IntPtr.Add(paths,i*DisplayModes.PathSize);
     // DISPLAYCONFIG_PATH_INFO contains source at offset 0 and target at 20.
     Header(packet,1,84,p,0,8);
     string gdi=DisplayConfigGetDeviceInfo(packet)==0?Marshal.PtrToStringUni(IntPtr.Add(packet,20)):null;
     Header(packet,2,420,p,20,28);
     bool targetKnown=DisplayConfigGetDeviceInfo(packet)==0&&Marshal.ReadInt32(p,60)!=0&&(Marshal.ReadInt32(p,68)&1)!=0;
     string endpoint=targetKnown?MonitorId(Marshal.PtrToStringUni(IntPtr.Add(packet,164))):null;
     int connector=targetKnown?Marshal.ReadInt32(packet,32):-1;
     Header(packet,4,276,p,20,28); // GET_ADAPTER_NAME uses the target adapter, with id zero.
     Marshal.WriteInt32(packet,16,0);
     string adapter=DisplayConfigGetDeviceInfo(packet)==0?Marshal.PtrToStringUni(IntPtr.Add(packet,20)):null;
     Header(packet,9,32,p,20,28);
     string color=DisplayConfigGetDeviceInfo(packet)!=0?"unknown":(Marshal.ReadInt32(packet,20)&2)!=0?"advanced":"sdr";
     var sample=DisplayModes.Read(modes,(int)mc,p,color);
     result.Add(new DisplayRoute(gdi,endpoint,adapter,Marshal.ReadInt32(p,36),connector,
      Marshal.ReadInt32(p,40),Marshal.ReadInt32(p,44),sample));
    }
    return result;
   }finally{Marshal.FreeHGlobal(paths);Marshal.FreeHGlobal(modes);Marshal.FreeHGlobal(packet);}
  }
  return null;
 }
 internal static bool BindDisplayRoutes(List<Monitor> monitors,List<DisplayRoute> routes,bool enumerationComplete){
  if(routes==null)return false;
  // Keep the existing color read for brightness, including when another display is missing.
  foreach(var monitor in monitors){
   var linked=routes.Where(route=>string.Equals(route.Gdi,monitor.Gdi,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(linked.Length==1)monitor.Color=linked[0].Color;
  }
  if(!enumerationComplete||routes.Count==0||routes.Count!=monitors.Count)return false;
  var sources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var endpoints=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  var outputs=new HashSet<string>(StringComparer.Ordinal);
  foreach(var route in routes){
   if(string.IsNullOrEmpty(route.Gdi)||string.IsNullOrEmpty(route.MonitorId)||route.Key==null||
     route.Rotation<1||route.Rotation>4||route.Scaling<1||route.Scaling>5||
     !sources.Add(route.Gdi)||!endpoints.Add(route.MonitorId)||!outputs.Add(route.Key))return false;
   var linked=monitors.Where(m=>string.Equals(m.Gdi,route.Gdi,StringComparison.OrdinalIgnoreCase)&&
    string.Equals(m.Id,route.MonitorId,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(linked.Length!=1)return false;
   linked[0].Route=route;
  }
  return true;
 }
 public static List<Monitor> Monitors(out bool pathsComplete) {
  var list=new List<Monitor>();
  bool complete=true;
  EnumProc proc=delegate(IntPtr h,IntPtr dc,IntPtr rect,IntPtr data){
   Info info=new Info();info.cb=Marshal.SizeOf(typeof(Info));
   if(!GetMonitorInfo(h,ref info)){complete=false;return true;}
   uint i;
   for(i=0;i<16;i++){
    Device d=new Device();d.cb=Marshal.SizeOf(typeof(Device));
    if(!EnumDisplayDevices(info.Name,i,ref d,1)){if(i==0)complete=false;break;}
    if(string.IsNullOrEmpty(d.Id)){complete=false;break;}
    string id=MonitorId(d.Id);
    if(id==null){
     complete=false;
     string[] parts=d.Id.Split('#');
     id=parts.Length>=3?"DISPLAY\\"+parts[1]+"\\"+parts[2]:d.Id;
    }
    string model="",serial="",hash="";byte[] edid=null;
    using(var key=Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\"+id+"\\Device Parameters")){if(key!=null)edid=key.GetValue("EDID") as byte[];}
    if(edid!=null&&edid.Length>=128){int sum=0;for(int j=0;j<128;j++)sum+=edid[j];if((sum&255)==0){for(int j=54;j<=108;j+=18){if(edid[j]==0&&edid[j+1]==0&&edid[j+2]==0){string s=Encoding.ASCII.GetString(edid,j+5,13).Trim('\0','\r','\n',' ');if(edid[j+3]==252)model=s;if(edid[j+3]==255)serial=s;}} using(var sha=System.Security.Cryptography.SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(edid)).Replace("-","");}}
    list.Add(new Monitor{H=h,Gdi=info.Name,Id=id,Model=model,Serial=serial,Hash=hash,Description=d.Description,Color="HDR状態不明",X=info.l,Y=info.t,Width=info.r-info.l,Height=info.b-info.t});
   }
   if(i==16)complete=false;
   return true;
  };
  bool enumerated=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,proc,IntPtr.Zero);
  GC.KeepAlive(proc);
  // QueryDisplayConfig always returns physical pixels. Reject virtualized GDI coordinates.
  bool physical=GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext())==2;
  pathsComplete=BindDisplayRoutes(list,ActiveRoutes(),enumerated&&complete)&&physical;
  if(!physical)foreach(var monitor in list)monitor.ModeError="dpi-context";
  return list;
 }
}
sealed class DisplayRoute {
 public readonly string Gdi,MonitorId,Key,Color;
 public readonly int Rotation,Scaling;
 public readonly DisplayModes Modes;

 public DisplayRoute(string gdi,string monitorId,string adapter,int technology,int connector,int rotation,int scaling,DisplayModes modes){
  Gdi=gdi;MonitorId=monitorId;Rotation=rotation;Scaling=scaling;Modes=modes;Color=modes.ColorLabel;
  if(!string.IsNullOrWhiteSpace(adapter)&&connector>=0&&technology!=-1){
   // Adapter device interface and connector metadata survive GDI/source/target index reassignment.
   string route=adapter.ToUpperInvariant()+"\n"+technology.ToString(CultureInfo.InvariantCulture)+"\n"+connector.ToString(CultureInfo.InvariantCulture);
   using(var sha=SHA256.Create())Key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(route))).Replace("-","");
  }
 }
}
sealed class Monitor {
 public IntPtr H; public string Gdi,Id,Model,Serial,Hash,Description,Color;public int X,Y,Width,Height;
 public DisplayRoute Route;
 public string ModeError;
 public bool Target {get{return string.Equals(Model,"AW3426DW",StringComparison.OrdinalIgnoreCase)&&Id.StartsWith("DISPLAY\\DEL",StringComparison.OrdinalIgnoreCase)&&Hash.Length==64;}}
 public string Identity {get{return Id+"|"+Hash;}}
 public XElement Xml(){
  var row=new XElement("monitor",new XAttribute("id",Id),new XAttribute("identity",Identity),new XAttribute("model",Model),new XAttribute("serial",Serial),new XAttribute("gdi",Gdi),new XAttribute("color",Color),new XAttribute("x",X),new XAttribute("y",Y),new XAttribute("width",Width),new XAttribute("height",Height),new XAttribute("target",Target));
  if(Route!=null)row.Add(new XAttribute("route",Route.Key),new XAttribute("rotation",Route.Rotation),new XAttribute("scaling",Route.Scaling),Route.Modes.Xml());
  if(ModeError!=null)row.SetAttributeValue("issue",ModeError);
  return row;
 }
}
static class Worker {
 public const string BrightnessReadCommand="brightness-read";
 public static bool ValidIdentity(string identity){
  if(string.IsNullOrEmpty(identity)||!identity.StartsWith("DISPLAY\\DEL",StringComparison.OrdinalIgnoreCase))return false;
  int separator=identity.IndexOf('|');
  if(separator<=11||identity.Length-separator-1!=64)return false;
  int instance=identity.IndexOf('\\',11);
  if(instance<=11||instance>=separator-1)return false;
  for(int i=0;i<separator;i++)if(char.IsWhiteSpace(identity[i])||char.IsControl(identity[i])||identity[i]=='"')return false;
  for(int i=separator+1;i<identity.Length;i++)if(!Uri.IsHexDigit(identity[i]))return false;
  return true;
 }
 internal static bool IsWrite(string command){
  return command=="brightness"||command=="sleep"||command=="wake"||command=="recover"||command=="recover-explicit";
 }
 internal static string RequestedIdentity(string[] args){
  string identity=args.Length>2?args[2]:null;
  if(IsWrite(args[1])&&!ValidIdentity(identity))
   throw new DdcException(DdcFailure.IdentityMismatch,UiLanguage.Text("書き込みには対象モニターの識別子が必要です。"));
  if(args[1]==BrightnessReadCommand&&!ValidIdentity(identity))
   throw new DdcException(DdcFailure.IdentityMismatch,UiLanguage.Text("輝度の再取得には復帰したモニターの識別子が必要です。"));
  return identity;
 }
 internal static Monitor SelectTarget(List<Monitor> list,string identity){
  var targets=list.FindAll(m=>m.Target);
  if(targets.Count!=1)
   throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("AW3426DWを一意に識別できません。対象数: ")+targets.Count);
  var target=targets[0];
  if(identity!=null&&!string.Equals(identity,target.Identity,StringComparison.Ordinal))
   throw new DdcException(DdcFailure.IdentityMismatch,UiLanguage.Text("記録されたAW3426DWと機器IDまたはEDIDが一致しません。"));
  if(list.FindAll(m=>m.Gdi==target.Gdi).Count!=1)
   throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("複製表示または曖昧なモニター経路です。"));
  return target;
 }
 internal static void GuardWrite(bool isConsole,int deadline,Func<bool> isCanceled){
  if(!isConsole)throw new DdcException(DdcFailure.Communication,"The interactive console changed.");
  if(OperationDeadline.Expired(deadline))throw new DdcException(DdcFailure.Communication,"Control request expired.");
  if(isCanceled!=null&&isCanceled())throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
 }
 static void SendVcp(IntPtr handle,byte code,uint value){
  if(!Native.SetVCPFeature(handle,code,value))
   throw new DdcException(DdcFailure.WriteFailed,UiLanguage.Text("VCP書き込み失敗: ")+Marshal.GetLastWin32Error());
 }
 static void WriteVcp(IntPtr handle,byte code,uint value,int deadline=0){
  GuardWrite(LocalBoundary.IsConsole,deadline,null);
  SendVcp(handle,code,value);
 }
 // Call with the same DDC mutex held for validation, the write and power readback.
 internal static void WithCurrentRequest(string path,string identity,string requestId,Action action){
  Store.WithPendingLock(path,()=>{
   if(!Store.MatchesPending(path,identity,requestId))
    throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
   action();
  });
 }
 internal static void SendSleep(string path,string identity,string requestId,int deadline,Func<bool> canSleep,Action send){
  if(string.IsNullOrEmpty(requestId))throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
  WithCurrentRequest(path,identity,requestId,()=>{
   GuardWrite(true,deadline,()=>SleepCancellation.IsCanceled(requestId)||!canSleep()||!TestGuardian.IsArmed(requestId));
   GuardWrite(true,deadline,()=>SleepCancellation.IsCanceled(requestId));
   send();
  });
 }
 internal static bool SleepWindowExpired(int now,int deadline){
  return deadline!=0&&unchecked(now-deadline)>=0;
 }
 static bool PowerIsOn(IntPtr handle){
  uint type,current,maximum;
  return Native.GetVCPFeatureAndVCPFeatureReply(handle,0xD6,out type,out current,out maximum)&&current==1;
 }
 internal static void RecoverPower(bool checkFirst,Func<bool> isOn,Action wake,Action waitForMonitor){
  if(checkFirst&&isOn())return;
  wake();
  if(isOn())return;
  waitForMonitor();
  if(!isOn())throw new DdcException(DdcFailure.WakeUnconfirmed,UiLanguage.Text("復帰送信後の電源Onを確認できません。"));
 }
 internal static void RecoverRequest(string path,string identity,string requestId,bool checkFirst,Func<bool> isOn,Action wake,Action waitForMonitor){
  Action recover=()=>RecoverPower(checkFirst,isOn,wake,waitForMonitor);
  // A null ID here must still match an identity-only beta.1 record.
  WithCurrentRequest(path,identity,requestId,recover);
 }
 internal static int Run(string[] args,int operationDeadline,string requestId=null,string proof=null){
  if(!LocalBoundary.IsConsole)return 1;
  Console.SetOut(new System.IO.StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
  try{
   if(args[1]=="sleep"&&(SleepCancellation.IsCanceled(requestId)||!ProofConfiguration.IsFingerprint(proof)))
    throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
   return WithDdc(()=>RunCore(args,operationDeadline,requestId,proof));
  }catch(DdcException ex){Console.Write(new XElement("error",new XAttribute("kind",ex.Failure),ex.Message));return 1;}
   catch(Exception ex){Console.Write(new XElement("error",Store.FormatException(ex)));return 1;}
 }
 internal static int WithDdc(Func<int> run,string lease="DDC"){
  using(var machine=LocalBoundary.MachineMutex(lease)){
   if(machine==null)throw new DdcException(DdcFailure.Communication,UiLanguage.Text("DDC通信の排他ロックを開けません。"));
   if(!LocalBoundary.Acquire(machine,2000))throw new DdcException(DdcFailure.Communication,UiLanguage.Text("別のDDC通信が処理中です。"));
   try{
    using(var mutex=new System.Threading.Mutex(false,"Local\\AlienNap-"+lease+"-Serial")){
     if(!LocalBoundary.Acquire(mutex,1000))throw new DdcException(DdcFailure.Communication,UiLanguage.Text("別のDDC通信が処理中です。"));
     try{return run();}
     finally{mutex.ReleaseMutex();}
    }
   }finally{machine.ReleaseMutex();}
  }
 }
 internal static bool MatchesSleepConfiguration(XElement snapshot,string target,string proof){
  var current=ProofConfiguration.Read(snapshot);
  return current!=null&&current.Matches(proof,target);
 }
 // Still inside the original DDC lease. The VCP read may have spanned a hotplug or HDR change.
 internal static void SendBrightness(Monitor before,List<Monitor> current,bool complete,Action write){
  var now=SelectTarget(current,before.Identity);
  if(!complete||now.H!=before.H||now.Gdi!=before.Gdi||now.Route==null||before.Route==null||
     now.Route.Key==null||now.Route.Key!=before.Route.Key||now.ModeError!=null||DisplayModes.Problem(now.Xml())!=null)
   throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("表示構成を確認できません。"));
  if(!now.Color.StartsWith("SDR",StringComparison.Ordinal)||!now.Route.Color.StartsWith("SDR",StringComparison.Ordinal))
   throw new DdcException(DdcFailure.Communication,UiLanguage.Text("HDRまたは状態不明のため輝度変更を停止しました。"));
  write();
 }
 static bool SleepConfigurationStillMatches(Monitor target,string proof){
  bool complete;
  var current=Native.Monitors(out complete);
  return complete&&current.Any(m=>m.Target&&m.Identity==target.Identity&&m.H==target.H&&m.Gdi==target.Gdi)&&
   MatchesSleepConfiguration(MonitorSnapshot(current,complete),target.Identity,proof);
 }
 internal static XElement MonitorSnapshot(List<Monitor> list,bool complete){
  var rows=list.Select(m=>m.Xml()).ToArray();
  string issue=rows.Select(m=>(string)m.Attribute("issue")).FirstOrDefault(s=>s!=null);
  if(issue==null)issue=complete?rows.Select(DisplayModes.Problem).FirstOrDefault(s=>s!=null):"routes";
  return new XElement("result",new XAttribute("pathsComplete",complete&&issue==null),
   issue==null?null:new XAttribute("issue",issue),rows);
 }
 static int RunCore(string[] args,int operationDeadline,string requestId,string proof){
  if(args[1]=="sleep"&&(string.IsNullOrEmpty(requestId)||SleepCancellation.IsCanceled(requestId)))
   throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
  string identity=RequestedIdentity(args);
  bool complete;
  var list=Native.Monitors(out complete);var root=MonitorSnapshot(list,complete);
  if(args[1]=="scan"){Console.Write(root);return 0;}
  // One logical display must map to one active EDID and one physical handle.
  var target=SelectTarget(list,identity);
  uint count;if(!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(target.H,out count)||count!=1)throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("物理モニターを一意に取得できません。"));
  var handles=new Native.Physical[1];if(!Native.GetPhysicalMonitorsFromHMONITOR(target.H,1,handles)||handles[0].Handle==IntPtr.Zero)throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("物理モニターハンドルの取得失敗"));
  try{IntPtr h=handles[0].Handle;uint t,c,max;
   if(args[1]=="recover-explicit"){
    RecoverPower(args[3]=="1",()=>PowerIsOn(h),()=>WriteVcp(h,0xD6,1),()=>System.Threading.Thread.Sleep(300));
   }else if(args[1]=="recover"){
    bool checkFirst=args.Length>3&&args[3]=="1";
    RecoverRequest(Store.PendingPath,target.Identity,requestId,checkFirst,()=>PowerIsOn(h),()=>WriteVcp(h,0xD6,1),()=>System.Threading.Thread.Sleep(300));
   }else if(IsWrite(args[1])){
    byte code=args[1]=="brightness"?(byte)0x10:(byte)0xD6;uint value=args[1]=="wake"?1u:4u;
    if(args[1]=="sleep"){
     if(SleepCancellation.IsCanceled(requestId)||!MatchesSleepConfiguration(root,target.Identity,proof))
      throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
     uint len; if(!Native.GetCapabilitiesStringLength(h,out len)||len==0||len>65535)throw new DdcException(DdcFailure.Communication,UiLanguage.Text("電源対応値を確認できません"));var caps=new StringBuilder((int)len);if(!Native.CapabilitiesRequestAndCapabilitiesReply(h,caps,len)||!System.Text.RegularExpressions.Regex.IsMatch(caps.ToString(),@"\bD6\([^)]*\b04\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new DdcException(DdcFailure.Communication,UiLanguage.Text("D6=04を申告していません"));
    }
    if(code==0x10&&(!complete||target.ModeError!=null||DisplayModes.Problem(target.Xml())!=null))
     throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("表示構成を確認できません。"));
    if(code==0x10){uint percent;if(args.Length<4||!uint.TryParse(args[3],out percent)||percent>100)throw new DdcException(DdcFailure.Communication,UiLanguage.Text("輝度は0〜100で指定してください。"));if(target.Color.StartsWith("HDR")||target.Color.Contains("不明"))throw new DdcException(DdcFailure.Communication,UiLanguage.Text("HDRまたは状態不明のため輝度変更を停止しました。"));if(!Native.GetVCPFeatureAndVCPFeatureReply(h,0x10,out t,out c,out max)||max==0)throw new DdcException(DdcFailure.Communication,UiLanguage.Text("輝度取得失敗"));value=(uint)Math.Round(max*percent/100.0);}
    if(args[1]=="sleep"){
     int testDeadline=args.Length>3?int.Parse(args[3],System.Globalization.CultureInfo.InvariantCulture):0;
     SendSleep(Store.PendingPath,target.Identity,requestId,operationDeadline,
      ()=>SleepConfigurationStillMatches(target,proof)&&LocalBoundary.CanSwitchOff&&!SleepWindowExpired(Environment.TickCount,testDeadline),
      ()=>SendVcp(h,code,value));
    }else if(args[1]=="wake"){
     WithCurrentRequest(Store.PendingPath,target.Identity,requestId,()=>WriteVcp(h,code,value,operationDeadline));
    }else if(code==0x10){
     bool freshComplete;
     var fresh=Native.Monitors(out freshComplete);
     SendBrightness(target,fresh,freshComplete,()=>WriteVcp(h,code,value,operationDeadline));
    }else WriteVcp(h,code,value,operationDeadline);
    root.SetAttributeValue("written",value);
   }else if(args[1]==BrightnessReadCommand||args[1]=="status"||args[1]=="capabilities"){
    bool ok=Native.GetVCPFeatureAndVCPFeatureReply(h,0x10,out t,out c,out max);
    int error=ok?0:Marshal.GetLastWin32Error();
    var brightness=new XElement("brightness",new XAttribute("ok",ok),new XAttribute("current",c),new XAttribute("max",max));
    if(!ok)brightness.SetAttributeValue("win32Error",error);
    root.Add(brightness);
    if(args[1]!=BrightnessReadCommand){
     ok=Native.GetVCPFeatureAndVCPFeatureReply(h,0xD6,out t,out c,out max);root.Add(new XElement("power",new XAttribute("ok",ok),new XAttribute("current",c)));
     if(args[1]=="capabilities"){uint n;if(Native.GetCapabilitiesStringLength(h,out n)&&n>0&&n<65536){var s=new StringBuilder((int)n);if(Native.CapabilitiesRequestAndCapabilitiesReply(h,s,n))root.Add(new XElement("capabilities",s.ToString()));}}
    }
   }else throw new DdcException(DdcFailure.Communication,UiLanguage.Text("不明なコマンド"));
  }finally{foreach(var p in handles)if(p.Handle!=IntPtr.Zero)Native.DestroyPhysicalMonitor(p.Handle);}
  Console.Write(root);return 0;
 }
}
}
