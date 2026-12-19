using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace DieGe
{
    // The Explorer view owns the grid. Never switch snap/auto-arrange, move an
    // icon off-screen, or assume an Explorer row still refers to the same file.
    internal static class DesktopPositions
    {
        static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
        public static Dictionary<string,DesktopHome> AtStartup(string[] files)
        {
            return Briefly(()=>Capture(files));
        }
        public static List<IconSpot> BeforeReturn()
        {
            return Briefly(()=>{
                using(var view=DesktopView.Connect()){
                    return !view.Visible||view.AutoArrange?null:view.Read(true,true);
                }
            });
        }
        static T Briefly<T>(Func<T> read) where T:class
        {
            // Logon sometimes starts the app before Explorer accepts COM calls.
            // Bound the wait; a late reader neither saves nor changes anything.
            T result=null;
            var reader=new Thread(new ThreadStart(delegate{
                try{result=read();}catch(Exception){}
            })){IsBackground=true};
            reader.SetApartmentState(ApartmentState.STA);
            reader.Start();
            return reader.Join(165)?result:null;
        }
        public static Dictionary<string,DesktopHome> Capture(string[] files)
        {
            var wanted=new HashSet<string>(files,Same);
            var found=new Dictionary<string,DesktopHome>(Same);
            using(var view=DesktopView.Connect()){
                if(!view.Visible||view.AutoArrange)return found;
                foreach(var spot in view.Read(true)){
                    if(!wanted.Contains(spot.File))continue;
                    found[spot.File]=new DesktopHome{X=spot.Center.X,Y=spot.Center.Y,
                        StepX=view.StepX,StepY=view.StepY,Icon=view.IconSize};
                }
            }
            return found;
        }
        public static List<Shortcut> Pending(Library lib)
        {
            var pending=new List<Shortcut>();
            foreach(var i in lib.All){
                if(i.Home==null||i.OnExit!=null)continue;
                try{
                    if(!lib.Managed(i)||!lib.Present(i))continue;
                    if(lib.InPlace(i)&&((int)File.GetAttributes(i.FileName)&i.LocalIcon.Added)==0)continue;
                    pending.Add(i);
                }catch(Exception){ /* ShowDesktop reports unavailable files. */ }
            }
            return pending;
        }
        // Allow cycles (A -> B -> A) but remove a whole dependency chain when
        // its end is blocked. Unrelated items, including virtual icons, win.
        internal static Dictionary<string,Point> Plan(Dictionary<string,DesktopHome> homes,
            List<IconSpot> visible,Rect[] screens,double dx,double dy,int icon)
        {
            var move=new Dictionary<string,Point>(Same);
            Func<Point,Point,bool> overlaps=(a,b)=>Math.Abs(a.X-b.X)<dx*.5&&Math.Abs(a.Y-b.Y)<dy*.5;
            foreach(var spot in visible){
                DesktopHome h;
                if(!Library.Local(spot.File)||!homes.TryGetValue(spot.File,out h))continue;
                if(!(Math.Abs(h.StepX-dx)<1&&Math.Abs(h.StepY-dy)<1&&h.Icon==icon))continue;
                var dest=new Point(h.X,h.Y);
                if(!screens.Any(r=>r.Contains(new Rect(dest.X-icon*.5,dest.Y-icon*.5,icon,icon))))continue;
                if((spot.Center-dest).Length<1||move.Values.Any(p=>overlaps(p,dest)))continue;
                move[spot.File]=dest;
            }
            bool changed;
            do{
                changed=false;
                foreach(var item in move.ToArray()){
                    if(!visible.Any(s=>!Same.Equals(s.File,item.Key)&&overlaps(s.Center,item.Value)&&
                       (String.IsNullOrEmpty(s.File)||!move.ContainsKey(s.File))))continue;
                    move.Remove(item.Key);changed=true;
                }
            }while(changed);
            return move;
        }
        internal static IconSpot SwappedWith(IconSpot item,DesktopHome home,List<IconSpot> before,
            List<IconSpot> live,Rect[] screens,double dx,double dy,int icon)
        {
            if(before==null||!Library.Local(item.File)||home.StepX!=dx||home.StepY!=dy||home.Icon!=icon)return null;
            var dest=new Point(home.X,home.Y);
            if(item.Center==dest||!screens.Any(r=>r.Contains(dest)&&r.Contains(item.Center)))return null;
            // Both identities must have crossed during this transaction and
            // both cells must be unambiguous. Never infer identity from a row.
            var original=before.FirstOrDefault(s=>s.Center==item.Center&&!String.IsNullOrEmpty(s.SystemId));
            if(original==null||before.Any(s=>s.Center==dest)||
                before.Count(s=>s.Center==item.Center)!=1||live.Count(s=>s.Center==dest)!=1||
                live.Count(s=>s.Center==item.Center)!=1)return null;
            return live.FirstOrDefault(s=>s.Center==dest&&s.SystemId==original.SystemId);
        }
        public static void Restore(Library lib,List<Shortcut> pending,List<IconSpot> before)
        {
            if(pending.Count==0)return;
            try{
                var returned=new Dictionary<string,DesktopHome>(Same);
                foreach(var i in pending){
                    if(lib.JustReturned(i))returned[i.LocalIcon==null?i.OnExit.Path:i.FileName]=i.Home;
                }
                if(returned.Count==0)return;
                using(var view=DesktopView.Connect()){
                    if(!view.Visible||view.AutoArrange)return;
                    var sw=Stopwatch.StartNew();
                    var screens=Shell.WorkAreas.ToArray();
                    List<IconSpot> live;
                    bool watch=before!=null&&before.Any(s=>s.SystemId!=null);
                    while(true){
                        live=view.Read(true,watch);
                        if(!view.Visible||view.AutoArrange)return;
                        if(live.Count(s=>s.File!=null&&returned.ContainsKey(s.File))>=returned.Count||
                            sw.ElapsedMilliseconds>=650)break;
                        Thread.Sleep(45);
                    }
                    var moves=Plan(returned,live,screens,view.StepX,view.StepY,view.IconSize);
                    if(moves.Count>0)view.PlaceBatch(moves,live);
                    if(!watch)return;
                    foreach(var item in live){
                        DesktopHome home;
                        if(!returned.TryGetValue(item.File,out home)||moves.ContainsKey(item.File))continue;
                        var other=SwappedWith(item,home,before,live,screens,view.StepX,view.StepY,view.IconSize);
                        if(other!=null)view.UndoSwap(item,other);
                    }
                }
            }catch(Exception){ /* The files are already restored. Leave placement to Explorer. */ }
        }
    }
}
