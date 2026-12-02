using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace AlienNap {
 static class DisplayPowerEvents {
  static Guid sessionDisplayStatus=new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
  [DllImport("user32.dll",SetLastError=true)]
  static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd,ref Guid setting,uint flags);
  [DllImport("user32.dll",SetLastError=true)]
  public static extern bool UnregisterPowerSettingNotification(IntPtr handle);
  public static IntPtr Watch(IntPtr hwnd){
   return RegisterPowerSettingNotification(hwnd,ref sessionDisplayStatus,0);
  }
  internal static bool IsDisplayOn(IntPtr data){
   return data!=IntPtr.Zero&&
    (Guid)Marshal.PtrToStructure(data,typeof(Guid))==sessionDisplayStatus&&
    Marshal.ReadInt32(data,16)==4&&Marshal.ReadInt32(data,20)==1;
  }
 }

 sealed class ManualWakeHold {
  bool awaitingInactive;
  TimeSpan deadline;
  public void Begin(TimeSpan now){
   awaitingInactive=true;
   deadline=now.Add(TimeSpan.FromSeconds(10));
  }
  public bool Blocks(TimeSpan now,bool known,bool active){
   if(known&&!active)awaitingInactive=false;
   return awaitingInactive||now<deadline;
  }
  public bool Monitoring {get{return awaitingInactive;}}
 }

 sealed class DisplayReadRetry {
  int attempts;
  TimeSpan? due;
  public bool Pending {get{return due.HasValue;}}
  bool running;
  public bool Begin(TimeSpan now){
   if(Pending||running)return false;
   attempts=0;
   due=now;
   return true;
  }
  public bool Take(TimeSpan now,bool blocked){
   if(blocked||!due.HasValue||now<due.Value)return false;
   due=null;
   running=true;
   attempts++;
   return true;
  }
  public void Failed(TimeSpan now){
   if(!running)return;
   running=false;
   if(attempts<3)due=now.Add(TimeSpan.FromSeconds(attempts==1?1:3));
  }
  public void Clear(){due=null;attempts=0;running=false;}
 }

 sealed class ManualSaver:IDisposable {
  [StructLayout(LayoutKind.Sequential)]
  struct Rect {public int Left,Top,Right,Bottom;}
  delegate void WinEvent(IntPtr hook,uint evt,IntPtr hwnd,int objectId,int childId,uint thread,uint time);
  [DllImport("user32.dll")]
  static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,WinEvent handler,uint process,uint thread,uint flags);
  [DllImport("user32.dll")]
  static extern bool UnhookWinEvent(IntPtr hook);
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern bool IsWindowVisible(IntPtr window);
  [DllImport("user32.dll")]
  static extern IntPtr GetWindow(IntPtr window,uint command);
  [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
  static extern int GetWindowLong(IntPtr window,int index);
  [DllImport("user32.dll")]
  static extern bool GetWindowRect(IntPtr window,out Rect bounds);
  [DllImport("user32.dll")]
  static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);

  readonly Dispatcher dispatcher;
  readonly Action<string> log;
  readonly WinEvent foreground;
  readonly WinEvent launchedWindow;
  readonly int session;
  IntPtr hook,launchHook;
  Process saver,launching;
  IntPtr saverWindow;
  string launchId;
  readonly Stopwatch launchClock=new Stopwatch();
  bool closed;
  public static string SystemSaverPath {get{return Path.Combine(Environment.SystemDirectory,"ssText3d.scr");}}
  public bool Active {get{return saver!=null&&!saver.HasExited&&IsWindowVisible(saverWindow);}}

  public ManualSaver(Dispatcher dispatcher,Action<string> log){
   this.dispatcher=dispatcher;this.log=log;
   using(var process=Process.GetCurrentProcess())session=process.SessionId;
   foreground=(h,e,window,obj,child,thread,time)=>{try{Observe(window);}catch(Exception error){log(UiLanguage.Text("スクリーンセーバーの確認: ")+Store.FormatException(error));}};
   launchedWindow=(h,e,window,obj,child,thread,time)=>{
    if(obj==0&&child==0)foreground(h,e,window,obj,child,thread,time);
   };
   hook=SetWinEventHook(3,3,IntPtr.Zero,foreground,0,0,2);
   if(hook==IntPtr.Zero)log(UiLanguage.Text("手動スクリーンセーバーの前面通知を登録できません。"));
   Observe(GetForegroundWindow());
  }

  internal static bool Candidate(string executable,string expectedPath,int actualSession,int expectedSession,bool child,bool owned){
   return !child&&!owned&&actualSession==expectedSession&&string.Equals(executable,expectedPath,StringComparison.OrdinalIgnoreCase);
  }
  internal static bool Covers(Rectangle actual,Rectangle expected){
   return expected.Width>0&&expected.Height>0&&
    Math.Abs(actual.Left-expected.Left)<=2&&Math.Abs(actual.Top-expected.Top)<=2&&
    Math.Abs(actual.Right-expected.Right)<=2&&Math.Abs(actual.Bottom-expected.Bottom)<=2;
  }
  public void ObserveForeground(){Observe(GetForegroundWindow());}
  public bool Sample(){
   if(launchId!=null&&!Active){
    if(launchClock.Elapsed>=TimeSpan.FromSeconds(15))FinishLaunch(ControlResult.Failed,UiLanguage.Text("全画面を15秒以内に確認できません"));
    else ObserveForeground();
   }
   return Active;
  }
  void Observe(IntPtr window){
   if(closed||Active||window==IntPtr.Zero||!IsWindowVisible(window)||
      (GetWindowLong(window,-16)&0x40C00000)!=0||GetWindow(window,4)!=IntPtr.Zero)return;
   Rect rect;
   if(!GetWindowRect(window,out rect))return;
   var bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
   if(!Covers(bounds,Forms.Screen.FromHandle(window).Bounds)&&!Covers(bounds,Forms.SystemInformation.VirtualScreen))return;
   uint pid;
   GetWindowThreadProcessId(window,out pid);
   if(pid==0)return;
   Process process=null;
   try{
    process=Process.GetProcessById((int)pid);
    if(!Candidate(process.MainModule.FileName,SystemSaverPath,process.SessionId,session,false,false))return;
    if(saver!=null)saver.Dispose();
    process.Exited+=SaverExited;
    process.EnableRaisingEvents=true;
    saver=process;
    saverWindow=window;
    process=null;
    if(launchId!=null&&launching!=null&&launching.Id==(int)pid){
     FinishLaunch(ControlResult.Completed,null);
    }
    log("手動スクリーンセーバー開始: ssText3d.scr");
   }catch(System.ComponentModel.Win32Exception){}
   catch(ArgumentException){}
   catch(InvalidOperationException){}
   finally{if(process!=null)process.Dispose();}
  }

  void SaverExited(object sender,EventArgs e){
   dispatcher.BeginInvoke(new Action(()=>{
    if(!ReferenceEquals(saver,sender))return;
    saver.Dispose();saver=null;
    if(!closed)log("手動スクリーンセーバー終了: ssText3d.scr");
   }));
  }
  public ControlResult Start(string id){
   ObserveForeground();
   if(Active)return ControlResult.Completed;
   if(launching!=null&&!launching.HasExited)return ControlResult.Rejected;
   if(launching!=null){
    FinishLaunch(ControlResult.Failed,UiLanguage.Text("スクリーンセーバーが終了しました"));
    launching.Dispose();launching=null;
   }
   var process=Process.Start(new ProcessStartInfo(SystemSaverPath,"/s"){UseShellExecute=false,CreateNoWindow=true});
   if(process==null)return ControlResult.Failed;
   process.Exited+=(s,e)=>dispatcher.BeginInvoke(new Action(()=>{
    if(ReferenceEquals(launching,process)){
     FinishLaunch(ControlResult.Failed,UiLanguage.Text("全画面を確認する前に終了しました"));
     launching.Dispose();launching=null;
    }
   }));
   launching=process;
   launchId=id;
   launchClock.Restart();
   launchHook=SetWinEventHook(0x8002,0x8002,IntPtr.Zero,launchedWindow,(uint)process.Id,0,2);
   process.EnableRaisingEvents=true;
   return ControlResult.Pending;
  }
  public bool LaunchPending {get{return launchId!=null;}}
  void FinishLaunch(ControlResult result,string detail){
   if(launchHook!=IntPtr.Zero){UnhookWinEvent(launchHook);launchHook=IntPtr.Zero;}
   if(launchId!=null)log("CLI確定 "+launchId+" "+result+" screensaver"+(detail==null?"":": "+detail));
   launchId=null;
   launchClock.Stop();
  }
  public void Dispose(){
   closed=true;
   FinishLaunch(ControlResult.Rejected,UiLanguage.Text("AlienNapを終了"));
   if(hook!=IntPtr.Zero){UnhookWinEvent(hook);hook=IntPtr.Zero;}
   if(saver!=null){saver.Dispose();saver=null;}
   if(launching!=null){launching.Dispose();launching=null;}
  }
 }
}
