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
  readonly NamedPipeServerStream pipe;
  readonly SecurityIdentifier owner;
  readonly int session;
  readonly Func<ControlCommand,string,int,Task<ControlResult>> execute;
  readonly Action<string> log;
  readonly Stopwatch elapsed=Stopwatch.StartNew();
  volatile bool closing;
  long nextAccept;

  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool CancelIoEx(SafePipeHandle pipe,IntPtr operation);

  static SecurityIdentifier CurrentUser(){
   using(var token=WindowsIdentity.GetCurrent())return token.User;
  }
  static int CurrentSession(){
   using(var process=Process.GetCurrentProcess())return process.SessionId;
  }
  public static string Name { get { return "AlienNap.Control.1."+CurrentUser().Value+"."+CurrentSession(); } }

  public ControlPipe(string name,Func<ControlCommand,string,int,Task<ControlResult>> execute,Action<string> log){
   this.execute=execute;this.log=log;
   owner=CurrentUser();session=CurrentSession();
   pipe=LocalBoundary.FirstPipe(name);
  }

  public async Task Listen(){
   while(!closing){
    try{
     await Task.Factory.FromAsync(pipe.BeginWaitForConnection,pipe.EndWaitForConnection,null).ConfigureAwait(false);
    }catch(Exception error){
     if(!closing)log(UiLanguage.Text("CLI待ち受け失敗: ")+error.Message);
     return;
    }
    try{await HandleClient().ConfigureAwait(false);}
    catch(UnauthorizedAccessException){}
    catch(IOException){}
    catch(ObjectDisposedException){return;}
    catch(Exception error){if(!closing)log(UiLanguage.Text("CLI通信失敗: ")+error.Message);}
    if(closing)return;
    try{pipe.Disconnect();}
    catch(ObjectDisposedException){return;}
    catch(IOException error){if(!closing)log(UiLanguage.Text("CLI切断失敗: ")+error.Message);return;}
   }
  }

  async Task HandleClient(){
   uint clientSession;
   if(!LocalBoundary.GetNamedPipeClientSessionId(pipe.SafePipeHandle,out clientSession)||clientSession!=session)return;
   var frame=await ReadFrame(pipe,HandshakeTimeout).ConfigureAwait(false);
   if(frame==null)return;
   SecurityIdentifier caller=null;
   pipe.RunAsClient(()=>{using(var token=WindowsIdentity.GetCurrent(true)){if(token!=null)caller=token.User;}});
   if(!owner.Equals(caller))return;
   string wire=Encoding.ASCII.GetString(frame);
   var command=wire.StartsWith(Protocol,StringComparison.Ordinal)?ControlCommand.Parse(wire.Substring(Protocol.Length)):null;
   if(command==null){await Reply(ControlResult.Invalid).ConfigureAwait(false);return;}
   if(elapsed.ElapsedMilliseconds<nextAccept){await Reply(ControlResult.Unavailable).ConfigureAwait(false);return;}
   nextAccept=elapsed.ElapsedMilliseconds+300;
   string id=Guid.NewGuid().ToString("N");
   int deadline=OperationDeadline.Start();
   await WriteFrame(pipe,new[]{(byte)ControlResult.Accepted}).ConfigureAwait(false);
   log("CLI受付 "+id+" "+command.Wire);
   ControlResult result;
   try{result=await execute(command,id,deadline).ConfigureAwait(false);}
   catch(Exception e){log(UiLanguage.Text("CLI操作エラー ")+id+": "+e.Message);result=ControlResult.Failed;}
   log("CLI結果 "+id+" "+result+" "+command.Wire);
   await Reply(result).ConfigureAwait(false);
  }
  async Task Reply(ControlResult result){
   await WriteFrame(pipe,new[]{(byte)result}).ConfigureAwait(false);
   // Give the client time to consume the response before Disconnect discards unread data.
   await ReadFrame(pipe,HandshakeTimeout).ConfigureAwait(false);
  }

  public static ControlResult Send(ControlCommand command,string name,int resultTimeout=ResultTimeout){
   if(command==null)return ControlResult.Invalid;
   bool sent=false;
   try{
    using(var client=LocalBoundary.ClientPipe(name)){
     client.Connect(650);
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
    var size=new byte[1];
    if(await Part(size,0,1).ConfigureAwait(false)!=1||size[0]==0||size[0]>max)return null;
    var frame=new byte[size[0]];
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
   var bytes=new byte[frame.Length+1];
   bytes[0]=(byte)frame.Length;
   Buffer.BlockCopy(frame,0,bytes,1,frame.Length);
   return stream.WriteAsync(bytes,0,bytes.Length);
  }
  public void Dispose(){closing=true;pipe.Dispose();}
 }
}
