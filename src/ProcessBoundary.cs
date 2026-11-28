using System;
using System.ComponentModel;
using System.Diagnostics;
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
 static class LocalBoundary {
  internal const string MachineMutexPrefix=@"Global\AlienNap.Beta.";
  [StructLayout(LayoutKind.Sequential)]
  struct SecurityAttributes {
   public int Size;
   public IntPtr SecurityDescriptor;
   public int Inherit;
  }
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern SafePipeHandle CreateNamedPipe(string name,uint openMode,uint pipeMode,uint instances,uint outSize,uint inSize,uint timeout,ref SecurityAttributes attributes);
  [DllImport("kernel32.dll",SetLastError=true)]
  internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out uint processId);
  [DllImport("kernel32.dll",SetLastError=true)]
  internal static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint processId);
  [DllImport("kernel32.dll",SetLastError=true)]
  internal static extern bool GetNamedPipeClientSessionId(SafePipeHandle pipe,out uint session);
  [DllImport("kernel32.dll",SetLastError=true)]
  internal static extern bool GetNamedPipeServerSessionId(SafePipeHandle pipe,out uint session);
  [DllImport("kernel32.dll")]
  static extern uint WTSGetActiveConsoleSessionId();
  [DllImport("kernel32.dll",SetLastError=true)]
  static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder path,ref int length);
  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool CloseHandle(IntPtr handle);

  public static SecurityIdentifier User(){
   using(var token=WindowsIdentity.GetCurrent())return token.User;
  }
  public static int Session(){
   using(var process=Process.GetCurrentProcess())return process.SessionId;
  }
  public static bool IsConsole {get{return (uint)Session()==WTSGetActiveConsoleSessionId();}}
  public static bool IsElevatedAdministrator(){
   using(var token=WindowsIdentity.GetCurrent())
    return new WindowsPrincipal(token).IsInRole(WindowsBuiltInRole.Administrator);
  }
  public static Mutex MachineMutex(string name){
   var security=new MutexSecurity();
   security.SetAccessRuleProtection(true,false);
   security.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid,null),
    MutexRights.Synchronize|MutexRights.Modify,AccessControlType.Allow));
   security.AddAccessRule(new MutexAccessRule(User(),MutexRights.FullControl,AccessControlType.Allow));
   string fullName=MachineMutexPrefix+name;
   bool created;
   try{return new Mutex(false,fullName,out created,security);}
   catch(UnauthorizedAccessException){
    try{return Mutex.OpenExisting(fullName,MutexRights.Synchronize|MutexRights.Modify);}
    catch(UnauthorizedAccessException){return null;}
    catch(WaitHandleCannotBeOpenedException){return null;}
   }
   catch(WaitHandleCannotBeOpenedException){return null;}
  }
  public static bool Acquire(Mutex mutex,int timeout){
   try{return mutex.WaitOne(timeout);}catch(AbandonedMutexException){return true;}
  }
  public static NamedPipeServerStream FirstPipe(string name){
   var owner=User();
   var security=new PipeSecurity();
   security.SetOwner(owner);
   security.SetAccessRuleProtection(true,false);
   security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
    PipeAccessRights.FullControl,AccessControlType.Deny));
   security.AddAccessRule(new PipeAccessRule(owner,PipeAccessRights.FullControl,AccessControlType.Allow));
   byte[] descriptor=security.GetSecurityDescriptorBinaryForm();
   var pin=GCHandle.Alloc(descriptor,GCHandleType.Pinned);
   try{
    var attributes=new SecurityAttributes{Size=Marshal.SizeOf(typeof(SecurityAttributes)),SecurityDescriptor=pin.AddrOfPinnedObject()};
    // Duplex, overlapped, first instance only. PIPE_REJECT_REMOTE_CLIENTS.
    var handle=CreateNamedPipe(@"\\.\pipe\"+name,0x40080003,0x8,1,512,512,0,ref attributes);
    if(handle.IsInvalid){
     int error=Marshal.GetLastWin32Error();
     handle.Dispose();
     throw new Win32Exception(error);
    }
    try{return new NamedPipeServerStream(PipeDirection.InOut,true,false,handle);}
    catch{handle.Dispose();throw;}
   }finally{pin.Free();}
  }
  public static NamedPipeClientStream ClientPipe(string name){
   return new NamedPipeClientStream(".",name,PipeAccessRights.ReadWrite|PipeAccessRights.ReadPermissions,
    PipeOptions.Asynchronous,TokenImpersonationLevel.Identification,HandleInheritability.None);
  }
  public static bool IsTrustedServer(NamedPipeClientStream pipe){
   uint session,pid;
   if(!GetNamedPipeServerSessionId(pipe.SafePipeHandle,out session)||session!=Session()||
    !User().Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))||
    !GetNamedPipeServerProcessId(pipe.SafePipeHandle,out pid))return false;
   return IsProductProcess(pid);
  }
  internal static bool IsProductProcess(uint pid){
   IntPtr process=OpenProcess(0x1000,false,pid);
   if(process==IntPtr.Zero)return false;
   try{
    int length=32768;
    var path=new StringBuilder(length);
    return QueryFullProcessImageName(process,0,path,ref length)&&
     string.Equals(path.ToString(),Store.Exe,StringComparison.OrdinalIgnoreCase);
   }finally{CloseHandle(process);}
  }
 }

 static class ChildRequest {
  const int MaxPayload=240;
  const int ConnectionBudget=1800;
  static string Name(string ticket){return "AlienNap.Child."+ticket;}
  public static Process Start(string role,string payload,bool redirect,int timeout=ConnectionBudget){
   string ticket=Guid.NewGuid().ToString("N");
   using(var pipe=LocalBoundary.FirstPipe(Name(ticket))){
    var start=new ProcessStartInfo(Store.Exe,"--internal "+role+" "+ticket){
     UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=redirect,RedirectStandardError=redirect
    };
    if(redirect){start.StandardOutputEncoding=Encoding.UTF8;start.StandardErrorEncoding=Encoding.UTF8;}
    var process=Process.Start(start);
    if(process==null)throw new IOException("Internal process could not start.");
    try{
     var connection=Task.Factory.FromAsync(pipe.BeginWaitForConnection,pipe.EndWaitForConnection,null);
     if(!connection.Wait(Math.Max(1,timeout)))throw new TimeoutException("Internal connection timed out.");
     uint pid,session;
     if(!LocalBoundary.GetNamedPipeClientProcessId(pipe.SafePipeHandle,out pid)||pid!=process.Id||
        !LocalBoundary.GetNamedPipeClientSessionId(pipe.SafePipeHandle,out session)||session!=LocalBoundary.Session())
      throw new UnauthorizedAccessException("Unexpected internal client.");
     ControlPipe.WriteFrame(pipe,Encoding.UTF8.GetBytes(payload),MaxPayload).GetAwaiter().GetResult();
     var receipt=ControlPipe.ReadFrame(pipe,Math.Max(1,timeout),MaxPayload).GetAwaiter().GetResult();
     if(receipt==null||receipt.Length!=1||receipt[0]!=1)throw new IOException("Internal request was not received.");
     return process;
    }catch{
     try{if(!process.HasExited)process.Kill();}catch{}
     process.Dispose();
     throw;
    }
   }
  }
  internal static string Receive(string ticket){
   Guid parsed;
   if(!Guid.TryParseExact(ticket,"N",out parsed))return null;
   try{
    using(var pipe=LocalBoundary.ClientPipe(Name(ticket))){
     pipe.Connect(ConnectionBudget);
     if(!LocalBoundary.IsTrustedServer(pipe))return null;
     var frame=ControlPipe.ReadFrame(pipe,ConnectionBudget,MaxPayload).GetAwaiter().GetResult();
     if(frame==null)return null;
     ControlPipe.WriteFrame(pipe,new byte[]{1}).GetAwaiter().GetResult();
     return new UTF8Encoding(false,true).GetString(frame);
    }
   }catch(Exception){return null;}
  }
 }

 static class OperationDeadline {
  public static int Start(){
   int value=unchecked(Environment.TickCount+15000);
   return value==0?1:value;
  }
  public static bool Expired(int deadline){return Worker.SleepWindowExpired(Environment.TickCount,deadline);}
 }
}
