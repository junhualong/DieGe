using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Forms=System.Windows.Forms;
namespace DieGe
{
    internal static class TrayChecks
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")]static extern bool EndMenu();
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder c,int n);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]static extern bool EnumThreadWindows(uint id,EnumWindow callback,IntPtr data);
        delegate bool EnumWindow(IntPtr h,IntPtr data);
        static bool MenuVisible()
        {
            bool visible=false;
            EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr d){
                var sb=new StringBuilder(100);GetClassName(h,sb,100);
                if(sb.ToString()=="#32768"&&IsWindowVisible(h))visible=true;
                return true;
            },IntPtr.Zero);
            return visible;
        }
        public static void Run(Action<bool,string> check)
        {
            using(var m=new TrayPopup())
            using(var test=new Forms.Form{Width=80, Height=50, Opacity=.01, ShowInTaskbar=false, StartPosition=Forms.FormStartPosition.Manual,Location=new Point(18,18),FormBorderStyle=Forms.FormBorderStyle.None})
            {
                test.Show();
                // Finish activation of the test window before the first native
                // menu loop. A late focus change dismisses that menu immediately.
                Diagnostics.Pump(220);
                var screen=Forms.Screen.PrimaryScreen.WorkingArea;
                var p=new Point(Forms.Cursor.Position.X>screen.Width/2?screen.Left+90:screen.Right-180,screen.Top+140);
                foreach(string action in new[]{"outside","escape","switch","command","outside","escape"})
                {
                    bool shown=false,foreground=false,timedOut=false;
                    using(var time=new Forms.Timer{Interval=135})
                    {
                        int tick=0;
                        time.Tick+=delegate{
                            ++tick;
                            if(!shown&&MenuVisible()){
                                shown=true;foreground=GetForegroundWindow()==m.Handle;
                                if(action=="outside"){
                                    PostMessage(test.Handle,0x201,new IntPtr(1),new IntPtr(0x000A000A));
                                    PostMessage(test.Handle,0x202,IntPtr.Zero,new IntPtr(0x000A000A));
                                }
                                if(action=="escape")PostMessage(m.Handle,0x100,new IntPtr(27),IntPtr.Zero);
                                if(action=="switch"){test.Activate();SetForegroundWindow(test.Handle);}
                                if(action=="command"){
                                    PostMessage(m.Handle,0x100,new IntPtr(40),IntPtr.Zero);
                                    PostMessage(m.Handle,0x100,new IntPtr(13),IntPtr.Zero);
                                }
                            }
                            if(tick>6){timedOut=true;EndMenu();time.Stop();}
                        };
                        int cmd;
                        for(int attempt=0;;attempt++){
                            time.Start();
                            cmd=m.Show(p,"显示所有集合",null,"退出");
                            time.Stop();
                            // Only retry if Windows cancelled the menu before
                            // the first timer tick. Never retry an observed action.
                            if(tick!=0||cmd!=-1||attempt==2)break;
                            Console.WriteLine("Menu cancelled before test input, waiting for focus to settle.");
                            Diagnostics.Pump(300);
                        }
                        Diagnostics.Pump(120);
                        Console.WriteLine("menu "+action+" shown="+shown+" foreground="+foreground+" cmd="+cmd+" timeout="+timedOut);
                        check(shown&&!timedOut&&!m.IsOpen&&!MenuVisible()&&cmd==(action=="command"?0:-1),"tray "+action+" dismisses cleanly");
                    }
                }
                test.Close();
            }
        }
    }
}
