using System;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Linq;

namespace AlienNap {
 static class DisplaySampling {
  internal const int IntervalMs=250;
  internal const int MaxSamples=4;

  // Read-only scans. A prior accepted sample is usable only within the same generation.
  internal static async Task<XElement> Stable(XElement first,ProofConfiguration previous,
   Func<Task<XElement>> scan,Func<int,Task> delay,Func<bool> current,Action<string> report,bool slowRetry=false){
   for(int i=0;i<MaxSamples;i++){
    if(i>0)await delay(IntervalMs);
    if(!current())return null;
    var snapshot=i==0&&first!=null?first:await scan();
    if(!current())return null;
    var candidate=ProofConfiguration.Read(snapshot);
    if(candidate!=null&&previous!=null&&candidate.Matches(previous.Fingerprint,previous.Target)){
     if(i>0)report("stable samples="+(i+1));
     return i==1&&first!=null?first:snapshot;
    }
    string issue=candidate==null?DisplayModes.Describe(snapshot):
     previous==null?"first":"changed";
    report("sample "+(i+1)+" "+issue);
    if(slowRetry&&candidate==null)break;
    previous=candidate;
   }
   return null;
  }

  internal static bool Same(ProofConfiguration accepted,XElement next){
   var actual=ProofConfiguration.Read(next);
   return accepted!=null&&actual!=null&&actual.Matches(accepted.Fingerprint,accepted.Target);
  }
 }

 sealed partial class Panel {
  readonly bool previewOnly;
  readonly DisplayChangeNotification environmentChanges=new DisplayChangeNotification();
  void QueueEnvironmentChange(Action change){
   environmentChanges.Receive(()=>{},()=>Dispatcher.BeginInvoke(new Action(()=>{
    try{change();}
    finally{environmentChanges.Processed();}
   })));
  }
  void ExpireDetectionWake(TimeSpan now){
   if(now>=detectionWakeUntil||(requestedDisplay==null&&detectionWakeVersion!=topologyVersion))
    wakeAfterDetection=false;
  }
  bool RequestDetectedWake(XElement scan){
   ExpireDetectionWake(recoveryClock.Elapsed);
   if(!wakeAfterDetection)return false;
   var targets=scan.Elements("monitor").Where(m=>(string)m.Attribute("target")=="true").ToArray();
   if(targets.Length!=1)return false;
   string id=(string)targets[0].Attribute("identity");
   if(!Worker.ValidIdentity(id))return false;
   wakeAfterDetection=false;
   if(requestedDisplay!=null&&requestedDisplay!=id)return false;
   manualWakeRequested=true;
   recovery.Request(id,recoveryClock.Elapsed,false);
   return true;
  }
  readonly DisplayArchive archive;
  DisplayState displayState=DisplayState.Reading;
  DisplayDetails currentDetails;
  readonly System.Collections.Generic.Dictionary<string,TimeSpan> displayLogTimes=new System.Collections.Generic.Dictionary<string,TimeSpan>();

  void DisplayLog(string reason){
   if(previewOnly)return;
   TimeSpan now=recoveryClock.Elapsed,prior;
   bool repeatedFailure=reason.StartsWith("mismatch ",StringComparison.Ordinal)||reason.StartsWith("retry ",StringComparison.Ordinal);
   if(displayLogTimes.TryGetValue(reason,out prior)&&now-prior<TimeSpan.FromSeconds(repeatedFailure?60:5))return;
   if(displayLogTimes.Count>=64)displayLogTimes.Clear();
   displayLogTimes[reason]=now;
   Store.Log("display "+reason);
  }
  void SetDisplayState(DisplayState state){
   if(displayState!=state){
    displayState=state;
    DisplayLog("state="+state);
   }
   if(state==DisplayState.Reading||state==DisplayState.Settling||state==DisplayState.Checking||state==DisplayState.Mismatch)
    proofText.Text=DisplayComparison.State(state);
   UpdateProofProfiles();
  }
  bool DisplayCurrent(int version,int session){
   return version==topologyVersion&&session==sessionVersion&&!displayChanges.Pending&&!environmentChanges.Pending&&!suspended&&
    !sessionState.SleepBlocked&&!sessionEnding&&!quitting&&!quitRequested;
  }
  bool AcceptDisplay(int version,int session){
   if(DisplayCurrent(version,session))return true;
   if(environmentChanges.Pending&&version==topologyVersion){
    PauseNap(DisplayComparison.State(DisplayState.Settling));
    detection.ScheduleNotification(recoveryClock.Elapsed);
   }
   DisplayLog("discard stale generation");
   return false;
  }
  void InvalidateDisplay(){
   topologyVersion++;
   if(wakeAfterDetection)ExpireDetectionWake(recoveryClock.Elapsed);
   verified=false;
   sleep.IsEnabled=false;
   pendingBrightness=null;
   if(debounce!=null)debounce.Stop();
   slider.IsEnabled=false;
   test.IsEnabled=false;
   ShowObservedConfiguration(null);
   SetDisplayState(DisplayState.Settling);
  }
  void SampleReport(string reason){
   if(reason.StartsWith("sample ",StringComparison.Ordinal)){
    if(verified)PauseNap(DisplayComparison.State(DisplayState.Settling));
    pendingBrightness=null;
    slider.IsEnabled=test.IsEnabled=false;
    if(debounce!=null)debounce.Stop();
    if(observedConfiguration!=null)ShowObservedConfiguration(null);
    SetDisplayState(DisplayState.Settling);
   }
   DisplayLog(reason);
  }
  ControlResult DisplayUnavailable(string issue){
   DisplayLog("retry "+issue);
   postWakeBrightness.Clear();
   ShowObservedConfiguration(null);
   SetDisplayState(DisplayState.Unavailable);
   pendingBrightness=null;
   if(debounce!=null)debounce.Stop();
   slider.IsEnabled=test.IsEnabled=false;
   waitingForExpectedTopology=true;
   proofTargetChange.Reset();
   connection.Text=DisplayComparison.State(DisplayState.Unavailable);
   ProbeFailed(AlertKind.Connection,connection.Text,UiLanguage.Text("モニターの電源とDisplayPort接続を確認し、「再検出 / 現在値を更新」を選んでください。"));
   return ControlResult.Failed;
  }
  void ObserveStable(ProofConfiguration configuration,XElement snapshot){
   observedConfiguration=configuration;
   currentDetails=DisplayDetails.Capture(snapshot,null,DateTimeOffset.UtcNow,false);
   var match=proofs.Match(configuration);
   if(match==null){
    SetDisplayState(DisplayState.Mismatch);
    var fields=proofs.Entries.SelectMany(p=>DisplayComparison.Summary(archive.Get(p),currentDetails).Split(',')).Distinct();
    DisplayLog("mismatch fields="+string.Join(",",fields.DefaultIfEmpty("no-profiles")));
   }else{
    SetDisplayState(DisplayState.Checking);
    DisplayLog("matched");
   }
  }
 }
}
