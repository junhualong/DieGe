using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DieGe
{
    // Sample actual WPF clocks on hidden test windows. No cursor or desktop changes.
    internal static class TransitionChecks
    {
        static int passed;
        static void Check(bool pass,string label)
        {
            if(!pass)throw new InvalidOperationException(label);
            ++passed;Console.WriteLine("PASS "+label);
        }
        static Border Plate(Flyout w){return (Border)((Grid)w.Content).Children[0];}
        static Flyout Prepare(Organizer host,Tile tile)
        {
            var w=host.PreparePanel(tile,true);
            w.Left-=9200;w.Top-=4500;
            return w;
        }
        static void Exercise(Organizer host,Tile tile,string label)
        {
            var setup=Stopwatch.StartNew();
            var w=Prepare(host,tile);
            double constructed=setup.Elapsed.TotalMilliseconds;
            var panel=Plate(w);
            var times=new List<double>();
            var sw=new Stopwatch();
            double first=-1,prev=0,alpha=0,scale=0,last=-1;
            bool monotone=true,inside=true,closing=false;
            bool fullFlash=false;
            var src=tile.Slot(4);
            src.X-=9200+w.Left;src.Y-=4500+w.Top;
            double miss=Double.NaN;
            DependencyPropertyChangedEventHandler shown=delegate{
                if(!w.IsVisible)return;
                fullFlash=panel.Opacity!=0;
                var pt=panel.RenderTransform.Transform(new Point((w.Bounds.Width-4)/2,(w.Bounds.Height-4)/2));
                pt.Offset(panel.Margin.Left,panel.Margin.Top);
                miss=(pt-src).Length;
            };
            w.IsVisibleChanged+=shown;
            EventHandler frame=delegate{
                if(!w.IsVisible||!panel.IsArrangeValid)return;
                scale=panel.RenderTransform.Value.M11;
                var bounds=panel.TransformToAncestor(w).TransformBounds(new Rect(panel.RenderSize));
                inside &= bounds.Left>=-.6 && bounds.Top>=-.6 && bounds.Right<=w.ActualWidth+.6&&bounds.Bottom<=w.ActualHeight+.6;
                if(first<0)first=scale;
                if(!closing){
                    if(scale+1e-5<prev||panel.Opacity+1e-5<alpha)monotone=false;
                    if(Math.Abs(scale-prev)>.000001 && scale>.17)times.Add(sw.Elapsed.TotalMilliseconds);
                }else if(scale>prev+.00001||panel.Opacity>alpha+.00001)monotone=false;
                alpha=panel.Opacity;prev=scale;last=scale;
            };
            CompositionTarget.Rendering+=frame;
            try{
                sw.Start();
                w.Reveal(true);
                var show=sw.Elapsed.TotalMilliseconds;
                Diagnostics.Pump(435);
                Console.WriteLine("  build={0:F1}, show={1:F1} ms",constructed,show);
                Check(!fullFlash&&miss<.01&&first>=0&&first<.9,label+" initial frame starts at tile, no full-size flash");
                Check(last>.99999&&panel.CacheMode==null&&alpha==1&&panel.RenderTransform.Value.IsIdentity,
                      label+" settled at native size and opacity");
                Check(Application.Current.Windows.OfType<Window>().Count(t=>t.IsVisible)==1,
                      label+" only one visible animation window");
                Check(w.ContainsPoint(new Point(w.Bounds.Left+45,w.Bounds.Top+75))&&
                      !w.ContainsPoint(new Point(src.X+w.Left,src.Y+w.Top)),label+" panel hit area excludes source");
                if(times.Count>1){
                    var gaps=times.Zip(times.Skip(1),(a,b)=>b-a).OrderBy(v=>v).ToArray();
                    Console.WriteLine("{0}  Show={1:F1} ms, movement starts by {2:F1} ms, {3} sampled changes, last={4:F1} ms, median gap={5:F1} ms, max gap={6:F1} ms",
                        label,show,times.First(),times.Count,times.Last(),gaps[gaps.Length/2],gaps.Last());
                }
                Check(times.Count>=6,label+" multiple intermediate positions");
                closing=true;host.ClosePopup();Diagnostics.Pump(280);
                Check(monotone&&inside&&!w.IsVisible,label+" smooth direction, no clipping and closed");
            }finally{CompositionTarget.Rendering-=frame;w.IsVisibleChanged-=shown;if(w.IsVisible)w.Close();}
        }
        internal static int Run(string station)
        {
            var lib=SampleUi.Fixtures(station);
            var host=new Organizer(lib,false);
            Console.WriteLine("WPF tier {0}, animations {1}",RenderCapability.Tier>>16,Motion.Enabled);
            if(!Motion.Enabled)throw new Exception("animation disabled by the OS");
            var group=lib.Data.Folders[0];
            var tile=new Tile(host,group){Left=53,Top=304};
            var near=new Tile(host,lib.Data.Folders[1]){Left=315,Top=198};
            var right=new Tile(host,lib.Data.Folders[2]){Left=Shell.Primary.Right-82,Top=Shell.Primary.Bottom-97};
            host.Tiles.AddRange(new[]{tile,near,right});
            foreach(int left in new[]{225,315,405})
                host.Tiles.Add(new Tile(host,group){Left=left,Top=296});
            var timer=Stopwatch.StartNew();
            host.WarmPanel();
            Console.WriteLine("create hidden handle {0:F2} ms",timer.Elapsed.TotalMilliseconds);
            Diagnostics.Pump(160);
            Exercise(host,tile,"distant");
            Exercise(host,near,"near");
            Exercise(host,right,"bottom-right");
            Exercise(host,tile,"distant repeat");
            foreach(int wait in new[]{0,62,170}){
                var w=Prepare(host,tile);w.Reveal(true);
                if(wait>0)Diagnostics.Pump(wait);
                var panel=Plate(w);
                double before=panel.RenderTransform.Value.M11;
                host.ClosePopup();
                bool continuous=!w.IsVisible||Math.Abs(panel.RenderTransform.Value.M11-before)<.0001;
                Diagnostics.Pump(255);
                Check(continuous&&!w.IsVisible,"interrupt at "+wait+" ms and close without jump");
            }
            var first=Prepare(host,near);first.Reveal(true);
            Diagnostics.Pump(93);host.ClosePopup();Diagnostics.Pump(38);
            // Reopen on a simulated secondary desktop without showing the test on screen.
            var nextTile=new Tile(host,group){Left=tile.Left,Top=tile.Top};
            var next=Prepare(host,nextTile);next.Reveal(true);
            Diagnostics.Pump(400);
            Check(first==next&&next.Tile==nextTile&&next.IsVisible&&next.IsHitTestVisible&&next.AllowDrop&&
                Plate(next).RenderTransform.Value.IsIdentity,"rapid switch reuses one window with correct group and input");
            host.ClosePopup(false);
            var instant=Prepare(host,near);instant.Reveal(false);
            Check(Plate(instant).RenderTransform.Value.IsIdentity&&Plate(instant).Opacity==1,"non-animated refresh");
            host.ClosePopup();Diagnostics.Pump(260);
            Check(!Application.Current.Windows.OfType<Window>().Any(w=>w.IsVisible),"no residual windows");
            foreach(var t in host.Tiles)t.Close();
            nextTile.Close();
            Console.WriteLine("Total {0} transition checks",passed);
            return 0;
        }
    }
}
