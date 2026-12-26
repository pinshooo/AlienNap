using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AlienNap {
static class Store {
 public static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AlienNap");
 public static readonly string Exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
 public static readonly string Version=FileVersionInfo.GetVersionInfo(Exe).ProductVersion??UiLanguage.Text("不明");
 static readonly object sync=new object();
 static readonly System.Collections.Generic.HashSet<string> prunedLogs=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
 static readonly Lazy<string> residentLogMutex=new Lazy<string>(()=>DataMutex("Log",Dir));
 internal const int MaxLogBytes=1024*1024;
 internal const int MaxLogArchives=3;
 internal const int MaxLogEntryChars=512;
 static readonly UTF8Encoding Utf8NoBom=new UTF8Encoding(false);
 static readonly System.Text.RegularExpressions.Regex controlChars=new System.Text.RegularExpressions.Regex(@"[\x00-\x1F\x7F]+");
 static readonly System.Text.RegularExpressions.Regex deviceToken=new System.Text.RegularExpressions.Regex(@"(?i)(?:\\\\\?\\)?DISPLAY[\\#][^\s|;,""'<>]+(?:\|[a-f0-9]{64})?");
 static readonly System.Text.RegularExpressions.Regex sidToken=new System.Text.RegularExpressions.Regex(@"(?i)\bS-1-\d+(?:-\d+)+\b");
 static readonly System.Text.RegularExpressions.Regex emailToken=new System.Text.RegularExpressions.Regex(@"(?i)\b[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}\b");
 static readonly System.Text.RegularExpressions.Regex hashToken=new System.Text.RegularExpressions.Regex(@"(?i)\b[a-f0-9]{64}\b");
 static readonly System.Text.RegularExpressions.Regex pathToken=new System.Text.RegularExpressions.Regex(@"(?i)(?:[a-z]:[\\/]|\\\\)[^\r\n""'<>|]+");
 internal static string SanitizeLog(string text){
  if(string.IsNullOrEmpty(text))return "";
  string clean=controlChars.Replace(text," ");
  clean=deviceToken.Replace(clean,"[device]");
  clean=sidToken.Replace(clean,"[sid]");
  clean=emailToken.Replace(clean,"[email]");
  clean=pathToken.Replace(clean,"[path]");
  clean=hashToken.Replace(clean,"[hash]").Trim();
  if(clean.Length>MaxLogEntryChars)clean=clean.Substring(0,MaxLogEntryChars-1)+"…";
  return clean;
 }
 internal static string FormatException(Exception error){
  if(error==null)return "";
  var ddc=error as DdcException;
  if(ddc!=null)return "DdcException: ["+ddc.Failure+"]";
  var win32=error as System.ComponentModel.Win32Exception;
  string name=error.GetType().Name+(win32!=null?" ("+win32.NativeErrorCode+")":"");
  return name;
 }
 static string NextArchivePath(string directory){
  string stamp=DateTime.Now.ToString("yyyyMMddHHmmssfff");
  string candidate=Path.Combine(directory,"app-"+stamp+".log");
  for(int i=1;File.Exists(candidate)&&i<1000;i++)candidate=Path.Combine(directory,"app-"+stamp+"-"+i+".log");
  return candidate;
 }
 static byte[] BuildLogEntry(string text,int maxBytes){
  string prefix=DateTime.Now.ToString("o")+" ";
  string body=SanitizeLog(text);
  string nl=Environment.NewLine;
  byte[] bytes=Utf8NoBom.GetBytes(prefix+body+nl);
  if(bytes.Length<=maxBytes)return bytes;
  int budget=maxBytes-Utf8NoBom.GetByteCount(prefix+nl);
  if(budget<=0)return new byte[0];
  int length=Math.Min(body.Length,budget);
  while(length>0&&Utf8NoBom.GetByteCount(body.Substring(0,length))>budget)length--;
  return Utf8NoBom.GetBytes(prefix+body.Substring(0,length)+nl);
 }
 static string DataMutex(string kind,string path){
  using(var sha=System.Security.Cryptography.SHA256.Create())
   return "Global\\AlienNap."+kind+"."+LocalBoundary.User().Value+"."+Convert.ToBase64String(
    sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()))).Replace('/','_');
 }
 static void TrimLegacyLog(string path,int maxBytes){
  byte[] tail;
  using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   if(stream.Length<=maxBytes)return;
   stream.Seek(-maxBytes,SeekOrigin.End);
   using(var reader=new BinaryReader(stream))tail=reader.ReadBytes(maxBytes);
  }
  int firstLine=Array.IndexOf(tail,(byte)'\n')+1;
  if(firstLine==0)firstLine=tail.Length;
  string temporary=path+".trim.tmp";
  using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None))
   stream.Write(tail,firstLine,tail.Length-firstLine);
  File.Replace(temporary,path,null);
 }
 internal static void WriteLog(string directory,string text,int maxBytes=MaxLogBytes,int maxArchives=MaxLogArchives,string mutexName=null){
  if(maxBytes<=0)return;
  try{
   byte[] payload=BuildLogEntry(text,maxBytes);
   if(payload.Length==0)return;
   lock(sync){
    using(var mutex=new Mutex(false,mutexName??DataMutex("Log",directory))){
     if(!LocalBoundary.Acquire(mutex,250))return;
     try{
      Directory.CreateDirectory(directory);
      var p=Path.Combine(directory,"app.log");
      long existing=File.Exists(p)?new FileInfo(p).Length:0;
      bool rotated=existing>0&&existing+payload.Length>maxBytes;
      if(rotated){
       if(existing>maxBytes)TrimLegacyLog(p,maxBytes);
       File.Move(p,NextArchivePath(directory));
      }
      if(rotated||!prunedLogs.Contains(directory)){
       var archives=Directory.GetFiles(directory,"app-*.log").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray();
       int keep=Math.Min(archives.Length,Math.Max(0,maxArchives));
       for(int i=0;i<archives.Length;i++){
        if(i<keep)TrimLegacyLog(archives[i],maxBytes);
        else File.Delete(archives[i]);
       }
       prunedLogs.Add(directory);
      }
      using(var stream=new FileStream(p,FileMode.Append,FileAccess.Write,FileShare.Read))
       stream.Write(payload,0,payload.Length);
     }finally{mutex.ReleaseMutex();}
    }
   }
  }catch{}
 }
 public static void Log(string text){
  try{WriteLog(Dir,text,mutexName:residentLogMutex.Value);}catch{}
 }
 public static void Save(XElement x,bool durable){SaveSettings(Path.Combine(Dir,"settings.xml"),x,durable);}
 internal static void SaveSettings(string path,XElement settings,bool durable=false){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string temporary=path+".tmp";
  using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None)){
   settings.Save(stream);
   if(durable)stream.Flush(true);
  }
  if(File.Exists(path))File.Replace(temporary,path,null);
  else File.Move(temporary,path);
 }
 public static XElement Load(out Exception error){return LoadSettings(Path.Combine(Dir,"settings.xml"),out error);}
 internal static XElement LoadSettings(string path,out Exception error){
  error=null;
  try{
   XElement settings;
   using(var reader=System.Xml.XmlReader.Create(path,new System.Xml.XmlReaderSettings{
    DtdProcessing=System.Xml.DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=131072}))
    settings=XElement.Load(reader);
   if(settings.Name!="settings")throw new IOException(UiLanguage.Text("settings.xml のルート要素が不正です。"));
   foreach(string name in new[]{"nap","light","notifications"}){
    var value=settings.Attribute(name);
    if(value!=null)System.Xml.XmlConvert.ToBoolean(value.Value);
   }
   return settings;
  }catch(FileNotFoundException){}
   catch(DirectoryNotFoundException){}
   catch(Exception e){error=e;}
  return new XElement("settings");
 }
 public static readonly string PendingPath=Path.Combine(Dir,"wake-pending.txt");
 public static void Pending(string identity,string requestId){
  WritePending(PendingPath,identity,requestId);
 }
 internal static string ReadPending(string path){
  string requestId;
  return ReadPending(path,out requestId);
 }
 internal static bool ValidRequestId(string id){
  return id!=null&&id.Length==32&&id.All(Uri.IsHexDigit);
 }
 internal static string ReadPending(string path,out string requestId){
  requestId=null;
  try{
   string record=File.ReadAllText(path);
   int sep=record.IndexOf('\n');
   if(sep<0)return record; // beta.1 stored only the identity.
   string identity=record.Substring(0,sep);
   string id=record.Substring(sep+1);
   if(!Worker.ValidIdentity(identity)||!ValidRequestId(id))return "";
   requestId=id;
   return identity;
  }
  catch(FileNotFoundException){return null;}
  catch(DirectoryNotFoundException){return null;}
 }
 internal static bool MatchesPending(string path,string identity,string requestId){
  string currentId;
  return ReadPending(path,out currentId)==identity&&currentId==requestId;
 }
 internal static void WithPendingLock(string path,Action action){
  using(var mutex=new Mutex(false,DataMutex("Pending",path))){
   if(!LocalBoundary.Acquire(mutex,250))throw new IOException("Pending wake record is busy.");
   try{action();}
   finally{mutex.ReleaseMutex();}
  }
 }
 internal static void WritePending(string path,string identity,string requestId=null){
  if(!Worker.ValidIdentity(identity))throw new ArgumentException(UiLanguage.Text("消灯するモニターの識別子が無効です。"));
  if(requestId!=null&&!ValidRequestId(requestId))throw new ArgumentException("Invalid sleep request ID.");
  WithPendingLock(path,()=>WritePendingFile(path,identity+(requestId==null?"":"\n"+requestId)));
 }
 static void WritePendingFile(string path,string record){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string temporary=path+".tmp";
  byte[] bytes=Encoding.UTF8.GetBytes(record);
  using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None)){
   stream.Write(bytes,0,bytes.Length);
   stream.Flush(true);
  }
  if(File.Exists(path))File.Replace(temporary,path,null);
  else File.Move(temporary,path);
 }
 public static void ClearPending(string identity,string requestId){
  WithPendingLock(PendingPath,()=>{
   string currentId;
   string current=ReadPending(PendingPath,out currentId);
   if(current==null)return;
   if(current!=identity||currentId!=requestId)throw new IOException("Pending wake record changed.");
   DeletePending(PendingPath);
  });
 }
 internal static void DeletePending(string path){
  try{File.Delete(path);}
  catch(DirectoryNotFoundException){}
 }
}
sealed class SessionSleepInterruptedException:IOException {
 public SessionSleepInterruptedException():base(UiLanguage.Text("Windowsのセッション終了により消灯が中断されました。")){}
}
static class Client {
 static readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
 static volatile bool sessionEnding;
 public static async Task<XElement> Call(string command,string identity="",int value=0,int timeout=12000,int deadline=0,string requestId=null,string proof=null){
  return await SerializedCall(command,()=>Run(command,identity,value,timeout,deadline:deadline,requestId:requestId,proof:proof)).ConfigureAwait(false);
 }
 internal static async Task<XElement> SerializedCall(string command,Func<XElement> run){
  await gate.WaitAsync().ConfigureAwait(false);
  try{
   return await Task.Run(()=>{
    if(command=="sleep"&&sessionEnding)throw new SessionSleepInterruptedException();
    return run();
   }).ConfigureAwait(false);
  }finally{gate.Release();}
 }
 public static void SetSessionEnding(bool ending){sessionEnding=ending;}
 public static void WakeBeforeSessionEnd(string identity,int budget,string requestId){
  if(!Worker.ValidIdentity(identity))return;
  WakeBeforeSessionEnd(budget,remaining=>Run(requestId==null?"wake-legacy":"wake",identity,0,remaining,false,requestId:requestId),e=>Store.Log(UiLanguage.Text("セッション終了時の復帰: ")+Store.FormatException(e)));
 }
 internal static void WakeBeforeSessionEnd(int budget,Action<int> run,Action<Exception> report){
  var elapsed=Stopwatch.StartNew();
  // The UI callback has its own deadline even if process creation or the driver stalls.
  var attempt=Task.Run(()=>{
   if(!gate.Wait(budget))return;
   try{
    int remaining=budget-(int)elapsed.ElapsedMilliseconds;
    if(sessionEnding&&remaining>0)run(remaining);
   }catch(Exception error){
    report(error);
   }finally{gate.Release();}
  });
  attempt.Wait(budget);
 }
 internal static string WorkerPayload(string command,string identity,int value,int deadline,string requestId,string proof){
  if(command.Contains("\n")||(identity!=null&&identity.Contains("\n")))throw new ArgumentException("Invalid worker field.");
  if(requestId!=null&&!Store.ValidRequestId(requestId))throw new ArgumentException("Invalid request ID.");
  if(proof!=null&&(command!="sleep"||!ProofConfiguration.IsFingerprint(proof)))throw new ArgumentException("Invalid proof.");
  string payload=command+"\n"+identity+"\n"+value+"\n"+deadline+"\n"+UiLanguage.Selection;
  if(requestId!=null)payload+="\n"+requestId;
  if(proof!=null)payload+="\n"+proof;
  if(!Entry.ValidWorkerFields(payload.Split('\n')))throw new ArgumentException("Invalid worker request.");
  return payload;
 }
 public static XElement Run(string command,string identity,int value,int timeout,bool waitAfterKill=true,int deadline=0,string requestId=null,string proof=null){
  if(OperationDeadline.Expired(deadline))throw new IOException("Control request expired.");
   if(command=="sleep"&&SleepCancellation.IsCanceled(requestId))throw new DdcException(DdcFailure.Canceled,UiLanguage.Text("消灯要求が取り消されました。"));
  var elapsed=Stopwatch.StartNew();
  string payload=WorkerPayload(command,identity,value,deadline,requestId,proof);
  using(var p=ChildRequest.Start("worker",payload,true,Math.Min(1500,Math.Max(1,timeout/2)))){
   var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(Math.Max(0,timeout-(int)elapsed.ElapsedMilliseconds))){
    try{p.Kill();if(waitAfterKill)p.WaitForExit(1000);}catch{}
    throw new DdcException(DdcFailure.Communication,UiLanguage.Text("DDC通信がタイムアウトしました。"));
   }
   string raw=output.GetAwaiter().GetResult();
   XElement xml;
   try{xml=XElement.Parse(raw);}
   catch(System.Xml.XmlException){
    error.GetAwaiter().GetResult();
    throw new DdcException(DdcFailure.Communication,UiLanguage.Text("DDCワーカーの応答が不正です。終了コード: ")+p.ExitCode);
   }
   if(p.ExitCode!=0||xml.Name=="error"){
    DdcFailure failure;
    if(!Enum.TryParse((string)xml.Attribute("kind"),out failure))failure=DdcFailure.Communication;
    throw new DdcException(failure,xml.Value);
   }
   return xml;
  }
 }
 public static int Rescue(string identity,string token){
  if(!Worker.ValidIdentity(identity))return 1;
  return TestGuardian.Run(token,8000,10000,1500,()=>{
   try{
    Run("recover",identity,0,6000,requestId:token);
    Store.Log("独立復帰監視: 電源Onを確認");
    return true;
   }catch(Exception e){Store.Log(UiLanguage.Text("独立復帰監視: ")+Store.FormatException(e));return false;}
  });
 }
 public static int WatchRescue(string identity,string token,uint parentPid){
  if(!Worker.ValidIdentity(identity))return 1;
  using(var parent=LocalBoundary.OpenProductWaitHandle(parentPid)){
   if(parent==null)return 1;
   return TestGuardian.RunWatch(token,parent,1500,1500,
    ()=>Store.MatchesPending(Store.PendingPath,identity,token),
    attempt=>{
     try{
      Run("recover",identity,attempt==0?1:0,6000,requestId:token);
      Store.Log("独立復帰監視: 電源Onを確認");
      return true;
     }catch(Exception e){Store.Log(UiLanguage.Text("独立復帰監視: ")+Store.FormatException(e));return false;}
    });
  }
 }
 public static string Topology(XElement xml,bool includeRoutes=true){
  string layout=string.Join(";",xml.Elements("monitor").Select(m=>
   (string)m.Attribute("identity")+":"+(string)m.Attribute("x")+","+(string)m.Attribute("y")+":"+
   (string)m.Attribute("width")+"x"+(string)m.Attribute("height")+":"+
   (includeRoutes?(string)m.Attribute("color")+":"+(string)m.Attribute("route")+":"+(string)m.Attribute("rotation")+":"+(string)m.Attribute("scaling"):
    LegacyTopologyColor((string)m.Attribute("color"))))
   .OrderBy(x=>x,StringComparer.Ordinal));
  return includeRoutes?(string)xml.Attribute("pathsComplete")+":"+layout:layout;
 }
 static string LegacyTopologyColor(string color){
  // The previous key used the refresh-rate label formatted in the Windows locale.
  const string suffix=" Hz";
  if(color==null||!color.EndsWith(suffix,StringComparison.Ordinal))return color;
  int separator=color.LastIndexOf(" · ",StringComparison.Ordinal);
  if(separator<0)return color;
  int start=separator+3;
  if(color.Length<start+suffix.Length)return color;
  double refresh;
  return double.TryParse(color.Substring(start,color.Length-start-suffix.Length),NumberStyles.Float,CultureInfo.InvariantCulture,out refresh)
   ?color.Substring(0,start)+refresh.ToString(CultureInfo.CurrentCulture)+suffix:color;
 }
}
sealed class TestGuardian:IDisposable {
 EventWaitHandle ready, completed, aborted;
 Process child;
 int exitWaiters;
 public int SleepDeadline { get; private set; }
 public bool WatchMode { get; private set; }
 public bool Disarmed { get; private set; }
 static string Name(string token,string suffix){return "Local\\AlienNap-Test-"+token+"-"+suffix;}

 public static TestGuardian Start(string identity,bool selftest=false,string token=null){
  token=token??Guid.NewGuid().ToString("N");
  if(!Store.ValidRequestId(token))throw new ArgumentException("Invalid request ID.");
  var guardian=new TestGuardian();
  try{
   guardian.ready=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"ready"));
   guardian.completed=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"completed"));
   guardian.aborted=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"aborted"));
   // A delayed sleep worker must not switch Off after this guardian can already have recovered.
   guardian.SleepDeadline=unchecked(Environment.TickCount+8000);
   if(guardian.SleepDeadline==0)guardian.SleepDeadline=-1;
   guardian.child=selftest?Process.Start(new ProcessStartInfo(Store.Exe,"--selftest guardian "+token+" "+identity){UseShellExecute=false,CreateNoWindow=true}):
    ChildRequest.Start("guardian",identity+"\n"+token+"\n"+UiLanguage.Selection,false);
   if(guardian.child==null)throw new IOException(UiLanguage.Text("独立復帰監視を起動できません。"));
   return guardian;
  }catch{guardian.Dispose();throw;}
 }

 public static TestGuardian StartWatch(string identity,string token){
  if(!Store.ValidRequestId(token))throw new ArgumentException("Invalid request ID.");
  var guardian=new TestGuardian{WatchMode=true};
  try{
   guardian.ready=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"ready"));
   guardian.completed=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"completed"));
   guardian.aborted=new EventWaitHandle(false,EventResetMode.ManualReset,Name(token,"aborted"));
   guardian.child=ChildRequest.Start("guardian",identity+"\n"+token+"\n"+UiLanguage.Selection+"\nwatch",false);
   if(guardian.child==null)throw new IOException(UiLanguage.Text("独立復帰監視を起動できません。"));
   return guardian;
  }catch{guardian.Dispose();throw;}
 }

 public bool HasExited { get { return child.HasExited; } }
 public bool WaitingForExit { get { return Volatile.Read(ref exitWaiters)!=0; } }
 public bool CanReap { get { return !WaitingForExit&&HasExited; } }
 internal int ChildId { get { return child.Id; } }
 public bool ProtectionLost { get { return WatchMode&&!Disarmed&&HasExited; } }
 public Task<bool> WaitUntilReady(int timeout){return Task.Run(()=>ready.WaitOne(timeout)&&!child.HasExited);}
 public void SleepFinished(){completed.Set();}
 public void AbortBeforeSleep(){Disarmed=true;aborted.Set();}
 public void Disarm(){Disarmed=true;try{aborted.Set();}catch(ObjectDisposedException){}}
 public Task<int?> WaitForExit(int timeout){
  // Claim the process before the worker starts, including when it is already exiting.
  Interlocked.Increment(ref exitWaiters);
  return Task.Run(()=>{
   try{return child.WaitForExit(timeout)?(int?)child.ExitCode:null;}
   finally{Interlocked.Decrement(ref exitWaiters);}
  });
 }

 internal static bool IsArmed(string token){
  if(!Store.ValidRequestId(token))return false;
  try{
   using(var life=Mutex.OpenExisting(Name(token,"life"),MutexRightsForHealth)){
    if(!LocalBoundary.Acquire(life,0))return true;
    life.ReleaseMutex();
    return false;
   }
  }catch(WaitHandleCannotBeOpenedException){return false;}
   catch(UnauthorizedAccessException){return false;}
 }
 const System.Security.AccessControl.MutexRights MutexRightsForHealth=
  System.Security.AccessControl.MutexRights.Synchronize|System.Security.AccessControl.MutexRights.Modify;

 internal static int Run(string token,int parentTimeout,int delay,int retryDelay,Func<bool> recover){
  if(!Store.ValidRequestId(token))return 1;
  try{
   using(var life=new Mutex(false,Name(token,"life")))
   using(var ready=EventWaitHandle.OpenExisting(Name(token,"ready")))
   using(var completed=EventWaitHandle.OpenExisting(Name(token,"completed")))
   using(var aborted=EventWaitHandle.OpenExisting(Name(token,"aborted"))){
    // Holding these handles before signalling readiness keeps rescue possible if the UI exits.
    if(!LocalBoundary.Acquire(life,0))return 1;
    try{
    ready.Set();
    if(WaitHandle.WaitAny(new[]{aborted,completed},parentTimeout)==0)return 2;
    Thread.Sleep(delay);
    for(int attempt=0;attempt<3;attempt++){
     if(recover())return 0;
     if(attempt<2)Thread.Sleep(retryDelay);
    }
    return 1;
    }finally{life.ReleaseMutex();}
   }
  }catch(WaitHandleCannotBeOpenedException){return 1;}
 }

 enum PendingCheck { Current, Stale, Unreadable }
 const int RecordBudgetMs=2000;
 static readonly int[] RecordRetryMs={200,400,800};

 static PendingCheck CheckPending(Func<bool> stillPending){
  try{return stillPending()?PendingCheck.Current:PendingCheck.Stale;}
  catch(IOException){return PendingCheck.Unreadable;}
  catch(UnauthorizedAccessException){return PendingCheck.Unreadable;}
  catch(System.Security.SecurityException){return PendingCheck.Unreadable;}
 }

 static int RecoverAfterExit(WaitHandle aborted,int retryDelay,Func<bool> stillPending,Func<int,bool> recover){
  // Share the read budget across all attempts, separate from the existing DDC timeouts.
  var readTime=new Stopwatch();
  int retries=0;
  for(int attempt=0;attempt<3;attempt++){
   readTime.Start();
   while(true){
    if(aborted.WaitOne(0))return 2;
    int remaining=(int)Math.Max(0,RecordBudgetMs-readTime.ElapsedMilliseconds);
    if(remaining==0)return 1;
    // Only the read runs in the background. A late result can never dispatch a wake.
    var read=Task.Run(()=>CheckPending(stillPending));
    int signal=WaitHandle.WaitAny(new[]{aborted,((IAsyncResult)read).AsyncWaitHandle},remaining);
    if(signal==0)return 2;
    if(signal==WaitHandle.WaitTimeout)return 1;
    PendingCheck result;
    using(read)result=read.GetAwaiter().GetResult();
    if(result==PendingCheck.Stale||aborted.WaitOne(0))return 2;
    remaining=(int)Math.Max(0,RecordBudgetMs-readTime.ElapsedMilliseconds);
    if(remaining==0)return 1;
    if(result==PendingCheck.Current)break;
    if(retries>=RecordRetryMs.Length)return 1;
    if(aborted.WaitOne(Math.Min(remaining,RecordRetryMs[retries++])))return 2;
   }
   readTime.Stop();
   if(aborted.WaitOne(0))return 2;
   if(recover(attempt))return 0;
   if(attempt<2&&aborted.WaitOne(retryDelay))return 2;
  }
  return 1;
 }

 internal static int RunWatch(string token,WaitHandle parentExited,int delay,int retryDelay,Func<bool> stillPending,Func<int,bool> recover){
  if(parentExited==null||stillPending==null||!Store.ValidRequestId(token))return 1;
  try{
   using(var life=new Mutex(false,Name(token,"life")))
   using(var ready=EventWaitHandle.OpenExisting(Name(token,"ready")))
   using(var completed=EventWaitHandle.OpenExisting(Name(token,"completed")))
   using(var aborted=EventWaitHandle.OpenExisting(Name(token,"aborted"))){
    if(!LocalBoundary.Acquire(life,0))return 1;
    try{
    ready.Set();
    // Wait with zero polling until disarmed on normal wake/cancel or parent process termination.
    if(WaitHandle.WaitAny(new WaitHandle[]{aborted,parentExited})==0)return 2;
    if(aborted.WaitOne(delay))return 2;
    return RecoverAfterExit(aborted,retryDelay,stillPending,recover);
    }finally{life.ReleaseMutex();}
   }
  }catch(WaitHandleCannotBeOpenedException){return 1;}
 }

 public void Dispose(){
  if(child!=null)child.Dispose();
  if(aborted!=null)aborted.Dispose();
  if(completed!=null)completed.Dispose();
  if(ready!=null)ready.Dispose();
 }
}
static class NapPolicy {
 public const string ProofPolicy="1";
 public static bool CompatibleProof(XElement settings){
  var policy=(string)settings.Attribute("napProofPolicy");
  return policy==null||policy==ProofPolicy;
 }
 public static bool ContainsTarget(string savedConnection,string identity){
  return savedConnection.Split(';').Contains(identity,StringComparer.Ordinal);
 }
 public static string ConnectionKey(XElement snapshot){
  return string.Join(";",snapshot.Elements("monitor").Select(m=>(string)m.Attribute("identity")).OrderBy(id=>id,StringComparer.Ordinal));
 }
 public static bool MatchesProof(string savedConnection,XElement snapshot){
  return !string.IsNullOrEmpty(savedConnection)&&string.Equals(savedConnection,ConnectionKey(snapshot),StringComparison.Ordinal);
 }
 public static bool ShouldSleep(bool known,bool running,bool enabled,bool verified,bool suspended,bool sleeping,bool testing,bool busy,double elapsed,int delay){return known&&running&&enabled&&verified&&!suspended&&!sleeping&&!testing&&!busy&&delay>=0&&delay<=86400&&elapsed>=delay;}
}
}
