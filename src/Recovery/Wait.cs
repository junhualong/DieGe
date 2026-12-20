using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Reflection;

[assembly:AssemblyTitle("叠格桌面恢复")]
[assembly:AssemblyFileVersion("2.4.1.0")]
// Wait on a process handle, without a timer, UI or file scan. A normal exit
// signals success after all pending changes have been written.
static class DesktopRecovery
{
    static int Main(string[] args)
    {
        string root=AppDomain.CurrentDomain.BaseDirectory;
        string exe=Path.Combine(root,"叠格.exe");
        try{
            if(args.Length!=0){
                int id;
                if(args.Length!=2||!Int32.TryParse(args[0],out id))return 1;
                Guid nonce;
                if(!Guid.TryParseExact(args[1],"N",out nonce))return 1;
                using(var ok=EventWaitHandle.OpenExisting(@"Local\DieGe.Restored."+nonce.ToString("N")))
                using(var process=Process.GetProcessById(id)){
                    if(!String.Equals(process.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))return 2;
                    process.WaitForExit();
                    if(ok.WaitOne(0))return 0;
                }
            }
            using(var p=Process.Start(new ProcessStartInfo(exe,args.Length==0?"--restore":"--recover-exit"){
                UseShellExecute=false,WorkingDirectory=root,CreateNoWindow=true})){
                return p==null?1:0;
            }
        }catch(Exception){return 1;}
    }
}
