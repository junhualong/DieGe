using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace DieGe
{
    internal static class GridChecks
    {
        static int count;
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("FAILED "+label);
            Console.WriteLine("PASS "+label);
            count++;
        }
        static Folder At(int i,int x,int y)
        {
            return new Folder{Name="格"+i,X=x*75,Y=y*98};
        }
        static bool Unique(Dictionary<Folder,DesktopCell> result,int n)
        {
            return result.Count==n&&result.Values.All(c=>!c.Reserved)&&result.Values.Distinct().Count()==n;
        }
        static void Model()
        {
            var grid=new DesktopGrid(new[]{new Rect(0,0,1200,792),new Rect(-900,-98,900,650)},75,98,48,
                new List<IconSpot>{new IconSpot{Center=new Point(37,26)},new IconSpot{Center=new Point(112,26)},
                new IconSpot{Center=new Point(37,124)}});
            Check(grid.Cells[0].Center==new Point(37,26)&&grid.Cells[0].Reserved,"first Explorer grid centre and reserved cell");
            Check(grid.Nearest(new Point(40,23)).At==new Point(75,98),"blocked location resolves to free slot");
            Check(grid.Nearest(new Point(-863,-72)).At==new Point(-900,-98),"negative monitor origins");
            Check(grid.Nearest(new Point(1198,785)).At==new Point(1125,686),"last complete cell stays inside work area");
            var tiles=Enumerable.Range(0,8).Select(i=>At(i,3+i%4,2+i/4)).ToArray();
            var model=grid.Snap(tiles);
            var result=grid.Insert(model,tiles[6],model[tiles[2]]);
            Check(result[tiles[6]]==model[tiles[2]]&&Enumerable.Range(2,4).All(i=>result[tiles[i]]==model[tiles[i+1]]),
                "reference sequence: four neighbours move one slot, wrapping to next row");
            Check(result[tiles[0]]==model[tiles[0]]&&result[tiles[7]]==model[tiles[7]],"surrounding cells unaffected");
            result=grid.Insert(model,tiles[0],model[tiles[3]]);
            Check(Enumerable.Range(1,3).All(i=>result[tiles[i]]==model[tiles[i-1]]),"push right through three neighbours");
            result=grid.Insert(model,tiles[2],model[tiles[1]]);
            Check(result[tiles[2]]==model[tiles[1]]&&result[tiles[1]]==model[tiles[2]],"adjacent swap");
            result=grid.Insert(model,tiles[1],grid.Cells[0]);
            Check(result.All(k=>model[k.Key]==k.Value),"guard native icon cells");
            var island=At(8,14,7);model=grid.Snap(tiles.Concat(new[]{island}));
            result=grid.Insert(model,island,model[tiles[3]]);
            Check(result[tiles[3]].Column==7&&result[tiles[3]].Row==2&&result[island]==model[tiles[3]],
                "distant insertion only pushes local neighbour");
            var blank=grid.Nearest(new Point(712,418));
            result=grid.Insert(model,island,blank);
            Check(result[island]==blank&&tiles.All(t=>result[t]==model[t]),"open space does not pack distant tiles");
            var damaged=At(9,3,2);damaged.X+=3;damaged.Y+=5;
            var snap=grid.Snap(tiles.Concat(new[]{damaged,new Folder()}));
            Check(Unique(snap,10)&&tiles.All(t=>snap[t]==model[t]),"repair duplicate and unset coordinates without disturbing aligned neighbours");
            var rng=new Random(32971);
            for(int k=0;k<1600;k++){
                var source=model.Keys.ElementAt(rng.Next(model.Count));
                var dest=k%4==0?grid.Cells[rng.Next(grid.Cells.Count)]:model.Values.ElementAt(rng.Next(model.Count));
                model=grid.Insert(model,source,dest);
                if(!Unique(model,9)||(!dest.Reserved&&model[source]!=dest))throw new Exception("collision at "+k);
            }
            Check(true,"1600 randomized repeated placements remained unique");
            foreach(int size in new[]{32,48,96}){
                int dx=Math.Max(75,size+26),dy=size+50;
                Tile.SetMetrics(dx,dy,size);
                var native=new List<IconSpot>{new IconSpot{Center=new Point(dx/2,size/2+2)}};
                var desktop=new DesktopGrid(new[]{new Rect(0,0,1920,1080)},dx,dy,size,native);
                var aligned=desktop.Cells.First(c=>c.Column==2&&c.Row==3);
                Check(Tile.W<=dx&&Tile.H<=dy&&aligned.Center==new Point(dx/2+2*dx,size/2+2+dy*3)
                    &&desktop.Cells.Count(c=>c.Reserved)==1,"Explorer icon size "+size+" matches cell centres");
            }
            Tile.SetMetrics(75,98,48);
        }
        public static int Run()
        {
            Model();
            Console.WriteLine("Total {0} grid checks",count);
            return 0;
        }
    }
}
