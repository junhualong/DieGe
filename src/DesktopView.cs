using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Linq;
using System.Windows;

namespace DieGe
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct DeskPoint {public int X,Y;}
    [ComImport,Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"),InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IShellWindows
    {
        void Count(); void Item(); void Enum(); void Register(); void Pending(); void Revoke(); void Navigate(); void Activated();
        [PreserveSig] int FindWindowSW([In,MarshalAs(UnmanagedType.Struct)] ref object loc,
            [In,MarshalAs(UnmanagedType.Struct)] ref object root,int cls,out int hwnd,int options,
            [MarshalAs(UnmanagedType.IDispatch)] out object window);
    }
    [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellServices
    {
        void QueryService(ref Guid service, ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellBrowser browser);
    }
    [ComImport,Guid("000214E2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(); void Help(); void InsertMenus(); void SetMenu(); void RemoveMenus(); void SetText(); void Enable(); void Translate();
        void Browse(); void GetStream(); void GetControlWindow(); void SendControlMsg();
        void QueryActiveShellView([MarshalAs(UnmanagedType.Interface)]out object view);
    }
    [ComImport,Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        void Mode(); void SetMode(); void GetFolder();
        [PreserveSig] int Item(int index,out IntPtr pidl);
        void ItemCount(uint flags,out int count);
        void Items(); void Marked();
        [PreserveSig] int GetFocusedItem(out int index);
        [PreserveSig] int GetItemPosition(IntPtr pidl,out DeskPoint point);
        [PreserveSig] int GetSpacing(out DeskPoint size);
        void DefaultSpacing();
        [PreserveSig] int GetAutoArrange();
        void Select();
        [PreserveSig] int SelectAndPositionItems(uint count,
            [In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] IntPtr[] pidls,
            [In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] DeskPoint[] points,uint flags);
    }

    internal class IconSpot
    {
        public string File;
        public string SystemId;
        public Point Center;
        public Rect Hit;
        public int Index;
    }
    internal sealed class DesktopView : IDisposable
    {
        [DllImport("shell32.dll")]static extern int SHGetNameFromIDList(IntPtr pidl,uint format,out IntPtr name);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern bool SHGetPathFromIDList(IntPtr pidl,StringBuilder path);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string text);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr window,ref DeskPoint point);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern void SHChangeNotify(int change,uint flags,string file,IntPtr other);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,IntPtr param);
        delegate bool EnumProc(IntPtr window,IntPtr param);

        object view;
        IFolderView folder;
        IntPtr list;
        public double Dpi,StepX,StepY;
        public int IconSize;
        public bool AutoArrange;
        public int SelectionCount {get{int count;folder.ItemCount(1,out count);return count;}}
        public int FocusIndex {get{int i;return folder.GetFocusedItem(out i)==0?i:-1;}}
        public bool Visible {get{return list!=IntPtr.Zero&&IsWindowVisible(list);}}
        public bool Ready {get{return view!=null&&IsWindow(list);}}
        public IntPtr HostWindow {get;private set;}
        public static DesktopView Connect()
        {
            var result=new DesktopView();
            object shell=null,browserWindow=null;
            IShellBrowser browser=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                object loc=0,root=null;int h;
                int hr=((IShellWindows)shell).FindWindowSW(ref loc,ref root,8,out h,1,out browserWindow);
                if(hr!=0||browserWindow==null)throw new InvalidOperationException("未连接到 Windows 桌面。");
                Guid sid=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"),iid=typeof(IShellBrowser).GUID;
                ((IShellServices)browserWindow).QueryService(ref sid,ref iid,out browser);
                browser.QueryActiveShellView(out result.view);
                result.folder=(IFolderView)result.view;
                EnumWindows(delegate(IntPtr top,IntPtr state){
                    var def=FindWindowEx(top,IntPtr.Zero,"SHELLDLL_DefView",null);
                    if(def==IntPtr.Zero)return true;
                    result.list=FindWindowEx(def,IntPtr.Zero,"SysListView32",null);
                    if(result.list!=IntPtr.Zero)result.HostWindow=top;
                    return result.list==IntPtr.Zero;
                },IntPtr.Zero);
                if(result.list==IntPtr.Zero)throw new InvalidOperationException("未找到桌面图标区域。");
                result.Metrics();
                return result;
            }catch{result.Dispose();throw;}
            finally{Release(browser);Release(browserWindow);Release(shell);}
        }
        void Metrics()
        {
            Dpi=Math.Max(1,GetDpiForWindow(list)/96.0);
            DeskPoint spacing;
            folder.GetSpacing(out spacing);
            StepX=spacing.X>0?spacing.X/Dpi:75; StepY=spacing.Y>0?spacing.Y/Dpi:96;
            var size=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Bags\1\Desktop","IconSize",48);
            IconSize=size is int?Math.Min(256,Math.Max(16,(int)size)):48;
            AutoArrange=folder.GetAutoArrange()==0;
        }
        static void Release(object o){if(o!=null&&Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
        public void Dispose(){Release(view);view=null;folder=null;}
        public static void Announce(string path,bool present)
        {
            Announce(path,present,Directory.Exists(path));
        }
        public static void AttributesChanged(string path,bool hiding)
        {
            if(!Library.Local(path))return;
            // On reveal, a directory-wide refresh can re-sort unrelated
            // icons. Only hiding needs the extra refresh: a synced folder
            // can otherwise remain in the desktop view after its flags change.
            SHChangeNotify(0x0800,0x2005,path,IntPtr.Zero);
            SHChangeNotify(0x2000,0x2005,path,IntPtr.Zero);
            if(hiding)
                SHChangeNotify(0x1000,0x2005,Path.GetDirectoryName(path),IntPtr.Zero);
        }
        public static void Announce(string path,bool present,bool directory)
        {
            if(Library.Local(path))
                SHChangeNotify(directory?(present?8:16):(present?2:4),0x2005,path,IntPtr.Zero);
        }
        public static List<string> RestoreDesktop(Library lib)
        {
            var pending=DesktopPositions.Pending(lib);
            var before=pending.Count==0?null:DesktopPositions.BeforeReturn();
            // Finish the moves and commit return identities before asking the
            // shell to read any icons. Include an interrupted prior return.
            var failed=lib.ShowDesktop();
            RefreshReturnedIcons(lib.All.Where(i=>i.OnExit!=null&&lib.Stored(i)&&lib.OnDesktop(i.OnExit.Path))
                .Select(i=>i.OnExit.Path).Concat(lib.All.Where(i=>lib.IsLink(i)&&lib.Present(i)).Select(i=>i.FileName)),true);
            DesktopPositions.Restore(lib,pending,before);
            return failed;
        }
        internal static void RefreshReturnedIcons(IEnumerable<string> paths,bool onExit)
        {
            const int UpdateItem=0x2000,AssocChanged=0x08000000;
            const uint PathW=5,FlushNoWait=0x2000;
            bool any=false;
            foreach(string file in paths){
                if(!Library.Local(file)||!Library.Supported(file)||!File.Exists(file))continue;
                any=true;
                SHChangeNotify(UpdateItem,PathW|FlushNoWait,file,IntPtr.Zero);
            }
            // Explorer can keep blank or generic shortcut images even after
            // UPDATEITEM and a view refresh. Invalidate cached associations
            // once per exit, never on each move, drag, or normal startup.
            if(onExit&&any)SHChangeNotify(AssocChanged,FlushNoWait,null,IntPtr.Zero);
        }
        public bool Place(string path,Point center)
        {
            if(!File.Exists(path)&&!Directory.Exists(path))return false;
            return PlaceBatch(new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase){{path,center}});
        }
        // Native placements only change Explorer's view. Resolve current child IDs
        // by path on each batch because Explorer may have renumbered its rows.
        public bool PlaceBatch(IDictionary<string,Point> moves,List<IconSpot> live=null)
        {
            if(moves.Count==0)return true;
            if(live==null)live=Read(true);
            if(!Ready||AutoArrange||!Visible)return false;
            IntPtr[] ids=new IntPtr[moves.Count];
            DeskPoint[] points=new DeskPoint[moves.Count];
            try{
                DeskPoint zero=new DeskPoint();if(!ClientToScreen(list,ref zero))return false;
                int i=0;
                foreach(var move in moves){
                    string path=move.Key;
                    if(!Library.Local(path))return false;
                    var spot=live.FirstOrDefault(s=>String.Equals(s.File,path,StringComparison.OrdinalIgnoreCase));
                    if(spot==null||folder.Item(spot.Index,out ids[i])!=0||ids[i]==IntPtr.Zero)return false;
                    var file=new StringBuilder(520);
                    if(!SHGetPathFromIDList(ids[i],file)||!String.Equals(file.ToString(),path,StringComparison.OrdinalIgnoreCase))return false;
                    points[i].X=(int)Math.Round((move.Value.X-IconSize/2.0)*Dpi)-zero.X;
                    points[i].Y=(int)Math.Round((move.Value.Y-IconSize/2.0)*Dpi)-zero.Y;
                    ++i;
                }
                return folder.SelectAndPositionItems((uint)i,ids,points,0x80000080u)==0;
            }finally{foreach(var id in ids)if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);}
        }
        static string SystemName(IntPtr id)
        {
            IntPtr name=IntPtr.Zero;
            try{
                if(SHGetNameFromIDList(id,0x80028000,out name)!=0||name==IntPtr.Zero)return null;
                string value=Marshal.PtrToStringUni(name);
                Guid clsid;
                return value!=null&&value.StartsWith("::{",StringComparison.Ordinal)&&
                    Guid.TryParse(value.Substring(2),out clsid)?clsid.ToString():null;
            }finally{if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);}
        }
        // Only undo a verified swap caused by this return. No virtual icon
        // participates in dragging, collection, or ordinary path placement.
        internal bool UndoSwap(IconSpot item,IconSpot displaced)
        {
            if(!Ready||AutoArrange||!Visible||SelectionCount!=0||!Library.Local(item.File)||
                String.IsNullOrEmpty(displaced.SystemId))return false;
            var ids=new IntPtr[2];var at=new DeskPoint[2];
            try{
                var spots=new[]{item,displaced};
                var zero=new DeskPoint();
                if(!ClientToScreen(list,ref zero))return false;
                for(int i=0;i<2;i++){
                    if(folder.Item(spots[i].Index,out ids[i])!=0||ids[i]==IntPtr.Zero||
                        folder.GetItemPosition(ids[i],out at[i])!=0)return false;
                    var center=new Point((zero.X+at[i].X)/Dpi+IconSize/2.0,(zero.Y+at[i].Y)/Dpi+IconSize/2.0);
                    if(center!=spots[i].Center)return false;
                }
                var file=new StringBuilder(520);
                if(!SHGetPathFromIDList(ids[0],file)||!String.Equals(file.ToString(),item.File,StringComparison.OrdinalIgnoreCase)||
                    SystemName(ids[1])!=displaced.SystemId)return false;
                return folder.SelectAndPositionItems(2,ids,new[]{at[1],at[0]},0x80000080u)==0;
            }finally{foreach(var id in ids)if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);}
        }
        public List<IconSpot> Read(bool includeOtherIcons=false,bool identifySystem=false)
        {
            Metrics();
            var all=new List<IconSpot>();
            int n;folder.ItemCount(2,out n);
            DeskPoint zero=new DeskPoint();ClientToScreen(list,ref zero);
            var sb=new StringBuilder(520);
            for(int i=0;i<n;i++)
            {
                IntPtr id;
                if(folder.Item(i,out id)!=0||id==IntPtr.Zero)continue;
                try{
                    sb.Clear();
                    bool hasFile=SHGetPathFromIDList(id,sb);
                    var file=hasFile?sb.ToString():"";
                    if(!includeOtherIcons&&!Library.Supported(file))continue;
                    DeskPoint pt;
                    if(folder.GetItemPosition(id,out pt)!=0)continue;
                    double x=(zero.X+pt.X)/Dpi+IconSize/2.0;
                    double y=(zero.Y+pt.Y)/Dpi+IconSize/2.0;
                    double side=Math.Min(Math.Min(StepX-3,StepY-4),Math.Max(40,IconSize+14));
                    all.Add(new IconSpot{File=file,SystemId=identifySystem&&!hasFile?SystemName(id):null,
                        Index=i,Center=new Point(x,y),Hit=new Rect(x-side/2,y-side/2,side,side+9)});
                }finally{Marshal.FreeCoTaskMem(id);}
            }
            return all;
        }
    }
}
