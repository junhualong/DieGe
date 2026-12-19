using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DieGe
{
    // One small click-through guide. Only the nearby free slots are marked.
    internal sealed class CellGuide : Window
    {
        readonly Canvas surface=new Canvas();
        readonly Border destination;
        public CellGuide()
        {
            Design.Bare(this);Width=250;Height=300;Title="叠格 · 网格落点";
            IsHitTestVisible=false;Focusable=false;
            Content=surface;
            destination=new Border{Width=62,Height=61,CornerRadius=new CornerRadius(15),
                Background=Design.ColorOf("#332FE6A7"),BorderBrush=Design.Mint,BorderThickness=new Thickness(1.5)};
            SourceInitialized+=delegate{Motion.PassThrough(this);};
            new WindowInteropHelper(this).EnsureHandle();
        }
        public void Indicate(DesktopGrid grid,DesktopCell target,HashSet<DesktopCell> used)
        {
            double dx=grid.PitchX,dy=grid.PitchY;
            Width=dx*3;Height=dy*3;
            Left=target.Center.X-Width/2;Top=target.Center.Y-Height/2;
            surface.Children.Clear();
            foreach(var cell in grid.Cells){
                if(cell.Screen!=target.Screen||Math.Abs(cell.Column-target.Column)>1||Math.Abs(cell.Row-target.Row)>1||
                    cell.Reserved||cell==target||used.Contains(cell))continue;
                double size=Tile.Face+1;
                var mark=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size/4),
                    Background=Design.ColorOf("#0AFFFFFF"),BorderBrush=Design.ColorOf("#46FFFFFF"),BorderThickness=new Thickness(1)};
                Canvas.SetLeft(mark,cell.Center.X-Left-size/2);Canvas.SetTop(mark,cell.Center.Y-Top-size/2);
                surface.Children.Add(mark);
            }
            destination.Width=Math.Min(dx-2,Tile.Face+14);destination.Height=Tile.Face+13;
            Canvas.SetLeft(destination,(Width-destination.Width)/2);Canvas.SetTop(destination,Height/2-Tile.Face/2-2);
            surface.Children.Add(destination);
            if(!IsVisible){Show();Shell.RaiseWithoutFocus(this);}
        }
    }

    internal sealed partial class Organizer
    {
        sealed class Slide
        {
            public Point From,To;
            public double Start,Duration;
        }
        readonly Dictionary<Tile,Slide> slides=new Dictionary<Tile,Slide>();
        static double Millis(){return Frames.Now;}
        void GlideTile(Tile tile,Point to,int duration)
        {
            Slide pending;
            if(slides.TryGetValue(tile,out pending)&&pending.To==to)return;
            var from=new Point(tile.Left,tile.Top);
            if(!Motion.Enabled||!tile.IsVisible||duration<=0||(from-to).Length<.6){
                slides.Remove(tile);tile.MoveTo(to);return;
            }
            slides[tile]=new Slide{From=from,To=to,Start=Millis(),Duration=duration};
            Frames.Start(StepSlides);
        }
        void StepSlides(double now)
        {
            foreach(var kv in slides.ToArray()){
                var s=kv.Value;
                double t=Shell.Clamp((now-s.Start)/s.Duration,0,1);
                double f=t*t*(3-2*t);
                Point p=s.From+(s.To-s.From)*f;
                if(t>=1){p=s.To;slides.Remove(kv.Key);}
                kv.Key.MoveTo(p);
            }
            if(slides.Count==0)StopSlides();
        }
        void StopSlides()
        {
            Frames.Stop(StepSlides);
            slides.Clear();
        }
        public void FinishSlides()
        {
            if(slides.Count==0)return;
            var moves=slides.ToArray();StopSlides();
            foreach(var kv in moves)kv.Key.MoveTo(kv.Value.To);
        }

        CellGuide guide;
        DesktopGrid lastGrid;
        Tile held;
        Folder moving;
        NativeShift shift;
        public bool GridMoving {get{return moving!=null;}}
        public string NativeSource {get{return moving!=null&&held==null&&shift!=null?shift.PathOf(moving):null;}}
        Dictionary<Folder,DesktopCell> initial;
        DesktopCell candidate;
        DesktopGrid dragGrid;
        DispatcherTimer hoverCell;
        DispatcherTimer checkGrid;
        double checkedAt;
        DesktopGrid CurrentGrid()
        {
            double beforeW=Tile.W,beforeH=Tile.H,beforeIcon=Tile.IconY;
            var current=Desktop==null?null:Desktop.Grid();
            if(current!=null)lastGrid=current;
            if(Tile.W!=beforeW||Tile.H!=beforeH||Tile.IconY!=beforeIcon)
                foreach(var tile in Tiles){tile.ResizeToGrid();tile.Redraw();}
            return current??lastGrid;
        }
        void InitializeGrid()
        {
            guide=new CellGuide();
            checkGrid=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(360)};
            checkGrid.Tick+=delegate{checkGrid.Stop();AlignToDesktop(true);};
        }
        public void ScheduleGridCheck()
        {
            if(checkGrid==null||closing||hidden)return;
            checkGrid.Stop();checkGrid.Start();
        }
        void CheckDesktop(bool justReturned)
        {
            if(Millis()-checkedAt<(justReturned?950:2800))return;
            AlignToDesktop(true);
        }
        void AlignToDesktop(bool animate)
        {
            if(hidden||closing||Busy||InDrag||GridMoving||Popup!=null||Desktop==null||Tiles.Count==0)return;
            checkedAt=Millis();
            var grid=CurrentGrid();
            if(grid==null)return;
            var plan=grid.Snap(Lib.Data.Folders);
            if(plan.Count!=Tiles.Count||!plan.Any(k=>ChangedCell(k.Key,k.Value)))return;
            StoreCells(plan);
            foreach(var t in Tiles)GlideTile(t,plan[t.Group].At,animate?205:0);
        }
        static bool ChangedCell(Folder g,DesktopCell cell)
        {
            return Math.Abs(g.X-cell.At.X)>.01||Math.Abs(g.Y-cell.At.Y)>.01||
                Double.IsNaN(g.X)||Double.IsNaN(g.Y);
        }
        void StoreCells(Dictionary<Folder,DesktopCell> plan)
        {
            var old=plan.Keys.ToDictionary(g=>g,g=>new Point(g.X,g.Y));
            if(!plan.Any(k=>ChangedCell(k.Key,k.Value)))return;
            foreach(var pair in plan){pair.Key.X=pair.Value.At.X;pair.Key.Y=pair.Value.At.Y;}
            try{Save();}
            catch{
                foreach(var pair in old){pair.Key.X=pair.Value.X;pair.Key.Y=pair.Value.Y;}
                throw;
            }
        }
        public bool BeginTileMove(Tile tile)
        {
            return StartMove(tile,null);
        }
        public bool BeginDesktopMove(string file)
        {
            return StartMove(null,file);
        }
        List<IconSpot> nativeTargets;
        public List<IconSpot> NativeTargets()
        {
            if(nativeTargets!=null)return nativeTargets;
            var targets=new List<IconSpot>();
            if(NativeSource==null)return targets;
            foreach(var entry in initial){
                if(entry.Key==moving)continue;
                var p=entry.Value.Center;
                targets.Add(new IconSpot{File=shift.IsNative(entry.Key)?shift.PathOf(entry.Key):null,
                    Center=p,Hit=new Rect(p.X-dragGrid.PitchX/2,p.Y-Tile.IconY,dragGrid.PitchX,dragGrid.PitchY)});
            }
            return nativeTargets=targets;
        }
        public bool MatchesNative(string[] paths)
        {
            return paths!=null&&paths.Length==1&&NativeSource!=null&&
                String.Equals(paths[0],NativeSource,StringComparison.OrdinalIgnoreCase);
        }
        public Tile OriginalTileAt(Point point)
        {
            if(NativeSource==null)return null;
            return Tiles.FirstOrDefault(t=>initial.ContainsKey(t.Group)&&
                (initial[t.Group].Center-point).Length<1);
        }
        int nativeVisit;
        public void AimNative(Point screen)
        {
            if(NativeSource==null)return;
            nativeVisit++;Aim(screen);
        }
        public void AimNativeTile(Tile tile)
        {
            if(NativeSource==null)return;
            // The icon centre is above the cell midpoint. The label and icon
            // should both target this cell, including during window hand-off.
            var p=Shell.CursorPosition;
            var centre=NativeTargets().FirstOrDefault(s=>s.Hit.Contains(p));
            AimNative(centre==null?tile.Slot(4):centre.Center);
        }
        public void LeaveNative()
        {
            if(NativeSource==null||candidate==null)return;
            int leave=++nativeVisit;
            // A displaced window can uncover the underlying receiving surface.
            // Let the next drag-enter arrive before deciding that the user left.
            Motion.After(55,()=>{if(leave==nativeVisit)ClearNativePreview();});
        }
        bool StartMove(Tile tile,string path)
        {
            if(InDrag||GridMoving||Busy||closing||hidden)return false;
            FinishSlides();
            ClosePopup(false);
            dragGrid=CurrentGrid()??DesktopGrid.Fallback();
            initial=dragGrid.Snap(Tiles.Select(t=>t.Group));
            if(initial.Count!=Tiles.Count||(tile!=null&&!initial.ContainsKey(tile.Group))){
                Notify("没有可用的桌面格子","请先给集合留出空位。");return false;
            }
            shift=Desktop==null?null:Desktop.PrepareShift(dragGrid,initial);
            if(shift!=null)lastGrid=null;
            moving=tile!=null?tile.Group:shift==null?null:shift.Find(path);
            if(moving==null){shift=null;initial=null;dragGrid=null;return false;}
            if(guide==null)guide=new CellGuide();
            held=tile;InDrag=tile!=null;candidate=null;
            if(tile!=null)held.Lift(true);
            hoverCell=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(180)};
            hoverCell.Tick+=delegate{hoverCell.Stop();if(moving!=null&&candidate!=null)PreviewCell();};
            return true;
        }
        public void TrackTile(Point at)
        {
            if(held==null)return;
            var p=Shell.FitTile(at.X,at.Y,Tile.W,Tile.H);
            held.MoveTo(p);
            Aim(p+new Vector(Tile.W/2,Tile.IconY));
        }
        public void Aim(Point center)
        {
            if(moving==null)return;
            if(candidate!=null&&Math.Abs(candidate.Center.X-center.X)<dragGrid.PitchX*.5+4&&
                Math.Abs(candidate.Center.Y-center.Y)<dragGrid.PitchY*.5+4)return;
            var next=dragGrid.Nearest(center,null,true);
            var used=new HashSet<DesktopCell>(initial.Where(k=>k.Key!=moving).Select(k=>k.Value));
            if(next==null||next.Reserved)next=dragGrid.Nearest(center,used);
            if(next==null||candidate==next)return;
            candidate=next;
            hoverCell.Stop();
            guide.Indicate(dragGrid,next,used);
            if(held!=null)Shell.RaiseWithoutFocus(held);
            // Ignore cells merely passed on the way. The mouse-up path commits
            // even a quick flick without waiting for this preview timeout.
            if(used.Contains(next))hoverCell.Start();
            else PreviewCell();
        }
        void PreviewCell()
        {
            var plan=dragGrid.Insert(initial,moving,candidate);
            if(shift!=null)shift.Preview(plan);
            foreach(var tile in Tiles)
                if(tile!=held)GlideTile(tile,plan[tile.Group].At,205);
        }
        public void ClearNativePreview()
        {
            if(NativeSource==null||candidate==null)return;
            nativeVisit++;
            hoverCell.Stop();candidate=null;
            if(guide.IsVisible)guide.Hide();
            if(shift!=null)shift.Undo();
            foreach(var tile in Tiles)GlideTile(tile,initial[tile.Group].At,150);
        }
        public void EndNativeMove(bool commit)
        {
            if(NativeSource!=null)EndTileMove(commit);
        }
        bool finishing;
        public void EndTileMove(bool commit)
        {
            if(moving==null||finishing)return;
            finishing=true;
            var active=held;
            nativeVisit++;
            hoverCell.Stop();hoverCell=null;
            if(guide!=null&&guide.IsVisible)guide.Hide();
            if(active!=null)active.Lift(false);
            bool accepted=false;
            try{
                if(commit&&candidate!=null){
                    var plan=dragGrid.Insert(initial,moving,candidate);
                    if(shift!=null&&!shift.Commit(plan)){
                        Notify("已取消移位","桌面图标发生变化，请重新拖动。");return;
                    }
                    StoreCells(Tiles.ToDictionary(t=>t.Group,t=>plan[t.Group]));
                    accepted=true;
                }
            }finally{
                if(!accepted&&shift!=null&&!shift.Undo())
                    Notify("桌面位置已变化","部分图标未能移回，文件仍在原路径。");
                held=null;moving=null;shift=null;candidate=null;initial=null;dragGrid=null;nativeTargets=null;InDrag=false;finishing=false;
                foreach(var tile in Tiles)GlideTile(tile,new Point(tile.Group.X,tile.Group.Y),tile==active?155:205);
            }
        }
        void CancelGrid()
        {
            EndNativeMove(false);
            if(held!=null){
                var tile=held;
                EndTileMove(false);
                if(tile.IsMouseCaptured)tile.ReleaseMouseCapture();
            }
            FinishSlides();
        }
    }
}
