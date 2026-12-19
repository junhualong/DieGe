using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace DieGe
{
    internal sealed class DesktopCell
    {
        public int Screen,Row,Column,Index;
        public Point At;
        public bool Reserved;
        public Point Center;
        public bool Adjacent(DesktopCell b)
        {
            return Screen==b.Screen&&Math.Abs(Column-b.Column)+Math.Abs(Row-b.Row)==1;
        }
    }

    // Derive the cell centres from Explorer, including the first row's icon offset.
    // Physical desktop entries occupy cells even when they aren't shortcuts.
    internal sealed class DesktopGrid
    {
        public readonly List<DesktopCell> Cells=new List<DesktopCell>();
        public readonly double PitchX,PitchY;
        readonly List<Rect> areas;
        public readonly List<IconSpot> Entries;
        static double Phase(IEnumerable<double> samples,double step,double fallback)
        {
            var residues=samples.Select(x=>x-Math.Floor(x/step)*step).ToList();
            if(residues.Count==0)return fallback;
            // A moved icon must not pull the whole lattice away from its native origin.
            var close=residues.Where(x=>Math.Abs(x-fallback)<=Math.Max(4,step*.1)).ToList();
            if(close.Count==0)return fallback;
            return close.GroupBy(v=>Math.Round(v)).OrderByDescending(g=>g.Count())
                .ThenBy(g=>Math.Abs(g.Key-fallback)).First().Average();
        }
        public DesktopGrid(IEnumerable<Rect> screens,double x,double y,double icon,List<IconSpot> entries)
        {
            Entries=entries;
            PitchX=Math.Max(x,Tile.W);PitchY=Math.Max(y,Tile.H);
            areas=screens.Distinct().ToList();
            for(int k=0;k<areas.Count;k++)
            {
                Rect area=areas[k];
                var active=entries.Where(s=>area.Contains(s.Center)).ToList();
                double firstX=Phase(active.Select(s=>s.Center.X-area.Left),PitchX,Math.Floor(PitchX/2));
                double firstY=Phase(active.Select(s=>s.Center.Y-area.Top),PitchY,icon/2+2);
                double left=area.Left+Math.Max(0,firstX-Tile.W/2);
                double top=area.Top+Math.Max(0,firstY-Tile.IconY);
                for(int row=0;top+row*PitchY+Tile.H<=area.Bottom+.01;row++)
                for(int col=0;left+col*PitchX+Tile.W<=area.Right+.01;col++){
                    var cell=new DesktopCell{Index=Cells.Count,Screen=k,Column=col,Row=row,
                        At=new Point(left+col*PitchX,top+row*PitchY)};
                    var p=cell.Center=cell.At+new Vector(Tile.W/2,Tile.IconY);
                    cell.Reserved=active.Any(s=>{
                        var dx=Math.Abs(p.X-s.Center.X);var dy=Math.Abs(p.Y-s.Center.Y);
                        return (dx<PitchX*.5&&dy<PitchY*.5)||
                            (dx<(Tile.W+icon)*.5-1&&dy<(Tile.H+icon)*.5-1);
                    });
                    Cells.Add(cell);
                }
            }
        }
        public static DesktopGrid From(DesktopView view,Library library=null)
        {
            var entries=view.Read(true).Where(s=>(library==null||!library.All.Any(i=>i.LocalIcon!=null&&
                  String.Equals(s.File,i.FileName,StringComparison.OrdinalIgnoreCase)&&library.Present(i)))&&
                (!Library.Supported(s.File)||System.IO.File.Exists(s.File))).ToList();
            Tile.SetMetrics(view.StepX,view.StepY,view.IconSize);
            return new DesktopGrid(Shell.WorkAreas,view.StepX,view.StepY,view.IconSize,entries);
        }
        public static DesktopGrid Fallback()
        {
            return new DesktopGrid(Shell.WorkAreas,75,98,48,new List<IconSpot>());
        }
        static bool Positioned(Folder f){
            return !Double.IsNaN(f.X)&&!Double.IsNaN(f.Y)&&!Double.IsInfinity(f.X)&&!Double.IsInfinity(f.Y);
        }
        static Point Center(Folder f){return new Point(f.X+Tile.W/2,f.Y+Tile.IconY);}
        public DesktopCell Nearest(Point p,HashSet<DesktopCell> taken=null,bool includeReserved=false)
        {
            DesktopCell best=null;
            double cost=Double.PositiveInfinity;
            int screen=areas.FindIndex(r=>r.Contains(p));
            foreach(var cell in Cells){
                if((!includeReserved&&cell.Reserved)||(taken!=null&&taken.Contains(cell)))continue;
                var d=cell.Center-p;
                double dist=d.LengthSquared;
                if(screen>=0&&screen!=cell.Screen)dist+=1e15;
                if(dist<cost){cost=dist;best=cell;}
            }
            return best;
        }
        public Dictionary<Folder,DesktopCell> Snap(IEnumerable<Folder> folders)
        {
            var result=new Dictionary<Folder,DesktopCell>();
            var taken=new HashSet<DesktopCell>();
            var pending=folders.ToList();
            // Give already aligned tiles first choice. A collision never moves a
            // neighbour that is still on its own free cell.
            var targets=pending.Where(Positioned).Select(g=>new{Group=g,Cell=Nearest(Center(g))})
                .Where(t=>t.Cell!=null).OrderBy(t=>(t.Cell.Center-Center(t.Group)).LengthSquared).ToList();
            foreach(var t in targets){
                var cell=Nearest(Center(t.Group),taken);
                if(cell==null)break;
                result[t.Group]=cell;taken.Add(cell);
            }
            // The tray's explicit "top right" command starts a pair of columns.
            var free=Cells.Where(c=>!c.Reserved&&!taken.Contains(c)).GroupBy(c=>c.Screen)
                .SelectMany(s=>{
                    int right=s.Max(c=>c.Column);
                    return s.OrderBy(c=>(right-c.Column)/2).ThenBy(c=>c.Row).ThenBy(c=>c.Column);
                }).GetEnumerator();
            foreach(var group in pending.Where(g=>!result.ContainsKey(g)))
                if(free.MoveNext())result[group]=free.Current;
            free.Dispose();
            return result;
        }
        static List<DesktopCell> Cluster(DesktopCell dest,IEnumerable<DesktopCell> cells)
        {
            var region=new List<DesktopCell>{dest};
            var rest=cells.Where(c=>c!=dest).ToList();
            for(int n=0;n<region.Count;n++){
                for(int i=rest.Count-1;i>=0;i--)
                    if(region[n].Adjacent(rest[i])){region.Add(rest[i]);rest.RemoveAt(i);}
            }
            region.Sort((a,b)=>a.Index.CompareTo(b.Index));
            return region;
        }
        public Dictionary<Folder,DesktopCell> Insert(Dictionary<Folder,DesktopCell> start,Folder moving,DesktopCell dest)
        {
            var plan=new Dictionary<Folder,DesktopCell>(start);
            if(dest==null||dest.Reserved||!start.ContainsKey(moving)||dest==start[moving])return plan;
            var occupied=start.ToDictionary(k=>k.Value,k=>k.Key);
            if(!occupied.ContainsKey(dest)){plan[moving]=dest;return plan;}
            var hole=start[moving];
            var region=Cluster(dest,occupied.Keys);
            if(region.Contains(hole)){
                // Shift the contiguous block in reading order, wrapping at its own
                // row boundary, not across all the unused columns of a large monitor.
                int a=region.IndexOf(hole),b=region.IndexOf(dest);
                int step=a<b?1:-1;
                for(int i=a;i!=b;i+=step)plan[occupied[region[i+step]]]=region[i];
            }else{
                // An insertion from a separate island pushes a local line towards
                // open space. Prefer the next column, then the next row.
                var path=FindVacancy(dest,occupied);
                if(path==null)plan[occupied[dest]]=hole;
                else for(int i=0;i+1<path.Count;i++)plan[occupied[path[i]]]=path[i+1];
            }
            plan[moving]=dest;
            return plan;
        }
        List<DesktopCell> FindVacancy(DesktopCell dest,Dictionary<DesktopCell,Folder> occupied)
        {
            var queue=new Queue<DesktopCell>();queue.Enqueue(dest);
            var parent=new Dictionary<DesktopCell,DesktopCell>();parent[dest]=null;
            while(queue.Count>0){
                var cell=queue.Dequeue();
                foreach(var next in Cells.Where(q=>!q.Reserved&&q.Adjacent(cell)&&!parent.ContainsKey(q))
                    .OrderBy(q=>q.Column>cell.Column?0:q.Row>cell.Row?1:q.Column<cell.Column?2:3)){
                    parent[next]=cell;
                    if(!occupied.ContainsKey(next)){
                        var result=new List<DesktopCell>();
                        for(var a=next;a!=null;a=parent[a])result.Add(a);
                        result.Reverse();return result;
                    }
                    queue.Enqueue(next);
                }
            }
            return null;
        }
    }
}
