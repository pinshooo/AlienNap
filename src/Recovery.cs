using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AlienNap {
 enum DdcFailure { Communication, TargetUnavailable, IdentityMismatch, WriteFailed, WakeUnconfirmed, Canceled }

 sealed class DdcException : System.IO.IOException {
  public DdcFailure Failure { get; private set; }

  public DdcException(DdcFailure failure, string message) : base(message) {
   Failure = failure;
  }
 }

 // All scheduling state is owned by the UI dispatcher. The caller supplies monotonic time.
 sealed class WakeRetry {
  static readonly int[] BackoffSeconds = { 2, 5, 10, 30, 30, 30, 30 };
  int writeFailures;
  TimeSpan due;
  TimeSpan settlingUntil;
  TimeSpan nextManualAttempt;
  bool writeFailureReported;

  public string Target { get; private set; }
  public int Failures { get; private set; }
  public bool Pending { get { return Target != null && !Exhausted; } }
  public bool Exhausted { get { return Target != null && Failures > BackoffSeconds.Length; } }

  public void Request(string target, TimeSpan now, bool settling) {
   if (!Worker.ValidIdentity(target)) return;
   if (!Pending) {
    Clear();
    Target = target;
    due = now;
   }
   if (settling) AllowSettling(now);
  }

  public void RequestImmediate(string target, TimeSpan now) {
   bool alreadyPending = Pending;
   Request(target, now, false);
   if (!Pending || Target != target) return;
   var allowed = now < nextManualAttempt ? nextManualAttempt : now;
   if (!alreadyPending || due > allowed) due = allowed;
  }

  public void BeginAttempt(TimeSpan now) {
   nextManualAttempt = now.Add(TimeSpan.FromSeconds(2));
  }

  void AllowSettling(TimeSpan now) {
   settlingUntil = now.Add(TimeSpan.FromSeconds(45));
   writeFailures = 0;
   if (Pending && due < now.Add(TimeSpan.FromSeconds(2))) due = now.Add(TimeSpan.FromSeconds(2));
  }

  public bool IsDue(TimeSpan now, bool blocked) {
   return Pending && !blocked && now >= due;
  }

  // Report repeated explicit write failures; the saved proof is independent of the retry budget.
  public bool Failed(TimeSpan now, DdcFailure failure) {
   if (!Pending) return false;
   if (Failures < BackoffSeconds.Length) due = now.Add(TimeSpan.FromSeconds(BackoffSeconds[Failures]));
   Failures++;
   if (failure == DdcFailure.WriteFailed && now >= settlingUntil) writeFailures++;
   else writeFailures = 0;
   if (writeFailures < 3 || writeFailureReported) return false;
   writeFailureReported = true;
   return true;
  }

  public void Clear() {
   Target = null;
   Failures = 0;
   due = settlingUntil = TimeSpan.Zero;
   writeFailures = 0;
   writeFailureReported = false;
  }
 }

 // A confirmed power state and a finished filesystem transaction are separate outcomes.
 sealed class PendingCleanup {
  public bool Waiting { get; private set; }
  public void Begin() { Waiting = true; }
  public Exception Finish(Action saveProof, Action deleteRecord,Action migrate=null,Action<Exception> migrationFailed=null) {
   try {
    saveProof();
    deleteRecord();
    Waiting = false;
   } catch (Exception error) {
    return error;
   }
   if(migrate!=null){
    try{migrate();}
    catch(Exception error){if(migrationFailed!=null)migrationFailed(error);}
   }
   return null;
  }
 }

 sealed class DisplayChangeNotification {
  int pending;
  public bool Pending {get{return Volatile.Read(ref pending)!=0;}}
  public void Receive(Action cancel,Action enqueue){
   Interlocked.Increment(ref pending);
   cancel();
   enqueue();
  }
  public void Processed(){Interlocked.Decrement(ref pending);}
 }

 sealed class DetectionRetry {
  internal static readonly TimeSpan NotificationDelay=TimeSpan.FromSeconds(2.5);
  static readonly int[] BackoffSeconds = { 5, 10, 20, 40, 60, 120 };
  TimeSpan? notification, retry;
  int failures;
  string lastError;

  public void ScheduleNotification(TimeSpan now) {
   notification=now+NotificationDelay;
  }
  public void ScheduleRetry(TimeSpan now, bool enabled) {
   if (!enabled) { CancelRetry(); return; }
   if (retry.HasValue) return;
   retry=now.Add(TimeSpan.FromSeconds(BackoffSeconds[failures]));
   failures=Math.Min(failures+1,BackoffSeconds.Length-1);
  }
  public bool Take(TimeSpan now, bool enabled) {
   // An older backoff must never consume a newer display quiet period.
   if(notification.HasValue&&now<notification.Value)return false;
   if (notification.HasValue||(enabled&&retry.HasValue&&now>=retry.Value)) {
    notification=retry=null;
    return true;
   }
   return false;
  }
  public bool ShouldLog(string error) {
   if (lastError==error) return false;
   lastError=error;
   return true;
  }
  public void CancelRetry() { retry=null;failures=0; }
  public void Succeeded() { CancelRetry();lastError=null; }
 }

 enum AlertKind { Startup, Connection, Communication, PcResume, PowerNap, PowerNapSleep, Proof, Wake, Settings, Record }

 sealed class AlertEpisodes {
  readonly HashSet<AlertKind> reported=new HashSet<AlertKind>();
  public bool Begin(AlertKind kind,bool enabled){return enabled&&reported.Add(kind);}
  public bool End(AlertKind kind){return reported.Remove(kind);}
 }

 sealed class MonitorHealth {
  public const int AlertAfter=3;
  public string Phase { get; private set; }
  public int Failures { get; private set; }
  public bool ResumePending { get { return Phase=="PC復帰"; } }
  public bool CanRetry { get { return Phase!=null&&Failures<AlertAfter; } }

  public void Begin(string phase){
   Phase=phase;
   Failures=0;
  }
  public int Failed(int observations=1){
   Failures=(int)Math.Min(int.MaxValue,(long)Failures+observations);
   return Failures;
  }
  public void Complete(){Phase=null;Failures=0;}
 }

 sealed class PowerSignals {
  TimeSpan? lastResume;
  public bool Suspended { get; private set; }
  public bool ResumeConfirmed { get; private set; }
  public bool Suspend(){
   if(Suspended)return false;
   Suspended=true;
   ResumeConfirmed=false;
   return true;
  }
  public bool Resume(TimeSpan now,bool inferred=false){
   // A gap without Suspend is only a recheck. A real Resume can upgrade it
   // within the duplicate window, even when Windows omitted Suspend.
   if(!Suspended&&lastResume.HasValue&&now-lastResume.Value<TimeSpan.FromSeconds(5)
      &&(inferred||ResumeConfirmed))return false;
   ResumeConfirmed=Suspended||!inferred;
   Suspended=false;
   lastResume=now;
   return true;
  }
 }

 sealed class SessionAvailability {
  public bool Locked { get; private set; }
  public bool ConsoleDisconnected { get; private set; }
  public bool SleepBlocked { get { return Locked || ConsoleDisconnected; } }

  public bool OnSwitch(Microsoft.Win32.SessionSwitchReason reason) {
   switch (reason) {
    case Microsoft.Win32.SessionSwitchReason.SessionLock:
     if (Locked) return false;
     Locked = true;
     return true;
    case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
     bool hadLock = Locked;
     Locked = false;
     return hadLock || !ConsoleDisconnected;
    case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
     if (ConsoleDisconnected) return false;
     ConsoleDisconnected = true;
     return true;
    case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
     bool hadDisconnect = ConsoleDisconnected;
     ConsoleDisconnected = false;
     return hadDisconnect || !Locked;
    default:
     return false;
   }
  }
 }

 static class RecoveryPolicy {
  public static uint? ReadPower(XElement status){
   var power=status.Element("power");
   return power!=null&&(bool?)power.Attribute("ok")==true?(uint?)power.Attribute("current"):null;
  }

  internal static async Task<XElement> ConfirmTestWake(string topology,Action checkContext,Func<int,Task<XElement>> read,
   Action confirmedOn,Action<string> log,Func<int> elapsed=null,Func<int,Task> wait=null){
   const int budget=10000, interval=500, readTimeout=2000;
   if(elapsed==null){
    var clock=Stopwatch.StartNew();
    elapsed=()=> (int)clock.ElapsedMilliseconds;
   }
   wait=wait??(ms=>Task.Delay(ms));
   int attempts=0;
   string reason="SafetyConditionChanged", lastRead="None";
   try{
    while(true){
     reason="SafetyConditionChanged";
     checkContext();
     int remaining=budget-elapsed();
     if(remaining<=0){
      reason="Deadline";
      throw new IOException(UiLanguage.Text("復帰送信後の電源Onを確認できません。"));
     }
     XElement status=null;
     uint? d6=null;
     attempts++;
     reason="ReadError";
     try{
      status=await read(Math.Min(remaining,readTimeout));
      d6=ReadPower(status);
      reason=d6==1?"On":d6.HasValue?"NotOn":"D6ReadFailed";
     }catch(DdcException e){
      reason=e.Failure.ToString();
      if(e.Failure!=DdcFailure.Communication)throw;
     }catch(IOException){reason="ReadIO";}
      catch(TimeoutException){reason="ReadTimeout";}
     finally{
      lastRead=reason;
      log("safety-wake attempt="+attempts+" d6_ok="+d6.HasValue+" d6="+
       (d6.HasValue?"0x"+d6.Value.ToString("X2"):"-")+" elapsed_ms="+elapsed()+" result="+reason);
     }
     if(d6==1)confirmedOn();
     reason="SafetyConditionChanged";
     checkContext();
     if(status!=null&&Client.Topology(status)!=topology){
      reason="TopologyChanged";
      throw new IOException(UiLanguage.Text("復帰状態または表示構成が一致しません。PowerNapは無効です。"));
     }
     if(d6==1&&elapsed()<budget)return status;
     remaining=budget-elapsed();
     if(remaining>0)await wait(Math.Min(interval,remaining));
    }
   }catch(Exception){
    log("safety-wake failed attempts="+attempts+" elapsed_ms="+elapsed()+" reason="+reason+" last_read="+lastRead);
    throw;
   }
  }

  public static bool ShouldHoldAfterWake(bool observedExternal, bool manualWakeRequested, bool startupPending) {
   return observedExternal || manualWakeRequested || startupPending;
  }
  public static bool ReapExitedGuardian(ref TestGuardian guardian,bool inUse,bool pending,string target,TimeSpan now,WakeRetry recovery,ManualWakeHold hold){
   if(inUse||guardian==null||!guardian.CanReap)return false;
   bool lost=pending&&guardian.ProtectionLost;
   guardian.Dispose();
   guardian=null;
   if(lost){
    hold.Begin(now);
    recovery.RequestImmediate(target,now);
   }
   return lost;
  }
 }

 sealed class ProofTargetChange {
  string candidate;
  public bool Observe(string current,bool matched,bool powerOn){
   if(matched||!powerOn){Reset();return false;}
   bool confirmed=candidate==current;
   candidate=current;
   return confirmed;
  }
  public void Reset(){candidate=null;}
 }

 // Only an already confirmed wake arms this read-only retry sequence.
 sealed class PostWakeBrightness {
  static readonly int[] BackoffSeconds = { 1, 2, 4 };
  TimeSpan due;
  public string Target { get; private set; }
  public int Attempts { get; private set; }

  public void Begin(string target) {
   Target=target;
   Attempts=0;
   due=TimeSpan.MaxValue;
  }

  public bool Schedule(TimeSpan now) {
   if(Target==null) return false;
   if(Attempts>=BackoffSeconds.Length){Clear();return false;}
   due=now.Add(TimeSpan.FromSeconds(BackoffSeconds[Attempts]));
   return true;
  }

  public bool Take(TimeSpan now,bool blocked) {
   if(Target==null||blocked||now<due) return false;
   Attempts++;
   due=TimeSpan.MaxValue;
   return true;
  }

  public void Clear(){Target=null;}

  public static bool TryRead(XElement result,out int value) {
   value=0;
   var reading=result.Element("brightness");
   if(reading==null||(bool?)reading.Attribute("ok")!=true)return false;
   var current=(uint?)reading.Attribute("current");
   var max=(uint?)reading.Attribute("max");
   if(!current.HasValue||!max.HasValue||max.Value==0)return false;
   value=(int)Math.Min(100,Math.Round(current.Value*100.0/max.Value));
   return true;
  }

  public static string FailureDetail(XElement result) {
   var reading=result.Element("brightness");
   var error=reading==null?null:(int?)reading.Attribute("win32Error");
   return error.HasValue&&error.Value!=0?UiLanguage.Text("VCP 0x10 読み取り失敗 (Win32 ")+error.Value+")":UiLanguage.Text("VCP 0x10 の有効な値を取得できません。");
  }
 }
}
