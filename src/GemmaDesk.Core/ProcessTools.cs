using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
namespace GemmaDesk.Core;
public sealed class ProcessTools : IDisposable {
    private readonly Workspace _ws;
    private readonly ConcurrentDictionary<int,Process> _owned=new();
    public ProcessTools(Workspace ws)=>_ws=ws;
    public async Task<string> RunAsync(string script,int seconds,CancellationToken cancel) {
        if(script.Length>20_000)throw new ArgumentException("Script too long.");
        var psi=new ProcessStartInfo{FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","WindowsPowerShell","v1.0","powershell.exe"),WorkingDirectory=_ws.Root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        foreach(var arg in new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command",script})psi.ArgumentList.Add(arg);
        // API key is kept in app memory; avoid forwarding common API-key environment variables.
        RemoveApiSecrets(psi);
        using var p=new Process{StartInfo=psi};
        if(!p.Start())throw new InvalidOperationException("Cannot launch PowerShell.");
        p.StandardInput.Close();
        var output=Drain(p.StandardOutput);var errors=Drain(p.StandardError);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        try {await p.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){};try{await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}catch(TimeoutException){};cancel.ThrowIfCancellationRequested();return "Timed out; attempted to terminate this command's process tree.";}
        return $"Exit code: {p.ExitCode}\nSTDOUT:\n{await output}\nSTDERR:\n{await errors}";
    }
    private static async Task<string> Drain(StreamReader reader){var buf=new char[4096];var sb=new StringBuilder();int n;while((n=await reader.ReadAsync(buf))>0){if(sb.Length<24_000)sb.Append(buf,0,Math.Min(n,24_000-sb.Length));}return sb.ToString();}
    public string Launch(string executable,string arguments) {
        if(string.IsNullOrWhiteSpace(executable)||executable.Length>1024||arguments.Length>10_000)throw new ArgumentException("Invalid process arguments.");
        var psi=new ProcessStartInfo{FileName=executable,Arguments=arguments,WorkingDirectory=_ws.Root,UseShellExecute=false};
        RemoveApiSecrets(psi);
        var p=Process.Start(psi)??throw new InvalidOperationException("Launch failed.");_owned[p.Id]=p;
        return $"Started {p.ProcessName}, PID {p.Id}. Use stop_process with this PID.";
    }
    private static void RemoveApiSecrets(ProcessStartInfo psi){foreach(var key in new[]{"GEMMADESK_API_KEY","GEMINI_API_KEY","GOOGLE_API_KEY","OPENAI_API_KEY","ANTHROPIC_API_KEY","HF_TOKEN"})psi.Environment.Remove(key);}
    public string List(){return string.Join("\n",_owned.Values.OrderBy(p=>p.Id).Select(p=>{try{return $"{p.Id}: {(p.HasExited?"exited":p.ProcessName)}";}catch{return $"{p.Id}: unavailable";}}));}
    public string Stop(int pid){if(!_owned.TryGetValue(pid,out var p))throw new UnauthorizedAccessException("Only agent-started processes may be stopped by this tool.");if(!p.HasExited){p.Kill(true);p.WaitForExit(5000);}return "Stopped agent-owned PID "+pid;}
    public void Dispose(){foreach(var p in _owned.Values)p.Dispose();_owned.Clear();}
}
