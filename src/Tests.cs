using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Xml.Linq;
using System.Runtime.InteropServices;
namespace AlienNap {
static class Tests {
 static int checks;
 static void Assert(bool success,string name){checks++;if(!success)throw new Exception(name);}
 static bool FailsWith(Action action,DdcFailure failure){
  try{action();return false;}
  catch(DdcException e){return e.Failure==failure;}
 }
 static TimeSpan At(int seconds){return TimeSpan.FromSeconds(seconds);}
 static void PublicationTests(){
  Assert(UiLanguage.UseJapanese("auto","ja")&&!UiLanguage.UseJapanese("auto","en"),"Windows display language is the default");
  Assert(!UiLanguage.UseJapanese("en","ja")&&UiLanguage.UseJapanese("ja","en"),"Explicit locale overrides Windows");
  Assert(UiLanguage.Normalize("unknown")=="auto"&&UiLanguage.Count>220,"Locale is bounded and translations are present");
  UiLanguage.Select("en");
  Assert(UiLanguage.Text("安全確認テストが必要です")=="Safety check required","English renders the safety notice");
  Assert(UiLanguage.Render("起動: AlienNap 1.3.0")=="Startup: AlienNap 1.3.0","Legacy Japanese events render in English");
  UiLanguage.Select("ja");
  Assert(UiLanguage.Text("安全確認テストが必要です")=="安全確認テストが必要です","Japanese retains the safety notice");
  Assert(Store.SanitizeLog(@"failed at Q:\Sample\Private\AlienNap.exe").Contains("[path]"),"Public logs redact absolute paths");
  Assert(Store.SanitizeLog(@"device DISPLAY\DELFAKE\example|"+new string('A',64))=="device [device]","Public logs redact device identity and EDID hash");
  Assert(!OperationDeadline.Expired(OperationDeadline.Start())&&OperationDeadline.Expired(unchecked(System.Environment.TickCount-5)),"Valid and elapsed CLI deadlines differ");
  ControlTimeoutTest();
  Assert(RunFixture("--worker")==4&&RunFixture("--guardian")==4,"Legacy direct worker and guardian invocations are blocked");
  Assert(RunFixture("--internal audit "+Guid.NewGuid().ToString("N"))==4,"A direct internal start without a trusted handoff is blocked");
  using(var child=ChildRequest.Start("audit","fixture",false,2200)){
   Assert(child.WaitForExit(3000)&&child.ExitCode==0,"Real child authenticates the product handoff without touching DDC");
  }
  string name="AlienNap.FirstInstance.Test."+Guid.NewGuid().ToString("N");
  using(var first=LocalBoundary.FirstPipe(name)){
   bool blocked=false;
   try{using(var duplicate=LocalBoundary.FirstPipe(name)){}}
   catch(System.ComponentModel.Win32Exception){blocked=true;}
   Assert(blocked,"First-instance pipe ownership cannot replace an existing listener");
  }
  string mutexName="Test."+Guid.NewGuid().ToString("N");
  using(var lease=LocalBoundary.MachineMutex(mutexName)){
   Assert(LocalBoundary.Acquire(lease,0),"Machine lease is available for the first owner");
   try{
    Assert(System.Threading.Tasks.Task.Run(()=>{
     using(var second=LocalBoundary.MachineMutex(mutexName)){
      if(!LocalBoundary.Acquire(second,0))return true;
      second.ReleaseMutex();
      return false;
     }
    }).GetAwaiter().GetResult(),"A second owner cannot enter the same machine lease");
   }finally{lease.ReleaseMutex();}
  }
  MachineMutexAccessTests();
  Assert(AppIcon.Window.IsFrozen&&AppIcon.Window.Width>0,"WPF loads the embedded window icon");
  using(var icon=AppIcon.Tray())
   Assert(icon.Width>0&&icon.Height>0&&icon.Handle!=IntPtr.Zero,"The embedded icon loads at the Windows notification area size");
  string token=Guid.NewGuid().ToString("N");
  string directory=Path.Combine(Path.GetTempPath(),"AlienNap-peer-test-"+token);
  Directory.CreateDirectory(directory);
  string copy=Path.Combine(directory,"AlienNap.exe");
  try{
   File.Copy(Store.Exe,copy);
   using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(copy,"--selftest peer "+token){
    UseShellExecute=false,CreateNoWindow=true})){
    // The fixture readiness file prevents a race with the initial connection.
    string ready=Path.Combine(directory,"ready");
    var wait=System.Diagnostics.Stopwatch.StartNew();
    while(!File.Exists(ready)&&!child.HasExited&&wait.ElapsedMilliseconds<3500)Thread.Sleep(20);
    Assert(File.Exists(ready)&&ControlPipe.Send(ControlCommand.Parse("wake"),"AlienNap.Peer.Test."+token)==ControlResult.Unavailable,
     "A same-user, same-session pipe owned by a different executable path is rejected");
    Assert(child.WaitForExit(4000)&&child.ExitCode==0,"The spoof fixture received no CLI request");
   }
  }finally{File.Delete(copy);File.Delete(Path.Combine(directory,"ready"));Directory.Delete(directory);}
 }
 static void MachineMutexAccessTests(){
  string name="AccessTest."+Guid.NewGuid().ToString("N");
  bool created;
  using(var owner=new Mutex(false,LocalBoundary.MachineMutexPrefix+name,out created)){
   var acl=new MutexSecurity();
   acl.SetAccessRuleProtection(true,false);
   var user=LocalBoundary.User();
   var rights=MutexRights.Synchronize|MutexRights.Modify;
   acl.AddAccessRule(new MutexAccessRule(user,rights,AccessControlType.Allow));
   owner.SetAccessControl(acl);
   using(var shared=LocalBoundary.MachineMutex(name)){
    Assert(shared!=null&&LocalBoundary.Acquire(shared,0),"Machine lock reopens with only the shared rights");
    shared.ReleaseMutex();
   }
   acl.AddAccessRule(new MutexAccessRule(user,rights,AccessControlType.Deny));
   owner.SetAccessControl(acl);
   using(var denied=LocalBoundary.MachineMutex(name))
    Assert(denied==null,"Access denial leaves no usable machine lock");
  }
 }
 static void ControlTimeoutTest(){
  string name="AlienNap.Timeout.Test."+Guid.NewGuid().ToString("N");
  var slowResult=new TaskCompletionSource<ControlResult>();
  int slowRequests=0;
  var pipe=new ControlPipe(name,(command,id,deadline)=>{
   if(command.Action!=ControlAction.PowerNap)return Task.FromResult(ControlResult.Completed);
   Interlocked.Increment(ref slowRequests);
   return slowResult.Task;
  },line=>{});
  var listening=pipe.Listen();
  try{
   Assert(ControlPipe.Send(ControlCommand.Parse("powernap toggle"),name,1000)==ControlResult.Unknown,
    "An accepted request with no timely result reports an unknown outcome");
   Assert(Volatile.Read(ref slowRequests)==1,"An accepted request is not replayed after timeout");
   slowResult.SetResult(ControlResult.Completed);
   Assert(ControlPipe.Send(ControlCommand.Parse("refresh"),name)==ControlResult.Completed,
    "The server accepts the next request after a timed-out client disconnects");
  }finally{
   slowResult.TrySetResult(ControlResult.Completed);
   pipe.Dispose();
   listening.GetAwaiter().GetResult();
  }
 }
 internal static int HoldFixture(string token){
  Guid parsed;
  if(!Guid.TryParseExact(token,"N",out parsed))return 1;
  try{
   using(var ev=EventWaitHandle.OpenExisting("Local\\AlienNap-SelfTest-Hold-"+token)){
    ev.WaitOne(5000);
    return 0;
   }
  }catch(WaitHandleCannotBeOpenedException){return 1;}
 }
 internal static int WatchGuardianFixture(string token,string pidText,string pendingPath,string markerPath){
  Guid parsed;
  uint pid;
  if(!Guid.TryParseExact(token,"N",out parsed)||!uint.TryParse(pidText,out pid))return 1;
  string temp=Path.GetFullPath(Path.GetTempPath());
  if(!Path.GetFullPath(pendingPath).StartsWith(temp,StringComparison.OrdinalIgnoreCase)||
     !Path.GetFullPath(markerPath).StartsWith(temp,StringComparison.OrdinalIgnoreCase))return 1;
  using(var parent=LocalBoundary.OpenProductWaitHandle(pid)){
   if(parent==null)return 1;
   return TestGuardian.RunWatch(token,parent,20,20,
    ()=>{
     try{return Store.MatchesPending(pendingPath,TestMonitorIdentity(),token);}
     catch(IOException){
      // The watch fixture can release its file lock as soon as the child saw it.
      using(var readFailed=EventWaitHandle.OpenExisting("Local\\AlienNap-Test-"+token+"-completed"))
       readFailed.Set();
      throw;
     }
    },
    attempt=>{File.WriteAllText(markerPath,"recovered:"+attempt);return true;});
  }
 }
 static void WatchGuardianProcessTests(){
  // 1. Unified watch guardian: parent crash recovery, normal disarm, cleared pending record, retries.
  string gToken=Guid.NewGuid().ToString("N");
  int attempts=0;
  using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-ready"))
  using(var completed=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-completed"))
  using(var aborted=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-aborted"))
  using(var parentExit=new ManualResetEvent(false)){
   var task=Task.Run(()=>TestGuardian.RunWatch(gToken,parentExit,0,10,()=>true,attempt=>++attempts==2));
   Assert(ready.WaitOne(2000),"Watch guardian signals readiness before waiting");
   parentExit.Set();
   Assert(task.GetAwaiter().GetResult()==0&&attempts==2,"Watch guardian recovers with bounded retries after parent exit");
  }
  gToken=Guid.NewGuid().ToString("N");
  attempts=0;
  using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-ready"))
  using(var completed=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-completed"))
  using(var aborted=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+gToken+"-aborted"))
  using(var parentExit=new ManualResetEvent(false)){
   var task=Task.Run(()=>TestGuardian.RunWatch(gToken,parentExit,0,10,()=>attempts==0,attempt=>{attempts++;return false;}));
   Assert(ready.WaitOne(2000),"Watch guardian ready for pending-cleared check");
   parentExit.Set();
   Assert(task.GetAwaiter().GetResult()==2&&attempts==1,"Watch guardian stops retrying once the pending record is cleared");
  }
  // Real multi-process watch guardian tests (parent exit triggers recovery; disarm exits cleanly; cleared record skips recovery).
  string workDir=Path.Combine(Path.GetTempPath(),"AlienNap-watch-test-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(workDir);
  try{
   foreach(string scenario in new[]{"kill","disarm","cleared","locked"}){
    string holdToken=Guid.NewGuid().ToString("N");
    string watchToken=Guid.NewGuid().ToString("N");
    string pending=Path.Combine(workDir,scenario+"-pending.txt");
    string marker=Path.Combine(workDir,scenario+"-marker.txt");
    Store.WritePending(pending,TestMonitorIdentity(),watchToken);
    using(var holdEvent=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-SelfTest-Hold-"+holdToken))
    using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+watchToken+"-ready"))
    using(var completed=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+watchToken+"-completed"))
    using(var aborted=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AlienNap-Test-"+watchToken+"-aborted"))
    using(var parentProc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Store.Exe,"--selftest hold "+holdToken){UseShellExecute=false,CreateNoWindow=true}))
    using(var watchProc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Store.Exe,"--selftest watch-guardian "+watchToken+" "+parentProc.Id+" \""+pending+"\" \""+marker+"\""){UseShellExecute=false,CreateNoWindow=true})){
     Assert(ready.WaitOne(4000),"Real watch guardian becomes ready for scenario: "+scenario);
     if(scenario=="disarm"){
      aborted.Set();
      Assert(watchProc.WaitForExit(4000)&&watchProc.ExitCode==2&&!File.Exists(marker),"Disarmed watch guardian exits without recovering");
      holdEvent.Set();
      parentProc.WaitForExit(3000);
     }else{
      if(scenario=="cleared")File.Delete(pending);
      using(var locked=scenario=="locked"?new FileStream(pending,FileMode.Open,FileAccess.Read,FileShare.None):null){
       parentProc.Kill();
       parentProc.WaitForExit(3000);
       if(locked!=null)Assert(completed.WaitOne(3000),"Real watch guardian observes a sharing violation after parent termination");
      }
      Assert(watchProc.WaitForExit(4000),"Real watch guardian finishes after parent exit: "+scenario);
      if(scenario=="kill"||scenario=="locked")Assert(watchProc.ExitCode==0&&File.Exists(marker)&&File.ReadAllText(marker)=="recovered:0","Real watch guardian recovers after parent process termination: "+scenario);
      else Assert(watchProc.ExitCode==2&&!File.Exists(marker),"Real watch guardian skips recovery when pending record was already cleared");
     }
    }
   }
  }finally{try{Directory.Delete(workDir,true);}catch{}}

 }

 static void Beta2StabilityTests(){
  // 2. Startup recovery arms post-wake re-sleep hold.
  Assert(RecoveryPolicy.ShouldHoldAfterWake(false,false,true),"Startup pending recovery arms re-sleep hold");
  Assert(RecoveryPolicy.ShouldHoldAfterWake(true,false,false)&&RecoveryPolicy.ShouldHoldAfterWake(false,true,false),"External and manual wake still arm re-sleep hold");
  Assert(!RecoveryPolicy.ShouldHoldAfterWake(false,false,false),"Normal screensaver-end wake does not require manual hold");
  var startupHold=new ManualWakeHold();
  if(RecoveryPolicy.ShouldHoldAfterWake(false,false,true))startupHold.Begin(At(0));
  Assert(startupHold.Blocks(At(15),true,true)&&!startupHold.Blocks(At(16),true,false),"Startup recovery blocks re-sleep during the same screensaver");

  // 3. Sleep cancellation before DDC write and isolation between old/new requests.
  using(var first=new SleepCancellation())
  using(var second=new SleepCancellation()){
   Assert(!SleepCancellation.IsCanceled(first.Token)&&!SleepCancellation.IsCanceled(second.Token),"Fresh sleep requests are active");
   Assert(!SleepCancellation.IsCanceled("")&&SleepCancellation.IsCanceled("not-a-guid"),"Empty token is ignored while malformed token fails closed");
   first.Cancel();
   Assert(first.Canceled&&SleepCancellation.IsCanceled(first.Token)&&!SleepCancellation.IsCanceled(second.Token),"Canceling one sleep request does not affect a newer request");
   Assert(FailsWith(()=>Worker.GuardWrite(true,0,()=>SleepCancellation.IsCanceled(first.Token)),DdcFailure.Canceled),"Canceled sleep is rejected immediately before VCP write");
   Assert(FailsWith(()=>Worker.GuardWrite(false,0,()=>false),DdcFailure.Communication),"Non-console write is rejected");
   Worker.GuardWrite(true,0,()=>SleepCancellation.IsCanceled(second.Token));
   string fakeId="DISPLAY\\DELFAKE\\fixture|"+new string('A',64);
   Assert(FailsWith(()=>Client.Run("sleep",fakeId,0,4000,requestId:first.Token),DdcFailure.Canceled),"Client aborts canceled sleep before spawning worker");
   using(var child=ChildRequest.Start("worker","sleep\n"+fakeId+"\n0\n0\nja\n"+first.Token+"\n"+new string('A',64),true,2200)){
    string raw=child.StandardOutput.ReadToEnd();
    Assert(child.WaitForExit(3000)&&child.ExitCode==1&&raw.Contains("Canceled"),"Real worker aborts canceled sleep without touching DDC");
   }
  }
  string disposedToken;
  using(var tempCancel=new SleepCancellation()){disposedToken=tempCancel.Token;}
  Assert(SleepCancellation.IsCanceled(disposedToken),"Disposed sleep cancellation token fails closed");

  // 4. Windows Lock and ConsoleDisconnect hold new sleeps until Unlock and ConsoleConnect.
  var session=new SessionAvailability();
  Assert(!session.SleepBlocked,"Active unlocked console allows sleep");
  Assert(session.OnSwitch(Microsoft.Win32.SessionSwitchReason.SessionLock)&&session.SleepBlocked,"SessionLock blocks new sleep");
  Assert(!session.OnSwitch(Microsoft.Win32.SessionSwitchReason.SessionLock),"Duplicate SessionLock is ignored");
  Assert(session.OnSwitch(Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect)&&session.SleepBlocked,"ConsoleDisconnect keeps sleep blocked");
  Assert(session.OnSwitch(Microsoft.Win32.SessionSwitchReason.SessionUnlock)&&session.SleepBlocked,"Unlock alone does not clear ConsoleDisconnect block");
  Assert(session.OnSwitch(Microsoft.Win32.SessionSwitchReason.ConsoleConnect)&&!session.SleepBlocked,"ConsoleConnect restores availability once both are cleared");

  // 5. Log sanitization, exception formatting, strict size cap, concurrent writes, rotation, and history compatibility.
  string sampleSid=string.Join("-",new[]{"S","1","5","21","1","2","3","1001"});
  string sampleMail=string.Join("@",new[]{"sample","example.invalid"});
  string dirty="line1\r\nline2 Q:\\Sample\\Private\\secret.txt \\\\?\\DISPLAY#DEL1234#inst "+sampleSid+" "+sampleMail+" "+new string('a',64);
  string sanitized=Store.SanitizeLog(dirty);
  Assert(!sanitized.Contains("\r")&&!sanitized.Contains("\n"),"Sanitized log is strictly single line");
  Assert(!sanitized.Contains("secret.txt")&&!sanitized.Contains("DEL1234")&&!sanitized.Contains(sampleSid)&&!sanitized.Contains(sampleMail)&&!sanitized.Contains(new string('a',64)),"Sanitized log redacts paths, device IDs, SIDs, emails, and standalone hashes");
  Assert(Store.SanitizeLog(new string('x',700)).Length==Store.MaxLogEntryChars,"Long log lines are bounded");
  var sampleEx=new IOException("Cannot open Q:\\Sample\\Private\\file.xml\r\n   at Stack.Trace()");
  string formatted=Store.FormatException(sampleEx);
  Assert(formatted=="IOException","Formatted exception omits raw exception text and preserves its type");
  var errEntry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 "+formatted);
  Assert(errEntry!=null&&errEntry.Kind==HistoryKind.Error,"Formatted exception parses as error history");
  var sessionEntry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 セッションイベント: SessionLock");
  var cancelEntry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 消灯要求を送信前に取り消し");
  Assert(sessionEntry!=null&&sessionEntry.Kind==HistoryKind.Power&&cancelEntry!=null&&cancelEntry.Kind==HistoryKind.Power,"New session and cancel events parse as power history");
  string logDir=Path.Combine(Path.GetTempPath(),"AlienNap-log-test-"+Guid.NewGuid().ToString("N"));
  string logMutex="Local\\AlienNap-LogTest-"+Guid.NewGuid().ToString("N");
  try{
   const int cap=512;
   var writers=Enumerable.Range(0,6).Select(w=>Task.Run(()=>{
    for(int i=0;i<15;i++)Store.WriteLog(logDir,"worker-"+w+"-entry-"+i+" "+new string('m',40),cap,3,logMutex);
   })).ToArray();
   Task.WaitAll(writers);
   var logFiles=Directory.GetFiles(logDir,"app*.log");
   Assert(logFiles.Length>=2&&logFiles.Length<=4,"Concurrent writes rotate logs within the archive limit");
   foreach(string file in logFiles)
    Assert(new FileInfo(file).Length<=cap,"Every log file strictly respects the byte cap before append");
   Assert(HistoryEntry.Read(logDir).Count>0,"Rotated concurrent logs remain readable by HistoryEntry.Read");
  }finally{try{Directory.Delete(logDir,true);}catch{}}
 }
 static void AwaitSignal(WaitHandle signal,string name){
  if(!signal.WaitOne(5000))throw new Exception(name);
 }
 static string TestMonitorIdentity(){return "DISPLAY\\DELFAKE\\fixture|"+new string('B',64);}
 internal static DisplayModes FixtureMode(int x=0,int y=0,int width=1920,int height=1080){
  return new DisplayModes{SourceX=x,SourceY=y,SourceWidth=width,SourceHeight=height,SignalWidth=width,SignalHeight=height,
   RefreshN=60,RefreshD=1,SyncN=60,SyncD=1,ColorState="sdr"};
 }
 static XElement ProfileMonitor(string id,bool target,int x,string gdi){
  return new XElement("monitor",new XAttribute("identity",id),new XAttribute("target",target),new XAttribute("gdi",gdi),
   new XAttribute("x",x),new XAttribute("y",0),new XAttribute("width",1920),new XAttribute("height",1080),new XAttribute("color","SDR · 60 Hz"),
   new XAttribute("route",new string(target?'A':'C',64)),new XAttribute("rotation",1),new XAttribute("scaling",1),FixtureMode(x).Xml());
 }
 static void ProofProfileTests(){
  string target=TestMonitorIdentity(), secondary="DISPLAY\\ABCFAKE\\receiver|"+new string('C',64);
  var a=new XElement("result",new XAttribute("pathsComplete",true),ProfileMonitor(target,true,0,"a"));
  var b=new XElement(a);
  b.Add(ProfileMonitor(secondary,false,1920,"b"));
  var aConfig=ProofConfiguration.Read(a);
  var bConfig=ProofConfiguration.Read(b);
  Assert(aConfig!=null&&bConfig!=null&&aConfig.MonitorCount==1&&bConfig.MonitorCount==2,"Receiver topology captures both identities and count");
  var reversed=new XElement("result",b.Attributes(),b.Elements().Reverse().Select(m=>new XElement(m)));
  Assert(ProofConfiguration.Read(reversed).Fingerprint==bConfig.Fingerprint,"Exact topology ignores enumeration order");

  bool incompatible,migrate;
  var date=new DateTimeOffset(2026,11,29,12,0,0,TimeSpan.Zero);
  var settings=new XElement("settings",new XAttribute("nap",true),new XAttribute("napProofV1",NapPolicy.ConnectionKey(a)));
  var profiles=ProofProfiles.Load(settings,out incompatible,out migrate);
  Assert(migrate&&!incompatible&&profiles.Count==1&&profiles.Entries[0].IsLegacy&&!profiles.Entries[0].VerifiedAt.HasValue&&
   profiles.Match(aConfig)==null&&profiles.ForTest(aConfig)!=null,"Legacy settings migrate without assigning an unobserved layout or date");
  Assert(profiles.Rename(profiles.Entries[0],"  Desk  "),"Rename imported configuration");
  profiles.Write(settings);
  profiles=ProofProfiles.Load(XElement.Parse(settings.ToString()),out incompatible,out migrate);
  Assert(!migrate&&!incompatible&&profiles.Count==1&&settings.Attribute("napProofV1")==null&&(bool)settings.Attribute("nap"),
   "Migrated shape is persisted without changing the PowerNap preference");
  profiles.Confirm(aConfig,date,"");
  var confirmedA=profiles.Match(aConfig);
  Assert(confirmedA!=null&&!confirmedA.IsLegacy&&confirmedA.Name=="Desk"&&confirmedA.VerifiedAt==date&&profiles.Count==1,
   "Confirming a legacy row preserves its name and records the tested layout");
  Assert(profiles.Match(bConfig)==null,"Unknown receiver configuration requires a test");
  profiles.Confirm(bConfig,date.AddMinutes(1),"Receiver on");
  Assert(profiles.Match(aConfig)==confirmedA&&profiles.Match(bConfig).Name=="Receiver on"&&profiles.Match(aConfig)==confirmedA,
   "A to B to A selects the exact saved proof and keeps the first confirmation");
  var detection=new DetectionRetry();
  detection.ScheduleNotification(At(0));
  detection.ScheduleNotification(At(2));
  Assert(!detection.Take(At(3),true)&&detection.Take(At(5),true),
   "Repeated connection events restart the quiet period before rechecking the current profile");
  profiles.Write(settings);
  profiles=ProofProfiles.Load(XElement.Parse(settings.ToString()),out incompatible,out migrate);
  Assert(!incompatible&&profiles.Count==2&&profiles.Match(aConfig).VerifiedAt==date&&profiles.Match(bConfig).VerifiedAt==date.AddMinutes(1),
   "Names, dates and both layouts round-trip through settings");

  var moved=new XElement(b);
  moved.Elements("monitor").Last().SetAttributeValue("y",100);
  moved.Elements("monitor").Last().Element("mode").SetAttributeValue("sourceY",100);
  Assert(profiles.Match(ProofConfiguration.Read(moved))==null&&!Worker.MatchesSleepConfiguration(moved,target,bConfig.Fingerprint),
   "Same EDIDs with a different layout do not match and cannot authorize Off");
  var replacement=new XElement(b);
  replacement.Element("monitor").SetAttributeValue("identity",target.Substring(0,target.Length-1)+"D");
  Assert(profiles.Match(ProofConfiguration.Read(replacement))==null&&!Worker.MatchesSleepConfiguration(replacement,target,bConfig.Fingerprint),
   "Target replacement or EDID change cannot reuse a saved proof");
  var unknown=new XElement(b);
  unknown.Elements("monitor").Last().SetAttributeValue("color","HDR状態不明");
  Assert(ProofConfiguration.Read(unknown)==null&&!Worker.MatchesSleepConfiguration(unknown,target,bConfig.Fingerprint),
   "Unknown display state cannot authorize Off");
  var mirrored=new XElement(b);
  mirrored.Elements("monitor").Last().SetAttributeValue("gdi","a");
  Assert(ProofConfiguration.Read(mirrored)==null,"Ambiguous mirrored paths cannot authorize Off");

  Assert(profiles.Remove(profiles.Match(aConfig))&&profiles.Match(aConfig)==null&&profiles.Match(bConfig)!=null,
   "Deleting the active proof blocks that configuration while retaining the other");
  new ProofProfiles().Write(settings);
  settings.SetAttributeValue("napProofV1",NapPolicy.ConnectionKey(a));
  profiles=ProofProfiles.Load(settings,out incompatible,out migrate);
  Assert(profiles.Count==0&&!migrate,"A persisted clear-all does not resurrect a stale legacy attribute");
  for(int i=0;i<ProofProfiles.Limit;i++){
   var layout=new XElement(a);
   layout.Element("monitor").SetAttributeValue("x",i);
   layout.Element("monitor").Element("mode").SetAttributeValue("sourceX",i);
   profiles.Confirm(ProofConfiguration.Read(layout),date,"");
  }
  Assert(profiles.Count==20&&!profiles.CanConfirm(bConfig)&&profiles.CanConfirm(aConfig)&&profiles.Match(aConfig)!=null,
   "At the cap new tests require space, retesting is allowed, and no proof is evicted");

  using(var cancel=new SleepCancellation())
  using(var guardian=TestGuardian.StartWatch(target,cancel.Token)){
   string record=Path.Combine(Path.GetTempPath(),"AlienNap-profile-test-"+cancel.Token+".txt");
   try{
    Assert(guardian.WaitUntilReady(5000).GetAwaiter().GetResult(),"Profile change fixture has an armed guardian");
    Store.WritePending(record,target,cancel.Token);
    int writes=0;
    Worker.WithDdc(()=>{
     Assert(FailsWith(()=>Worker.SendSleep(record,target,cancel.Token,0,
      ()=>Worker.MatchesSleepConfiguration(b,target,aConfig.Fingerprint),()=>writes++),DdcFailure.Canceled)&&writes==0,
      "Worker rejects topology switched after the initial check even if the new layout was also approved");
     Worker.SendSleep(record,target,cancel.Token,0,()=>Worker.MatchesSleepConfiguration(a,target,aConfig.Fingerprint),()=>writes++);
     Assert(writes==1,"Worker callback sends Off only for the exact requested topology");
     var changes=new DisplayChangeNotification();
     Action queued=null;
     Assert(FailsWith(()=>Worker.SendSleep(record,target,cancel.Token,0,()=>{
      changes.Receive(cancel.Cancel,()=>queued=changes.Processed);
      return true;
     },()=>writes++),DdcFailure.Canceled)&&writes==1&&changes.Pending&&queued!=null,
      "Notification cancels a worker at the final guard before the UI callback runs");
     queued();
     Assert(!changes.Pending,"New sleep stays blocked until the queued display change is processed");
     return 0;
    },"DDC.Test."+cancel.Token);
   }finally{guardian.Disarm();File.Delete(record);File.Delete(record+".tmp");}
  }
  using(var canceled=new SleepCancellation()){
   canceled.Cancel();
   string longTarget="DISPLAY\\DELFAKE\\"+new string('a',125)+"|"+new string('B',64);
   string payload="sleep\n"+longTarget+"\n0\n0\nja\n"+canceled.Token+"\n"+aConfig.Fingerprint;
   using(var child=ChildRequest.Start("worker",payload,true,2200)){
    string result=child.StandardOutput.ReadToEnd();
    Assert(payload.Length>byte.MaxValue&&child.WaitForExit(4000)&&child.ExitCode==1&&result.Contains("Canceled"),
     "Authenticated worker framing carries a long identity and topology proof with the sleep request");
   }
  }
 }
 static Monitor RouteFixture(string gdi,bool target){
  return new Monitor{Gdi=gdi,Id=target?"DISPLAY\\DELFAKE\\fixture":"DISPLAY\\ABCFAKE\\receiver",
   Model=target?"AW3426DW":"Receiver",Hash=new string(target?'B':'C',64),Serial="",Color="HDR状態不明",
   X=target?0:1920,Y=0,Width=1920,Height=1080};
 }
 static XElement RouteSnapshot(List<Monitor> monitors,List<DisplayRoute> routes,bool enumerated=true){
  return Worker.MonitorSnapshot(monitors,Native.BindDisplayRoutes(monitors,routes,enumerated));
 }
 static void ProofReviewFixTests(){
  var monitor=RouteFixture("DISPLAY1",true);
  var receiver=RouteFixture("DISPLAY2",false);
  var output=new DisplayRoute(monitor.Gdi,monitor.Id,"fixture-adapter",10,1,1,1,FixtureMode());
  var hdmi=new DisplayRoute(receiver.Gdi,receiver.Id,"fixture-adapter",5,1,1,1,FixtureMode(1920));
  var one=new List<Monitor>{monitor};
  var two=new List<Monitor>{monitor,receiver};
  var onePath=new List<DisplayRoute>{output};
  var bothPaths=new List<DisplayRoute>{output,hdmi};
  var a=ProofConfiguration.Read(RouteSnapshot(one,onePath));
  var b=ProofConfiguration.Read(RouteSnapshot(two,bothPaths));
  Assert(a!=null&&b!=null&&a.Target==b.Target,"Active path inventory pairs each valid monitor with its route");
  foreach(var changed in new[]{
   new DisplayRoute(monitor.Gdi,monitor.Id,"fixture-adapter",10,1,3,1,FixtureMode()),
   new DisplayRoute(monitor.Gdi,monitor.Id,"fixture-adapter",10,1,1,4,FixtureMode()),
   new DisplayRoute(monitor.Gdi,monitor.Id,"fixture-adapter",10,2,1,1,FixtureMode()),
   new DisplayRoute(monitor.Gdi,monitor.Id,"other-adapter",10,1,1,1,FixtureMode())}){
   var snapshot=RouteSnapshot(one,new List<DisplayRoute>{changed});
   Assert(ProofConfiguration.Read(snapshot)!=null&&!Worker.MatchesSleepConfiguration(snapshot,a.Target,a.Fingerprint),
    "Rotation, scaling, connector and adapter are part of the saved proof");
  }
  Assert(!Worker.MatchesSleepConfiguration(RouteSnapshot(one,bothPaths),a.Target,a.Fingerprint),
   "The worker cannot treat missing enumeration of an active receiver path as the approved single display");
  Assert(!Worker.MatchesSleepConfiguration(RouteSnapshot(one,onePath,false),a.Target,a.Fingerprint)&&
   !Worker.MatchesSleepConfiguration(RouteSnapshot(one,null),a.Target,a.Fingerprint),
   "Enumeration and active path query failures cannot authorize Off");
  var unknown=new DisplayRoute(monitor.Gdi,null,"fixture-adapter",10,1,1,1,FixtureMode());
  var wrong=new DisplayRoute(monitor.Gdi,receiver.Id,"fixture-adapter",10,1,1,1,FixtureMode());
  var clone=new DisplayRoute(monitor.Gdi,receiver.Id,"fixture-adapter",5,1,1,1,FixtureMode());
  var ambiguousOutput=new DisplayRoute(receiver.Gdi,receiver.Id,"fixture-adapter",10,1,1,1,FixtureMode(1920));
  Assert(!Worker.MatchesSleepConfiguration(RouteSnapshot(one,new List<DisplayRoute>{unknown}),a.Target,a.Fingerprint)&&
   !Worker.MatchesSleepConfiguration(RouteSnapshot(one,new List<DisplayRoute>{wrong}),a.Target,a.Fingerprint)&&
   !Worker.MatchesSleepConfiguration(RouteSnapshot(two,new List<DisplayRoute>{output,clone}),a.Target,a.Fingerprint)&&
   !Worker.MatchesSleepConfiguration(RouteSnapshot(two,new List<DisplayRoute>{output,ambiguousOutput}),a.Target,a.Fingerprint),
   "Missing target identity, GDI to endpoint disagreement, duplicate sources and ambiguous outputs fail closed");

  var profiles=new ProofProfiles();
  var date=DateTimeOffset.UtcNow;
  profiles.Confirm(a,date,"Amp off");
  profiles.Confirm(b,date,"Amp on");
  var reconnected=RouteFixture("DISPLAY7",true);
  var resumed=ProofConfiguration.Read(RouteSnapshot(new List<Monitor>{reconnected},new List<DisplayRoute>{
   new DisplayRoute(reconnected.Gdi,reconnected.Id,"FIXTURE-ADAPTER",10,1,1,1,FixtureMode())}));
  Assert(profiles.Match(a).Name=="Amp off"&&profiles.Match(b).Name=="Amp on"&&profiles.Match(resumed)==profiles.Match(a),
   "Amp off-on-off restores the saved layout despite a transient GDI name change or adapter path casing");

  bool incompatible,migrate;
  var settings=new XElement("settings",new XElement("napProofProfiles",new XAttribute("version","1"),
   new XElement("profile",new XAttribute("name","Previous"),new XAttribute("topology",a.PreviousFingerprint),
    new XAttribute("target",a.Target),new XAttribute("monitors",1),new XAttribute("verifiedAt",date.ToString("o")))));
  var old=ProofProfiles.Load(settings,out incompatible,out migrate);
  Assert(!incompatible&&migrate&&old.Count==1&&old.Entries[0].RequiresConfirmation&&old.Match(a)==null&&
   old.ForTest(a).VerifiedAt==date&&old.ForTest(a).Name=="Previous","Version-one fingerprint is kept as metadata and cannot authorize sleep");
  old.Write(settings);
  old=ProofProfiles.Load(settings,out incompatible,out migrate);
  Assert(!migrate&&old.Match(a)==null&&old.ForTest(a)!=null,"A settings rewrite preserves the recheck requirement");
  old.Confirm(a,date,"");
  Assert(old.Count==1&&old.Match(a).Name=="Previous","Retesting the same previous layout replaces its old fingerprint");
  var refreshSnapshot=RouteSnapshot(one,onePath);
  refreshSnapshot.Element("monitor").SetAttributeValue("color","SDR · 59.94 Hz");
  string canonical=ProofConfiguration.Read(refreshSnapshot).Fingerprint;
  var culture=Thread.CurrentThread.CurrentCulture;
  try{
   Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
   Assert(Client.Topology(refreshSnapshot,false).EndsWith("59,94 Hz",StringComparison.Ordinal)&&
    ProofConfiguration.Read(refreshSnapshot).Fingerprint==canonical,"Legacy layout migration respects the previous locale without changing the new key");
  }finally{Thread.CurrentThread.CurrentCulture=culture;}

  var owner=new System.Windows.Window();
  owner.Resources[typeof(System.Windows.Controls.Button)]=new System.Windows.Style(typeof(System.Windows.Controls.Button));
  var window=new ProofProfilesWindow(owner,(selected,name,all)=>Task.FromResult(false));
  var before=old.Entries;
  window.Update(before,a);
  old.Confirm(b,date,"New layout");
  window.Update(old.Entries,b);
  Assert(before.Count==1&&old.Count==2,"An open management window can render a newly added configuration from an independent snapshot");
  window.Close();
  owner.Close();

  var cleanup=new PendingCleanup();
  cleanup.Begin();
  bool deleted=false,uiReported=false,migrationReported=false;
  var failure=cleanup.Finish(
   ()=>ProofProfilesWindow.UpdateSafely(()=>{throw new InvalidOperationException();},e=>uiReported=true),
   ()=>deleted=true,()=>{if(!deleted||cleanup.Waiting)throw new InvalidOperationException();throw new IOException("fixture");},
   e=>migrationReported=e is IOException);
  Assert(failure==null&&!cleanup.Waiting&&deleted&&uiReported&&migrationReported,
   "UI update and best-effort migration failures do not retain the recovered record");
  cleanup.Begin();
  deleted=false;
  Assert(cleanup.Finish(()=>{throw new IOException("fixture");},()=>deleted=true) is IOException&&cleanup.Waiting&&!deleted,
   "A failed required safety revocation still retains the pending record");
 }
 static void WakeRecordRace(string path){
  string identity=TestMonitorIdentity(),old=Guid.NewGuid().ToString("N"),next=Guid.NewGuid().ToString("N");
  string lease="DDC.Test."+old;
  using(var checkedRecord=new ManualResetEvent(false)){
   int writes=0;
   Task<bool> stale=null;
   Store.WritePending(path,identity,old);
   Worker.WithDdc(()=>{
    stale=Task.Run(()=>{
     bool current=Store.MatchesPending(path,identity,old);
     checkedRecord.Set();
     return current&&FailsWith(()=>Worker.WithDdc(()=>{
      Worker.RecoverRequest(path,identity,old,false,()=>false,()=>writes++,()=>{});
      return 0;
     },lease),DdcFailure.Canceled);
    });
    AwaitSignal(checkedRecord,"Guardian did not read its record before the replacement");
    Store.WritePending(path,identity,next);
    return 0;
   },lease);
   Assert(stale.GetAwaiter().GetResult()&&writes==0,"Old guardian rechecks the generation after DDC exclusion and cannot wake a newer request");
   Assert(Store.MatchesPending(path,identity,next),"The stale recovery leaves the new record intact");
   Worker.WithDdc(()=>{
    Assert(FailsWith(()=>Worker.RecoverRequest(path,identity.Replace("fixture","replacement"),next,false,()=>false,()=>writes++,()=>{}),
     DdcFailure.Canceled)&&writes==0,"Recovery rejects the wrong device even with the current request ID");
    Worker.RecoverRequest(path,identity,next,false,()=>writes==1,()=>writes++,()=>{});
    return 0;
   },lease);
   Assert(writes==1,"The current guarded request writes once and confirms power readback");
   Store.WritePending(path,identity); // Exact beta.1 format.
   string requestId;
   Assert(Store.ReadPending(path,out requestId)==identity&&requestId==null,"Reads a beta.1 record without a generation");
   Worker.WithDdc(()=>{
    Worker.RecoverRequest(path,identity,requestId,false,()=>writes==2,()=>writes++,()=>{});
    return 0;
   },lease);
   Assert(writes==2,"Explicit/startup recovery can use the beta.1 record");
   Assert(!Store.MatchesPending(path,identity,old),"No modern guardian claims a legacy record");
  }
 }
 static void GuardianExitRaces(string path){
  string identity=TestMonitorIdentity(),lease="DDC.Test."+Guid.NewGuid().ToString("N");
  foreach(bool afterWrite in new[]{false,true}){
   using(var cancel=new SleepCancellation()){
    var guardian=TestGuardian.StartWatch(identity,cancel.Token);
    try{
     Store.WritePending(path,identity,cancel.Token);
     Assert(guardian.WaitUntilReady(5000).GetAwaiter().GetResult()&&TestGuardian.IsArmed(cancel.Token),"Product guardian arms the worker guard");
     if(!afterWrite){
      using(var duplicate=TestGuardian.Start("success",true,token:cancel.Token)){
       Assert(duplicate.WaitForExit(5000).GetAwaiter().GetResult()==1&&TestGuardian.IsArmed(cancel.Token),
        "A second helper cannot own the same request");
      }
     }
     bool off=false;
     if(afterWrite)Worker.WithDdc(()=>{Worker.SendSleep(path,identity,cancel.Token,0,()=>true,()=>off=true);return 0;},lease);
     using(var child=Process.GetProcessById(guardian.ChildId)){
      child.Kill();
      Assert(child.WaitForExit(5000),"Fixture guardian exited on demand");
     }
     if(!afterWrite)
      Assert(FailsWith(()=>Worker.WithDdc(()=>{Worker.SendSleep(path,identity,cancel.Token,0,()=>true,()=>off=true);return 0;},lease),
       DdcFailure.Canceled)&&!off,"A dead helper after ready cannot authorize Off");
     else{
      var retry=new WakeRetry();
      var hold=new ManualWakeHold();
      // Tick runs after Off while the manual/CLI Sleep continuation still owns the guardian.
      Assert(!RecoveryPolicy.ReapExitedGuardian(ref guardian,true,true,identity,At(0),retry,hold)&&
       guardian!=null&&guardian.ProtectionLost&&!retry.Pending,
       "Tick leaves the dead guardian valid for the active Sleep continuation");
      Assert(off&&RecoveryPolicy.ReapExitedGuardian(ref guardian,false,true,identity,At(0),retry,hold)&&
       guardian==null&&retry.IsDue(At(0),false),
       "Sleep releases the dead guardian and makes recovery due immediately");
      Worker.WithDdc(()=>{Worker.RecoverRequest(path,retry.Target,cancel.Token,false,()=>!off,()=>off=false,()=>{});return 0;},lease);
      Assert(!off&&hold.Blocks(At(15),true,true),"Fallback wakes the recorded target and holds automatic sleep in the same saver");
     }
    }finally{if(guardian!=null)guardian.Dispose();}
   }
  }
  using(var cancel=new SleepCancellation()){
   Store.WritePending(path,identity,cancel.Token);
   using(var guardian=TestGuardian.Start("success",true,token:cancel.Token)){
    Assert(guardian.WaitUntilReady(5000).GetAwaiter().GetResult(),"Timed safety guardian is ready");
    var session=new LocalBoundary.SessionInfo{Level=1,SessionId=2,ConnectState=0,Flags=1};
    Assert(LocalBoundary.IsUnlocked(session,2),"Active and explicitly unlocked session is known");
    int writes=0;
    Worker.WithDdc(()=>{
     // Simulate the lock at the native query boundary, after safety-test readiness.
     session.Flags=0;
     Assert(FailsWith(()=>Worker.SendSleep(path,identity,cancel.Token,0,()=>LocalBoundary.IsUnlocked(session,2),()=>writes++),
      DdcFailure.Canceled),"Safety-check Off is rejected when the console locks before send");
     session.Flags=-1;
     Assert(FailsWith(()=>Worker.SendSleep(path,identity,cancel.Token,0,()=>LocalBoundary.IsUnlocked(session,2),()=>writes++),
      DdcFailure.Canceled)&&writes==0,"Unknown session state is fail closed");
     return 0;
    },lease);
    guardian.AbortBeforeSleep();
   }
  }
 }
 static void DisarmedGuardianWaitRace(){
  string token=Guid.NewGuid().ToString("N");
  var guardian=TestGuardian.StartWatch(TestMonitorIdentity(),token);
  try{
   Assert(guardian.WaitUntilReady(5000).GetAwaiter().GetResult(),"Disarm fixture guardian is ready");
   var waiting=guardian.WaitForExit(5000);
   Assert(guardian.WaitingForExit&&!guardian.CanReap,"The guardian retains its process while an exit waiter is active");
   guardian.Disarm();
   Assert(waiting.GetAwaiter().GetResult()==2,"An exit waiter keeps the process available through disarm");
   var retry=new WakeRetry();
   Assert(!RecoveryPolicy.ReapExitedGuardian(ref guardian,false,true,TestMonitorIdentity(),At(0),retry,new ManualWakeHold())&&
    guardian==null&&!retry.Pending,"The finished wait releases an intentionally disarmed guardian without queueing recovery");
  }finally{
   if(guardian!=null){guardian.Disarm();guardian.Dispose();}
  }
 }
 static void ConcurrentControlWake(string path,bool inDriver){
  string identity=TestMonitorIdentity();
  string id=Guid.NewGuid().ToString("N");
  string name="AlienNap.ControlRace."+id,lease="DDC.Test."+id;
  using(var cancel=new SleepCancellation())
  using(var guardian=TestGuardian.StartWatch(identity,cancel.Token))
  using(var blocked=new ManualResetEvent(false))
  using(var resume=new ManualResetEvent(false)){
   Assert(guardian.WaitUntilReady(5000).GetAwaiter().GetResult(),"Control race guardian is ready");
   Store.WritePending(path,identity,cancel.Token);
   var order=new ConcurrentQueue<string>();
   Action barrier=()=>{blocked.Set();AwaitSignal(resume,"Sleep test barrier was not released");};
   Task<int> wake=null;
   var pipe=new ControlPipe(name,(command,correlation,deadline,requestCancellation)=>{
    if(command.Action==ControlAction.Wake){
     wake=Task.Run(()=>Worker.WithDdc(()=>{
      Worker.RecoverRequest(path,identity,cancel.Token,false,()=>true,()=>order.Enqueue("on"),()=>{});
      return 0;
     },lease));
     return Task.FromResult(ControlResult.Pending);
    }
    return Task.Run(()=>{
     using(requestCancellation.Register(cancel.Cancel)){
      bool rejected=FailsWith(()=>Worker.WithDdc(()=>{
       if(!inDriver)barrier();
       Worker.SendSleep(path,identity,cancel.Token,deadline,()=>true,()=>{order.Enqueue("off");if(inDriver)barrier();});
       return 0;
      },lease),DdcFailure.Canceled);
      return rejected||cancel.Canceled?ControlResult.Rejected:ControlResult.Completed;
     }
    });
   },line=>{});
   var listening=pipe.Listen();
   try{
    var sleep=Task.Run(()=>ControlPipe.Send(ControlCommand.Parse("sleep"),name));
    AwaitSignal(blocked,"Sleep did not reach the controlled worker boundary");
    Assert(ControlPipe.Send(ControlCommand.Parse("wake"),name)==ControlResult.Pending&&cancel.Canceled,
     "Authenticated CLI Wake is accepted while the earlier Sleep reply is pending and cancels the worker token");
    resume.Set();
    Assert(sleep.GetAwaiter().GetResult()==ControlResult.Rejected&&wake.GetAwaiter().GetResult()==0,
     "The pipe replies and recovery settles after the DDC transaction");
    Assert(order.SequenceEqual(inDriver?new[]{"off","on"}:new[]{"on"}),
     inDriver?"An in-flight driver write cannot be undone, and wake is next under the DDC lock":"Cancellation before the final guard prevents the delayed Off");
   }finally{resume.Set();pipe.Dispose();listening.GetAwaiter().GetResult();guardian.Disarm();}
  }
 }
 static string LogFixtureDirectory(string id){return Path.Combine(Path.GetTempPath(),"AlienNap-LogRace-"+id);}
 static string LogFixtureEvent(string id,string phase){return "Local\\AlienNap-LogRace-"+id+"-"+phase;}
 internal static int LogWriterFixture(string id,string writer){
  Guid parsed;
  if(!Guid.TryParseExact(id,"N",out parsed)||(writer!="a"&&writer!="b"))return 1;
  using(var ready=EventWaitHandle.OpenExisting(LogFixtureEvent(id,writer)))
  using(var go=EventWaitHandle.OpenExisting(LogFixtureEvent(id,"go"))){
   ready.Set();
   if(!go.WaitOne(5000))return 1;
   for(int i=0;i<20;i++)Store.WriteLog(LogFixtureDirectory(id),writer+"-"+i,512);
   return 0;
  }
 }
 static void CrossProcessLogRotation(){
  string id=Guid.NewGuid().ToString("N"),dir=LogFixtureDirectory(id);
  Directory.CreateDirectory(dir);
  try{
   File.WriteAllText(Path.Combine(dir,"app.log"),string.Concat(Enumerable.Repeat("legacy active\r\n",80)));
   File.WriteAllText(Path.Combine(dir,"app-20000101000000000.log"),string.Concat(Enumerable.Repeat("legacy archive\r\n",80)));
   using(var aReady=new EventWaitHandle(false,EventResetMode.ManualReset,LogFixtureEvent(id,"a")))
   using(var bReady=new EventWaitHandle(false,EventResetMode.ManualReset,LogFixtureEvent(id,"b")))
   using(var go=new EventWaitHandle(false,EventResetMode.ManualReset,LogFixtureEvent(id,"go")))
   using(var a=Process.Start(new ProcessStartInfo(Store.Exe,"--selftest log-writer "+id+" a"){UseShellExecute=false,CreateNoWindow=true}))
   using(var b=Process.Start(new ProcessStartInfo(Store.Exe,"--selftest log-writer "+id+" b"){UseShellExecute=false,CreateNoWindow=true})){
    AwaitSignal(aReady,"First log-writing process not ready");
    AwaitSignal(bReady,"Second log-writing process not ready");
    go.Set();
    Assert(a.WaitForExit(5000)&&b.WaitForExit(5000)&&a.ExitCode==0&&b.ExitCode==0,"Both real log-writing processes finish");
   }
   var files=Directory.GetFiles(dir,"app*.log");
   Assert(files.Length==4&&files.All(f=>new FileInfo(f).Length<=512),"Concurrent process rotation caps the active file and oversized legacy archives");
   var entries=HistoryEntry.Read(dir).Select(e=>e.Description).ToArray();
   Assert(entries.Contains("a-19")&&entries.Contains("b-19")&&entries.Length==40&&entries.Distinct().Count()==40,
    "All inter-process log entries are complete, unique and readable after rotation");
  }finally{Directory.Delete(dir,true);}
 }
 static void WakeBeforeSleepDispatch(){
  string name="AlienNap.ControlRace."+Guid.NewGuid().ToString("N");
  using(var acceptedSleep=new ManualResetEvent(false))
  using(var dispatch=new ManualResetEvent(false)){
   var pipe=new ControlPipe(name,(command,id,deadline,cancel)=>{
    if(command.Action==ControlAction.Wake)return Task.FromResult(ControlResult.Completed);
    return Task.Run(()=>{
     acceptedSleep.Set();
     AwaitSignal(dispatch,"Sleep dispatch was not released");
     return cancel.IsCancellationRequested?ControlResult.Rejected:ControlResult.Failed;
    });
   },line=>{});
   var listening=pipe.Listen();
   try{
    var sleep=Task.Run(()=>ControlPipe.Send(ControlCommand.Parse("sleep"),name));
    AwaitSignal(acceptedSleep,"Sleep was not accepted");
    Assert(ControlPipe.Send(ControlCommand.Parse("wake"),name)==ControlResult.Completed,"Wake is accepted before Sleep registers its worker cancellation callback");
    dispatch.Set();
    Assert(sleep.GetAwaiter().GetResult()==ControlResult.Rejected,"An accepted but not yet dispatched Sleep sees the preserved cancellation");
   }finally{dispatch.Set();pipe.Dispose();listening.GetAwaiter().GetResult();}
  }
 }
 static int WatchAfterExit(string token,Func<EventWaitHandle,bool> read,Func<int,bool> recover){
  string prefix="Local\\AlienNap-Test-"+token+"-";
  using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+"ready"))
  using(var completed=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+"completed"))
  using(var aborted=new EventWaitHandle(false,EventResetMode.ManualReset,prefix+"aborted"))
  using(var parentExited=new ManualResetEvent(true))
   return TestGuardian.RunWatch(token,parentExited,0,5,()=>read(aborted),recover);
 }
 static void WatchRecordTests(){
  string token=Guid.NewGuid().ToString("N"),identity=TestMonitorIdentity();
  string path=Path.Combine(Path.GetTempPath(),"AlienNap-watch-read-"+token+".txt");
  try{
   foreach(string scenario in new[]{"recover","delete","replace","cancel","stale-at-write"}){
    Store.WritePending(path,identity,token);
    int reads=0,writes=0,attempts=0;
    int result=WatchAfterExit(token,aborted=>{
     if(++reads==1){
      try{
       using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
        return Store.MatchesPending(path,identity,token);
      }catch(IOException){
       if(scenario=="delete")File.Delete(path);
       if(scenario=="replace")Store.WritePending(path,identity,Guid.NewGuid().ToString("N"));
       if(scenario=="cancel")aborted.Set();
       throw;
      }
     }
     return Store.MatchesPending(path,identity,token);
    },attempt=>{
     attempts++;
     if(scenario=="stale-at-write")Store.WritePending(path,identity,Guid.NewGuid().ToString("N"));
     try{
      Worker.WithDdc(()=>{
       Worker.RecoverRequest(path,identity,token,false,()=>true,()=>writes++,()=>{});
       return 0;
      },"DDC.Test."+token);
      return true;
     }catch(DdcException error){if(error.Failure!=DdcFailure.Canceled)throw;return false;}
    });
    if(scenario=="recover")
     Assert(result==0&&reads==2&&attempts==1&&writes==1,"A transient sharing violation does not consume a wake attempt");
    else
     Assert(result==2&&writes==0&&attempts==(scenario=="stale-at-write"?1:0),"No stale wake after a read failure: "+scenario);
    if(scenario=="cancel")Assert(reads==1,"Disarming interrupts record retries");
   }
   Store.WritePending(path,identity,token);
   int denied=0,wakes=0;
   int code=WatchAfterExit(token,aborted=>{denied++;throw new UnauthorizedAccessException();},attempt=>{wakes++;return true;});
   Assert(code==1&&denied==4&&wakes==0&&Store.MatchesPending(path,identity,token),
    "Persistent record denial exhausts the bounded reads without writing or clearing the record");
   int probes=0;
   var attempted=new List<int>();
   code=WatchAfterExit(token,aborted=>{
    probes++;
    if(probes==2||probes==4)return Store.MatchesPending(path,identity,token);
    throw new IOException("Temporary read error");
   },attempt=>{attempted.Add(attempt);return false;});
   Assert(code==1&&probes==6&&attempted.SequenceEqual(new[]{0,1})&&Store.MatchesPending(path,identity,token),
    "Read retries are shared across failed wake attempts without consuming DDC attempts or deleting the record");
   using(var release=new ManualResetEvent(false))
   using(var finished=new ManualResetEvent(false)){
    var elapsed=Stopwatch.StartNew();
    try{
     code=WatchAfterExit(token,aborted=>{
      try{release.WaitOne(6000);return true;}
      finally{finished.Set();}
     },attempt=>{wakes++;return true;});
     Assert(code==1&&elapsed.ElapsedMilliseconds<5000,"A blocked read cannot extend the guardian's record budget indefinitely");
    }finally{release.Set();Assert(finished.WaitOne(2000),"The delayed read unwinds");}
    Assert(wakes==0&&Store.MatchesPending(path,identity,token),"A late matching read cannot initiate recovery or clear the record");
   }
  }finally{File.Delete(path);File.Delete(path+".tmp");}
 }
 static void ReviewBlockerTests(){
  string dir=Path.Combine(Path.GetTempPath(),"AlienNap-review-test-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);
  try{
   string path=Path.Combine(dir,"wake-pending.txt");
   WakeRecordRace(path);
   GuardianExitRaces(path);
   DisarmedGuardianWaitRace();
   ConcurrentControlWake(path,false);
   ConcurrentControlWake(path,true);
  }finally{Directory.Delete(dir,true);}
  CrossProcessLogRotation();
  WakeBeforeSleepDispatch();
 }
 internal static int PeerFixture(string token){
  Guid parsed;
  if(!Guid.TryParseExact(token,"N",out parsed))return 1;
  string directory=Path.GetDirectoryName(Store.Exe);
  if(Path.GetFileName(directory)!="AlienNap-peer-test-"+token)return 1;
  using(var pipe=LocalBoundary.FirstPipe("AlienNap.Peer.Test."+token)){
   var connected=System.Threading.Tasks.Task.Factory.FromAsync(pipe.BeginWaitForConnection,pipe.EndWaitForConnection,null);
   File.WriteAllText(Path.Combine(directory,"ready"),"ready");
   return connected.Wait(3500)&&ControlPipe.ReadFrame(pipe,1500).GetAwaiter().GetResult()==null?0:1;
  }
 }
 static int RunFixture(string arguments){
  using(var fixture=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Store.Exe,arguments){
   UseShellExecute=false,CreateNoWindow=true})){
   if(!fixture.WaitForExit(5000))throw new Exception("Fixture did not exit.");
   return fixture.ExitCode;
  }
 }
 static void ControlAndDisplayTests(){
  foreach(string text in new[]{"wake","sleep","refresh","brightness 0","brightness 100","powernap on","powernap off","powernap toggle","screensaver"})
   Assert(ControlCommand.Parse(text)!=null,"Valid CLI syntax: "+text);
  foreach(string text in new[]{"","sleep now","brightness -1","brightness 101","brightness 1.5","brightness 30\0","powernap true","screensaver /p","--worker wake",new string('x',65)})
   Assert(ControlCommand.Parse(text)==null,"Invalid CLI syntax: "+text);
  Assert(ControlCommand.Parse("brightness 35").Level==35,"CLI stores the parsed brightness");
  using(var invalidFrame=new MemoryStream(new byte[]{65,1,2,3})){
   Assert(ControlPipe.ReadFrame(invalidFrame,100).GetAwaiter().GetResult()==null&&invalidFrame.Position==1,"Oversized pipe request is rejected before reading its body");
  }
  using(var partialFrame=new MemoryStream(new byte[]{3,65})){
   Assert(ControlPipe.ReadFrame(partialFrame,100).GetAwaiter().GetResult()==null,"Truncated pipe request is rejected");
  }
  string name="AlienNap.SelfTest."+Guid.NewGuid().ToString("N");
  Assert(ControlPipe.Send(ControlCommand.Parse("wake"),name)==ControlResult.Unavailable,"No resident is an unavailable request, without starting a UI");
  var log=new List<string>();
  int executions=0;
  var pipe=new ControlPipe(name,(command,id,deadline)=>{
   executions++;
   return System.Threading.Tasks.Task.FromResult(command.Action==ControlAction.Wake?ControlResult.Pending:ControlResult.Completed);
  },line=>log.Add(line));
  var listening=pipe.Listen();
  try{
   Assert(ControlPipe.Send(ControlCommand.Parse("wake"),name)==ControlResult.Pending,"Authenticated local IPC keeps accepted and pending distinct");
   Assert(executions==1&&log.Count==2&&log[0].StartsWith("CLI受付")&&log[1].Contains("Pending"),"IPC logs acceptance and outcome");
   Assert(ControlPipe.Send(ControlCommand.Parse("powernap toggle"),name)==ControlResult.Unavailable&&executions==1,"Rapid second action is not applied");
   Thread.Sleep(330);
   Assert(ControlPipe.Send(ControlCommand.Parse("refresh"),name)==ControlResult.Completed&&executions==2,"IPC accepts a later request after cooldown");
   using(var raw=new System.IO.Pipes.NamedPipeClientStream(".",name,System.IO.Pipes.PipeDirection.InOut)){
    raw.Connect(1500);
    raw.WriteByte(65);
    Assert(raw.ReadByte()==-1&&executions==2,"Oversized request is disconnected without dispatching");
   }
   using(var raw=new System.IO.Pipes.NamedPipeClientStream(".",name,System.IO.Pipes.PipeDirection.InOut)){
    raw.Connect(1500);
    raw.WriteByte(5);
    raw.WriteByte(65);
    Assert(raw.ReadByte()==-1&&executions==2,"A stalled partial packet times out without dispatching");
   }
   Assert(ControlPipe.Send(ControlCommand.Parse("sleep"),name)==ControlResult.Completed&&executions==3,"The listener still accepts commands after faulty clients");
  }finally{pipe.Dispose();listening.GetAwaiter().GetResult();}
  Assert(listening.IsCompleted,"Idle IPC listener stops when the pipe closes");

  var hold=new ManualWakeHold();
  hold.Begin(At(10));
  Assert(hold.Blocks(At(21),true,true),"A long-running saver is still held after explicit wake");
  Assert(hold.Blocks(At(22),false,false),"Unknown saver state cannot release the hold");
  Assert(!hold.Blocks(At(23),true,false)&&!hold.Blocks(At(24),true,true),"After a verified end the next saver is eligible");
  hold.Begin(At(30));
  Assert(hold.Blocks(At(31),true,false)&&hold.Blocks(At(38),true,true)&&!hold.Blocks(At(40),true,true),"Fast saver restart still respects the wake grace period");
  var retry=new DisplayReadRetry();
  retry.Begin(At(1));
  Assert(retry.Take(At(1),false),"Display-on event schedules a read");
  retry.Begin(At(1));
  Assert(!retry.Take(At(1),false),"Display event during the same read cannot duplicate it");
  retry.Failed(At(1));
  Assert(!retry.Take(At(1),false)&&retry.Take(At(2),false),"First display-state retry has a delay");
  retry.Failed(At(2));
  Assert(!retry.Take(At(4),false)&&retry.Take(At(5),false),"Second display-state retry backs off");
  retry.Failed(At(5));
  Assert(!retry.Pending&&!retry.Take(At(10),false),"An event cannot create unbounded polling");

  IntPtr signal=Marshal.AllocHGlobal(24);
  try{
   Marshal.StructureToPtr(new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5"),signal,false);
   Marshal.WriteInt32(signal,16,4);
   Marshal.WriteInt32(signal,20,1);
   Assert(DisplayPowerEvents.IsDisplayOn(signal),"Parse Windows session-display On");
   Marshal.WriteInt32(signal,20,2);
   Assert(!DisplayPowerEvents.IsDisplayOn(signal),"Display dim is not a wake trigger");
   Marshal.WriteInt32(signal,16,3);
   Assert(!DisplayPowerEvents.IsDisplayOn(signal),"Reject the wrong notification length");
  }finally{Marshal.FreeHGlobal(signal);}
  string saver=ManualSaver.SystemSaverPath;
  Assert(ManualSaver.Candidate(saver,saver,1,1,false,false),"System 3D Text in the same session can be recognized");
  Assert(!ManualSaver.Candidate(saver,saver,2,1,false,false)&&!ManualSaver.Candidate(saver,saver,1,1,true,false),"Ignore other sessions and child previews");
  Assert(!ManualSaver.Candidate(saver,saver,1,1,false,true)&&!ManualSaver.Candidate("other.scr",saver,1,1,false,false),"Ignore owned settings and unrecognized paths");
  var screen=new System.Drawing.Rectangle(-1920,0,1920,1080);
  Assert(ManualSaver.Covers(screen,screen)&&!ManualSaver.Covers(new System.Drawing.Rectangle(-800,100,600,400),screen),"Require a full-display window, including on a secondary monitor");
 }
 static void HealthAndProofTests(){
  Assert(Store.Version=="1.4.0-beta.3","Version is read from the built EXE");
  var entry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 起動: AlienNap "+Store.Version+" · "+Store.Exe);
  Assert(entry!=null&&entry.Kind==HistoryKind.App&&entry.Description.Contains(Store.Exe),"Versioned startup log retains the exact executable path");
  Assert(NapPolicy.CompatibleProof(new XElement("settings")),"Legacy proof remains eligible after upgrading");
  Assert(NapPolicy.CompatibleProof(new XElement("settings",new XAttribute("napProofPolicy",NapPolicy.ProofPolicy))),"Current proof policy is reusable");
  Assert(!NapPolicy.CompatibleProof(new XElement("settings",new XAttribute("napProofPolicy","future"))),"Different safety policy requires a new test");
  Assert(NapPolicy.ContainsTarget("other;device|edid","device|edid")&&!NapPolicy.ContainsTarget("other;device|edid","device|changed"),"Target reuse requires full exact identity");
  var change=new ProofTargetChange();
  Assert(!change.Observe("new",false,false)&&!change.Observe("new",false,true),"Unavailable or one-time identity changes do not request a new test");
  Assert(change.Observe("new",false,true),"Stable replacement requires a test for the new connection");
  Assert(!change.Observe("original",true,true)&&!change.Observe("new",false,true),"Return to the original connection clears the replacement evidence");
  var health=new MonitorHealth();
  health.Begin("PC復帰");
  Assert(health.ResumePending&&health.CanRetry,"Resume recheck is available regardless of PowerNap opt-in");
  Assert(health.Failed()<MonitorHealth.AlertAfter&&health.Failed()<MonitorHealth.AlertAfter,"Temporary communication failures remain below the alert threshold");
  Assert(health.Failed()==MonitorHealth.AlertAfter&&!health.CanRetry&&health.ResumePending,"Bounded ordinary recheck reports a persistent fault");
  health.Complete();
  Assert(!health.ResumePending&&!health.CanRetry,"Normal recovery ends resume checks");
  var power=new PowerSignals();
  Assert(power.Suspend()&&!power.Suspend(),"Duplicate suspend events are coalesced");
  Assert(power.Resume(At(100))&&!power.Resume(At(101))&&!power.Suspended,"Distinct Windows resume feeds only trigger one recheck");
  Assert(power.Suspend()&&power.Resume(At(102)),"Separate suspend cycles are not dropped during deduplication");
  Assert(power.Resume(At(110)),"Resume signal still works without a preceding suspend signal");
  var alerts=new AlertEpisodes();
  Assert(!alerts.Begin(AlertKind.Communication,false)&&alerts.Begin(AlertKind.Communication,true),"Notifications can be disabled without silencing later incidents");
  Assert(!alerts.Begin(AlertKind.Communication,true)&&alerts.Begin(AlertKind.Record,true),"One alert per ongoing fault type");
  Assert(alerts.End(AlertKind.Communication)&&!alerts.End(AlertKind.Communication)&&alerts.Begin(AlertKind.Communication,true),"Only an alerted incident can generate recovery and later alert again");
  string path=Path.GetTempFileName();
  try{
   Exception error;
   File.WriteAllText(path,"<settings nap=\"true\" notifications=\"false\"/>");
   var settings=Store.LoadSettings(path,out error);
   Assert(error==null&&(bool?)settings.Attribute("notifications")==false,"Notification preference is compatible with existing settings");
   File.WriteAllText(path,"<settings notifications=\"invalid\"/>");
   Assert(Store.LoadSettings(path,out error).Name=="settings"&&error!=null,"Invalid settings are reported");
   Assert(File.ReadAllText(path).Contains("invalid"),"Invalid settings are not overwritten on load");
   File.Delete(path);
   Assert(Store.LoadSettings(path,out error).Name=="settings"&&error==null,"Absent settings are normal on first launch");
  }finally{File.Delete(path);}
 }
 static void PostWakeBrightnessTests(){
  const string command=Worker.BrightnessReadCommand;
  string identity="DISPLAY\\DELFAKE\\fixture|"+new string('A',64);
  Assert(!Worker.IsWrite(command),"Post-wake brightness uses a read-only worker command");
  Assert(FailsWith(()=>Worker.RequestedIdentity(new[]{"--worker",command}),DdcFailure.IdentityMismatch),"Readback requires the confirmed device identity");
  Assert(Worker.RequestedIdentity(new[]{"--worker",command,identity})==identity,"Readback keeps the exact recovered device");
  var status=new XElement("result",
   new XElement("brightness",new XAttribute("ok",false),new XAttribute("current",0),new XAttribute("max",0),new XAttribute("win32Error",31)),
   new XElement("power",new XAttribute("ok",true),new XAttribute("current",1)));
  int value;
  Assert(!PostWakeBrightness.TryRead(status,out value)&&PostWakeBrightness.FailureDetail(status).Contains("Win32 31"),"Power On and a failed VCP 0x10 read are independent");
  status.Element("brightness").SetAttributeValue("ok",true);
  Assert(!PostWakeBrightness.TryRead(status,out value),"A zero maximum is unavailable");
  status.Element("brightness").SetAttributeValue("max",100);
  Assert(PostWakeBrightness.TryRead(status,out value)&&value==0,"Zero percent remains a valid reading");
  status.Element("brightness").SetAttributeValue("current",30);
  Assert(PostWakeBrightness.TryRead(status,out value)&&value==30,"Recovered unchanged brightness can be shown as a percentage");

  var retry=new PostWakeBrightness();
  Assert(!retry.Take(At(10),false),"Idle timer does not start a brightness read");
  retry.Begin(identity);
  Assert(!retry.Take(At(20),false),"Wait for the initial refresh before scheduling another read");
  retry.Clear();
  Assert(!retry.Schedule(At(20)),"Initial success cancels all extra reads");
  retry.Begin(identity);
  Assert(retry.Schedule(At(20))&&!retry.Take(At(20),false)&&!retry.Take(At(21),true)&&retry.Take(At(21),false),"First retry waits, and editing or busy state defers it");
  Assert(!retry.Take(At(21),false),"An outstanding read cannot be taken twice");
  Assert(retry.Schedule(At(21))&&!retry.Take(At(22),false)&&retry.Take(At(23),false),"Second retry waits two seconds");
  Assert(retry.Schedule(At(23))&&!retry.Take(At(26),false)&&retry.Take(At(27),false),"Third retry waits four seconds");
  Assert(!retry.Schedule(At(27))&&retry.Target==null&&!retry.Take(At(100),false),"Persistent failure stops after three reads");
  retry.Begin(identity);
  retry.Schedule(At(30));
  retry.Clear();
  Assert(!retry.Take(At(31),false),"A new power transition or changed device cancels readback");
  var entry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 復帰後の輝度取得成功: 30%");
  Assert(entry!=null&&entry.Kind==HistoryKind.Brightness,"Recovered brightness is classified as a brightness event");
 }
 static void BackgroundAndGuardianTests(){
  var detection=new DetectionRetry();
  detection.ScheduleRetry(At(0),false);
  Assert(!detection.Take(At(120),false),"PowerNap off never schedules repeated detection");
  detection.ScheduleNotification(At(120));
  Assert(!detection.Take(At(122),false)&&detection.Take(At(123),false),"Display notification refreshes once even when disabled");
  Assert(!detection.Take(At(124),false),"Display notification is consumed only once");
  detection.ScheduleRetry(At(200),true);
  Assert(!detection.Take(At(204),true)&&detection.Take(At(205),true),"Detection initially waits five seconds");
  detection.ScheduleRetry(At(205),true);
  Assert(!detection.Take(At(214),true)&&detection.Take(At(215),true),"Detection retry doubles after a failure");
  detection.ScheduleRetry(At(215),true);
  detection.CancelRetry();
  Assert(!detection.Take(At(300),true),"Turning off PowerNap cancels periodic detection");
  Assert(detection.ShouldLog("a")&&!detection.ShouldLog("a")&&detection.ShouldLog("b"),"Identical detection errors are suppressed");
  detection.Succeeded();
  Assert(detection.ShouldLog("b"),"A later outage is logged after success");
 
  IntPtr notification=Marshal.AllocHGlobal(32);
  try{
   Marshal.WriteInt32(notification,32);
   Marshal.WriteInt32(notification,4,5);
   Marshal.StructureToPtr(new Guid("A5DCBF10-6530-11D2-901F-00C04FB951ED"),IntPtr.Add(notification,12),false);
   Assert(!Native.IsMonitorNotification(0x8000,notification),"USB interface arrival is ignored");
   Marshal.StructureToPtr(new Guid("E6F07B5F-EE97-4A90-B076-33F57BF4EAA7"),IntPtr.Add(notification,12),false);
   Assert(Native.IsMonitorNotification(0x8000,notification)&&Native.IsMonitorNotification(0x8004,notification),"Monitor arrival and removal are accepted");
   Assert(!Native.IsMonitorNotification(7,notification)&&!Native.IsMonitorNotification(0x8004,IntPtr.Zero),"Broad topology hint is not a monitor interface notification");
   Marshal.WriteInt32(notification,4,2);
   Assert(!Native.IsMonitorNotification(0x8004,notification),"Non-interface payload cannot qualify");
   Marshal.WriteInt32(notification,4,5);
   Marshal.WriteInt32(notification,20);
   Assert(!Native.IsMonitorNotification(0x8000,notification),"Short notification is rejected before reading the GUID");
  }finally{Marshal.FreeHGlobal(notification);}

  using(var guardian=TestGuardian.Start("success",true)){
   Assert(guardian.WaitUntilReady(4000).GetAwaiter().GetResult(),"Guardian child completes the readiness handshake");
   Assert(!guardian.WaitForExit(25).GetAwaiter().GetResult().HasValue,"Guardian waits for sleep completion");
   guardian.SleepFinished();
   Assert(guardian.WaitForExit(4000).GetAwaiter().GetResult()==0,"Successful child wake is reported by exit code");
  }
  using(var guardian=TestGuardian.Start("fail",true)){
   Assert(guardian.WaitUntilReady(4000).GetAwaiter().GetResult(),"Non-success test child can become ready");
   guardian.SleepFinished();
   Assert(guardian.WaitForExit(4000).GetAwaiter().GetResult()==1,"Unconfirmed wake is distinguished from success");
  }
  using(var guardian=TestGuardian.Start("fail",true)){
   Assert(guardian.WaitUntilReady(4000).GetAwaiter().GetResult(),"Guardian ready before pre-sleep cancellation");
   guardian.AbortBeforeSleep();
   Assert(guardian.WaitForExit(4000).GetAwaiter().GetResult()==2,"Cancellation exits without attempting recovery");
  }
  using(var guardian=TestGuardian.Start("success",true)){
   Assert(guardian.WaitUntilReady(4000).GetAwaiter().GetResult(),"Failsafe guardian ready");
   Assert(guardian.WaitForExit(4000).GetAwaiter().GetResult()==0,"Guardian recovers even without the parent's completion signal");
  }
  Assert(!Worker.SleepWindowExpired(100,0)&&!Worker.SleepWindowExpired(99,100),"Normal sleep and a current test have no deadline violation");
  Assert(Worker.SleepWindowExpired(100,100)&&Worker.SleepWindowExpired(101,100),"Delayed test worker must refuse Off");
  Assert(!Worker.SleepWindowExpired(int.MaxValue,int.MinValue)&&Worker.SleepWindowExpired(int.MinValue,int.MaxValue),"Deadline works across Windows tick counter wrap");
 }
 static void SafetyWakeConfirmationTests(){
  var on=new XElement("result",new XElement("monitor",new XAttribute("identity",TestMonitorIdentity()),new XAttribute("x",0)),
   new XElement("power",new XAttribute("ok",true),new XAttribute("current",1)));
  var unavailable=new XElement(on);
  unavailable.Element("power").SetAttributeValue("ok",false);
  var off=new XElement(on);
  off.Element("power").SetAttributeValue("current",4);
  string topology=Client.Topology(on);
  int elapsed=0, reads=0, confirmations=0;
  var log=new List<string>();
  Func<int,Task> delay=ms=>{elapsed+=ms;return Task.CompletedTask;};
  Func<Func<int,Task<XElement>>,Action,XElement> confirm=(read,check)=>RecoveryPolicy.ConfirmTestWake(
   topology,check,read,()=>confirmations++,log.Add,()=>elapsed,delay).GetAwaiter().GetResult();
  Assert(confirm(ms=>Task.FromResult(on),()=>{})==on&&elapsed==0&&confirmations==1,
   "Safety check returns immediately on a valid first On reading");

  confirmations=0;log.Clear();
  Assert(confirm(ms=>{
   switch(++reads){
    case 1:return Task.FromException<XElement>(new DdcException(DdcFailure.Communication,"private fixture message"));
    case 2:return Task.FromResult(unavailable);
    case 3:return Task.FromResult(off);
    default:return Task.FromResult(on);
   }
  },()=>{})==on&&reads==4&&elapsed==1500&&confirmations==1,"Safety check tolerates transient communication, failed read and Off");
  Assert(log.Count==4&&log[0].Contains("Communication")&&log[1].Contains("D6ReadFailed")&&log[2].Contains("d6=0x04")&&
   log[3].Contains("elapsed_ms=1500")&&!string.Join(" ",log).Contains("private fixture message"),
   "Wake diagnostics include D6 and timing without copying exception text");

  elapsed=0;reads=0;confirmations=0;log.Clear();
  try{
   confirm(ms=>{reads++;return Task.FromResult(off);},()=>{});
   Assert(false,"Persistent Off must not pass the safety check");
  }catch(IOException){
   Assert(elapsed==10000&&reads==20&&confirmations==0&&log.Last().Contains("reason=Deadline last_read=NotOn"),
    "Safety check fails at the deadline and records its last read outcome");
  }

  elapsed=0;reads=0;confirmations=0;log.Clear();
  Assert(FailsWith(()=>confirm(ms=>{
   if(++reads==1)return Task.FromResult(off);
   return Task.FromException<XElement>(new DdcException(DdcFailure.IdentityMismatch,"private fixture identity"));
  },()=>{}),DdcFailure.IdentityMismatch)&&reads==2&&elapsed==500&&confirmations==0&&log.Last().Contains("reason=IdentityMismatch"),
   "Safety check aborts immediately on a target mismatch during retry");

  var changed=new XElement(on);
  changed.Element("monitor").SetAttributeValue("x",1920);
  elapsed=0;reads=0;confirmations=0;log.Clear();
  try{
   confirm(ms=>Task.FromResult(++reads==1?off:changed),()=>{});
   Assert(false,"Changed topology must not pass the safety check");
  }catch(IOException){
   Assert(reads==2&&elapsed==500&&confirmations==1&&log.Last().Contains("reason=TopologyChanged"),
    "Changed topology aborts proof while preserving already confirmed power for record cleanup");
  }

  elapsed=0;reads=0;confirmations=0;log.Clear();
  try{
   confirm(ms=>{reads++;return Task.FromResult(unavailable);},()=>{if(elapsed>0)throw new SessionSleepInterruptedException();});
   Assert(false,"Session change must not pass the safety check");
  }catch(SessionSleepInterruptedException){
   Assert(reads==1&&confirmations==0,"Safety condition change during retry stops before another DDC read");
  }
 }
 static void AdditionalRecoveryTests(){
  string id="DISPLAY\\DELFAKE\\fixture|"+new string('A',64);
  var retry=new WakeRetry();
  retry.Request(id,At(0),true);
  retry.RequestImmediate(id,At(0));
  Assert(retry.IsDue(At(0),false),"Explicit wake bypasses initial settling delay");
  retry.BeginAttempt(At(0));
  retry.Failed(At(0),DdcFailure.TargetUnavailable);
  retry.RequestImmediate(id,At(1));
  Assert(!retry.IsDue(At(1),false)&&retry.IsDue(At(2),false),"Repeated clicks are rate limited");
  retry.BeginAttempt(At(2));
  retry.Failed(At(2),DdcFailure.Communication);
  retry.Request(id,At(4),false);
  Assert(!retry.IsDue(At(4),false),"Automatic duplicate preserves backoff");
  retry.RequestImmediate(id,At(4));
  Assert(retry.IsDue(At(4),false)&&!retry.IsDue(At(4),true),"Manual override is retained while another command is busy");
  for(int i=0;i<6;i++)retry.Failed(At(5+i*30),DdcFailure.TargetUnavailable);
  Assert(retry.Exhausted,"Original automatic attempt limit still applies");
  retry.RequestImmediate(id,At(200));
  Assert(retry.Failures==0&&retry.IsDue(At(200),false),"Explicit wake restarts an exhausted request");
  retry.Clear();
  retry.RequestImmediate("unusable",At(201));
  Assert(!retry.Pending,"A corrupt record cannot queue a write");
 
  string record=Path.GetTempFileName(),settings=Path.GetTempFileName();
  try{
   File.WriteAllText(record,"truncated");
   Assert(!Worker.ValidIdentity(Store.ReadPending(record)),"Corrupt contents are distinguishable from a missing record");
   Store.WritePending(record,id);
   var cleanup=new PendingCleanup();
   cleanup.Begin();
   using(var locked=new FileStream(settings,FileMode.Open,FileAccess.Read,FileShare.Read)){
    var error=cleanup.Finish(()=>Store.SaveSettings(settings,new XElement("settings")),()=>Store.DeletePending(record));
    Assert(error!=null&&cleanup.Waiting&&File.Exists(record),"Settings write failure retains record and cleanup block");
   }
   using(var locked=new FileStream(record,FileMode.Open,FileAccess.Read,FileShare.Read)){
    var error=cleanup.Finish(()=>Store.SaveSettings(settings,new XElement("settings")),()=>Store.DeletePending(record));
    Assert(error!=null&&cleanup.Waiting&&XElement.Load(settings).Name=="settings","Record deletion failure stays separate from successful proof save");
   }
   Assert(cleanup.Finish(()=>{},()=>Store.DeletePending(record))==null&&!cleanup.Waiting&&!File.Exists(record),"File-only retry unblocks cleanup without DDC");
   Store.DeletePending(record);
   Assert(Store.ReadPending(record)==null,"Already removed record is a clean result");
  }finally{File.Delete(record);File.Delete(record+".tmp");File.Delete(settings);File.Delete(settings+".tmp");}
 
  using(var started=new ManualResetEventSlim(false))
  using(var release=new ManualResetEventSlim(false)){
   var operation=Client.SerializedCall("status",()=>{started.Set();release.Wait(5000);return new XElement("result");});
   int wakes=0;
   try{
    Assert(started.Wait(2000),"A fake DDC command holds the production serialization gate");
    Client.SetSessionEnding(true);
    Client.WakeBeforeSessionEnd(50,remaining=>Interlocked.Increment(ref wakes),error=>{});
    Assert(wakes==0,"Session-end deadline does not overlap running communication");
   }finally{release.Set();operation.GetAwaiter().GetResult();}
   try{
    bool interrupted=false;
    try{Client.SerializedCall("sleep",()=>new XElement("unexpected")).GetAwaiter().GetResult();}
    catch(SessionSleepInterruptedException){interrupted=true;}
    Assert(interrupted,"Session ending interrupts a new sleep before the worker runs");
    Client.WakeBeforeSessionEnd(1500,remaining=>Interlocked.Increment(ref wakes),error=>{});
    Assert(wakes==1,"Session-ending wake runs once when the gate is free");
   }finally{Client.SetSessionEnding(false);}
   Assert(Client.SerializedCall("sleep",()=>new XElement("resumed")).GetAwaiter().GetResult().Name=="resumed","Cancellation restores the command gate");
  }
  var entry=HistoryEntry.Parse("2026-11-28T00:00:00.0000000+09:00 利用者が未復帰記録と安全確認を解除");
  Assert(entry!=null&&entry.Kind==HistoryKind.Power,"Manual record cleanup is a power history event");
 }
 static void RecoveryTests(){
  var target=new Monitor{Model="AW3426DW",Id="DISPLAY\\DELFAKE\\fixture",Hash=new string('A',64),Gdi="DISPLAY1"};
  var replacement=new Monitor{Model=target.Model,Id=target.Id,Hash=new string('B',64),Gdi=target.Gdi};
  var other=new Monitor{Model="UP2516D",Id="DISPLAY\\DEL1234\\other",Hash=target.Hash,Gdi="DISPLAY2"};
  foreach(string command in new[]{"brightness","sleep","wake","recover"}){
   Assert(FailsWith(()=>Worker.RequestedIdentity(new[]{"--worker",command}),DdcFailure.IdentityMismatch),command+" rejects missing identity");
   Assert(FailsWith(()=>Worker.RequestedIdentity(new[]{"--worker",command,""}),DdcFailure.IdentityMismatch),command+" rejects empty identity");
   Assert(Worker.RequestedIdentity(new[]{"--worker",command,target.Identity})==target.Identity,command+" accepts full identity");
  }
  Assert(Worker.RequestedIdentity(new[]{"--worker","status"})==null,"Read-only status still accepts omitted identity");
  Assert(!Worker.ValidIdentity("DISPLAY\\DEL1234\\\"other|"+target.Hash),"Reject quoted command argument");
  Assert(!Worker.ValidIdentity(target.Id+"|"+new string('Z',64)),"Reject invalid hash");
  Assert(Worker.SelectTarget(new List<Monitor>{other,target},target.Identity)==target,"Only the identified AW3426DW is selected");
  Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{other},target.Identity),DdcFailure.TargetUnavailable),"Absent display must not fall back to another monitor");
  Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{replacement,other},target.Identity),DdcFailure.IdentityMismatch),"Changed EDID must not receive a write");
  replacement.Id="DISPLAY\\DELFAKE\\different";
  replacement.Hash=target.Hash;
  Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{replacement},target.Identity),DdcFailure.IdentityMismatch),"Changed connection must not receive a write");
  Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{target,replacement},target.Identity),DdcFailure.TargetUnavailable),"Reject multiple AW3426DW candidates");
  other.Gdi=target.Gdi;
  Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{target,other},target.Identity),DdcFailure.TargetUnavailable),"Reject shared GDI path");

  var retry=new WakeRetry();
  retry.Request(target.Identity,At(0),false);
  Assert(retry.Pending&&!retry.IsDue(At(0),true),"Busy wake is retained");
  retry.Request(replacement.Identity,At(1),false);
  Assert(retry.Target==target.Identity&&retry.IsDue(At(1),false),"Duplicate wake preserves original target");
  Assert(!retry.Failed(At(1),DdcFailure.WriteFailed)&&!retry.IsDue(At(2),false)&&retry.IsDue(At(3),false),"First retry waits two seconds");
  retry.Request(target.Identity,At(2),false);
  Assert(!retry.IsDue(At(2),false),"Duplicate wake does not bypass scheduled delay");
  Assert(!retry.Failed(At(3),DdcFailure.WriteFailed)&&!retry.IsDue(At(7),false)&&retry.IsDue(At(8),false),"Second retry waits five seconds");
  Assert(retry.Failed(At(8),DdcFailure.WriteFailed)&&retry.Pending,"Third explicit write failure is reported while recovery continues");
  retry.Clear();
  Assert(!retry.Pending&&!retry.Exhausted,"Confirmed wake clears outstanding request");

  retry.Request(target.Identity,At(100),true);
  Assert(!retry.IsDue(At(101),false)&&retry.IsDue(At(102),false),"Resume allows time for display re-enumeration");
  foreach(int now in new[]{102,104,109})
   Assert(!retry.Failed(At(now),DdcFailure.WriteFailed),"Resume grace suppresses repeated-write diagnosis at "+now);
  foreach(int now in new[]{119,149,179,209,239})
   Assert(!retry.Failed(At(now),DdcFailure.TargetUnavailable),"Temporary absence is not a write failure at "+now);
  Assert(retry.Exhausted&&!retry.Pending&&!retry.IsDue(At(300),false),"Absent display does not retry indefinitely");
  retry.Request(target.Identity,At(300),false);
  Assert(retry.IsDue(At(300),false)&&retry.Failures==0,"Manual wake can restart exhausted recovery");
  Assert(!retry.Failed(At(300),DdcFailure.IdentityMismatch),"Changed monitor is not counted as a write failure");
  Assert(!retry.Failed(At(302),DdcFailure.WakeUnconfirmed),"Unconfirmed readback is not a write failure");
  retry.Clear();
  retry.Request(target.Identity,At(400),true);
  Assert(!retry.Failed(At(444),DdcFailure.WriteFailed),"Write failure just before grace boundary does not count");
  Assert(!retry.Failed(At(446),DdcFailure.WriteFailed),"Write failure after resume grace begins the consecutive count");
  Assert(!retry.Failed(At(451),DdcFailure.TargetUnavailable),"Losing the display interrupts the consecutive count");
  Assert(!retry.Failed(At(461),DdcFailure.WriteFailed)&&!retry.Failed(At(491),DdcFailure.WriteFailed),"Intervening non-write failure prevents premature revocation");
  Assert(retry.Failed(At(521),DdcFailure.WriteFailed),"Three new write failures after settling are reported");

  int writes=0;
  Worker.RecoverPower(true,()=>true,()=>writes++,()=>{throw new Exception("unexpected wait");});
  Assert(writes==0,"Already-on monitor receives no wake write");
  int reads=0, waits=0;
  Worker.RecoverPower(true,()=>++reads==3,()=>writes++,()=>waits++);
  Assert(writes==1&&reads==3&&waits==1,"Manual or automatic recovery succeeds only after On readback");
  Assert(FailsWith(()=>Worker.RecoverPower(false,()=>false,()=>writes++,()=>{}),DdcFailure.WakeUnconfirmed),"A successful write alone is not proof of wake");
  bool wroteOn=false;
  Worker.RecoverPower(false,()=>wroteOn,()=>wroteOn=true,()=>{throw new Exception("unexpected wait");});
  Assert(wroteOn,"Normal recovery sends On before reading power");

  string record=Path.GetTempFileName();
  try{
   Assert(Store.ReadPending(record)=="","Empty record differs from missing record and blocks fallback");
   Store.WritePending(record,target.Identity);
   var nextSession=new WakeRetry();
   nextSession.Request(Store.ReadPending(record),At(0),true);
   Assert(nextSession.Target==target.Identity&&nextSession.IsDue(At(2),false),"Startup recovery uses the persisted identity");
   Assert(FailsWith(()=>Worker.SelectTarget(new List<Monitor>{replacement},nextSession.Target),DdcFailure.IdentityMismatch)
    &&Store.ReadPending(record)==target.Identity,"Replacement leaves the startup record intact");
  }finally{File.Delete(record+".tmp");File.Delete(record);}
  Assert(Store.ReadPending(record)==null,"Missing record needs no startup recovery");
 }
 internal static XElement SampleDisplay(int width,int signal){
  var row=ProfileMonitor(TestMonitorIdentity(),true,0,"DISPLAY1");
  row.SetAttributeValue("width",width);
  row.SetAttributeValue("height",1440);
  row.SetAttributeValue("color","SDR · 279.96 Hz");
  row.SetAttributeValue("scaling",width==signal?1:4);
  var mode=FixtureMode(0,0,width,1440);
  mode.SignalWidth=signal;
  mode.RefreshN=mode.SyncN=279962;
  mode.RefreshD=mode.SyncD=1000;
  row.Element("mode").ReplaceWith(mode.Xml());
  return new XElement("result",new XAttribute("pathsComplete",true),row);
 }
 static void DisplayPhaseTests(){
  var mixed=new XElement("result",new XAttribute("pathsComplete",true),ProfileMonitor(TestMonitorIdentity(),true,0,"GDI"));
  var row=mixed.Element("monitor");
  row.SetAttributeValue("width",2560);
  row.SetAttributeValue("height",1440);
  row.Element("mode").Remove();
  row.Add(new XElement("mode",new XAttribute("sourceWidth",3440),new XAttribute("sourceHeight",1440),
   new XAttribute("sourceX",0),new XAttribute("sourceY",0)));
  Assert(ProofConfiguration.Read(mixed)==null,"GDI 2560 and QDC 3440 cannot form a proof");
  var retry=new DetectionRetry();
  retry.ScheduleRetry(At(0),true);
  retry.ScheduleNotification(At(4));
  Assert(!retry.Take(At(5),true)&&retry.Take(At(7),true),"An older retry cannot consume the notification quiet period");
  DisplayTests.Run(Assert);
 }
 static void RequestFormatTests(){
  string path=Path.GetTempFileName(),target=TestMonitorIdentity(),token=Guid.NewGuid().ToString("N");
  string prefix="recover\n"+target+"\n1\n0\nja";
  int calls=0;
  Func<string[],int,string,string,int> sink=(cmd,deadline,id,proof)=>{calls++;return 712;};
  try{
   foreach(var bad in new[]{""," "+token,token+" ",token+"\n","\n"+token,token+"\r\n","\t"+token,token.Substring(1),token+"0","x"+token.Substring(1)}){
    File.WriteAllText(path,target+"\n"+bad);
    string id;
    Assert(Store.ReadPending(path,out id)==""&&id==null,"Reject malformed pending ID, length "+bad.Length);
    bool blocked=false;
    try{Client.WorkerPayload("recover",target,1,0,bad,null);}catch(ArgumentException){blocked=true;}
    Assert(blocked&&Entry.DispatchWorker((prefix+"\n"+bad).Split('\n'),sink)==(int)ControlResult.Invalid&&calls==0,
     "Sender and worker reject malformed ID without dispatch");
   }
   foreach(string malformed in new[]{prefix,prefix+"\n"+token+"\nproof","wake\n"+target+"\n0\n0\nja","sleep\n"+target+"\n0\n0\nja\n"+token,
      "status\n"+target+"\n0\n0\nja\n","recover-explicit\n"+target+"\n0\n0\nja\n"+token,"unknown\n\n0\n0\nja"})
    Assert(Entry.DispatchWorker(malformed.Split('\n'),sink)==(int)ControlResult.Invalid&&calls==0,"Reject wrong IPC arity or command");
   Assert(Entry.ValidGuardianFields(new[]{target,token,"ja"})&&Entry.ValidGuardianFields(new[]{target,token,"ja","watch"})&&
    !Entry.ValidGuardianFields(new[]{target,token,"ja","other"})&&!Entry.ValidGuardianFields(new[]{target,token+" ","ja"})&&
    !Entry.ValidGuardianFields(new[]{target,token,"ja","watch","extra"}),"Guardian commands require exact framing");
   foreach(string op in new[]{"scan","status","brightness","brightness-read","capabilities","sleep","wake","recover","recover-legacy","wake-legacy","recover-explicit"}){
    string id=op=="sleep"||op=="wake"||op=="recover"?token.ToUpperInvariant():null;
    string proof=op=="sleep"?new string('B',64):null;
    var fields=Client.WorkerPayload(op,op=="scan"?"":target,1,0,id,proof).Split('\n');
    Assert(Entry.DispatchWorker(fields,(cmd,deadline,actual,hash)=>cmd[1]==op.Replace("-legacy","")&&actual==id&&hash==proof?712:0)==712,
     "Round trip preserves worker command and request ID: "+op);
   }
   bool injected=false;
   try{Client.WorkerPayload("recover",target+"\n0",0,0,null,null);}catch(ArgumentException){injected=true;}
   Assert(injected,"Identity delimiters cannot replace a missing ID");
   Store.WritePending(path,target);
   string legacy;
   Assert(Store.ReadPending(path,out legacy)==target&&legacy==null,"Identity-only legacy record remains valid");
   Store.WritePending(path,target,token);
   Assert(FailsWith(()=>Worker.RecoverRequest(path,target,legacy,false,()=>true,()=>calls++,()=>{}),DdcFailure.Canceled)&&calls==0,
    "Legacy recovery cannot claim a replacement record");
  }finally{File.Delete(path);}
 }
 public static int Run(){try{
  UiLanguage.Select("ja");
  RequestFormatTests();
  Panel.ReviewTransitions(TestMonitorIdentity(),Assert);
  Panel.FinalTransitionTests(TestMonitorIdentity(),Assert);
  Panel.DelayTransitionTests(Assert);
  DisplayPhaseTests();
  WatchRecordTests();
  WatchGuardianProcessTests();
  Panel.ResumeTransitionTests(TestMonitorIdentity(),Assert);
  Panel.SaverTransitionTests(TestMonitorIdentity(),Assert);
  Assert(Marshal.SizeOf(typeof(Native.Info))==104,"MONITORINFOEX layout");
  Assert(Marshal.SizeOf(typeof(Native.Device))==840,"DISPLAY_DEVICE layout");
  Assert(Marshal.SizeOf(typeof(Native.Physical))==264,"Physical monitor x64 layout");
  var a=new XElement("result",new XElement("monitor",new XAttribute("identity","a"),new XAttribute("width",1),new XAttribute("height",2),new XAttribute("color","SDR")),new XElement("monitor",new XAttribute("identity","b")));
  var b=new XElement("result",a.Elements().Reverse().Select(x=>new XElement(x)));
  Assert(Client.Topology(a)==Client.Topology(b),"Enumeration order must not invalidate topology");
  var saved=XElement.Parse(new XElement("settings",new XAttribute("nap",true),new XAttribute("napProofV1",NapPolicy.ConnectionKey(a))).ToString());
  string proof=(string)saved.Attribute("napProofV1");
  Assert((bool)saved.Attribute("nap")&&NapPolicy.MatchesProof(proof,b),"Reload enabled preference and match reordered connection");
  b.Element("monitor").Remove();
  Assert(!NapPolicy.MatchesProof(proof,b)&&NapPolicy.MatchesProof(proof,a),"Temporary monitor loss pauses, original connection resumes");
  b=new XElement(a);
  b.Element("monitor").SetAttributeValue("identity","same-model-different-device");
  Assert(!NapPolicy.MatchesProof(proof,b),"Replacement monitor requires a safety test");
  saved.SetAttributeValue("napProofV1",null);
  Assert((bool)saved.Attribute("nap")&&!NapPolicy.MatchesProof((string)saved.Attribute("napProofV1"),a),"Revocation keeps user preference but blocks automation");
  const string stamp="2026-11-26T13:47:05.7969447+09:00 ";
  var history=HistoryEntry.Parse(stamp+"sleep automatic");
  Assert(history!=null&&history.Kind==HistoryKind.Power&&history.Description.Contains("自動消灯"),"Read historical PowerNap entry");
  history=HistoryEntry.Parse(stamp+"brightness=30");
  Assert(history!=null&&history.Kind==HistoryKind.Brightness&&history.Description.Contains("30%"),"Read historical brightness entry");
  history=HistoryEntry.Parse(stamp+"手動復帰確認成功 DISPLAY\\sample-id");
  Assert(history!=null&&!history.Description.Contains("sample-id"),"Hide display identity in safety test history");
  Assert(HistoryEntry.Parse("   at AlienNap.Panel.Wake()")==null,"Ignore multiline error stack traces");
  foreach(string key in new[]{"identity","width","height","color","x","y"}){
   b=new XElement(a);b.Element("monitor").SetAttributeValue(key,"changed");Assert(Client.Topology(a)!=Client.Topology(b),"Detect topology change: "+key);
  }
  Assert(NapPolicy.ShouldSleep(true,true,true,true,false,false,false,false,10,10),"Delay boundary");
  Assert(!NapPolicy.ShouldSleep(true,true,true,true,false,false,false,false,9.9,10),"Before delay");
  for(int i=0;i<8;i++){
   bool[] flags={true,true,true,true,false,false,false,false}; flags[i]=!flags[i];
   Assert(!NapPolicy.ShouldSleep(flags[0],flags[1],flags[2],flags[3],flags[4],flags[5],flags[6],flags[7],100,0),"Safety guard "+i);
  }
  Assert(!NapPolicy.ShouldSleep(true,true,true,true,false,false,false,false,100,-1),"Invalid negative delay");
  Assert(!NapPolicy.ShouldSleep(true,true,true,true,false,false,false,false,100000,86401),"Invalid excessive delay");
  var impostor=new Monitor{Model="AW3426DW",Id="DISPLAY\\HPN1234\\fake",Hash=new string('A',64)};
  Assert(!impostor.Target,"Reject model name without Dell identity");
  impostor.Id="DISPLAY\\DEL1234\\fake";impostor.Hash="";Assert(!impostor.Target,"Reject invalid EDID");
  RecoveryTests();
  AdditionalRecoveryTests();
  SafetyWakeConfirmationTests();
  ProofProfileTests();
  ProofReviewFixTests();
  BackgroundAndGuardianTests();
  PostWakeBrightnessTests();
  HealthAndProofTests();
  ControlAndDisplayTests();
  PublicationTests();
  Beta2StabilityTests();
  ReviewBlockerTests();
  File.WriteAllText(Path.Combine(Path.GetDirectoryName(Store.Exe),"selftest.txt"),"PASS: "+checks+" checks ("+Store.Version+").\r\nNo monitor writes performed.");return 0;
 }catch(Exception e){
  try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(Store.Exe),"selftest.txt"),"FAIL: "+e);}catch(IOException){}
  return 1;
 }}
}

// Exercise the dispatcher's actual transitions on an unshown preview panel.
// Stop at the recovery queue: no Loaded event, device calls or user files.
sealed partial class Panel {
 internal static void ReviewTransitions(string target,Action<bool,string> check){
  var full=Tests.SampleDisplay(3440,3440);
  var other=new XElement(full);
  string replacement=target.Replace("fixture","replacement");
  other.Element("monitor").SetAttributeValue("identity",replacement);
  foreach(bool changed in new[]{false,true}){
   var p=new Panel(false,true);
   var result=p.RefreshCore(false,false,null,null,(op,id)=>{
    check(op=="scan"&&p.Wake().Result==ControlResult.Pending,"Wake while first scan is outstanding");
    p.InvalidateDisplay();
    return Task.FromResult(full);
   },ms=>Task.FromResult(0)).GetAwaiter().GetResult();
   check(result==ControlResult.Rejected&&!p.wakeAfterDetection&&!p.RequestDetectedWake(changed?other:full)&&!p.recovery.Pending,
    "An unbound Wake cannot survive display invalidation, replacement="+changed);
   p.RefreshCore(false,false,null,null,(op,id)=>{
    p.Wake().GetAwaiter().GetResult();
    p.Wake().GetAwaiter().GetResult();
    return Task.FromResult(other);
   },ms=>Task.FromResult(0)).GetAwaiter().GetResult();
   check(p.recovery.Pending&&p.recovery.Target==replacement&&!p.RequestDetectedWake(other),"A new request can bind once in the new generation");
  }
  var bound=new Panel(false,true){detectingTarget=target};
  bound.QueueWake(false,true);
  bound.InvalidateDisplay();
  check(bound.RequestDetectedWake(full)&&bound.recovery.Target==target,"Bound request can follow the same display");
  var recorded=new Panel(false,true){sleeping=true,sleepIdentity=target};
  recorded.QueueWake(true);
  recorded.InvalidateDisplay();
  recorded.ExpireDetectionWake(TimeSpan.FromDays(1));
  check(recorded.recovery.Target==target&&recorded.recovery.Pending,"Recorded recovery has no detection deadline");

  foreach(string stage in new[]{"scan","guardian","worker"})
  foreach(bool formal in new[]{false,true})
  using(var cancel=new SleepCancellation()){
   var p=new Panel(false,true){verified=true,desiredNap=true,ticking=true,lastTick=TimeSpan.Zero,
    saverSince=TimeSpan.Zero,activeSleep=cancel,activeSleepAutomatic=true,sleeping=stage=="worker",sleepIdentity=target};
   bool gap;
   Action interrupt=()=>{
    check(!p.BeginTick(TimeSpan.FromMilliseconds(14999),out gap)&&!cancel.Canceled&&p.saverSince.HasValue,"Below gap threshold: "+stage);
    check(!p.BeginTick(TimeSpan.FromMilliseconds(29999),out gap)&&cancel.Canceled&&SleepCancellation.IsCanceled(cancel.Token)
     &&!p.saverSince.HasValue&&p.deferredGap,"Reentrant gap signals active Off immediately: "+stage);
   };
   if(stage=="guardian"){
    var ready=new TaskCompletionSource<bool>();
    p.WatchAutoSleep(ready.Task,cancel,()=>{interrupt();ready.SetResult(true);return SaverState.Running;}).GetAwaiter().GetResult();
   }else{
    var reply=new TaskCompletionSource<XElement>();
    p.WatchAutoSleep(reply.Task,cancel,()=>{interrupt();reply.SetResult(stage=="scan"?full:new XElement("result"));return SaverState.Running;}).GetAwaiter().GetResult();
   }
   if(stage=="worker"){
    string path=System.IO.Path.GetTempFileName();
    try{
     Store.WritePending(path,target,cancel.Token);
     bool sent=false;
     try{Worker.SendSleep(path,target,cancel.Token,0,()=>true,()=>sent=true);}catch(DdcException e){if(e.Failure!=DdcFailure.Canceled)throw;}
     check(!sent&&Store.MatchesPending(path,target,cancel.Token),"Cancellation reaches final write guard and preserves record");
    }finally{File.Delete(path);}
   }
   if(formal)p.ApplyPowerSignal(false,TimeSpan.FromSeconds(30),false);
   p.ticking=false;
   check(p.BeginTick(TimeSpan.FromSeconds(31),out gap)&&gap!=formal,"Deferred gap consumed once or covered by Resume: "+stage);
  }
  using(var manual=new SleepCancellation()){
   var p=new Panel(false,true){activeSleep=manual,lastTick=TimeSpan.Zero,ticking=true,desiredNap=true,verified=true};
   bool gap;
   p.BeginTick(TimeSpan.FromSeconds(15),out gap);
   p.saverSince=TimeSpan.Zero;
   p.config.SetAttributeValue("delay",0);
   check(!manual.Canceled&&!p.ShouldAutoSleep(SaverState.Running,false,TimeSpan.FromSeconds(16)),"Deferred gap blocks even zero-delay automatic Off but preserves manual Off");
  }
 }
 internal static void FinalTransitionTests(string target,Action<bool,string> check){
  foreach(var stop in new[]{SaverState.Unknown,SaverState.Stopped})
  foreach(int seconds in new[]{0,60,86400}){
   var p=new Panel(false,true){verified=true,desiredNap=true,holdUntilSaverStops=true};
   p.config.SetAttributeValue("delay",seconds);
   p.ObserveSaver(SaverState.Running,TimeSpan.Zero);
   using(var cancel=new SleepCancellation()){
    var operation=new TaskCompletionSource<bool>();
    var watch=p.WatchAutoSleep(operation.Task,cancel,()=>stop);
    operation.SetResult(true);
    check(watch.Result&&cancel.Canceled&&p.holdUntilSaverStops&&!p.saverSince.HasValue,
     "Preparation cancels without releasing hold: "+stop+" "+seconds);
   }
   p.holdUntilSaverStops=false;
   var restart=TimeSpan.FromSeconds(seconds+1);
   bool hold=p.ObserveSaver(SaverState.Running,restart);
   check(p.ShouldAutoSleep(SaverState.Running,hold,restart)==(seconds==0)&&
    p.ShouldAutoSleep(SaverState.Running,hold,restart+TimeSpan.FromSeconds(seconds)),"Fresh delay after a missed transition");
   check(!p.StillAutomatic(stop)&&!p.saverSince.HasValue,"Final pre-record check also resets the clock");
  }
  var tick=new Panel(false,true){lastTick=TimeSpan.Zero,ticking=true,saverSince=TimeSpan.Zero};
  bool gap;
  check(!tick.BeginTick(TimeSpan.FromSeconds(15),out gap)&&!tick.BeginTick(TimeSpan.FromSeconds(16),out gap),"Reentry is blocked");
  tick.ticking=false;
  check(tick.BeginTick(TimeSpan.FromSeconds(17),out gap)&&gap&&tick.ApplyPowerSignal(false,TimeSpan.FromSeconds(17),true)
   &&!tick.saverSince.HasValue&&!tick.resumeWakePending,"One retained gap resets the delay without forcing On");
  check(tick.BeginTick(TimeSpan.FromSeconds(18),out gap)&&!gap,"Gap delivered once");
  tick.ticking=true;
  tick.BeginTick(TimeSpan.FromSeconds(40),out gap);
  tick.ApplyPowerSignal(false,TimeSpan.FromSeconds(41),false);
  tick.ticking=false;
  check(tick.BeginTick(TimeSpan.FromSeconds(47),out gap)&&!gap,"Formal resume covers deferred recheck");
  var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"AlienNap-record-"+Guid.NewGuid().ToString("N"));
  string token=Guid.NewGuid().ToString("N"),other=Guid.NewGuid().ToString("N");
  try{
   File.WriteAllText(path,target+"\n"+token);
   var startup=new Panel(false,true);
   var manual=new Panel(false,true);
   var missing=new Panel(false,true);
   var reset=new Panel(false,true);
   using(File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    startup.ReadStartupRecord(path,true);
    manual.ReadStartupRecord(path,true);
    reset.ReadStartupRecord(path,true);
    missing.ReadStartupRecord(path,true);
    check(startup.sleeping&&startup.startupPending&&!startup.recovery.Pending&&startup.unreadableRecord
     &&!startup.recoveryNotice.Contains(path),"Startup sharing violation holds Off without logging the path");
    startup.RetryStartupRecord(path);
    for(int i=0;i<4;i++)manual.RetryStartupRecord(path);
    check(!manual.recovery.Pending&&manual.startupReadsLeft==0&&!manual.ResetMatches(path),"Bounded retries and no reset under contention");
   }
   reset.ResetPending().GetAwaiter().GetResult();
   check(reset.recovery.Target==target&&reset.pendingRequestId==token&&reset.sleeping&&File.Exists(path),"Reset after contention queues recovery instead of deleting data");
   startup.RetryStartupRecord(path);
   check(startup.recovery.Target==target&&startup.pendingRequestId==token&&startup.startupReadsLeft==0,"Recover original startup request after unlock");
   manual.RetryStartupRecord(path);
   check(!manual.recovery.Pending,"No permanent polling after retry budget");
   manual.busy=true; // hold at queue, never invoke DDC
   check(manual.Wake().Result==ControlResult.Pending&&manual.recovery.Target==target&&manual.pendingRequestId==token,"Manual Wake rereads after retry exhaustion");
   File.WriteAllText(path,target+"\n"+other);
   bool sent=false;
   try{Worker.WithCurrentRequest(path,target,startup.pendingRequestId,()=>sent=true);}catch(DdcException e){if(e.Failure!=DdcFailure.Canceled)throw;}
   check(!sent&&!startup.ResetMatches(path)&&!startup.ReadStartupRecord(path,false)&&startup.pendingRequestId==token,"Replacement cannot inherit old recovery or reset");
   File.Delete(path);
   missing.RetryStartupRecord(path);
   check(missing.sleeping&&!missing.recovery.Pending&&!missing.ResetMatches(path),"Missing during retry never falls back to the connected device");
   File.WriteAllText(path,target+"\nbroken");
   var broken=new Panel(false,true);
   broken.ReadStartupRecord(path,true);
   check(broken.sleeping&&!broken.unreadableRecord&&broken.startupReadsLeft==0&&!broken.recovery.Pending&&broken.ResetMatches(path),"Damaged record remains blocked for explicit reset");
   File.WriteAllText(path,target);
   var legacy=new Panel(false,true);
   check(legacy.ReadStartupRecord(path,true)&&legacy.pendingRequestId==null&&legacy.sleepIdentity==target,"Legacy startup record remains supported");
  }finally{File.Delete(path);}
 }
 internal static void DelayTransitionTests(Action<bool,string> check){
  var p=new Panel(false,true){desiredNap=true,verified=true};
  Action blur=()=>p.delay.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.UIElement.LostFocusEvent));
  Func<int,SaverState,bool> sample=(ms,state)=>{
   var now=TimeSpan.FromMilliseconds(ms);
   return p.ShouldAutoSleep(state,p.ObserveSaver(state,now),now);
  };
  Func<int,bool> running=ms=>sample(ms,SaverState.Running);
  p.delay.Text="60";blur();
  check(p.SavedDelayText=="60"&&!running(0),"Start a saved one-minute wait");
  // Synthetic elapsed time only. No machine clock changes or actual waits.
  check(!running(59999)&&running(60000),"Use elapsed time through the precise delay boundary");
  check(!sample(61000,SaverState.Stopped)&&!running(62000)&&!running(121999),"A stopped saver resets the wait");
  check(!sample(122000,SaverState.Unknown)&&!running(123000)&&running(183000),"Unknown also restarts a full wait");
  p.ApplyPowerSignal(true,TimeSpan.FromSeconds(184),false);
  check(!running(185000),"Suspend discards the countdown");
  p.ApplyPowerSignal(false,TimeSpan.FromHours(6),false);
  check(!running(21600000)&&!running(21659999)&&running(21660000),"Suspend time cannot satisfy a delay");
  p.ApplyPowerSignal(false,TimeSpan.FromSeconds(21661),true);
  check(!running(21661000)&&!p.recovery.Pending,"A suspected gap restarts the wait without Wake");
  p.ApplyPowerSignal(false,TimeSpan.FromSeconds(21662),false);
  check(!running(21662000)&&!running(21721999)&&running(21722000),"Official resume after a gap restarts the wait");
  p.holdUntilSaverStops=true;
  p.ApplyPowerSignal(false,TimeSpan.FromSeconds(21723),false);
  check(!running(21723000)&&!running(21783000)&&p.holdUntilSaverStops,"Restarting a delay preserves the wake hold");
  sample(21784000,SaverState.Stopped);
  foreach(var invalid in new[]{""," ","-1","86401","2147483648","1.5","abc"}){
   p.delay.Text=invalid;
   p.Save();
   check(p.SavedDelayText=="60"&&p.delay.Text==invalid&&!running(21785000),"Resize while editing ["+invalid+"]");
   blur();
   check(p.SavedDelayText=="60"&&p.delay.Text=="60"&&p.delayError.Text.Contains("変更されていません"),
    "Blur preserves previous delay for ["+invalid+"]");
  }
  try{
   UiLanguage.Select("en");
   p.delay.Text="wrong";blur();
   check(p.delayError.Text.Contains("has not changed"),"Explain delay error in English");
  }finally{UiLanguage.Select("ja");}
  p.delay.Text="86400";blur();
  check(p.SavedDelayText=="86400"&&!running(22000000)&&running(108400000),"Inclusive maximum of 24 hours");
  p.delay.Text="0";p.Save();
  check(!running(108401000)&&p.SavedDelayText=="86400","Unfinished zero draft cannot shorten the delay");
  blur();
  check(p.SavedDelayText=="0"&&running(108402000)&&p.delayError.Text=="","Explicit zero is valid");
  p.delay.Text="";blur();
  check(p.SavedDelayText=="0"&&p.delay.Text=="0","Preserve a previously saved zero");
  using(var pending=new SleepCancellation()){
   p.activeSleep=pending;p.activeSleepAutomatic=true;
   p.delay.Text="45";
   check(pending.Canceled&&!p.saverSince.HasValue,"Editing cancels pending automatic Off");
   p.activeSleep=null;p.activeSleepAutomatic=false;
  }
  blur();
  check(p.SavedDelayText=="45"&&!running(108403000),"New delay starts with a new observation");
  p.config.SetAttributeValue("delay","bad");
  p.Save();
  check(p.SavedDelayText=="bad"&&!running(108500000),"Never coerce a damaged setting to zero");
 }
 internal static void SaverTransitionTests(string target,Action<bool,string> check){
  var panel=new Panel(false,true){verified=true,desiredNap=true,sleepIdentity=target};
  int seconds=0;
  Func<SaverState,bool> step=state=>{
   var now=TimeSpan.FromSeconds(seconds++);
   bool keepOn=panel.ObserveSaver(state,now);
   panel.QueueRequiredWake(state);
   return panel.ShouldAutoSleep(state,keepOn,now);
  };
  check(!step(SaverState.Unknown)&&!step(SaverState.Stopped)&&step(SaverState.Running),
   "Only a running saver permits automatic Off at zero delay");
  panel.sleeping=panel.owned=true;
  check(!step(SaverState.Unknown)&&panel.recovery.Pending&&panel.recovery.Target==target,
   "Losing the saver signal while automatically off prioritizes recovery of the recorded target");
  panel.recovery.Clear();
  panel.sleeping=panel.owned=false;
  seconds+=30;
  check(!step(SaverState.Running)&&!step(SaverState.Unknown)&&!step(SaverState.Running),
   "An unknown-triggered wake holds Off for the rest of the same saver");
  check(!step(SaverState.Stopped)&&step(SaverState.Running),"A confirmed stop allows the following saver to sleep");

  panel.sleepFailedThisSaver=true;
  check(!step(SaverState.Unknown)&&panel.sleepFailedThisSaver&&!step(SaverState.Running),
   "Unknown cannot clear a failed automatic Off");
  check(!step(SaverState.Stopped)&&!panel.sleepFailedThisSaver&&step(SaverState.Running),
   "The next saver can retry a failed Off after a confirmed stop");
  panel.sleeping=true;
  check(!step(SaverState.Unknown)&&!panel.recovery.Pending,"An unknown saver does not wake a manual Off");
  panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(seconds),false);
  check(!step(SaverState.Unknown)&&panel.recovery.Pending,"A real PC resume wakes even with an unknown saver");
  panel.recovery.Clear();
  panel.sleeping=false;
  check(!step(SaverState.Running),"Unknown during PC resume cannot release the resume hold");
  panel.manualWakeHold.Begin(TimeSpan.FromSeconds(seconds));
  check(!step(SaverState.Stopped)&&!step(SaverState.Running),"A known stop still respects the manual wake grace period");
  seconds+=11;
  check(step(SaverState.Running),"A new saver becomes eligible after the manual grace period");
  panel.manualWakeHold.Begin(TimeSpan.FromSeconds(seconds));
  seconds+=20;
  check(!step(SaverState.Unknown)&&!step(SaverState.Running),"An unknown saver cannot release an expired manual hold");
 }

 internal static void ResumeTransitionTests(string target,Action<bool,string> check){
  foreach(bool automatic in new[]{false,true}){
   string mode=automatic?"automatic":"manual";
   var panel=new Panel(false,true){sleeping=true,owned=automatic,sleepIdentity=target};
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(16),true);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending&&!panel.holdUntilSaverStops,"A timer gap alone does not wake "+mode+" Off");
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(17),false);
   panel.QueueRequiredWake(SaverState.Running);
   check(panel.recovery.Target==target&&panel.recovery.Pending&&panel.holdUntilSaverStops,
    "Official resume after a gap recovers "+mode+" Off even without Suspend");
   panel.recovery.Clear();
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(18),false);
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(19),true);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending,"Duplicate official and inferred notifications do not repeat "+mode+" Wake");

   check(panel.ApplyPowerSignal(true,TimeSpan.FromSeconds(19),false)&&
    !panel.ApplyPowerSignal(true,TimeSpan.FromSeconds(19),false),"A new Suspend is accepted once for "+mode+" Off");
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(20),true);
   panel.QueueRequiredWake(SaverState.Running);
   check(panel.recovery.Pending&&!panel.suspended,"Suspend followed only by a timer gap recovers "+mode+" Off");
   panel.recovery.Clear();
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(21),false);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending,"Official resume after a Suspend-backed inference is already covered for "+mode);

   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(30),false);
   panel.recoveryRunning=true;
   panel.QueueRequiredWake(SaverState.Running);
   check(panel.resumeWakePending&&!panel.recovery.Pending,"An in-flight attempt defers resume processing for "+mode);
   panel.recoveryRunning=false;
   panel.QueueRequiredWake(SaverState.Running);
   check(panel.recovery.Pending&&!panel.resumeWakePending,"Deferred resume queues once for "+mode);
   panel.recovery.Clear();
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(31),true);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending,"A later timer gap cannot duplicate an official resume for "+mode);

   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(40),false);
   panel.ApplyPowerSignal(true,TimeSpan.FromSeconds(41),false);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending&&panel.suspended,"A Suspend arriving before dispatch defers "+mode+" Wake");
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(42),false);
   panel.QueueRequiredWake(SaverState.Running);
   check(panel.recovery.Pending&&!panel.suspended,"A new cycle within the duplicate window still queues "+mode+" Wake");
   panel.recovery.Clear();
   panel.sleeping=panel.owned=false;
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(60),true);
   panel.ApplyPowerSignal(false,TimeSpan.FromSeconds(61),false);
   panel.QueueRequiredWake(SaverState.Running);
   check(!panel.recovery.Pending&&!panel.wakeAfterDetection,"Resume promotion with the screen already on needs no Wake");
  }
 }
}
}
