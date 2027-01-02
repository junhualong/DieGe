using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace DieGe
{
    // Only create a receiving area while dragging one of this desktop's items.
    internal sealed class DesktopDrop : IDisposable
    {
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]static extern int GetSystemMetrics(int metric);
        [StructLayout(LayoutKind.Sequential)]struct LastInput { public uint Size,At; }
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput input);
        readonly Organizer host;
        readonly DispatcherTimer timer;
        DesktopView view;
        public IntPtr DesktopWindow {get{return view!=null&&view.Ready?view.HostWindow:Shell.DesktopWindow;}}
        DropSurface surface,warm;
        Point start;
        bool down,prepared;
        int releases;
        int activeButton=GetSystemMetrics(23)==0?1:2;
        public bool Suspended;
        int interval=16;
        int nextProbe;
        void Tune(bool pressed)
        {
            int now=Environment.TickCount;
            int next=16;
            if(!pressed&&surface==null&&!down){
                if(interval==16&&unchecked(now-nextProbe)<0&&nextProbe!=0)return;
                nextProbe=unchecked(now+400);
                var input=new LastInput{Size=8};
                if(Suspended||host.Busy)next=100;
                else if(GetLastInputInfo(ref input)&&unchecked((uint)now-input.At)>2200)next=36;
            }
            if(next!=interval){timer.Interval=TimeSpan.FromMilliseconds(next);interval=next;}
        }
        public DesktopDrop(Organizer host)
        {
            this.host=host;
            timer=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(16)};
            timer.Tick+=Tick;
        }
        public void Start()
        {
            warm=new DropSurface(host,new List<IconSpot>());
            new System.Windows.Interop.WindowInteropHelper(warm).EnsureHandle();
            timer.Start();
            try{Connect();}catch(Exception){host.Notify("等待 Windows 桌面","可从托盘菜单选择两个快捷方式创建集合。");}
        }
        void Connect()
        {
            if(view!=null&&view.Ready)return;
            if(view!=null)view.Dispose();
            view=DesktopView.Connect();
        }
        public List<IconSpot> Read()
        {
            try{
                Connect();
                if(view.Visible)return view.Read(true).Where(s=>host.Lib.CanCollect(s.File)).ToList();
            }catch(Exception){ResetView();}
            return new List<IconSpot>();
        }
        public DesktopGrid Grid()
        {
            try{Connect();return DesktopGrid.From(view,host.Lib);}
            catch(Exception){ResetView();return null;}
        }
        public NativeShift PrepareShift(DesktopGrid grid,Dictionary<Folder,DesktopCell> slots)
        {
            return view!=null&&view.Ready&&view.Visible&&!view.AutoArrange?
                new NativeShift(view,grid,slots):null;
        }
        void ResetView(){if(view!=null)view.Dispose();view=null;}
        public void Reconnect()
        {
            Clear();ResetView();
            if(!timer.IsEnabled)return;
            try{Connect();}catch(Exception){ResetView();}
        }
        void Tick(object sender,EventArgs e)
        {
            bool pressed=(GetAsyncKeyState(activeButton)&0x8000)!=0;
            Tune(pressed);
            // Check before the InDrag early return. A lost release must not
            // block all future tile clicks or leave a grid guide on screen.
            if(host.WatchingPress)host.CheckHeldInput(pressed,(GetAsyncKeyState(27)&0x8000)!=0);
            if(Suspended||host.InDrag||host.Busy){Clear();return;}
            if(!pressed&&surface==null)host.CheckTileLayer(false);
            if(pressed&&(GetAsyncKeyState(27)&0x8000)!=0){Clear();down=true;prepared=true;return;}
            if(!pressed)
            {
                if(down){
                    if(prepared&&Shell.DesktopActive)host.ScheduleGridCheck();
                    down=false;prepared=false;releases=0;
                }
                if((surface!=null||host.NativeSource!=null)&&++releases>=3)Clear();
                return;
            }
            if(prepared)return;
            Point p=Shell.CursorPosition;
            if(!down)
            {
                Clear();down=true;start=p;
                if(!Shell.OverDesktop()||(GetAsyncKeyState(17)&0x8000)!=0||
                    (GetAsyncKeyState(18)&0x8000)!=0){prepared=true;return;}
            }
            if((p-start).Length<4)return;
            prepared=true;
            try{
                Connect();
                if(!view.Visible||view.SelectionCount<1)return;
                var all=view.Read(true);
                int focus=view.FocusIndex;
                var origin=all.FirstOrDefault(s=>s.Hit.Contains(start))??all.FirstOrDefault(s=>s.Index==focus&&
                    Math.Abs(s.Center.X-start.X)<view.StepX*.5&&Math.Abs(s.Center.Y-start.Y)<view.StepY*.7);
                if(origin==null||!Library.Local(origin.File)||(!File.Exists(origin.File)&&!Directory.Exists(origin.File)))return;
                if((GetAsyncKeyState(activeButton)&0x8000)==0)return;
                List<IconSpot> targets;
                if(view.SelectionCount==1&&!view.AutoArrange&&host.BeginDesktopMove(origin.File)){
                    targets=host.NativeTargets();
                }else{
                    if(!host.Lib.OnDesktop(origin.File))return;
                    targets=all.Where(s=>s.File!=origin.File&&host.Lib.OnDesktop(s.File)).ToList();
                }
                if(targets.Count==0){host.EndNativeMove(false);return;}
                surface=warm;surface.Configure(targets);
                surface.Show();Shell.PutBehindApps(surface,DesktopWindow);
            }
            catch(Exception){Clear();ResetView();}
        }
        void Clear()
        {
            if(surface!=null){var temp=surface;surface=null;temp.ResetHover();temp.Hide();temp.Configure(new List<IconSpot>());}
            host.EndNativeMove(false);
            down=false;prepared=false;
        }
        public void Position(string path,Point target,int tries=0)
        {
            if(timer==null||!timer.IsEnabled)return;
            try{
                Connect();
                if(view.AutoArrange||view.Place(path,target))return;
            }catch(Exception){ResetView();}
            if(tries<6)Motion.After(150,()=>Position(path,target,tries+1));
        }
        public void Dispose(){timer.Stop();Clear();if(warm!=null)warm.Close();ResetView();}
    }

    internal sealed class DropSurface:Window
    {
        readonly Organizer host;
        List<IconSpot> items;
        readonly Canvas canvas=new Canvas();
        readonly Border highlight;
        IconSpot current;
        Tile collection;
        string[] dragFiles;
        public DropSurface(Organizer host,List<IconSpot> targets)
        {
            this.host=host;
            Design.Bare(this);AllowDrop=true;Focusable=false;Title="叠格 · 桌面拖放";
            SourceInitialized+=delegate{Motion.ToolWindow(this);};
            Width=1;Height=1;
            Content=canvas;canvas.Background=Brushes.Transparent;
            highlight=new Border{Width=68,Height=68,CornerRadius=new CornerRadius(19),
                Background=Design.Glass("#F7496459","#F620342E"),BorderBrush=Design.Mint,
                BorderThickness=new Thickness(1.5),Visibility=Visibility.Hidden,IsHitTestVisible=false,
                RenderTransformOrigin=new Point(.5,.5)};
            Configure(targets);
            PreviewDragEnter+=Over;PreviewDragOver+=Over;
            PreviewDragLeave+=delegate{ResetHover();host.LeaveNative();};
            PreviewDrop+=Receive;
        }
        public void ResetHover()
        {
            dragFiles=null;Preview(null,null);Hover(null);
        }
        void Hover(Tile tile)
        {
            if(collection!=null&&collection!=tile)host.LeaveCollection(collection);
            collection=tile;
            if(tile!=null)host.HoverCollection(tile);
        }
        public void Configure(List<IconSpot> targets)
        {
            dragFiles=null;current=null;items=targets;
            highlight.Visibility=Visibility.Hidden;
            canvas.Children.Clear();
            if(targets.Count==0){Width=Height=1;return;}
            var bounds=Rect.Empty;
            foreach(var spot in targets)bounds.Union(spot.Hit);
            bounds.Inflate(12,22);
            Left=bounds.Left;Top=bounds.Top;Width=bounds.Width;Height=bounds.Height;
            var brush=Design.ColorOf("#01000000");
            foreach(var spot in items){
                var b=new Border{Width=spot.Hit.Width,Height=spot.Hit.Height,Background=brush};
                Canvas.SetLeft(b,spot.Hit.Left-Left);Canvas.SetTop(b,spot.Hit.Top-Top);canvas.Children.Add(b);
            }
            canvas.Children.Add(highlight);
        }
        IconSpot Target(DragEventArgs e,out string[] files)
        {
            if(dragFiles==null||e.RoutedEvent==UIElement.PreviewDragEnterEvent)dragFiles=Organizer.Paths(e);
            files=dragFiles;
            if(files.Length==0||(!host.MatchesNative(files)&&!files.All(host.Lib.OnDesktop)))return null;
            var p=e.GetPosition(this);
            p.Offset(Left,Top);
            var spot=items.FirstOrDefault(s=>s.Hit.Contains(p));
            if(spot==null||dragFiles.Contains(spot.File,StringComparer.OrdinalIgnoreCase))return null;
            if(!host.MatchesNative(files)&&!host.Lib.OnDesktop(spot.File))return null;
            return spot;
        }
        bool Reorder(DragEventArgs e,IconSpot spot,string[] paths)
        {
            if(spot==null||!host.MatchesNative(paths))return false;
            if(spot.File==null){
                var pointer=e.GetPosition(this);pointer.Offset(Left,Top);
                return !host.CollectAtTile(paths,e.KeyStates,pointer,spot.Center);
            }
            if(!host.Lib.OnDesktop(paths[0])||!host.Lib.OnDesktop(spot.File))return true;
            var p=e.GetPosition(this);p.Offset(Left,Top);
            // Centre-to-centre shortcut drops still create collections.
            return (e.KeyStates&DragDropKeyStates.ShiftKey)!=0||
                Math.Abs(p.X-spot.Center.X)>Tile.Face/2||Math.Abs(p.Y-spot.Center.Y)>Tile.Face/2;
        }
        void Over(object sender,DragEventArgs e)
        {
            string[] paths;var spot=Target(e,out paths);
            e.Handled=true;e.Effects=spot==null?DragDropEffects.None:Organizer.Effect(e);
            // Explorer may transfer the drag here while a displaced tile slides
            // back. Keep both hover-open and direct drop available on that slot.
            bool shift=e.Effects!=DragDropEffects.None&&Reorder(e,spot,paths);
            Hover(spot!=null&&spot.File==null&&e.Effects!=DragDropEffects.None&&!shift?
                host.OriginalTileAt(spot.Center):null);
            if(shift){
                Preview(null,null);host.AimNative(spot.Center);return;
            }
            host.ClearNativePreview();
            Preview(spot!=null&&spot.File!=null&&host.Lib.OnDesktop(spot.File)&&
                e.Effects!=DragDropEffects.None?spot:null,paths);
        }
        void Preview(IconSpot spot,string[] paths)
        {
            if(current==spot)return;
            current=spot;
            if(spot==null){highlight.Visibility=Visibility.Hidden;return;}
            Canvas.SetLeft(highlight,spot.Center.X-Left-34);Canvas.SetTop(highlight,spot.Center.Y-Top-34);
            var row=Design.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
            foreach(string file in new[]{spot.File,paths[0]})
            {
                var img=Design.Picture(new Shortcut{FileName=file},25);
                img.Margin=new Thickness(2);row.Children.Add(img);
            }
            highlight.Child=row;highlight.Visibility=Visibility.Visible;Motion.Scale(highlight,.72,1,185,true);
        }
        void Receive(object sender,DragEventArgs e)
        {
            ResetHover();
            string[] paths;var spot=Target(e,out paths);
            e.Handled=true;e.Effects=spot==null?DragDropEffects.None:Organizer.Effect(e);
            if(e.Effects==DragDropEffects.None)return;
            if(Reorder(e,spot,paths)){
                host.AimNative(spot.Center);host.EndNativeMove(true);
                if(IsVisible)Hide();return;
            }
            var tile=spot.File==null?host.OriginalTileAt(spot.Center):null;
            host.EndNativeMove(false);
            if(tile!=null&&paths.All(host.Lib.CanCollect)){
                var cursor=Shell.CursorPosition;
                if(IsVisible)Hide();
                Dispatcher.BeginInvoke(new Action(()=>host.AddFiles(tile,paths,tile.Group.Items.Count,false,cursor)),
                    DispatcherPriority.Background);
                return;
            }
            if(!host.Lib.OnDesktop(spot.File))return;
            var point=Shell.CursorPosition;
            Dispatcher.BeginInvoke(new Action(()=>{
                if(IsVisible)Hide();
                host.Pair(spot,paths,null,point);
            }),DispatcherPriority.Background);
        }
    }
}
