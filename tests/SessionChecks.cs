using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace DieGe
{
    internal static class SessionChecks
    {
        static void Check(bool ok,string name){
            if(!ok)throw new InvalidOperationException("FAILED "+name);
            Console.WriteLine("PASS "+name);
        }
        static void Wait(int count,Func<bool> ok,string test){
            var sw=Stopwatch.StartNew();
            for(int i=0;i<count;i++){Diagnostics.Pump(75);if(ok()){Check(true,test+" ("+sw.ElapsedMilliseconds+" ms)");return;}}
            Check(false,test);
        }
        static bool Hidden(string p){return (File.GetAttributes(p)&FileAttributes.Hidden)!=0;}
        public static int Run(string station)
        {
            string d=Path.Combine(station,"desktop"),c=Path.Combine(station,"public"),s=Path.Combine(station,"store"),r=Path.Combine(station,"state");
            var p=Diagnostics.Make(d,"app.lnk");var q=Diagnostics.Make(c,"app.url");
            string exe=Path.Combine(d,"app.exe"),dir=Path.Combine(d,"My.folder.v1");
            string outside=Path.Combine(station,"not-a-desktop.exe");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"untouched.txt"),"preserve");
            File.Copy(Path.Combine(Path.GetDirectoryName(typeof(Library).Assembly.Location),"LaunchProbe.exe"),exe);
            File.WriteAllText(outside,"outside");
            Func<Library> reload=()=>new Library(r,d,s,c);
            var lib=reload();
            lib.Data.Sync.OriginalPaths=false;
            var group=new Folder{Name="一",X=900,Y=588};
            var attr=File.GetAttributes(dir);
            var bits=File.GetAttributes(exe);
            Check(!lib.CanCollect(outside)&&!lib.CanCollect(station),"restrict exe and folder to the desktop");
            Check(DesktopPicker.Available(lib,"全部",c).Count==4,"picker includes desktop programs and directories");
            lib.Insert(group,new[]{p,q,exe,dir},0);
            Check(!File.Exists(p)&&!File.Exists(q)&&lib.All.Count(lib.Stored)==2,"both shortcut stores retained");
            Check(Hidden(exe)&&Hidden(dir)&&File.Exists(exe)&&Directory.Exists(dir),"in-place hide");
            Check(lib.All.Count(lib.InPlace)==2&&lib.All.All(lib.Present),"identity and launch paths");
            Check(group.Items.Last().Label=="My.folder.v1","folder name with periods");
            Check(lib.All.Where(lib.InPlace).All(i=>Art.Icon(i.FileName)!=null),"real icons for program and directory");
            var launch=new Organizer(lib,false);
            string marker=Path.Combine(d,"launched.txt");
            launch.Launch(lib.All.First(i=>i.FileName==exe));
            Wait(35,()=>File.Exists(marker)&&File.ReadAllLines(marker).SequenceEqual(new[]{exe,d}),"launch hidden program with original path and working directory");
            Check(File.ReadAllText(Path.Combine(dir,"untouched.txt"))=="preserve"&&!Hidden(Path.Combine(dir,"untouched.txt")),"child not modified");
            Check(DesktopPicker.Available(lib,"全部",c).Count==0,"already managed items excluded");
            string[] ids=lib.All.Select(i=>i.Id).ToArray();
            var original=lib.All.Select(i=>i.FileName).ToArray();
            File.WriteAllText(p,"independent new file");
            for(int cycle=0;cycle<3;cycle++){
                Check(lib.ShowDesktop().Count==0,"show collection on exit "+cycle);
                Check(lib.All.Where(lib.Stored).All(i=>!File.Exists(i.FileName)&&File.Exists(i.OnExit.Path))&&
                    File.ReadAllText(p)=="independent new file","collision-safe exit "+cycle);
                Check(File.GetAttributes(dir)==attr&&File.GetAttributes(exe)==bits,"prior flags restored "+cycle);
                Check(lib.ShowDesktop().Count==0&&Directory.GetFiles(d,"*.lnk").Length==2,"repeated exit idempotent "+cycle);
                lib=reload();
                Check(lib.Resume().Count==0&&lib.All.All(lib.Present)&&lib.All.All(i=>i.OnExit==null)&&Hidden(exe)&&Hidden(dir),"restart recollects all "+cycle);
                Check(lib.All.Select(i=>i.Id).SequenceEqual(ids)&&lib.All.Select(i=>i.FileName).SequenceEqual(original)&&
                    lib.Data.Folders.Single().X==900&&lib.Data.Folders.Single().Y==588,"order identities and placement "+cycle);
            }
            lib.Remove(lib.All.Single(i=>i.FileName==exe));
            Check(File.GetAttributes(exe)==bits&&Hidden(dir),"drag program out restores only it");
            lib.Remove(lib.All.Single(i=>i.FileName==dir));
            Check(File.GetAttributes(dir)==attr&&lib.All.Count()==2,"restore folder at original path");
            lib.ShowDesktop();
            var changed=lib.All.First().OnExit.Path;
            File.WriteAllText(changed,"changed while quit");
            lib=reload();
            Check(lib.Resume().Count==1&&File.ReadAllText(changed)=="changed while quit","do not take an edited shortcut");
            string preserved=lib.All.First().Id;
            lib.Insert(lib.Data.Folders.First(),new[]{changed},0);
            Check(lib.All.Count()==2&&lib.All.First().Id==preserved&&lib.All.First().OnExit==null&&
                !File.Exists(changed)&&File.ReadAllText(lib.All.First().FileName)=="changed while quit","manual re-add reuses record without a duplicate");
            lib.ShowDesktop();changed=lib.All.First().OnExit.Path;
            File.WriteAllText(changed,"another edit");lib=reload();lib.Resume();
            lib.Remove(lib.All.First(),true);
            Check(!lib.All.Any()&&File.Exists(q),"missing record removal still dissolves singleton");
            var other=Diagnostics.Make(d,"independent.url");
            lib.Insert(new Folder{Name="原位",X=315,Y=632},new[]{exe,dir},0);
            lib.Remove(lib.All.First());
            Check(!Hidden(dir)&&!Hidden(exe)&&lib.Data.Folders.Count==0,"last local item unhidden on dissolution");
            var t=new Folder{Name="混合",X=225,Y=300};
            lib.Insert(t,new[]{dir,other},0);
            lib.Dissolve(t);
            Check(File.Exists(other)&&!Hidden(dir),"dissolve mixed group");
            var a=Diagnostics.Make(d,"first.url");var b=Diagnostics.Make(d,"second.url");
            var host=new Organizer(lib,false);
            lib.Insert(t,new[]{a,b},0);host.Rebuild();Diagnostics.Pump(100);
            var tile=host.Tiles.Single();
            var effect=Diagnostics.Raise(tile,UIElement.PreviewDropEvent,new Point(32,20),dir,exe);
            Diagnostics.Pump(440);
            Check(effect==DragDropEffects.Link&&t.Items.Count==4&&Hidden(dir)&&Hidden(exe),"tile drop collects both local types");
            host.RemoveItem(t.Items[2]);host.RemoveItem(t.Items[2]);Diagnostics.Pump(285);
            Check(!Hidden(dir)&&!Hidden(exe),"tile drag out restores both local types");
            foreach(var w in host.Tiles.ToList())w.Close();
            lib.Dissolve();
            lib.Insert(new Folder{Name="替换"},new[]{dir,exe},0);
            lib.ShowDesktop();
            File.Move(exe,Path.Combine(station,"saved-test.exe"));
            File.WriteAllText(exe,"replacement");
            lib=reload();
            Check(lib.Resume().Count==1&&!Hidden(exe)&&Hidden(dir),"replaced executable is never hidden or launched");
            lib.ShowDesktop();
            File.SetAttributes(dir,attr);File.SetAttributes(exe,bits);
            return 0;
        }
    }
}
