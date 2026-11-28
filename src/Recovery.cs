using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace AlienNap {
 enum DdcFailure { Communication, TargetUnavailable, IdentityMismatch, WriteFailed, WakeUnconfirmed }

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
  public Exception Finish(Action saveProof, Action deleteRecord) {
   try {
    saveProof();
    deleteRecord();
    Waiting = false;
    return null;
   } catch (Exception error) {
    return error;
   }
  }
 }

 sealed class DetectionRetry {
  static readonly int[] BackoffSeconds = { 5, 10, 20, 40, 60, 120 };
  TimeSpan? notification, retry;
  int failures;
  string lastError;

  public void ScheduleNotification(TimeSpan now) {
   notification=now.Add(TimeSpan.FromSeconds(2.5));
  }
  public void ScheduleRetry(TimeSpan now, bool enabled) {
   if (!enabled) { CancelRetry(); return; }
   if (retry.HasValue) return;
   retry=now.Add(TimeSpan.FromSeconds(BackoffSeconds[failures]));
   failures=Math.Min(failures+1,BackoffSeconds.Length-1);
  }
  public bool Take(TimeSpan now, bool enabled) {
   if ((notification.HasValue&&now>=notification.Value)||(enabled&&retry.HasValue&&now>=retry.Value)) {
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
  public bool Suspend(){
   if(Suspended)return false;
   Suspended=true;
   return true;
  }
  public bool Resume(TimeSpan now){
   if(!Suspended&&lastResume.HasValue&&now-lastResume.Value<TimeSpan.FromSeconds(5))return false;
   Suspended=false;
   lastResume=now;
   return true;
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
