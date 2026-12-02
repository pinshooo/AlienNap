using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace AlienNap {
 enum ControlResult : byte { Completed=0, Invalid=1, Unavailable=2, Pending=3, Rejected=4, Failed=5, Unknown=6, Accepted=7 }
 enum ControlAction { Sleep, Wake, Refresh, Brightness, PowerNap, Screensaver }

 sealed class ControlCommand {
  public readonly ControlAction Action;
  public readonly string Argument;
  public readonly int Level;
  public readonly string Wire;
  ControlCommand(ControlAction action,string argument,int level,string wire){
   Action=action;Argument=argument;Level=level;Wire=wire;
  }
  public static ControlCommand Parse(string wire){
   if(string.IsNullOrEmpty(wire)||wire.Length>ControlPipe.MaxRequest-4)return null;
   var parts=wire.Split(' ');
   switch(parts[0]){
    case "sleep": return Simple(parts,ControlAction.Sleep,wire);
    case "wake": return Simple(parts,ControlAction.Wake,wire);
    case "refresh": return Simple(parts,ControlAction.Refresh,wire);
    case "screensaver": return Simple(parts,ControlAction.Screensaver,wire);
    case "brightness":
     int level;
     if(parts.Length==2&&IsDigits(parts[1])&&int.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out level)&&level<=100)
      return new ControlCommand(ControlAction.Brightness,parts[1],level,wire);
     return null;
    case "powernap":
     if(parts.Length==2&&(parts[1]=="on"||parts[1]=="off"||parts[1]=="toggle"))
      return new ControlCommand(ControlAction.PowerNap,parts[1],0,wire);
     return null;
    default:return null;
   }
  }
  static bool IsDigits(string text){
   foreach(char ch in text)if(ch<'0'||ch>'9')return false;
   return text.Length!=0;
  }
  static ControlCommand Simple(string[] parts,ControlAction action,string wire){
   return parts.Length==1?new ControlCommand(action,null,0,wire):null;
  }
 }

 sealed class ControlPipe:IDisposable {
  public const int MaxRequest=64;
  const string Protocol="AN1 ";
  const int HandshakeTimeout=1800;
  const int ResultTimeout=35000;
  readonly NamedPipeServerStream pipe,wakePipe;
  readonly SecurityIdentifier owner;
  readonly int session;
  readonly Func<ControlCommand,string,int,CancellationToken,Task<ControlResult>> execute;
  readonly Action<string> log;
  readonly Stopwatch elapsed=Stopwatch.StartNew();
  volatile bool closing;
  readonly object admission=new object();
  CancellationTokenSource activeSleep;
  bool wakeInFlight;
  long nextAccept;
  static string WakeName(string name){return name+".wake";}

  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool CancelIoEx(SafePipeHandle pipe,IntPtr operation);

  static SecurityIdentifier CurrentUser(){
   using(var token=WindowsIdentity.GetCurrent())return token.User;
  }
  static int CurrentSession(){
   using(var process=Process.GetCurrentProcess())return process.SessionId;
  }
  public static string Name { get { return "AlienNap.Control.1."+CurrentUser().Value+"."+CurrentSession(); } }

  public ControlPipe(string name,Func<ControlCommand,string,int,Task<ControlResult>> execute,Action<string> log)
   :this(name,(command,id,deadline,cancel)=>execute(command,id,deadline),log){}
  public ControlPipe(string name,Func<ControlCommand,string,int,CancellationToken,Task<ControlResult>> execute,Action<string> log){
   this.execute=execute;this.log=log;
   owner=CurrentUser();session=CurrentSession();
   pipe=LocalBoundary.FirstPipe(name);
   try{wakePipe=LocalBoundary.FirstPipe(WakeName(name));}
   catch{pipe.Dispose();throw;}
  }

  public Task Listen(){return Task.WhenAll(Listen(pipe,false),Listen(wakePipe,true));}
  async Task Listen(NamedPipeServerStream listener,bool wakeOnly){
   while(!closing){
    try{
     await Task.Factory.FromAsync(listener.BeginWaitForConnection,listener.EndWaitForConnection,null).ConfigureAwait(false);
    }catch(Exception error){
     if(!closing)log(UiLanguage.Text("CLI待ち受け失敗: ")+Store.FormatException(error));
     return;
    }
    try{await HandleClient(listener,wakeOnly).ConfigureAwait(false);}
    catch(UnauthorizedAccessException){}
    catch(IOException){}
    catch(ObjectDisposedException){return;}
    catch(Exception error){if(!closing)log(UiLanguage.Text("CLI通信失敗: ")+Store.FormatException(error));}
    if(closing)return;
    try{listener.Disconnect();}
    catch(ObjectDisposedException){return;}
    catch(IOException error){if(!closing)log(UiLanguage.Text("CLI切断失敗: ")+Store.FormatException(error));return;}
   }
  }

  async Task HandleClient(NamedPipeServerStream connection,bool wakeOnly){
   uint clientSession;
   if(!LocalBoundary.GetNamedPipeClientSessionId(connection.SafePipeHandle,out clientSession)||clientSession!=session)return;
   var frame=await ReadFrame(connection,HandshakeTimeout).ConfigureAwait(false);
   if(frame==null)return;
   SecurityIdentifier caller=null;
   connection.RunAsClient(()=>{using(var token=WindowsIdentity.GetCurrent(true)){if(token!=null)caller=token.User;}});
   if(!owner.Equals(caller))return;
   string wire=Encoding.ASCII.GetString(frame);
   var command=wire.StartsWith(Protocol,StringComparison.Ordinal)?ControlCommand.Parse(wire.Substring(Protocol.Length)):null;
   if(command==null||(wakeOnly&&command.Action!=ControlAction.Wake)){await Reply(connection,ControlResult.Invalid).ConfigureAwait(false);return;}
   bool isWake=command.Action==ControlAction.Wake;
   CancellationTokenSource cancellation=null;
   bool accepted;
   lock(admission){
    bool interruptSleep=isWake&&activeSleep!=null;
    bool conflictsWithWake=wakeInFlight&&(isWake||command.Action==ControlAction.Sleep);
    accepted=!conflictsWithWake&&(interruptSleep||elapsed.ElapsedMilliseconds>=nextAccept);
    if(accepted){
     nextAccept=elapsed.ElapsedMilliseconds+300;
     if(command.Action==ControlAction.Sleep)activeSleep=cancellation=new CancellationTokenSource();
     if(isWake){
      wakeInFlight=true;
      if(interruptSleep)activeSleep.Cancel();
     }
    }
   }
   if(!accepted){await Reply(connection,ControlResult.Unavailable).ConfigureAwait(false);return;}
   string id=Guid.NewGuid().ToString("N");
   int deadline=OperationDeadline.Start();
   try{
    await WriteFrame(connection,new[]{(byte)ControlResult.Accepted}).ConfigureAwait(false);
    log("CLI受付 "+id+" "+command.Wire);
    ControlResult result;
    try{result=await execute(command,id,deadline,cancellation==null?CancellationToken.None:cancellation.Token).ConfigureAwait(false);}
    catch(Exception e){log(UiLanguage.Text("CLI操作エラー ")+id+": "+Store.FormatException(e));result=ControlResult.Failed;}
    log("CLI結果 "+id+" "+result+" "+command.Wire);
    await Reply(connection,result).ConfigureAwait(false);
   }finally{
    lock(admission){
     if(isWake)wakeInFlight=false;
     if(cancellation!=null){activeSleep=null;cancellation.Dispose();}
    }
   }
  }
  static async Task Reply(NamedPipeServerStream connection,ControlResult result){
   await WriteFrame(connection,new[]{(byte)result}).ConfigureAwait(false);
   // Give the client time to consume the response before Disconnect discards unread data.
   await ReadFrame(connection,HandshakeTimeout).ConfigureAwait(false);
  }

  public static ControlResult Send(ControlCommand command,string name,int resultTimeout=ResultTimeout){
   if(command==null)return ControlResult.Invalid;
   bool sent;
   if(command.Action==ControlAction.Wake){
    var result=SendTo(command,WakeName(name),200,resultTimeout,out sent);
    if(sent||result!=ControlResult.Unavailable)return result;
    // An older resident only implements the original endpoint. Never retry a sent request.
   }
   return SendTo(command,name,650,resultTimeout,out sent);
  }
  static ControlResult SendTo(ControlCommand command,string name,int connectTimeout,int resultTimeout,out bool sent){
   sent=false;
   try{
    using(var client=LocalBoundary.ClientPipe(name)){
     client.Connect(connectTimeout);
     if(!LocalBoundary.IsTrustedServer(client))return ControlResult.Unavailable;
     sent=true;
     WriteFrame(client,Encoding.ASCII.GetBytes(Protocol+command.Wire)).GetAwaiter().GetResult();
     int reply=ResultCode(ReadFrame(client,HandshakeTimeout).GetAwaiter().GetResult());
     if(reply==(int)ControlResult.Accepted)reply=ResultCode(ReadFrame(client,resultTimeout).GetAwaiter().GetResult());
     if(reply<0||reply>(int)ControlResult.Failed)return ControlResult.Unknown;
     try{WriteFrame(client,new byte[]{0}).GetAwaiter().GetResult();}catch(IOException){}
     return (ControlResult)reply;
    }
   }catch(Exception){
    return sent?ControlResult.Unknown:ControlResult.Unavailable;
   }
  }
  static int ResultCode(byte[] frame){return frame!=null&&frame.Length==1?frame[0]:-1;}

  internal static async Task<byte[]> ReadFrame(Stream stream,int timeout,int max=MaxRequest){
   var reader=new FrameReader(stream,max);
   using(var delay=new CancellationTokenSource()){
    var read=reader.Read();
    if(await Task.WhenAny(read,Task.Delay(timeout,delay.Token)).ConfigureAwait(false)==read){
     delay.Cancel();
     return await read.ConfigureAwait(false);
    }
    reader.Cancel();
    try{await read.ConfigureAwait(false);}catch(IOException){}catch(OperationCanceledException){}
    return null;
   }
  }
  sealed class FrameReader {
   readonly Stream stream;
   readonly int max;
   readonly object gate=new object();
   bool canceled;
   public FrameReader(Stream stream,int max){this.stream=stream;this.max=max;}
   Task<int> Part(byte[] bytes,int offset,int count){
    lock(gate)return canceled?Task.FromResult(0):stream.ReadAsync(bytes,offset,count);
   }
   public void Cancel(){
    lock(gate){
     canceled=true;
     var transport=stream as PipeStream;
     if(transport!=null)CancelIoEx(transport.SafePipeHandle,IntPtr.Zero);
    }
   }
   public async Task<byte[]> Read(){
    var size=new byte[max>byte.MaxValue?2:1];
    if(await Part(size,0,1).ConfigureAwait(false)!=1)return null;
    int length=size[0];
    if(size.Length==2){
     if(await Part(size,1,1).ConfigureAwait(false)!=1)return null;
     length|=size[1]<<8;
    }
    if(length==0||length>max)return null;
    var frame=new byte[length];
    int offset=0;
    while(offset<frame.Length){
     int count=await Part(frame,offset,frame.Length-offset).ConfigureAwait(false);
     if(count==0)return null;
     offset+=count;
    }
    return frame;
   }
  }
  internal static Task WriteFrame(Stream stream,byte[] frame,int max=MaxRequest){
   if(frame.Length==0||frame.Length>max)throw new IOException("CLI packet length");
   // Only authenticated internal requests use the larger frame. Public CLI frames stay byte-sized.
   int header=max>byte.MaxValue?2:1;
   var bytes=new byte[frame.Length+header];
   bytes[0]=(byte)frame.Length;
   if(header==2)bytes[1]=(byte)(frame.Length>>8);
   Buffer.BlockCopy(frame,0,bytes,header,frame.Length);
   return stream.WriteAsync(bytes,0,bytes.Length);
  }
  public void Dispose(){closing=true;pipe.Dispose();wakePipe.Dispose();}
 }
}
