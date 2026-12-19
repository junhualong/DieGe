using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DieGe
{
    // A native drag gets a private copy of the desktop cells. Real files are
    // represented only in this session, never as saved collections.
    internal sealed class NativeShift
    {
        readonly DesktopView view;
        readonly DesktopGrid grid;
        readonly Dictionary<Folder,IconSpot> native=new Dictionary<Folder,IconSpot>();
        readonly Dictionary<string,Point> original=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,Point> latest=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> touched=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string,Point> from,to;
        bool failed,running,writing;
        double start,previous;
        readonly Dictionary<string,Point> coords=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
        public NativeShift(DesktopView view,DesktopGrid grid,Dictionary<Folder,DesktopCell> plan)
        {
            this.view=view;this.grid=grid;
            if(view==null||!view.Ready||!view.Visible||view.AutoArrange)return;
            foreach(var group in grid.Entries.GroupBy(s=>grid.Nearest(s.Center,null,true))){
                var cell=group.Key;
                if(cell==null||!cell.Reserved||group.Count()!=1)continue;
                var s=group.First();
                if(!Library.Local(s.File)||(!File.Exists(s.File)&&!Directory.Exists(s.File))||
                    (s.Center-cell.Center).Length>3||original.ContainsKey(s.File))continue;
                cell.Reserved=false;
                var token=new Folder{Name=Path.GetFileName(s.File),X=cell.At.X,Y=cell.At.Y};
                plan[token]=cell;native[token]=s;
                latest[s.File]=original[s.File]=s.Center;
            }
        }
        public Folder Find(string path)
        {
            return native.Where(k=>String.Equals(k.Value.File,path,StringComparison.OrdinalIgnoreCase))
                .Select(k=>k.Key).FirstOrDefault();
        }
        public bool IsNative(Folder f){return native.ContainsKey(f);}
        public string PathOf(Folder f){return native[f].File;}
        Dictionary<string,Point> Changes(Dictionary<Folder,DesktopCell> plan)
        {
            var result=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
            foreach(var pair in native){
                var cell=plan[pair.Key];
                var dest=(cell.Center-pair.Value.Center).Length<=3?pair.Value.Center:cell.Center;
                if((latest[pair.Value.File]-dest).Length>.01)result[pair.Value.File]=dest;
            }
            return result;
        }
        bool Write(Dictionary<string,Point> positions,List<IconSpot> live)
        {
            if(positions.Count==0)return true;
            if(writing)return false;
            writing=true;
            try{
                foreach(var p in positions)touched.Add(p.Key);
                if(!view.PlaceBatch(positions,live))return false;
                foreach(var p in positions)latest[p.Key]=p.Value;
                return true;
            }catch(Exception){return false;}
            finally{writing=false;}
        }
        void Stop()
        {
            if(running)Frames.Stop(Frame);
            running=false;
        }
        public void Preview(Dictionary<Folder,DesktopCell> plan)
        {
            Stop();
            if(failed)return;
            to=Changes(plan);
            if(to.Count==0)return;
            if(!Motion.Enabled){failed=!Write(to,grid.Entries);return;}
            from=to.Keys.ToDictionary(path=>path,path=>latest[path],StringComparer.OrdinalIgnoreCase);
            start=Frames.Now;previous=start-16;running=true;
            Frames.Start(Frame);
        }
        void Frame(double now)
        {
            if(!running||writing)return;
            if(now-previous<12)return;
            previous=now;
            double t=Shell.Clamp((now-start)/205,0,1);
            double u=t*t*(3-2*t);
            coords.Clear();
            foreach(var p in to)coords[p.Key]=t>=1?p.Value:from[p.Key]+(p.Value-from[p.Key])*u;
            if(!Write(coords,grid.Entries))failed=true;
            if(failed||t>=1)Stop();
        }
        public bool Commit(Dictionary<Folder,DesktopCell> plan)
        {
            Stop();
            if(failed)return false;
            var update=Changes(plan);
            var live=view.Read(true);
            if(view.AutoArrange||!view.Visible||Math.Abs(grid.PitchX-view.StepX)>1||
                Math.Abs(grid.PitchY-view.StepY)>1)return false;
            // Never push a newly arrived icon or apply positions by stale row number.
            foreach(var s in live){
                Point expected;
                if(latest.TryGetValue(s.File,out expected)){
                    if((s.Center-expected).Length>2)return false;
                }else if(plan.Values.Any(c=>Math.Abs(s.Center.X-c.Center.X)<grid.PitchX/2&&
                    Math.Abs(s.Center.Y-c.Center.Y)<grid.PitchY/2))return false;
            }
            if(native.Values.Any(s=>!live.Any(i=>String.Equals(i.File,s.File,StringComparison.OrdinalIgnoreCase))))return false;
            if(!Write(update,live))return false;
            if(touched.Count==0)return true;
            var actual=view.Read(true);
            return touched.All(path=>actual.Any(s=>String.Equals(s.File,path,StringComparison.OrdinalIgnoreCase)
                &&(s.Center-latest[path]).Length<=2));
        }
        public bool Undo()
        {
            Stop();
            if(touched.Count==0)return true;
            try{
                var live=view.Read(true);
                var restore=new Dictionary<string,Point>(StringComparer.OrdinalIgnoreCase);
                // A drop outside our surface might already have been handled by
                // Explorer. Roll back only positions that are still our preview.
                foreach(var s in live.Where(s=>touched.Contains(s.File)))
                    if((s.Center-latest[s.File]).Length<=2)restore[s.File]=original[s.File];
                bool ok=Write(restore,live);
                if(ok)touched.Clear();
                return ok;
            }catch(Exception){return false;}
        }
    }
}
