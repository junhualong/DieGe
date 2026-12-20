using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace DieGe
{
    static class UpgradeChecks
    {
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
        static extern IntPtr WindowBits(IntPtr h,int index);
        [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint command);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        static void WindowChecks(Organizer host,Folder group)
        {
            const long tool=0x80,app=0x40000,topmost=8,transparent=0x20;
            var tile=new Tile(host,group){Left=-7100,Top=-5000,Opacity=0};
            var second=new Tile(host,group){Left=-7200,Top=-5000,Opacity=0};
            var cover=new Window{Left=-7300,Top=-5000,Width=90,Height=65};
            Design.Bare(cover);
            var surface=new DropSurface(host,new List<IconSpot>());
            var panel=new Flyout(host);
            var shell=GetShellWindow();
            try{
                tile.Show();Diagnostics.Pump(50);
                foreach(Window w in new Window[]{tile,panel,surface}){
                    var h=new WindowInteropHelper(w).EnsureHandle();
                    long ex=WindowBits(h,-20).ToInt64();
                    Check((ex&(tool|app|topmost|transparent))==tool&&!w.ShowInTaskbar,
                        w.GetType().Name+" excluded from switcher without topmost or mouse passthrough");
                    Check(shell==IntPtr.Zero||GetWindow(h,4)!=shell,w.GetType().Name+" independent of Explorer input");
                }
                var hwnd=new WindowInteropHelper(tile).Handle;
                var anchor=new WindowInteropHelper(surface).Handle;
                surface.Left=-7100;surface.Top=-5000;surface.Show();
                var front=GetForegroundWindow();
                Check(Shell.PlaceAbove(tile,anchor)&&GetWindow(anchor,3)==hwnd,"insert tile immediately above a covering window");
                Check(Shell.PlaceAbove(tile,anchor)&&GetForegroundWindow()==front,"reposition is repeatable without activation");
                Check(!Shell.PlaceAbove(tile,IntPtr.Zero),"missing desktop is safe during shell restart");
                second.Show();cover.Show();
                var appHandle=new WindowInteropHelper(cover).Handle;
                Shell.PlaceAbove(surface,appHandle);
                Shell.StackTiles(new[]{tile,second},anchor);
                Check(GetWindow(anchor,3)==hwnd&&GetWindow(hwnd,3)==second.Handle,
                    "both tiles follow the raised desktop");
                Shell.PlaceAbove(cover,anchor);
                Shell.StackTiles(new[]{tile,second},anchor);
                Check(GetWindow(anchor,3)==hwnd&&GetWindow(hwnd,3)==second.Handle&&GetWindow(second.Handle,3)==appHandle,
                    "restored application covers both tiles");
                tile.Hide();
                Check(!Shell.PlaceAbove(tile,anchor)&&!tile.IsVisible,"leave paused groups hidden");
                tile.Show();Shell.PutBehindApps(tile);Diagnostics.Pump(45);
                Check((WindowBits(hwnd,-20).ToInt64()&(tool|app|topmost))==tool,"show after hide keeps tool style");
                Check(tile.AllowDrop&&tile.IsHitTestVisible&&tile.Focusable,"tile still accepts mouse, drops and keyboard");
                Check(surface.AllowDrop&&surface.IsHitTestVisible,"desktop drag targets still accept drops");
            }finally{cover.Close();second.Close();panel.Close();surface.Close();tile.Close();}
        }
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("FAILED "+label);
            Console.WriteLine("PASS "+label);
        }
        static DesktopHome Home(int col)
        {
            return new DesktopHome{X=37+75*col,Y=26,StepX=75,StepY=98,Icon=48};
        }
        static IconSpot Spot(int pos,string file)
        {
            return new IconSpot{File=file,Center=new Point(Home(pos).X,26)};
        }
        static void Positions(string station)
        {
            string a=@"C:\Desktop\A.lnk",b=@"C:\Desktop\B.lnk",file=@"C:\Desktop\file.exe";
            var live=new List<IconSpot>{Spot(1,a),Spot(2,b),Spot(0,""),Spot(3,file)};
            var homes=new Dictionary<string,DesktopHome>{{a,Home(2)},{b,Home(1)}};
            Func<Dictionary<string,Point>> plan=()=>DesktopPositions.Plan(homes,live,new[]{new Rect(0,0,500,480)},75,98,48);
            var moves=plan();
            Check(moves.Count==2&&moves[a]==live[1].Center&&moves[b]==live[0].Center,"swap two returned icons with one batch");
            homes[b]=Home(0);
            Check(plan().Count==0,"protect system icon and any dependent move");
            homes[b]=Home(3);
            Check(plan().Count==0,"new desktop item keeps its slot");
            homes[b]=Home(23);
            Check(plan().Count==0,"ignore disconnected display");
            homes[b]=Home(4);homes[b].StepX=90;
            Check(plan().Count==0,"skip incompatible grid");
            homes[b]=Home(4);homes[b].Icon=32;
            Check(plan().Count==0,"skip changed icon size");
            homes[a]=Home(4);homes[b]=Home(4);
            Check(plan().Count==1,"collision has one winner");
            homes[a]=Home(1);homes[b]=Home(2);
            Check(plan().Count==0,"no-op for stable desktop");
            var original=new List<IconSpot>{Spot(1,"")};
            original[0].SystemId="system-a";
            var sys=Spot(2,"");sys.SystemId="system-a";
            var after=new List<IconSpot>{live[0],sys};
            Func<IconSpot> swapped=()=>DesktopPositions.SwappedWith(live[0],Home(2),original,after,
                new[]{new Rect(0,0,500,480)},75,98,48);
            Check(swapped()==sys,"recognise a swap during the current return only");
            sys.SystemId="system-b";
            Check(swapped()==null,"do not move a different virtual icon");
            sys.SystemId="system-a";original.Add(Spot(2,file));
            Check(swapped()==null,"previously occupied slot blocks swap");
            original.Clear();
            Check(swapped()==null,"no prior snapshot, no swap");
            var desk=Path.Combine(station,"local");
            var dir=Directory.CreateDirectory(Path.Combine(desk,"department")).FullName;
            var shortcut=Diagnostics.Make(desk,"shortcut.url");
            Func<Library> reload=()=>new Library(Path.Combine(station,"layout"),desk,Path.Combine(station,"vault"),Path.Combine(station,"pub"));
            var lib=reload();
            int captures=0;
            lib.ReadDesktopHomes=paths=>{
                captures++;return paths.Select((path,k)=>new {path,k}).ToDictionary(p=>p.path,p=>Home(p.k+1));
            };
            var group=new Folder{Name="Test"};
            lib.Insert(group,new[]{dir,shortcut},0);
            lib=reload();
            Check(captures==1&&lib.All.First().Home.X==112&&lib.All.Last().Home.X==187,"one capture per gesture, persisted mapping");
            Check(DesktopPositions.Pending(lib).Count==2,"eligible shortcuts and hidden folders");
            Check(lib.ShowDesktop().Count==0&&lib.All.All(lib.JustReturned),"identify actual returned items");
            Check(DesktopPositions.Pending(lib).Count==0,"manual recovery never shuffles already visible icons");
            lib.ReadDesktopHomes=paths=>paths.ToDictionary(p=>p,p=>Home(4));
            Check(lib.Resume().Count==0&&reload().All.All(i=>i.Home.X==337),"respect edits to layout made while closed");
            lib.ShowDesktop();
            lib.ReadDesktopHomes=paths=>{throw new IOException("offline");};
            Check(lib.Resume().Count==0&&reload().All.All(i=>i.Home.X==337),"Explorer unavailable, retain prior positions");
            lib.ShowDesktop();
        }
        static Border Plate(Flyout f){return (Border)((Grid)f.Content).Children[0];}
        static T Find<T>(DependencyObject root) where T:DependencyObject
        {
            if(root is T)return (T)root;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
                var hit=Find<T>(VisualTreeHelper.GetChild(root,i));if(hit!=null)return hit;
            }
            return null;
        }
        public static int Run(string root)
        {
            Positions(root);
            var lib=new Library(Path.Combine(root,"ui"),Path.Combine(root,"d"),Path.Combine(root,"s"),Path.Combine(root,"c"));
            var folders=new[]{new Folder{Name="小集合"},new Folder{Name="大集合"}};
            for(int n=0;n<2;n++){
                for(int k=0;k<(n==0?3:24);k++)folders[n].Items.Add(new Shortcut{
                    FileName=typeof(Library).Assembly.Location,Alias="Item "+n+"-"+k});
                lib.Data.Folders.Add(folders[n]);
            }
            var host=new Organizer(lib,false);
            WindowChecks(host,folders[0]);
            Check(QuickFind.Match(lib,"iTeM 0-1").Single()==folders[0].Items[1],"case insensitive word filtering");
            Check(QuickFind.Match(lib,"大集合 Item").Count==24,"search across group names and aliases");
            Check(QuickFind.Match(lib,Path.GetFileName(typeof(Library).Assembly.Location)).Count==27,"original file name searchable");
            Check(QuickFind.Match(lib,"unrelated").Count==0,"no matches");
            var find=new QuickFind(lib);
            Shortcut selected=null;bool locate=false;
            find.Picked+=(i,j)=>{selected=i;locate=j;};
            find.Filter("unrelated");find.Pick(0,false);
            Check(selected==null,"empty result cannot launch");
            find.Filter("0-1");find.Pick(0,true);
            Check(selected==folders[0].Items[1]&&locate,"locate command returns exactly one hit without launching");
            find.Pick(0,false);Check(locate,"closed search ignores duplicate activation");
            var t=new Tile(host,folders[0]){Left=12,Top=120};
            var u=new Tile(host,folders[1]){Left=91,Top=120};
            host.Tiles.AddRange(new[]{t,u});
            host.WarmPanel();
            var w=host.PreparePanel(t,true);
            var first=Plate(w);
            w.Left-=6000;w.Top-=2000;w.Reveal(true);Diagnostics.Pump(360);
            host.ClosePopup();Diagnostics.Pump(60);
            double scale=first.RenderTransform.Value.M11,alpha=first.Opacity;
            host.Open(t,true,true);
            Check(w==host.Popup&&Plate(w)==first&&Math.Abs(first.RenderTransform.Value.M11-scale)<.001&&
                Math.Abs(first.Opacity-alpha)<.001&&w.IsHitTestVisible&&w.AllowDrop,"reverse an in-flight close without jumping");
            Diagnostics.Pump(380);
            Check(w.IsVisible&&first.RenderTransform.Value.IsIdentity&&first.CacheMode==null,"old completion cannot dismiss reopened panel");
            host.ClosePopup(false);
            w=host.PreparePanel(u,true);
            w.Left-=6000;w.Top-=2000;w.Reveal(false);Diagnostics.Pump(100);
            var grid=Find<System.Windows.Controls.Primitives.UniformGrid>(w);
            Check(Plate(w)==first&&grid.Children.Count==24&&((Border)grid.Children[0]).Tag==u.Group.Items[0],"surface reused with current group and actions");
            var scroll=Find<ScrollViewer>(w);
            w.SmoothScroll(94);Diagnostics.Pump(30);w.SmoothScroll(94);Diagnostics.Pump(200);
            Check(Math.Abs(scroll.VerticalOffset-188)<1&&Frames.Count==0,"scroll accumulates repeated wheel input and unsubscribes");
            w.SmoothScroll(80);Diagnostics.Pump(24);host.ClosePopup(false);
            Check(Frames.Count==0,"dismiss cancels scroll work");
            w=host.PreparePanel(t,true);
            w.Left-=6000;w.Top-=2000;w.Reveal(false);Diagnostics.Pump(80);
            grid=Find<System.Windows.Controls.Primitives.UniformGrid>(w);
            Check(grid.Children.Cast<Border>().Count(b=>b.IsVisible)==3&&
                grid.Children.Cast<Border>().All(b=>b.Tag==null||folders[0].Items.Contains((Shortcut)b.Tag))&&
                Find<ScrollViewer>(w).VerticalOffset==0,"short group has correct slots, no stale actions or scroll");
            host.ClosePopup(false);
            int calls=0;
            var t0=Stopwatch.StartNew();
            for(int j=0;j<60;j++){host.PreparePanel(t,true);host.ClosePopup(false);}
            Console.WriteLine("rebind_ms={0:F3}",t0.Elapsed.TotalMilliseconds/60);
            Action<double> test=null;
            test=now=>{calls++;Frames.Stop(test);};
            Frames.Start(test);Frames.Start(test);Diagnostics.Pump(120);
            Check(calls==1&&Frames.Count==0,"single subscription even when scheduled twice");
            host.WaitAt(t,()=>calls+=10);host.WaitAt(u,()=>calls+=20);host.WaitAt(null,null);
            Diagnostics.Pump(430);
            Check(calls==1,"cancelled hover cannot open a stale collection");
            while(u.Group.Items.Count<55)u.Group.Items.Add(new Shortcut{
                FileName=typeof(Library).Assembly.Location,Alias="Extra "+u.Group.Items.Count});
            w=host.PreparePanel(u,true);
            var previous=Plate(w);
            host.ClosePopup(false);
            w=host.PreparePanel(t,true);
            var content=(FrameworkElement)w.Content;
            var dimensions=new Size(w.Width,w.Height);
            content.Measure(dimensions);content.Arrange(new Rect(dimensions));content.UpdateLayout();
            var small=Find<System.Windows.Controls.Primitives.UniformGrid>(w);
            Check(Plate(w)!=previous&&small!=null&&small.Children.Count==3,
                "oversized surface discarded before showing a small group");
            host.ClosePopup(false);
            w.Close();t.Close();u.Close();
            return 0;
        }
    }
}
