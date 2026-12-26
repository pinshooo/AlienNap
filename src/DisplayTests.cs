using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AlienNap {
 static class DisplayTests {
  static void ModeTable(Action<bool,string> check){
   var path=Marshal.AllocHGlobal(72);
   var modes=Marshal.AllocHGlobal(128);
   try{
    Marshal.Copy(new byte[72],0,path,72);
    Marshal.Copy(new byte[128],0,modes,128);
    // Distinct source / target LUIDs, same local ID. Target listed first.
    Marshal.WriteInt64(path,0,0x100000002L);Marshal.WriteInt32(path,8,7);Marshal.WriteInt32(path,12,1);
    Marshal.WriteInt64(path,20,0x200000002L);Marshal.WriteInt32(path,28,7);
    Marshal.WriteInt32(path,48,279962);Marshal.WriteInt32(path,52,1000);
    Marshal.WriteInt32(modes,0,2);Marshal.WriteInt32(modes,4,7);Marshal.WriteInt64(modes,8,0x200000002L);
    Marshal.WriteInt32(modes,32,60000);Marshal.WriteInt32(modes,36,1001);
    Marshal.WriteInt32(modes,40,3440);Marshal.WriteInt32(modes,44,1440);
    Marshal.WriteInt32(modes,64,1);Marshal.WriteInt32(modes,68,7);Marshal.WriteInt64(modes,72,0x100000002L);
    Marshal.WriteInt32(modes,80,2560);Marshal.WriteInt32(modes,84,1440);
    Marshal.WriteInt32(modes,92,-1440);Marshal.WriteInt32(modes,96,-860);
    Func<DisplayModes> read=()=>DisplayModes.Read(modes,2,path,"sdr");
    var m=read();
    check(m.Error==null&&m.SourceX==-1440&&m.SourceY==-860&&m.SourceWidth==2560&&m.SourceHeight==1440,
     "Resolve source by index, type, local ID and full adapter LUID");
    check(m.SignalWidth==3440&&m.SignalHeight==1440&&m.SyncN==60000&&m.SyncD==1001,
     "Decode target active pixels and signal vSync independently");
    check(m.RefreshN==279962&&m.RefreshD==1000&&m.ColorLabel=="SDR · 279.96 Hz","Keep the v2 rounded path frequency");
    Marshal.WriteInt32(path,12,-1);
    check(read().Error=="source-mode","Reject invalid source sentinel");
    Marshal.WriteInt32(path,12,1);
    Marshal.WriteInt32(path,32,2);
    check(read().Error=="target-mode","Reject a target index equal to mode count");
    Marshal.WriteInt32(path,32,0);
    Marshal.WriteInt32(modes,0,1);
    check(read().Error=="target-mode","Reject an index referring to the wrong union member");
    Marshal.WriteInt32(modes,0,2);
    Marshal.WriteInt32(modes,68,8);
    check(read().Error=="source-mode","Reject mode ID mismatch");
    Marshal.WriteInt32(modes,68,7);
    Marshal.WriteInt64(modes,8,0x100000002L);
    check(read().Error=="target-mode","Matching low LUID bits are insufficient");
    Marshal.WriteInt32(path,68,8);
    check(read().Error=="virtual-path","Never treat split virtual indexes as ordinary indexes");
   }finally{Marshal.FreeHGlobal(modes);Marshal.FreeHGlobal(path);}
  }
  static XElement OtherDisplay(XElement original,int rotation){
   var row=new XElement(original.Element("monitor"));
   row.SetAttributeValue("target",false);
   row.SetAttributeValue("identity",@"DISPLAY\ABCFAKE\other|"+new string('C',64));
   row.SetAttributeValue("route",new string('C',64));
   row.SetAttributeValue("gdi","DISPLAY2");
   row.SetAttributeValue("rotation",rotation);
   row.SetAttributeValue("x",-1440);row.SetAttributeValue("y",-860);
   row.SetAttributeValue("width",1440);row.SetAttributeValue("height",2560);
   row.SetAttributeValue("color","SDR · 60 Hz");
   row.Element("mode").ReplaceWith(Tests.FixtureMode(-1440,-860,2560,1440).Xml());
   return row;
  }
  static void Modes(Action<bool,string> check,XElement full,XElement scaled){
   var config=ProofConfiguration.Read(full);
   check(config.Fingerprint=="F85BFE1D39F9DB9C6FC542593A2AE31F8BDBEE30CCCE4A2D9CD24F10AAA71C7A",
    "Exact v2 fingerprint for the reference 3440 desktop");
   check(ProofConfiguration.Read(scaled)!=null&&!DisplaySampling.Same(config,scaled),
    "A consistent 2560 desktop scaled to 3440 is a distinct valid layout");
   foreach(int rotation in new[]{2,4}){
    var multi=new XElement(full);
    multi.Add(OtherDisplay(full,rotation));
    check(ProofConfiguration.Read(multi).MonitorCount==2,"Mixed portrait with negative origin and landscape "+rotation);
    multi.Elements("monitor").Last().SetAttributeValue("rotation",1);
    check(ProofConfiguration.Read(multi)==null,"Swapped dimensions need an actual quarter turn "+rotation);
   }
   var flipped=new XElement(full);
   flipped.Element("monitor").SetAttributeValue("rotation",3);
   check(ProofConfiguration.Read(flipped)!=null&&!DisplaySampling.Same(config,flipped),"180 degrees retains dimensions but not authorization");
   foreach(var key in new[]{"sourceWidth","sourceHeight","sourceX","sourceY","signalWidth","signalHeight","colorState"}){
    var broken=new XElement(full);
    broken.Element("monitor").Element("mode").SetAttributeValue(key,null);
    check(!Worker.MatchesSleepConfiguration(broken,config.Target,config.Fingerprint),"Incomplete "+key+" fails the worker gate");
   }
   var offset=new XElement(full);
   offset.Element("monitor").Element("mode").SetAttributeValue("sourceX",-1);
   check(DisplayModes.Describe(offset).Contains("gdi-source-position")&&ProofConfiguration.Read(offset)==null,"Reject stale QDC origin");
   var unknown=new XElement(full);
   unknown.Element("monitor").Element("mode").SetAttributeValue("colorState","unknown");
   check(!DisplaySampling.Same(config,unknown),"Unavailable color cannot reuse cached SDR");
   var hdr=new XElement(full);
   hdr.Element("monitor").SetAttributeValue("color","HDR / Advanced Color 有効 · 279.96 Hz");
   hdr.Element("monitor").Element("mode").SetAttributeValue("colorState","advanced");
   check(ProofConfiguration.Read(hdr)!=null&&!Worker.MatchesSleepConfiguration(hdr,config.Target,config.Fingerprint),
    "HDR transition invalidates the SDR proof");
   var otherRate=new XElement(full);
   otherRate.Element("monitor").SetAttributeValue("color","SDR · 279.97 Hz");
   otherRate.Element("monitor").Element("mode").SetAttributeValue("refreshN",279970);
   check(!DisplaySampling.Same(config,otherRate),"No extra tolerance for a change of rounded Hz");
   var monitor=new Monitor{Id=@"DISPLAY\DELFAKE\fixture",Hash=new string('B',64),Model="AW3426DW",Serial="",
    Gdi="DISPLAY1",Color="SDR",X=0,Y=0,Width=3440,Height=1440,ModeError=null};
   monitor.Route=new DisplayRoute(monitor.Gdi,monitor.Id,"adapter",10,0,1,1,Tests.FixtureMode(0,0,3440,1440));
   foreach(string change in new[]{"none","HDR","unknown","device","handle","route","incomplete","duplicate"}){
    var modes=Tests.FixtureMode(0,0,3440,1440);
    if(change=="HDR"||change=="unknown")modes.ColorState=change=="HDR"?"advanced":"unknown";
    var fresh=new Monitor{Id=monitor.Id,Hash=change=="device"?new string('C',64):monitor.Hash,
     Model=monitor.Model,Serial="",Gdi=monitor.Gdi,Color=modes.ColorLabel,Width=3440,Height=1440,
     H=change=="handle"?new IntPtr(123):monitor.H};
    fresh.Route=new DisplayRoute(fresh.Gdi,fresh.Id,"adapter",10,change=="route"?1:0,1,1,modes);
    var list=new System.Collections.Generic.List<Monitor>{fresh};
    if(change=="duplicate")list.Add(fresh);
    int writes=0;
    bool rejected=false;
    try{Worker.SendBrightness(monitor,list,change!="incomplete",()=>writes++);}
    catch(DdcException){rejected=true;}
    check(change=="none"?writes==1&&!rejected:writes==0&&rejected,"Post-VCP brightness guard: "+change);
   }
   monitor.ModeError="dpi-context";
   var dpi=Worker.MonitorSnapshot(new System.Collections.Generic.List<Monitor>{monitor},true);
   check((string)dpi.Attribute("issue")=="dpi-context"&&ProofConfiguration.Read(dpi)==null,"Reject virtualized GDI coordinates");
  }

  static void Sampling(Action<bool,string> check,XElement full,XElement scaled){
   var mixed=new XElement(full);
   mixed.Element("monitor").Element("mode").SetAttributeValue("sourceWidth",2560);
   var reverse=new XElement(scaled);
   reverse.Element("monitor").Element("mode").SetAttributeValue("sourceWidth",3440);
   foreach(var bad in new[]{mixed,reverse}){
    var prior=ProofConfiguration.Read(bad==mixed?full:scaled);
    check(!Worker.MatchesSleepConfiguration(bad,prior.Target,prior.Fingerprint),"Mixed frames cannot authorize the GDI layout");
    string reason=DisplayModes.Describe(bad);
    check(reason.Contains("GDI=")&&reason.Contains("QDC=")&&!reason.Contains("fixture"),"Mixed frame logs contain geometry only");
   }
   int scans=0,waits=0;
   bool current=true;
   Func<XElement[],ProofConfiguration,bool,XElement> run=(frames,prior,slow)=>{
    scans=waits=0;
    return DisplaySampling.Stable(null,prior,()=>Task.FromResult(frames[scans++]),
     ms=>{if(ms!=250)throw new Exception("Unexpected sampling interval");waits++;return Task.FromResult(0);},
     ()=>current,_=>{},slow).GetAwaiter().GetResult();
   };
   var baseline=ProofConfiguration.Read(full);
   check(run(new[]{full},baseline,false)==full&&scans==1&&waits==0,"An unchanged stable generation needs one scan");
   check(run(new[]{mixed,reverse,full,full},null,false)==full&&waits==3,"Both transition directions followed by a restored pair");
   check(run(new[]{scaled,full,full},baseline,false)==full&&scans==3,"Change without notification needs a second matching sample");
   check(run(new[]{full,scaled,full,scaled},null,false)==null&&scans==4,"Bound oscillating scans");
   check(run(new[]{full,mixed,full,scaled},null,false)==null,"An invalid observation breaks the streak");
   check(run(new[]{scaled,scaled},null,false)==scaled&&waits==1,"Stable mismatch is distinct from incomplete");
   check(run(new[]{mixed},null,true)==null&&scans==1&&waits==0,"A persistent failure returns to backoff");
   check(run(new[]{full,full},null,true)==full&&waits==1,"Recovery on a slow retry still requires a stable pair");
   var status=new XElement(full);
   status.Add(new XElement("power",new XAttribute("ok",true)));
   check(DisplaySampling.Stable(status,null,()=>Task.FromResult(full),_=>Task.FromResult(0),()=>true,_=>{})
    .GetAwaiter().GetResult()==status,"A confirmed external wake reuses the same-generation power read");
   check(DisplaySampling.Stable(null,null,()=>Task.FromResult(full),_=>{current=false;return Task.FromResult(0);},
    ()=>current,_=>{}).GetAwaiter().GetResult()==null,"A new event during the delay cancels the old generation");
   var retry=new DetectionRetry();
   retry.ScheduleNotification(TimeSpan.Zero);
   retry.ScheduleNotification(TimeSpan.FromSeconds(2));
   check(!retry.Take(TimeSpan.FromSeconds(3),true)&&retry.Take(TimeSpan.FromMilliseconds(4500),true)&&
    !retry.Take(TimeSpan.FromSeconds(5),true),"Duplicate notification restarts quiet period once");
  }

  static void Details(Action<bool,string> check,XElement full,XElement scaled){
   var now=new DateTimeOffset(2026,12,12,6,0,0,TimeSpan.Zero);
   var proofs=new ProofProfiles();
   var config=ProofConfiguration.Read(full);
   proofs.Confirm(config,now,"Desktop");
   var profile=proofs.Match(config);
   var settings=new XElement("settings",new XAttribute("nap",true));
   proofs.Write(settings);
   string previous=settings.ToString();
   string path=Path.Combine(Path.GetTempPath(),"AlienNap-display-"+Guid.NewGuid().ToString("N")+".xml");
   try{
    var archive=new DisplayArchive(path);
    archive.Load(proofs);
    check(archive.Get(profile)==null&&profile.Matches(config),"Missing diagnostic file does not invalidate a v2 proof");
    archive.Remember(profile,scaled,false,now);
    check(archive.Get(profile)==null&&!File.Exists(path),"Never infer the old layout from a different fingerprint");
    archive.Remember(profile,full,false,now.AddMinutes(1));
    var loaded=new DisplayArchive(path);
    loaded.Load(proofs);
    var original=loaded.Get(profile);
    check(original!=null&&!original.FromTest&&original.Captured==now.AddMinutes(1),"Persist exact-match backfill with timestamp and origin");
    string xml=File.ReadAllText(path);
    check(!xml.Contains("fixture")&&!xml.Contains("DISPLAY")&&!xml.Contains(new string('B',64))&&!xml.Contains("Desktop"),
     "No identity, raw EDID key or profile name in sidecar");
    loaded.Remember(profile,full,false,now.AddMinutes(2));
    check(File.ReadAllText(path)==xml,"No repeated backfill");
    loaded.Remember(profile,full,true,now.AddMinutes(3));
    loaded.Load(proofs);
    check(loaded.Get(profile).FromTest&&loaded.Get(profile).Captured==now.AddMinutes(3),"Safety test supersedes backfill");
    var saved=loaded.Get(profile);
    loaded.Remember(profile,full,false,now.AddMinutes(4));
    check(loaded.Get(profile)==saved,"A later exact match cannot overwrite measured history");
    bool incompatible,migrate;
    var rollback=ProofProfiles.Load(settings,out incompatible,out migrate);
    rollback.Write(settings);
    check(settings.ToString()==previous&&!incompatible&&!migrate&&rollback.Match(config)!=null,
     "Round-trip v2 settings without new fields or verification changes");
    var current=DisplayDetails.Capture(scaled,null,now,false);
    check(DisplayComparison.Summary(saved,current)=="desktop,scaling,source","Scaled desktop change leaves output signal unchanged");
    var diagnostic=new XElement(full);
    var mode=diagnostic.Element("monitor").Element("mode");
    mode.SetAttributeValue("refreshN",279961);
    mode.SetAttributeValue("signalWidth",3840);
    mode.SetAttributeValue("syncD",0);
    var info=DisplayDetails.Capture(diagnostic,null,now,false);
    var delta=DisplayComparison.Compare(saved,info).Where(l=>l.Changed).ToArray();
    check(delta.Length==3&&delta.All(l=>l.Diagnostic)&&DisplaySampling.Same(config,diagnostic),
     "Signal, raw path Hz and vSync stay diagnostic only");
    check(new ProofProfiles().Match(ProofConfiguration.Read(diagnostic))==null,
     "Metadata cannot replace a missing safety proof");
    var moved=new XElement(full);
    var row=moved.Element("monitor");
    row.SetAttributeValue("route",new string('A',63)+"F");
    row.SetAttributeValue("x",-2);row.Element("mode").SetAttributeValue("sourceX",-2);
    row.SetAttributeValue("rotation",3);
    row.SetAttributeValue("color","HDR / Advanced Color 有効 · 279.96 Hz");
    row.Element("mode").SetAttributeValue("colorState","advanced");
    var other=DisplayDetails.Capture(moved,null,now,false);
    check(DisplayComparison.Summary(saved,other)=="position,color,rotation,route"&&!DisplaySampling.Same(config,moved),
     "Compare full route even with an identical displayed prefix, position, HDR and rotation");
    var multi=new XElement(full);
    multi.Add(OtherDisplay(full,2));
    var pair=DisplayDetails.Capture(multi,null,now,false);
    check(DisplayComparison.Summary(saved,pair)=="count,added"&&DisplayComparison.Summary(pair,saved)=="count,removed",
     "Distinguish connection from removal without fabricated field changes");
    check(DisplayComparison.Summary(null,pair)=="details-unavailable"&&!DisplayComparison.Compare(saved,null).Any(l=>l.Changed),
     "Missing data never appears as a disconnected monitor");
    foreach(var language in new[]{"ja","en"}){
     UiLanguage.Select(language);
     check(Enum.GetValues(typeof(DisplayState)).Cast<DisplayState>().Select(DisplayComparison.State).Distinct().Count()==7,
      "All display states distinct in "+language);
     check(DisplayComparison.Compare(saved,info).Single(l=>l.Key=="vsync").After==(language=="ja"?"取得不能":"Unavailable"),
      "Handle zero denominator in "+language);
    }
    UiLanguage.Select("ja");
    var corrupt=XElement.Load(path);
    corrupt.Descendants("screen").First().SetAttributeValue("width",2560);
    corrupt.Save(path);
    loaded.Load(proofs);
    check(loaded.Get(profile)==null&&proofs.Match(config)==profile&&proofs.Match(ProofConfiguration.Read(scaled))==null,
     "Damaged metadata cannot change authorization either way");
    File.WriteAllText(path,"<displayDetails version=\"1\"><record");
    check(!loaded.Load(proofs)&&loaded.Get(profile)==null&&proofs.Match(config)==profile,"Truncated details are non-authoritative");
    File.WriteAllText(path,"<!DOCTYPE displayDetails><displayDetails version=\"1\" />");
    check(!loaded.Load(proofs),"Disallow DTDs even in optional diagnostic files");
    loaded.Remember(profile,full,true,now);
    proofs.Confirm(config,now.AddMinutes(5),"");
    check(loaded.Get(proofs.Match(config))==null&&loaded.Prune(proofs),"Do not attach metadata from a different safety check");
    loaded.Load(proofs);
    check(loaded.Get(proofs.Match(config))==null,"Pruning persists without deleting a proof");
   }finally{UiLanguage.Select("ja");File.Delete(path);File.Delete(path+".tmp");}
  }

  internal static void Run(Action<bool,string> check){
   var full=Tests.SampleDisplay(3440,3440);
   var scaled=Tests.SampleDisplay(2560,3440);
   ModeTable(check);
   Modes(check,full,scaled);
   Sampling(check,full,scaled);
   Details(check,full,scaled);
   Panel.DisplayGenerationTests(check,full,scaled);
  }
 }

 sealed partial class Panel {
  internal static void DisplayGenerationTests(Action<bool,string> check,XElement full,XElement scaled){
   var proof=ProofConfiguration.Read(full);
   foreach(string stage in new[]{"scan","status","session","suspend","queued","changed"}){
    var panel=new Panel(false,true){identity="old",inventory="old",pendingBrightness=15};
    string label=panel.connection.Text;
    double brightness=panel.slider.Value;
    panel.proofs.Confirm(proof,DateTimeOffset.UtcNow,"");
    int reads=0;
    Func<string,string,Task<XElement>> read=(op,id)=>{
     if(op=="scan"){
      if(stage=="scan")panel.InvalidateDisplay();
      return Task.FromResult(full);
     }
     reads++;
     if(stage=="status")panel.InvalidateDisplay();
     if(stage=="session")panel.sessionVersion++;
     if(stage=="suspend")panel.ApplyPowerSignal(true,TimeSpan.Zero,false);
     if(stage=="queued")panel.environmentChanges.Receive(()=>{},()=>{});
     return Task.FromResult(stage=="changed"?scaled:full);
    };
    var result=panel.RefreshCore(false,false,null,null,read,_=>Task.FromResult(0)).GetAwaiter().GetResult();
    check(result==(stage=="changed"?ControlResult.Failed:ControlResult.Rejected)&&reads==(stage=="scan"?0:1)&&
     panel.identity=="old"&&panel.inventory=="old"&&panel.slider.Value==brightness&&
     (stage=="changed"?panel.displayState==DisplayState.Unavailable:panel.connection.Text==label)&&
     !panel.verified&&!panel.slider.IsEnabled&&!panel.test.IsEnabled&&panel.pendingBrightness==null&&
     panel.currentDetails==null&&panel.observedConfiguration==null&&!panel.busy,
     "Refresh discards stale or contradictory data before updating controls: "+stage);
   }
   var live=new Panel(false,true){identity=proof.Target,waitingForExpectedTopology=true};
   live.proofs.Confirm(proof,DateTimeOffset.UtcNow,"");
   int statusCount=0,scanCount=0;
   var frame=scaled;
   Func<string,string,Task<XElement>> sample=(op,target)=>{
    if(op=="scan"){scanCount++;return Task.FromResult(frame);}
    statusCount++;
    var result=new XElement(frame);
    result.Add(new XElement("power",new XAttribute("ok",true),new XAttribute("current",1)),
     new XElement("brightness",new XAttribute("ok",true),new XAttribute("current",30),new XAttribute("max",100)));
    return Task.FromResult(result);
   };
   Func<ControlResult> refresh=()=>live.RefreshCore(true,false,null,null,sample,_=>Task.FromResult(0)).GetAwaiter().GetResult();
   check(refresh()==ControlResult.Rejected&&scanCount==2&&statusCount==0&&!live.verified,
    "Rechecking a known mismatch uses no DDC reads");
   frame=full;
   live.InvalidateDisplay();
   check(refresh()==ControlResult.Completed&&scanCount==4&&statusCount==1&&live.slider.Value==30,
    "Restore through the production scan / status sequence using a single power and brightness read");
   check(live.displayState==DisplayState.Paused?!live.verified:live.verified&&live.displayState==DisplayState.Ready&&
    live.proofTopology==proof.Fingerprint&&live.archive.Get(live.proofs.Match(proof))!=null,
    "Only an available session can resume a v2 proof after a successful DDC result");
   live.suspended=true;
   check(refresh()==ControlResult.Rejected&&scanCount==4&&statusCount==1,"No detection while suspended");
   live.suspended=false;
   live.sessionState.OnSwitch(Microsoft.Win32.SessionSwitchReason.SessionLock);
   check(refresh()==ControlResult.Rejected&&scanCount==4&&statusCount==1,"No detection while locked");
   var p=new Panel(false,true){sleeping=true,owned=true,sleepIdentity=proof.Target,verified=true};
   p.ObserveSaver(SaverState.Unknown,TimeSpan.Zero);
   p.InvalidateDisplay();
   p.QueueRequiredWake(SaverState.Unknown);
   check(!p.verified&&p.holdUntilSaverStops&&p.recovery.Pending&&p.recovery.Target==proof.Target,
    "Changing generation cannot cancel unknown-saver recovery or release its hold");
   p.recovery.Clear();
   p.ApplyPowerSignal(true,TimeSpan.Zero,false);
   p.ApplyPowerSignal(false,TimeSpan.FromSeconds(15),true);
   p.InvalidateDisplay();
   p.QueueRequiredWake(SaverState.Running);
   check(p.recovery.Pending&&p.holdUntilSaverStops&&p.recovery.Target==proof.Target,
    "Wake reservation survives display invalidation after PC resume");
   var explicitWake=new Panel(false,true);
   explicitWake.QueueWake(false,true);
   var incomplete=new XElement(full);
   incomplete.SetAttributeValue("pathsComplete",false);
   incomplete.Element("monitor").Element("mode").Remove();
   check(explicitWake.RequestDetectedWake(incomplete)&&explicitWake.recovery.Target==proof.Target&&
    !explicitWake.verified&&!explicitWake.wakeAfterDetection,"Explicit recovery stays independent of Off validation");
   incomplete.Add(new XElement(incomplete.Element("monitor")));
   explicitWake.recovery.Clear();
   explicitWake.QueueWake(false,true);
   check(!explicitWake.RequestDetectedWake(incomplete),"Ambiguous targets cannot route a new explicit wake");
   var delayed=new Panel(false,true){topologySettlesAt=TimeSpan.FromHours(1)};
   check(delayed.Wake().Result==ControlResult.Rejected&&!delayed.wakeAfterDetection&&!delayed.RequestDetectedWake(full),
    "Rejected Wake must not run on a later scan");
   delayed.QueueWake(false,true);
   delayed.ExpireDetectionWake(delayed.detectionWakeUntil);
   check(!delayed.RequestDetectedWake(full)&&!delayed.recovery.Pending,"Expired detection Wake cannot fire");
   delayed.detectingTarget=proof.Target+"different";
   delayed.QueueWake(false,true);
   check(!delayed.RequestDetectedWake(full)&&!delayed.wakeAfterDetection,"A changed device cannot inherit an in-flight Wake");
  }
 }
}
