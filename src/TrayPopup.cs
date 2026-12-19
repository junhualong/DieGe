using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace DieGe
{
    // Track a native menu with a real top-level owner, even when all tiles are hidden.
    internal sealed class TrayPopup : Forms.NativeWindow, IDisposable
    {
        const uint Separator=0x800, RightButton=2, ReturnCommand=0x100, NoNotify=0x80,
            WorkArea=0x10000, AlignBottom=0x20, AlignRight=8;
        const int ActivateApp=0x1C, NullMessage=0;
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string text);
        [DllImport("user32.dll")]static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]static extern int MenuItemFromPoint(IntPtr owner,IntPtr menu,Point pt);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern uint TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll")]static extern bool EndMenu();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string name);
        readonly int shellReady=RegisterWindowMessage("TaskbarCreated");
        public event Action ExplorerReady;
        public bool IsOpen {get;private set;}
        public TrayPopup()
        {
            CreateHandle(new Forms.CreateParams{
                Caption="叠格 · 托盘菜单",Style=unchecked((int)0x80000000),ExStyle=0x80,Width=1,Height=1
            });
        }
        protected override void WndProc(ref Forms.Message m)
        {
            if(m.Msg==ActivateApp&&m.WParam==IntPtr.Zero&&IsOpen)EndMenu();
            if(shellReady!=0&&m.Msg==shellReady&&ExplorerReady!=null)ExplorerReady();
            base.WndProc(ref m);
        }
        static bool MouseDown()
        {
            return (GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0||
                   (GetAsyncKeyState(4)&0x8000)!=0;
        }
        uint Track(IntPtr menu,Point at,uint flags)
        {
            SetForegroundWindow(Handle);
            IntPtr foreground=GetForegroundWindow();
            if(foreground==Handle)return TrackPopupMenuEx(menu,flags,at.X,at.Y,Handle,IntPtr.Zero);
            // Windows can decline activation when another application owns the foreground.
            // Only during that menu's native loop, dismiss on focus change or an outside click.
            using(var fallback=new Forms.Timer{Interval=16})
            {
                bool down=MouseDown();
                fallback.Tick+=delegate{
                    IntPtr current=GetForegroundWindow();
                    if(current==Handle){fallback.Stop();return;}
                    bool now=MouseDown();
                    if((current!=IntPtr.Zero&&current!=foreground)||
                       (now&&!down&&MenuItemFromPoint(IntPtr.Zero,menu,Forms.Cursor.Position)<0))EndMenu();
                    down=now;
                };
                fallback.Start();
                try{return TrackPopupMenuEx(menu,flags,at.X,at.Y,Handle,IntPtr.Zero);}
                finally{fallback.Stop();}
            }
        }
        public int Show(Point at,params string[] labels)
        {
            if(IsOpen||Handle==IntPtr.Zero)return -1;
            IntPtr menu=CreatePopupMenu();
            if(menu==IntPtr.Zero)throw new Win32Exception();
            IsOpen=true;
            try
            {
                for(int i=0;i<labels.Length;i++)
                    if(!AppendMenu(menu,labels[i]==null?Separator:0,(UIntPtr)(uint)(i+1),labels[i]))
                        throw new Win32Exception();
                Rectangle area=Forms.Screen.FromPoint(at).WorkingArea;
                uint flags=RightButton|ReturnCommand|NoNotify|WorkArea;
                if(at.Y>=area.Bottom-12)flags|=AlignBottom;
                if(at.X>=area.Right-235)flags|=AlignRight;
                uint result=Track(menu,at,flags);
                return result==0?-1:(int)result-1;
            }
            finally
            {
                IsOpen=false;
                // Finish foreground activation before the next right click on the notification icon.
                PostMessage(Handle,NullMessage,IntPtr.Zero,IntPtr.Zero);
                DestroyMenu(menu);
            }
        }
        public void Dispose(){if(IsOpen)EndMenu();if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
}
