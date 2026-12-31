using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Forms=System.Windows.Forms;

namespace DieGe
{
    internal static class Shell
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder text, int size);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
        [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr WindowStyle(IntPtr h,int index);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int cap);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
        static readonly double Scale = DpiRatio();
        static double DpiRatio()
        {
            var dc=GetDC(IntPtr.Zero);
            try {return Math.Max(1, GetDeviceCaps(dc,88)/96.0);}
            finally {ReleaseDC(IntPtr.Zero,dc);}
        }
        static string ClassOf(IntPtr h)
        {
            var s=new StringBuilder(128);
            GetClassName(h,s,s.Capacity);
            return s.ToString();
        }
        public static bool IsDesktop(IntPtr h)
        {
            if (h==IntPtr.Zero) return false;
            var name=ClassOf(h);
            return name=="Progman" || name=="WorkerW" || h==GetDesktopWindow();
        }
        public static bool DesktopActive {get{return IsDesktop(GetForegroundWindow());}}
        // Show Desktop can raise Progman/WorkerW without minimizing our HWNDs.
        // Insert directly above the desktop. Giving Explorer ownership instead
        // would couple the two UI threads during an OLE drag.
        const uint prevWindow=3,keepFocusAndBounds=0x213;
        static bool Topmost(IntPtr hwnd)
        {
            return (WindowStyle(hwnd,-20).ToInt64()&8)!=0;
        }
        internal static IntPtr DesktopWindow {get{return GetShellWindow();}}
        internal static IntPtr Above(IntPtr window){return GetWindow(window,prevWindow);}
        internal static bool PlaceAbove(Window window,IntPtr below)
        {
            if(!window.IsVisible||below==IntPtr.Zero)return false;
            var hwnd=new WindowInteropHelper(window).Handle;
            if(hwnd==IntPtr.Zero||hwnd==below)return false;
            var above=Above(below);
            if(above==hwnd)return true;
            if(above!=IntPtr.Zero&&Topmost(above))above=IntPtr.Zero;
            if(!SetWindowPos(hwnd,above,0,0,0,0,keepFocusAndBounds))return false;
            // The neighbouring window can change bands between the two calls.
            if(Topmost(hwnd))SetWindowPos(hwnd,new IntPtr(-2),0,0,0,0,keepFocusAndBounds);
            return true;
        }
        internal static void StackTiles(IEnumerable<Tile> tiles,IntPtr desktop)
        {
            if(desktop==IntPtr.Zero)return;
            var below=desktop;
            foreach(var tile in tiles){
                if(tile.WindowState==WindowState.Minimized)tile.WindowState=WindowState.Normal;
                if(!tile.IsVisible)tile.Show();
                if(!PlaceAbove(tile,below))break;
                below=tile.Handle;
            }
        }
        public static bool OverDesktop()
        {
            IntPtr h=WindowFromPoint(Forms.Cursor.Position);
            return IsDesktop(GetAncestor(h,2));
        }
        public static bool Over(Window w)
        {
            if (w==null || !w.IsVisible) return false;
            var h=GetAncestor(WindowFromPoint(Forms.Cursor.Position),2);
            return h==new WindowInteropHelper(w).Handle;
        }
        public static void PutBehindApps(Window w,IntPtr desktop=default(IntPtr))
        {
            if(!PlaceAbove(w,desktop==IntPtr.Zero?DesktopWindow:desktop))
                SetWindowPos(new WindowInteropHelper(w).Handle,new IntPtr(1),0,0,0,0,keepFocusAndBounds);
        }
        public static void RaiseWithoutFocus(Window w)
        {
            SetWindowPos(new WindowInteropHelper(w).Handle,IntPtr.Zero,0,0,0,0,keepFocusAndBounds);
        }
        public static bool MoveWindowTo(IntPtr handle,Point p)
        {
            return handle!=IntPtr.Zero&&SetWindowPos(handle,IntPtr.Zero,
                (int)Math.Round(p.X*Scale),(int)Math.Round(p.Y*Scale),0,0,0x215);
        }
        public static void PositionPanel(Window window,Rect bounds)
        {
            // A transparent HWND can synchronously redraw once per coordinate
            // change. Commit the new rectangle in one message while still hidden.
            var h=new WindowInteropHelper(window).Handle;
            if(h!=IntPtr.Zero&&!window.IsVisible&&
                (window.Left!=bounds.X||window.Top!=bounds.Y||window.Width!=bounds.Width||window.Height!=bounds.Height)){
                SetWindowPos(h,IntPtr.Zero,(int)Math.Round(bounds.X*Scale),(int)Math.Round(bounds.Y*Scale),
                    (int)Math.Round(bounds.Width*Scale),(int)Math.Round(bounds.Height*Scale),0x214);
            }
            // Before the first Show, WPF may not consume WM_WINDOWPOSCHANGED.
            if(window.Left!=bounds.Left)window.Left=bounds.Left;
            if(window.Top!=bounds.Top)window.Top=bounds.Top;
            if(window.Width!=bounds.Width)window.Width=bounds.Width;
            if(window.Height!=bounds.Height)window.Height=bounds.Height;
        }
        public static Point CursorPosition
        {
            get {var p=Forms.Cursor.Position;return new Point(p.X/Scale,p.Y/Scale);}
        }
        static Rect RectOf(System.Drawing.Rectangle r)
        {
            return new Rect(r.Left/Scale,r.Top/Scale,r.Width/Scale,r.Height/Scale);
        }
        public static Rect WorkArea(double x, double y)
        {
            return RectOf(Forms.Screen.FromPoint(new System.Drawing.Point((int)(x*Scale),(int)(y*Scale))).WorkingArea);
        }
        public static Rect Primary {get{return RectOf(Forms.Screen.PrimaryScreen.WorkingArea);}}
        public static IEnumerable<Rect> WorkAreas {get{return Forms.Screen.AllScreens
            .OrderByDescending(s=>s.Primary).Select(s=>RectOf(s.WorkingArea));}}
        public static Rect Virtual {get{return RectOf(Forms.SystemInformation.VirtualScreen);}}
        public static double Clamp(double n,double low,double high){return Math.Min(Math.Max(low,high),Math.Max(low,n));}
        public static Point FitTile(double x,double y,double width,double height)
        {
            var r=WorkArea(x+width/2,y+height/2);
            return new Point(Clamp(x,r.Left,r.Right-width),Clamp(y,r.Top,r.Bottom-height));
        }
        public static Point FitPanel(Rect tile,Size popup,Rect area,IEnumerable<Rect> others=null)
        {
            double right=tile.Right+1, left=tile.Left-popup.Width-1;
            double y=Clamp(tile.Top-4,area.Top,area.Bottom-popup.Height);
            var candidates=new List<double>{right,left};
            var neighbors=new List<Rect>();
            if(others!=null)foreach(var r in others)
            {
                if(r.Bottom<y||r.Top>y+popup.Height||r==tile)continue;
                neighbors.Add(r);
                candidates.Add(r.Right+1);
                candidates.Add(r.Left-popup.Width-1);
            }
            double best=Double.PositiveInfinity,x=right;
            foreach(double pos in candidates)
            {
                if(pos<area.Left||pos+popup.Width>area.Right)continue;
                if(pos<tile.Right&&pos+popup.Width>tile.Left)continue;
                double score=pos<tile.Left?left-pos+.1:pos-right;
                foreach(Rect neighbor in neighbors)
                    if(pos+14<neighbor.Right&&pos+popup.Width-14>neighbor.Left)score+=230;
                if(score<best){best=score;x=pos;}
            }
            return new Point(Clamp(x,area.Left,area.Right-popup.Width),y);
        }
    }

    internal static partial class Art
    {
        static readonly Dictionary<string,ImageSource> Cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
        [DllImport("user32",EntryPoint="PrivateExtractIconsW", CharSet=CharSet.Unicode)]
        static extern uint ReadIcon(string src,int i,int w,int h, out IntPtr handle, out uint res, uint n, uint flags);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfo
        {
            public IntPtr icon;
            public int index;
            public uint attributes;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string label;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type;
        }
        [DllImport("shell32",CharSet=CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string p,uint attr,ref FileInfo info,uint cb,uint flags);
        static string IconPath(string path,out int index)
        {
            index=0;
            if(path.EndsWith(".url",StringComparison.OrdinalIgnoreCase))
            {
                string ico=null;
                using (var r=new StreamReader(path,Encoding.Default,true))
                {
                    for(int n=0;n<120;n++)
                    {
                        string line=r.ReadLine();
                        if (line==null) break;
                        if(line.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase)) ico=line.Substring(9);
                        if(line.StartsWith("IconIndex=",StringComparison.OrdinalIgnoreCase)) Int32.TryParse(line.Substring(10),out index);
                    }
                }
                return ico;
            }
            if(!Library.Supported(path))return Library.IsProgram(path)?path:null;
            return LinkPath(path,true,out index);
        }
        internal static string LinkPath(string path,bool preferIcon,out int index)
        {
            index=0;
            object sc=null;
            try
            {
                sc=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)sc).Load(path,0);
                var link=(IShellLink)sc;
                var icon=new StringBuilder(1024);
                if(preferIcon&&link.GetIconLocation(icon,icon.Capacity,out index)>=0&&icon.Length>0)return icon.ToString();
                index=0;
                // SLGP_RAWPATH only. Do not call Resolve, launch the target or save changes.
                return link.GetPath(icon,icon.Capacity,IntPtr.Zero,4)>=0?icon.ToString():null;
            }
            finally
            {
                if(sc!=null)Marshal.ReleaseComObject(sc);
            }
        }
        public static void Clear(){Cache.Clear();dirty=true;}
        internal static void Forget(string path){Cache.Remove(path);dirty=true;}
        public static ImageSource Icon(string path)
        {
            ImageSource source;
            if(String.IsNullOrEmpty(path))return null;
            if(Cache.TryGetValue(path,out source))return source;
            IntPtr native=IntPtr.Zero;
            try
            {
                if(!Library.Local(path))return null;
                bool directory=Directory.Exists(path);
                if(!directory&&(!(Library.Supported(path)||Library.IsProgram(path))||!File.Exists(path)))return null;
                if(!directory)try
                {
                    int index;
                    string target=IconPath(path,out index);
                    if(!String.IsNullOrWhiteSpace(target))
                    {
                        target=Environment.ExpandEnvironmentVariables(target.Trim().Trim('"'));
                        if(Library.Local(target)&&File.Exists(target))
                        {
                            uint id;
                            ReadIcon(target,index,64,64,out native,out id,1,0);
                        }
                    }
                }
                catch(Exception) { /* The shell can supply a fallback icon. */ }
                if(native==IntPtr.Zero)
                {
                    var info=new FileInfo();
                    SHGetFileInfo(path,0,ref info,(uint)Marshal.SizeOf(info),0x100);
                    native=info.icon;
                }
                if(native==IntPtr.Zero)return null;
                var bitmap=Imaging.CreateBitmapSourceFromHIcon(native,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                if(Cache.Count>=Limit)Cache.Remove(Cache.Keys.First());
                Cache[path]=bitmap;dirty=true;
                return bitmap;
            }
            catch(Exception){return null;}
            finally {if(native!=IntPtr.Zero)DestroyIcon(native);}
        }
    }
}
