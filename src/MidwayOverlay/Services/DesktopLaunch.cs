using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Avalonia.Threading;

namespace MidwayOverlay.Services;

// A second Explorer launch brings this installation's existing window forward, without starting GSI or registering keys twice.
internal sealed partial class DesktopLaunch : IDisposable
{
    private readonly Mutex gate;
    private readonly NamedPipeServerStream server;
    private readonly CancellationTokenSource stop = new();
    private Task? listener;
    private DesktopLaunch(Mutex mutex,string name)
    {
        gate=mutex;
        server=new NamedPipeServerStream(name,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
    }
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static DesktopLaunch? Enter(string directory)
    {
        using var id=WindowsIdentity.GetCurrent();
        using var proc=Process.GetCurrentProcess();
        string install=Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
        string name=$"MidwayOverlay.Open.{id.User!.Value}.{proc.SessionId}.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(install)))[..20]}";
        var mutex=new Mutex(false,"Local\\"+name,out var primary);
        if(primary)
        {
            try{return new DesktopLaunch(mutex,name);}
            catch{mutex.Dispose();throw;}
        }
        using(mutex)
        using(var pipe=new NamedPipeClientStream(".",name,PipeDirection.Out,PipeOptions.CurrentUserOnly))
        {
            pipe.Connect(5000);
            if(GetNamedPipeServerProcessId(pipe.SafePipeHandle,out uint pid)!=0)AllowSetForegroundWindow(pid);
            pipe.WriteByte(1);
        }
        return null;
    }
    internal void Listen(Action show) => listener=RunAsync(show,stop.Token);
    private async Task RunAsync(Action show,CancellationToken ct)
    {
        var message=new byte[1];
        while(!ct.IsCancellationRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                if(await server.ReadAsync(message,ct).ConfigureAwait(false)==1 && message[0]==1)
                    Dispatcher.UIThread.Post(show);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(IOException e){Trace.TraceWarning("重新打开窗口时连接已断开："+e.Message);}
            finally{if(server.IsConnected)server.Disconnect();}
        }
    }
    public void Dispose()
    {
        stop.Cancel();
        try{listener?.GetAwaiter().GetResult();}
        finally{server.Dispose();gate.Dispose();stop.Dispose();}
    }
    [LibraryImport("kernel32.dll")] private static partial int GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    [LibraryImport("user32.dll")] private static partial int AllowSetForegroundWindow(uint processId);
}
