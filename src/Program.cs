using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly:AssemblyTitle("叠格")]
[assembly:AssemblyProduct("叠格 桌面收纳")]
[assembly:AssemblyDescription("桌面快捷方式分组工具")]
[assembly:AssemblyVersion("2.0.0.0")]
[assembly:AssemblyFileVersion("2.4.1.0")]
[assembly:ComVisible(false)]

namespace DieGe
{
    static class Program
    {
        static EventWaitHandle WatchExit()
        {
            string token=Guid.NewGuid().ToString("N");
            var ok=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\DieGe.Restored."+token);
            try{
                string root=AppDomain.CurrentDomain.BaseDirectory;
                string guard=Path.Combine(root,"叠格恢复.exe");
                if(File.Exists(guard)){
                    using(var self=System.Diagnostics.Process.GetCurrentProcess())
                    using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        guard,self.Id+" "+token){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true})){}
                }
            }catch(Exception){ /* Normal exit still restores the desktop. */ }
            return ok;
        }
        [STAThread]
        public static int Main(string[] args)
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
#if TEST
            return Diagnostics.Run(app,args);
#else
            bool fresh;
            bool login=Array.Exists(args,a=>String.Equals(a,"--startup",StringComparison.OrdinalIgnoreCase));
            bool restore=Array.Exists(args,a=>String.Equals(a,"--restore",StringComparison.OrdinalIgnoreCase));
            bool recovery=Array.Exists(args,a=>String.Equals(a,"--recover-exit",StringComparison.OrdinalIgnoreCase));
            using(var mutex=new Mutex(true,@"Local\DieGe.Desktop.976e22cd",out fresh))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DieGe.Show.976e22cd"))
            using(var close=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DieGe.Return.976e22cd"))
            {
                if(!fresh){if(restore)close.Set();else if(!login&&!recovery)show.Set();return 0;}
                string state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DieGe");
                string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var parent=Directory.GetParent(desktop);
                string storage=Path.Combine(parent==null?desktop:parent.FullName,"叠格收纳","快捷方式");
                try{
                    var lib=new Library(state,desktop,storage);
                    if(restore||recovery){
                        lib.Changed=DesktopView.Announce;lib.AttributesChanged=DesktopView.AttributesChanged;
                        var failed=DesktopView.RestoreDesktop(lib);
                        if(failed.Count>0)MessageBox.Show("以下项目无法恢复显示。\n"+String.Join("、",failed),"叠格");
                        return failed.Count>0?1:0;
                    }
                    using(var ok=WatchExit()){
                    var organizer=new Organizer(lib,true,login);
                    var notify=ThreadPool.RegisterWaitForSingleObject(show,(s,t)=>{
                        if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(organizer.BringBack));
                    },null,Timeout.Infinite,false);
                    var shutdown=ThreadPool.RegisterWaitForSingleObject(close,(s,t)=>{
                        if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(organizer.Quit));
                    },null,Timeout.Infinite,false);
                    app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e){
                        e.Handled=true;
                        organizer.Busy=false;
                        organizer.Warn("操作未能完成，请检查路径和访问权限。\n\n"+e.Exception.Message);
                    };
                    app.SessionEnding+=delegate{organizer.Quit();};
                    try{app.Run();}
                    finally{notify.Unregister(null);shutdown.Unregister(null);organizer.ReturnDesktop();ok.Set();}
                    return 0;
                    }
                }
                catch(Exception ex)
                {
                    MessageBox.Show("无法启动叠格。\n"+ex.Message+"\n\n布局目录\n"+state,"叠格",MessageBoxButton.OK,MessageBoxImage.Error);
                    return 1;
                }
            }
#endif
        }
    }
}
