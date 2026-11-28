using System;
using System.Diagnostics;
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
 static readonly System.Text.RegularExpressions.Regex deviceToken=new System.Text.RegularExpressions.Regex(@"(?i)DISPLAY\\[^\s|;]+(?:\|[a-f0-9]{64})?");
 static readonly System.Text.RegularExpressions.Regex pathToken=new System.Text.RegularExpressions.Regex(@"(?i)(?:[a-z]:\\|\\\\)[^\r\n""'<>|]+");
 internal static string SanitizeLog(string text){
  return pathToken.Replace(deviceToken.Replace(text,"[device]"),"[path]");
 }
 public static void Log(string text){try{lock(sync){Directory.CreateDirectory(Dir);var p=Path.Combine(Dir,"app.log");if(File.Exists(p)&&new FileInfo(p).Length>1024*1024)File.Move(p,Path.Combine(Dir,"app-"+DateTime.Now.ToString("yyyyMMddHHmmssfff")+".log"));foreach(var f in Directory.GetFiles(Dir,"app-*.log").OrderByDescending(x=>x).Skip(3))File.Delete(f);File.AppendAllText(p,DateTime.Now.ToString("o")+" "+SanitizeLog(text)+Environment.NewLine,Encoding.UTF8);}}catch{}}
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
 public static void Pending(string identity){
  WritePending(PendingPath,identity);
 }
 internal static string ReadPending(string path){
  try{return File.ReadAllText(path);}
  catch(FileNotFoundException){return null;}
  catch(DirectoryNotFoundException){return null;}
 }
 internal static void WritePending(string path,string identity){
  if(!Worker.ValidIdentity(identity))throw new ArgumentException(UiLanguage.Text("消灯するモニターの識別子が無効です。"));
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string temporary=path+".tmp";
  byte[] bytes=Encoding.UTF8.GetBytes(identity);
  using(var stream=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None)){
   stream.Write(bytes,0,bytes.Length);
   stream.Flush(true);
  }
  if(File.Exists(path))File.Replace(temporary,path,null);
  else File.Move(temporary,path);
 }
 public static void ClearPending(){DeletePending(PendingPath);}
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
  public static async Task<XElement> Call(string command,string identity="",int value=0,int timeout=12000,int deadline=0){
  return await SerializedCall(command,()=>Run(command,identity,value,timeout,deadline:deadline)).ConfigureAwait(false);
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
 public static void WakeBeforeSessionEnd(string identity,int budget){
  if(!Worker.ValidIdentity(identity))return;
  WakeBeforeSessionEnd(budget,remaining=>Run("wake",identity,0,remaining,false),e=>Store.Log(UiLanguage.Text("セッション終了時の復帰: ")+e.Message));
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
 public static XElement Run(string command,string identity,int value,int timeout,bool waitAfterKill=true,int deadline=0){
  if(OperationDeadline.Expired(deadline))throw new IOException("Control request expired.");
  var elapsed=Stopwatch.StartNew();
  string payload=command+"\n"+identity+"\n"+value+"\n"+deadline+"\n"+UiLanguage.Selection;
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
    string detail=error.GetAwaiter().GetResult().Trim();
    throw new DdcException(DdcFailure.Communication,UiLanguage.Text("DDCワーカーの応答が不正です。終了コード: ")+p.ExitCode+(detail.Length==0?"":" · "+detail));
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
    Run("recover",identity,0,6000);
    Store.Log("独立復帰監視: 電源Onを確認");
    return true;
   }catch(Exception e){Store.Log(UiLanguage.Text("独立復帰監視: ")+e.Message);return false;}
  });
 }
 public static string Topology(XElement xml){return string.Join(";",xml.Elements("monitor").Select(m=>(string)m.Attribute("identity")+":"+(string)m.Attribute("x")+","+(string)m.Attribute("y")+":"+(string)m.Attribute("width")+"x"+(string)m.Attribute("height")+":"+(string)m.Attribute("color")).OrderBy(x=>x));}
}
sealed class TestGuardian:IDisposable {
 EventWaitHandle ready, completed, aborted;
 Process child;
 public int SleepDeadline { get; private set; }
 static string Name(string token,string suffix){return "Local\\AlienNap-Test-"+token+"-"+suffix;}

 public static TestGuardian Start(string identity,bool selftest=false){
  string token=Guid.NewGuid().ToString("N");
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

 public bool HasExited { get { return child.HasExited; } }
 public Task<bool> WaitUntilReady(int timeout){return Task.Run(()=>ready.WaitOne(timeout)&&!child.HasExited);}
 public void SleepFinished(){completed.Set();}
 public void AbortBeforeSleep(){aborted.Set();}
 public Task<int?> WaitForExit(int timeout){return Task.Run(()=>child.WaitForExit(timeout)?(int?)child.ExitCode:null);}

 internal static int Run(string token,int parentTimeout,int delay,int retryDelay,Func<bool> recover){
  Guid parsed;
  if(!Guid.TryParseExact(token,"N",out parsed))return 1;
  try{
   using(var ready=EventWaitHandle.OpenExisting(Name(token,"ready")))
   using(var completed=EventWaitHandle.OpenExisting(Name(token,"completed")))
   using(var aborted=EventWaitHandle.OpenExisting(Name(token,"aborted"))){
    // Holding these handles before signalling readiness keeps rescue possible if the UI exits.
    ready.Set();
    if(WaitHandle.WaitAny(new[]{aborted,completed},parentTimeout)==0)return 2;
    Thread.Sleep(delay);
    for(int attempt=0;attempt<3;attempt++){
     if(recover())return 0;
     if(attempt<2)Thread.Sleep(retryDelay);
    }
    return 1;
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
