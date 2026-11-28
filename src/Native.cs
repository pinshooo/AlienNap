using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
 public static Device GetDevice(string name,uint i) { Device d=new Device(); d.cb=Marshal.SizeOf(typeof(Device)); EnumDisplayDevices(name,i,ref d,1); return d; }
 static void Header(IntPtr p,int type,int size,IntPtr path,int adapterOffset,int idOffset) { for(int i=0;i<size;i++) Marshal.WriteByte(p,i,0); Marshal.WriteInt32(p,0,type); Marshal.WriteInt32(p,4,size); Marshal.WriteInt64(p,8,Marshal.ReadInt64(path,adapterOffset)); Marshal.WriteInt32(p,16,Marshal.ReadInt32(path,idOffset)); }
 public static Dictionary<string,string> ColorInfo() {
  var result=new Dictionary<string,string>(); uint pc,mc; if(GetDisplayConfigBufferSizes(2,out pc,out mc)!=0)return result;
  IntPtr paths=Marshal.AllocHGlobal((int)pc*72),modes=Marshal.AllocHGlobal((int)mc*64),packet=Marshal.AllocHGlobal(420);
  try {if(QueryDisplayConfig(2,ref pc,paths,ref mc,modes,IntPtr.Zero)!=0)return result;
   for(int i=0;i<pc;i++){IntPtr p=IntPtr.Add(paths,i*72); Header(packet,1,84,p,0,8); if(DisplayConfigGetDeviceInfo(packet)!=0)continue; string gdi=Marshal.PtrToStringUni(IntPtr.Add(packet,20)); Header(packet,9,32,p,20,28); string color="HDR状態不明"; if(DisplayConfigGetDeviceInfo(packet)==0){int f=Marshal.ReadInt32(packet,20); color=(f&2)!=0?"HDR / Advanced Color 有効":"SDR";} uint n=(uint)Marshal.ReadInt32(p,48),d=(uint)Marshal.ReadInt32(p,52); result[gdi]=color+ (d==0?"":" · "+Math.Round((double)n/d,2)+" Hz"); }
  }finally{Marshal.FreeHGlobal(paths);Marshal.FreeHGlobal(modes);Marshal.FreeHGlobal(packet);} return result;
 }
 public static List<Monitor> Monitors() {
  var list=new List<Monitor>(); var colors=ColorInfo();
  EnumProc proc=delegate(IntPtr h,IntPtr dc,IntPtr rect,IntPtr data){Info info=new Info();info.cb=Marshal.SizeOf(typeof(Info));if(!GetMonitorInfo(h,ref info))return true;
   for(uint i=0;i<16;i++){Device d=GetDevice(info.Name,i);if(string.IsNullOrEmpty(d.Id))break;
    string[] parts=d.Id.Split('#'); string id=parts.Length>=3?"DISPLAY\\"+parts[1]+"\\"+parts[2]:d.Id; string model="",serial="",hash="";byte[] edid=null;
    using(var key=Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\"+id+"\\Device Parameters")){if(key!=null)edid=key.GetValue("EDID") as byte[];}
    if(edid!=null&&edid.Length>=128){int sum=0;for(int j=0;j<128;j++)sum+=edid[j];if((sum&255)==0){for(int j=54;j<=108;j+=18){if(edid[j]==0&&edid[j+1]==0&&edid[j+2]==0){string s=Encoding.ASCII.GetString(edid,j+5,13).Trim('\0','\r','\n',' ');if(edid[j+3]==252)model=s;if(edid[j+3]==255)serial=s;}} using(var sha=System.Security.Cryptography.SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(edid)).Replace("-","");}}
    list.Add(new Monitor{H=h,Gdi=info.Name,Id=id,Model=model,Serial=serial,Hash=hash,Description=d.Description,Color=colors.ContainsKey(info.Name)?colors[info.Name]:"HDR状態不明",X=info.l,Y=info.t,Width=info.r-info.l,Height=info.b-info.t});
   }return true;}; EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,proc,IntPtr.Zero); GC.KeepAlive(proc);return list;
 }
}
sealed class Monitor {
 public IntPtr H; public string Gdi,Id,Model,Serial,Hash,Description,Color;public int X,Y,Width,Height;
 public bool Target {get{return string.Equals(Model,"AW3426DW",StringComparison.OrdinalIgnoreCase)&&Id.StartsWith("DISPLAY\\DEL",StringComparison.OrdinalIgnoreCase)&&Hash.Length==64;}}
 public string Identity {get{return Id+"|"+Hash;}}
 public XElement Xml(){return new XElement("monitor",new XAttribute("id",Id),new XAttribute("identity",Identity),new XAttribute("model",Model),new XAttribute("serial",Serial),new XAttribute("gdi",Gdi),new XAttribute("color",Color),new XAttribute("x",X),new XAttribute("y",Y),new XAttribute("width",Width),new XAttribute("height",Height),new XAttribute("target",Target));}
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
  return command=="brightness"||command=="sleep"||command=="wake"||command=="recover";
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
 static void WriteVcp(IntPtr handle,byte code,uint value,int deadline=0){
  if(!LocalBoundary.IsConsole)throw new DdcException(DdcFailure.Communication,"The interactive console changed.");
  if(OperationDeadline.Expired(deadline))throw new DdcException(DdcFailure.Communication,"Control request expired.");
  if(!Native.SetVCPFeature(handle,code,value))
   throw new DdcException(DdcFailure.WriteFailed,UiLanguage.Text("VCP書き込み失敗: ")+Marshal.GetLastWin32Error());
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
 internal static int Run(string[] args,int operationDeadline){
  if(!LocalBoundary.IsConsole)return 1;
  Console.SetOut(new System.IO.StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true});
  using(var machine=LocalBoundary.MachineMutex("DDC")){
   if(machine==null){Console.Write(new XElement("error",UiLanguage.Text("DDC通信の排他ロックを開けません。")));return 1;}
   if(!LocalBoundary.Acquire(machine,2000)){Console.Write(new XElement("error",UiLanguage.Text("別のDDC通信が処理中です。")));return 1;}
   try{
    using(var mutex=new System.Threading.Mutex(false,"Local\\AlienNap-DDC-Serial")){
     if(!LocalBoundary.Acquire(mutex,1000)){Console.Write(new XElement("error",UiLanguage.Text("別のDDC通信が処理中です。")));return 1;}
     try{return RunCore(args,operationDeadline);}
     finally{mutex.ReleaseMutex();}
    }
   }finally{machine.ReleaseMutex();}
  }
 }
 static int RunCore(string[] args,int operationDeadline){ try {
  string identity=RequestedIdentity(args);
  var list=Native.Monitors();var root=new XElement("result");foreach(var m in list)root.Add(m.Xml());
  if(args[1]=="scan"){Console.Write(root);return 0;}
  // One logical display must map to one active EDID and one physical handle.
  var target=SelectTarget(list,identity);
  uint count;if(!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(target.H,out count)||count!=1)throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("物理モニターを一意に取得できません。"));
  var handles=new Native.Physical[1];if(!Native.GetPhysicalMonitorsFromHMONITOR(target.H,1,handles)||handles[0].Handle==IntPtr.Zero)throw new DdcException(DdcFailure.TargetUnavailable,UiLanguage.Text("物理モニターハンドルの取得失敗"));
  try{IntPtr h=handles[0].Handle;uint t,c,max;
   if(args[1]=="recover"){
    bool checkFirst=args.Length>3&&args[3]=="1";
    RecoverPower(checkFirst,()=>PowerIsOn(h),()=>WriteVcp(h,0xD6,1),()=>System.Threading.Thread.Sleep(300));
   }else if(IsWrite(args[1])){
    byte code=args[1]=="brightness"?(byte)0x10:(byte)0xD6;uint value=args[1]=="wake"?1u:4u;
    if(args[1]=="sleep"){uint len; if(!Native.GetCapabilitiesStringLength(h,out len)||len==0||len>65535)throw new Exception(UiLanguage.Text("電源対応値を確認できません"));var caps=new StringBuilder((int)len);if(!Native.CapabilitiesRequestAndCapabilitiesReply(h,caps,len)||!System.Text.RegularExpressions.Regex.IsMatch(caps.ToString(),@"\bD6\([^)]*\b04\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new Exception(UiLanguage.Text("D6=04を申告していません"));}
    if(code==0x10){uint percent;if(args.Length<4||!uint.TryParse(args[3],out percent)||percent>100)throw new Exception(UiLanguage.Text("輝度は0〜100で指定してください。"));if(target.Color.StartsWith("HDR")||target.Color.Contains("不明"))throw new Exception(UiLanguage.Text("HDRまたは状態不明のため輝度変更を停止しました。"));if(!Native.GetVCPFeatureAndVCPFeatureReply(h,0x10,out t,out c,out max)||max==0)throw new Exception(UiLanguage.Text("輝度取得失敗"));value=(uint)Math.Round(max*percent/100.0);}
    int deadline;
    if(args[1]=="sleep"&&args.Length>3&&(!int.TryParse(args[3],out deadline)||SleepWindowExpired(Environment.TickCount,deadline)))
     throw new DdcException(DdcFailure.Communication,UiLanguage.Text("安全確認テストの消灯可能時間を過ぎました。"));
    WriteVcp(h,code,value,operationDeadline);root.SetAttributeValue("written",value);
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
   }else throw new Exception(UiLanguage.Text("不明なコマンド"));
  }finally{foreach(var p in handles)if(p.Handle!=IntPtr.Zero)Native.DestroyPhysicalMonitor(p.Handle);}
  Console.Write(root);return 0;
 }catch(DdcException ex){Console.Write(new XElement("error",new XAttribute("kind",ex.Failure),ex.Message));return 1;}
 catch(Exception ex){Console.Write(new XElement("error",ex.Message));return 1;}}
}
}
