using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace DieGe
{
    internal static class InputChecks
    {
        static int count;
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("FAILED "+label);
            count++;Console.WriteLine("PASS "+label);
        }
        static void MouseEvent(Tile tile,RoutedEvent action)
        {
            tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left)
                {RoutedEvent=action,Source=tile});
        }
        static void Down(Tile tile)
        {
            MouseEvent(tile,UIElement.MouseLeftButtonDownEvent);
            if(!tile.IsMouseCaptured)throw new Exception("Tile could not take mouse capture");
        }
        static void Up(Tile tile){MouseEvent(tile,UIElement.MouseLeftButtonUpEvent);}
        static bool Guide(){return Application.Current.Windows.OfType<CellGuide>().Any(g=>g.IsVisible);}
        static void Reset(Organizer host,Tile target,byte[] saved,string label)
        {
            host.FinishSlides();
            Check(!Guide()&&!host.InDrag&&!host.GridMoving&&!target.IsMouseCaptured&&target.Cursor==null&&
                host.Tiles.All(t=>(new Point(t.Left,t.Top)-new Point(t.Group.X,t.Group.Y)).Length<1)&&
                File.ReadAllBytes(host.Lib.StateFile).SequenceEqual(saved),label);
        }
        static void Click(Organizer host,Tile target,string label)
        {
            Down(target);Up(target);Diagnostics.Pump(40);
            Check(host.Popup!=null&&host.Popup.Tile==target&&host.Popup.IsVisible&&
                !host.InDrag&&!host.GridMoving&&!target.IsMouseCaptured,label);
            host.ClosePopup(false);Diagnostics.Pump(35);
        }
        public static int Run(string station)
        {
            var lib=new Library(Path.Combine(station,"state"),Path.Combine(station,"desktop"),
                Path.Combine(station,"storage"),Path.Combine(station,"public"));
            var host=new Organizer(lib,false);
            var cells=DesktopGrid.Fallback().Cells.Where(c=>c.Screen==0&&c.Row==3&&c.Column>=3).Take(3).ToArray();
            for(int n=0;n<2;n++){
                var g=new Folder{Name="测试集合 "+n,X=cells[n].At.X,Y=cells[n].At.Y};
                lib.Insert(g,new[]{Diagnostics.Make(lib.Desktop,"A"+n+".url"),Diagnostics.Make(lib.Desktop,"B"+n+".url")},0);
                var tile=new Tile(host,g){Left=g.X,Top=g.Y,Opacity=.04};
                host.Tiles.Add(tile);tile.Show();
            }
            var a=host.Tiles[0];var b=host.Tiles[1];var delta=cells[1].At-cells[0].At;
            var before=File.ReadAllBytes(lib.StateFile);
            Diagnostics.Pump(130);
            try{
                Down(a);a.MovePressed(new Vector(7,0));
                Check(!host.InDrag&&!Guide()&&a.IsMouseCaptured,"7 pixel click jitter does not start grid preview");
                Up(a);Diagnostics.Pump(50);
                Check(host.Popup!=null&&host.Popup.Tile==a&&host.Popup.IsVisible,"first click opens the intended collection");
                host.ClosePopup(false);Diagnostics.Pump(40);
                host.BeforeMoveReady=()=>a.ReleaseMouseCapture();
                Down(a);a.MovePressed(delta);host.BeforeMoveReady=null;
                Reset(host,a,before,"capture lost during Explorer lookup leaves no drag");
                Click(host,b,"next collection opens immediately after capture loss");
                host.BeforeMoveReady=()=>Up(a);
                Down(a);a.MovePressed(delta);host.BeforeMoveReady=null;
                Check(host.Popup!=null&&host.Popup.Tile==a,"release dispatched inside grid lookup accepted only once");
                host.ClosePopup(false);
                Reset(host,a,before,"nested mouse-up never publishes a stale move");
                host.BeforeMoveReady=()=>{a.ReleaseMouseCapture();Down(a);};
                Down(a);a.MovePressed(delta);host.BeforeMoveReady=null;
                Check(!host.InDrag&&!Guide()&&a.IsMouseCaptured,"an old move cannot consume a fresh press");
                Up(a);host.ClosePopup(false);
                Down(a);a.MovePressed(delta);
                Check(host.HoldsTile(a)&&a.IsMouseCaptured&&Guide(),"deliberate drag shows the grid");
                host.CheckHeldInput(true,false);Diagnostics.Pump(240);host.CheckHeldInput(true,false);
                Check(host.HoldsTile(a)&&Guide()&&a.IsMouseCaptured,"held button still permits a long drag");
                a.ReleaseMouseCapture();Diagnostics.Pump(260);
                Reset(host,a,before,"mid-preview capture loss restores displaced tiles and clears the guide");
                Click(host,a,"same collection can be opened after loss");
                Down(a);a.MovePressed(delta);
                host.CheckHeldInput(false,false);
                Check(host.HoldsTile(a),"one release sample allows a queued MouseUp");
                Up(a);Reset(host,a,before,"normal release in grace period completes without leftover state");
                Down(a);a.MovePressed(delta);host.CheckHeldInput(true,true);
                Reset(host,a,before,"Escape cancels drag even without keyboard activation");
                Down(a);a.MovePressed(delta);
                Down(b);Up(b);
                Check(host.Popup!=null&&host.Popup.Tile==b,"new click cancels a stale drag before the poll timer runs");
                host.ClosePopup(false);Reset(host,a,before,"fresh click does not save an unfinished rearrangement");
                var poller=new DesktopDrop(host){Suspended=true};
                try{
                    poller.Start();
                    Check(host.BeginTileMove(a),"recreate orphan grid drag");
                    host.TrackTile(cells[0].At+new Vector(7,0));
                    Check(!a.IsMouseCaptured&&host.InDrag&&Guide(),"reproduce visible guide with no window capture");
                    Diagnostics.Pump(75);
                    Reset(host,a,before,"input timer cancels orphan without a click");
                    Down(a);a.MovePressed(delta);
                    var clock=Stopwatch.StartNew();
                    while(host.InDrag&&clock.ElapsedMilliseconds<1100)Diagnostics.Pump(20);
                    Check(!host.InDrag&&clock.ElapsedMilliseconds<900,"lost release recovers without moving the mouse, ms="+clock.ElapsedMilliseconds);
                    Reset(host,a,before,"missed release cancels preview without changing disk layout");
                    Click(host,b,"click works after timer recovery");
                }finally{poller.Dispose();}
                int ok=0;
                for(int n=0;n<20;n++){
                    Down(a);a.MovePressed(delta);a.ReleaseMouseCapture();host.FinishSlides();
                    if(!host.InDrag&&!Guide()&&!host.GridMoving&&!a.IsMouseCaptured)ok++;
                }
                Check(ok==20,"twenty repeated interruptions leave no locked input");
                Click(host,a,"original collection still opens after repeated interruptions");
                Reset(host,a,before,"all input recovery checks preserve collection layout and order");
                Console.WriteLine("Total "+count+" input checks");return 0;
            }finally{
                host.BeforeMoveReady=null;host.CancelHeldTile();host.ClosePopup(false);
                foreach(var tile in host.Tiles){if(tile.IsMouseCaptured)tile.ReleaseMouseCapture();tile.Close();}
                lib.ShowDesktop();
            }
        }
    }
}
