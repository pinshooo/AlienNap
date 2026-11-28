using System;
using System.Collections.Generic;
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
  Assert(Store.Version=="1.4.0-beta.1","Version is read from the built EXE");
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
 public static int Run(){try{
  UiLanguage.Select("ja");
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
  BackgroundAndGuardianTests();
  PostWakeBrightnessTests();
  HealthAndProofTests();
  ControlAndDisplayTests();
  PublicationTests();
  File.WriteAllText(Path.Combine(Path.GetDirectoryName(Store.Exe),"selftest.txt"),"PASS: "+checks+" checks (217 prior checks plus public-beta regressions).\r\nNo monitor writes performed.");return 0;
 }catch(Exception e){
  try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(Store.Exe),"selftest.txt"),"FAIL: "+e);}catch(IOException){}
  return 1;
 }}
}
}
