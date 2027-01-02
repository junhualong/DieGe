using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace DieGe
{
    // All files, including update and removal fixtures, live in Diagnostics' private station.
    internal static class DailyChecks
    {
        static int passed,failed;
        static void Check(bool ok,string name)
        {
            if(ok)passed++;else failed++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        }
        static void Trial(string name,Action run)
        {
            try{run();}catch(Exception ex){failed++;Console.WriteLine("FAIL "+name+" "+ex);}
        }
        static Library Open(string dir)
        {
            foreach(var sub in new[]{"desk","shared","bin"})Directory.CreateDirectory(Path.Combine(dir,sub));
            return new Library(Path.Combine(dir,"state"),Path.Combine(dir,"desk"),Path.Combine(dir,"bin"),Path.Combine(dir,"shared"));
        }
        static bool Hidden(string path){return (File.GetAttributes(path)&FileAttributes.Hidden)!=0;}
        static Folder Group(Library lib,string id,int n)
        {
            var folder=new Folder{Name=id,X=225,Y=294};
            var files=Enumerable.Range(0,n).Select(k=>Diagnostics.Make(lib.Desktop,id+"-"+k+".url")).ToArray();
            lib.Insert(folder,files,0);
            return folder;
        }
        static void Scan(Library lib,int second)
        {
            var scan=new SyncScan();
            var items=lib.All.ToArray();
            lib.ApplySync(items,items.Select(scan.Read).ToArray(),new DateTime(2027,1,2,0,0,0,DateTimeKind.Utc).AddSeconds(second));
        }
        static void Bulk(string dir,int n,int[] lost,int[] order,bool auto)
        {
            var lib=Open(dir);var group=Group(lib,"mix",n);
            int j=0;foreach(var item in group.Items)item.Alias="alias"+j++;
            lib.Save();
            var all=group.Items.ToArray();
            var bytes=all.Select(i=>File.ReadAllBytes(i.FileName)).ToArray();
            foreach(int k in lost)File.Delete(all[k].FileName);
            Scan(lib,0);Scan(lib,60);Scan(lib,122);
            if(lib.Data.Recent.Count!=lost.Length)throw new Exception("batch was not committed");
            foreach(int k in order){
                lib=Open(dir);
                if(auto){File.WriteAllBytes(all[k].FileName,bytes[k]);lib.Reconnect();}
                else lib.RestoreRecent(lib.Data.Recent.Single(r=>r.Item.Id==all[k].Id));
            }
            lib=Open(dir);
            var after=lib.Data.Folders.Single();
            string label="batch "+(auto?"auto":"manual")+" "+n+" recover "+String.Join(",",order);
            Check(after.Id==group.Id&&after.X==225&&after.Y==294&&lib.Data.Recent.Count==0&&
                after.Items.Count==n&&lib.All.All(i=>lib.Present(i)&&Hidden(i.FileName)&&
                bytes[Array.FindIndex(all,z=>z.Id==i.Id)].SequenceEqual(File.ReadAllBytes(i.FileName))),label+" identity and content");
            Check(after.Items.Select(i=>i.Id).SequenceEqual(all.Select(i=>i.Id))&&
                after.Items.Select(i=>i.Alias).SequenceEqual(all.Select(i=>i.Alias)),label+" order, got "+String.Join(",",after.Items.Select(i=>i.Alias)));
        }
        static void UpdatingPair(string dir,bool transfer)
        {
            var lib=Open(dir);var source=Group(lib,"source",2);var dest=Group(lib,"dest",2);
            var updating=source.Items.First();var dragged=source.Items.Last();
            var original=File.ReadAllBytes(updating.FileName);
            var backup=Path.Combine(lib.StateDir,"同步副本",updating.Id+".bin");
            File.Delete(updating.FileName);Scan(lib,1);
            bool blocked=false;
            try{
                if(transfer)lib.Transfer(dragged,dest,1);
                else lib.Remove(dragged);
            }catch(IOException){blocked=true;}
            var label=transfer?"cross group":"drag out";
            lib=Open(dir);
            Check(blocked&&lib.All.Count()==4&&lib.Data.Folders.Count==2&&lib.All.Any(i=>i.Id==updating.Id)&&
                File.Exists(backup)&&Hidden(dragged.FileName),"update during "+label+" keeps pair and backup");
            File.WriteAllBytes(updating.FileName,original);Scan(lib,40);lib.Reconnect();
            lib=Open(dir);
            Check(lib.All.Any(i=>i.Id==updating.Id&&lib.Present(i)&&Hidden(i.FileName))&&lib.Data.Recent.Count==0,
                "rapid update recovers after "+label);
        }
        static void FailedEdit(string dir)
        {
            var lib=Open(dir);var group=Group(lib,"saved",3);
            var before=File.ReadAllBytes(lib.StateFile);
            var beforeCache=Directory.GetFiles(Path.Combine(lib.StateDir,"同步副本")).Length;
            var item=Diagnostics.Make(lib.Desktop,"extra.url");
            bool failedSave=false;
            using(File.Open(lib.StateFile+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
                try{lib.Insert(group,new[]{item},1);}catch(IOException){failedSave=true;}
            }
            Check(failedSave&&!Hidden(item)&&before.SequenceEqual(File.ReadAllBytes(lib.StateFile))&&group.Items.Count==3,"locked layout cancels insert without losing files");
            Check(Directory.GetFiles(Path.Combine(lib.StateDir,"同步副本")).Length==beforeCache,"failed insert leaves no untracked recovery copy");
            lib.Insert(group,new[]{item},1);
            Check(Open(dir).All.Count()==4&&Hidden(item),"retry insert after temporary save failure");
        }
        static void ScanWriteConflict(string dir)
        {
            var lib=Open(dir);var group=Group(lib,"rename",3);
            var original=group.Items.First().FileName;
            string moved=Path.Combine(lib.Desktop,"changed-name.url");
            File.Move(original,moved);
            bool locked=false;
            using(File.Open(lib.StateFile+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
                try{Scan(lib,0);}catch(IOException){locked=true;}
            }
            Check(locked&&lib.All.First().FileName==Open(dir).All.First().FileName,"layout lock does not split memory and disk on rename");
            Scan(lib,2);lib=Open(dir);
            Check(lib.All.First().FileName==moved&&lib.Present(lib.All.First()),"retry rename after lock released survives restart");
        }
        static void MoveAndSave(string dir)
        {
            var lib=Open(dir);var a=Group(lib,"A",3);var b=Group(lib,"B",2);
            var files=lib.All.ToDictionary(i=>i.FileName,i=>Library.Digest(i.FileName));var before=File.ReadAllBytes(lib.StateFile);
            bool rolled=false;
            using(File.Open(lib.StateFile+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
                try{lib.Transfer(b.Items[1],a,1);}catch(IOException){rolled=true;}
            }
            Check(rolled&&lib.All.All(i=>Hidden(i.FileName))&&before.SequenceEqual(File.ReadAllBytes(lib.StateFile))&&b.Items.Count==2&&a.Items.Count==3,
                "locked layout rolls back group transfer including singleton visibility");
            var id=b.Items.Last().Id;var sibling=b.Items.First().FileName;
            lib.Transfer(b.Items.Last(),a,1);lib=Open(dir);
            Check(lib.Data.Folders.Count==1&&lib.All.ElementAt(1).Id==id&&!Hidden(sibling)&&lib.All.All(i=>Hidden(i.FileName)),"retry transfer keeps normal dissolution");
            lib.Dissolve();
            Check(files.All(p=>!Hidden(p.Key)&&p.Value==Library.Digest(p.Key)),"all originals remain byte-identical after edits");
        }
        static void Rounds(string dir)
        {
            var lib=Open(dir);var random=new Random(261);
            for(int n=0;n<8;n++)Group(lib,"round"+n,5);
            var initial=lib.All.ToDictionary(i=>i.Id,i=>i.FileName);
            for(int i=0;i<300;i++){
                var source=lib.Data.Folders.Where(g=>g.Items.Count>2).OrderBy(g=>random.Next()).First();
                var item=source.Items[random.Next(source.Items.Count)];
                var target=lib.Data.Folders[random.Next(lib.Data.Folders.Count)];
                lib.Transfer(item,target,random.Next(target.Items.Count+1));
                if(i%13==0){
                    var ids=lib.All.Select(s=>s.Id).ToArray();
                    if(lib.ShowDesktop().Count!=0||initial.Values.Any(Hidden))throw new Exception("exit");
                    lib=Open(dir);
                    if(lib.Resume().Count!=0||!ids.SequenceEqual(lib.All.Select(s=>s.Id))||!lib.All.All(s=>initial[s.Id]==s.FileName&&lib.Present(s)&&Hidden(s.FileName)))
                        throw new Exception("resume "+i);
                }
            }
            Check(lib.Data.Folders.Count==8&&lib.All.Count()==40&&lib.All.Select(i=>i.Id).Distinct().Count()==40,"300 transfers and 24 exit/resume cycles");
        }
        static void UpdateDuringLock(string dir)
        {
            var lib=Open(dir);
            var pathA=Path.Combine(dir,"current.txt");
            var pathB=Path.Combine(dir,"next.txt");
            File.WriteAllText(pathA,"v1");File.WriteAllText(pathB,"v2");
            var file=Path.Combine(lib.Desktop,"item.url");
            var old=System.Text.Encoding.ASCII.GetBytes("[InternetShortcut]\r\nURL="+new Uri(pathA).AbsoluteUri+"\r\n");
            var updated=System.Text.Encoding.ASCII.GetBytes("[InternetShortcut]\r\nURL="+new Uri(pathB).AbsoluteUri+"\r\n");
            File.WriteAllBytes(file,old);
            lib.Insert(new Folder{Name="update"},new[]{file,Diagnostics.Make(lib.Common,"B.url")},0);
            Scan(lib,0);
            var item=lib.All.First();var original=item.LocalIcon;
            var copy=Path.Combine(lib.StateDir,"同步副本",item.Id+".bin");
            using(var writer=File.Open(file,FileMode.Open,FileAccess.Write,FileShare.None)){
                writer.SetLength(0);Scan(lib,5);
                Check(lib.All.Count()==2&&File.ReadAllBytes(copy).SequenceEqual(old)&&!lib.PendingSync,"scanner skips a locked shortcut mid-update");
                writer.Write(updated,0,updated.Length);
            }
            bool threw=false;
            using(File.Open(lib.StateFile+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
                try{Scan(lib,7);}catch(IOException){threw=true;}
            }
            Check(threw&&item.LocalIcon==original&&File.ReadAllBytes(copy).SequenceEqual(old)&&
                Open(dir).All.First().LocalIcon.Hash==original.Hash,"failed update save keeps the previous recovery bytes and metadata");
            Scan(lib,9);lib=Open(dir);
            Check(lib.All.First().LocalIcon.Hash==Library.Digest(file)&&File.ReadAllBytes(copy).SequenceEqual(updated)&&
                Directory.GetFiles(Path.GetDirectoryName(copy)).Length==2&&lib.All.All(i=>lib.Present(i)&&Hidden(i.FileName)),
                "retry saves latest content and clears only temporary copies");
        }
        static void Staggered(string dir,bool expire)
        {
            var lib=Open(dir);var group=Group(lib,"series",6);var all=group.Items.ToArray();
            File.Delete(all[1].FileName);Scan(lib,0);Scan(lib,60);Scan(lib,123);
            File.Delete(all[3].FileName);Scan(lib,86400);Scan(lib,86460);Scan(lib,86523);
            lib=Open(dir);
            if(lib.Data.Recent.Count!=2)throw new Exception("expected two removal records");
            if(expire){
                var at=lib.Data.Recent.Min(r=>r.AtUtc).AddDays(30);
                bool failedSave=false;
                using(File.Open(lib.StateFile+".tmp",FileMode.Create,FileAccess.Write,FileShare.None)){
                    try{lib.Expire(at);}catch(IOException){failedSave=true;}
                }
                Check(failedSave&&lib.Data.Recent.Count==2&&Directory.GetFiles(Path.Combine(lib.StateDir,"同步副本")).Length==6,
                    "expiration with unwritable layout preserves all recovery copies");
                lib.Expire(at);
            }else lib.RestoreRecent(lib.Data.Recent.Single(r=>r.Item.Id==all[1].Id));
            lib=Open(dir);lib.RestoreRecent(lib.Data.Recent.Single(r=>r.Item.Id==all[3].Id));
            lib=Open(dir);
            Check(lib.All.Select(i=>i.Id).SequenceEqual(all.Where(i=>!expire||i!=all[1]).Select(i=>i.Id))&&
                lib.Data.Recent.Count==0&&lib.All.All(i=>lib.Present(i)&&Hidden(i.FileName)),
                expire?"staggered restoration after earlier recovery expires":"staggered restoration after earlier item returns first");
        }
        static void LegacyOrder(string dir)
        {
            var lib=Open(dir);var group=Group(lib,"prior",5);
            var all=group.Items.ToArray();
            File.Delete(all[0].FileName);File.Delete(all[2].FileName);
            Scan(lib,0);Scan(lib,65);Scan(lib,130);
            var doc=new System.Xml.XmlDocument();doc.Load(lib.StateFile);
            foreach(System.Xml.XmlNode n in doc.SelectNodes("//SyncRemoval/Rank"))n.ParentNode.RemoveChild(n);
            doc.Save(lib.StateFile);lib=Open(dir);
            foreach(var record in lib.Data.Recent.ToArray())lib.RestoreRecent(record);
            Check(Open(dir).All.Select(i=>i.Id).SequenceEqual(all.Select(i=>i.Id)),"restore previous version's batch without rank metadata");
        }
        static void MixedRecovery(string dir,int mode)
        {
            // Simulate two batches recorded before the upgrade, followed by
            // a new removal after the user reopens the same desktop.
            var lib=Open(dir);var group=Group(lib,"migrate",8);
            var all=group.Items.ToArray();
            File.Delete(all[1].FileName);File.Delete(all[4].FileName);
            Scan(lib,0);Scan(lib,60);Scan(lib,121);
            File.Delete(all[3].FileName);
            Scan(lib,180);Scan(lib,240);Scan(lib,301);
            var xml=new System.Xml.XmlDocument();xml.Load(lib.StateFile);
            foreach(System.Xml.XmlNode n in xml.SelectNodes("//SyncRemoval/Rank"))n.ParentNode.RemoveChild(n);
            xml.Save(lib.StateFile);
            lib=Open(dir);
            File.Delete(all[6].FileName);Scan(lib,360);Scan(lib,420);Scan(lib,481);
            var order=mode==0?new[]{1,3,4,6}:mode==1?new[]{6,4,3,1}:new[]{4,6,1,3};
            foreach(int k in order){
                lib=Open(dir);
                lib.RestoreRecent(lib.Data.Recent.Single(r=>r.Item.Id==all[k].Id));
            }
            lib=Open(dir);
            Check(lib.Data.Recent.Count==0&&lib.Data.Folders.Single().Id==group.Id&&
                lib.All.Select(i=>i.Id).SequenceEqual(all.Select(i=>i.Id))&&
                lib.All.All(i=>lib.Present(i)&&Hidden(i.FileName)),
                "preserve order across pre-upgrade batches and 2.6.2 recovery "+mode);
        }
        static void RetryPair(string dir)
        {
            var lib=Open(dir);var group=Group(lib,"retry",2);var target=Group(lib,"target",3);
            var pair=group.Items.ToArray();var moved=Path.Combine(dir,"while updating.url");
            File.Move(pair[0].FileName,moved);
            try{lib.Transfer(pair[1],target,0);}catch(IOException){}
            File.Move(moved,pair[0].FileName);Scan(lib,1);
            if(lib.Locate(pair[1])==group)lib.Transfer(pair[1],target,0);
            Check(lib.Data.Folders.Count==1&&!Hidden(pair[0].FileName)&&Hidden(pair[1].FileName)&&
                lib.All.First().Id==pair[1].Id&&lib.All.Count()==4,"retry after update completes dissolves original pair normally");
        }

        static void RandomGrid()
        {
            var random=new Random(1148);int total=0;
            foreach(var screens in new[]{new[]{new Rect(0,0,1366,728)},new[]{new Rect(-1280,0,1280,984),new Rect(0,0,1920,1030)},new[]{new Rect(0,0,1920,1040),new Rect(1920,-400,1200,1880)}}){
                var grid=new DesktopGrid(screens,75,98,48,new List<IconSpot>());
                foreach(var c in grid.Cells)c.Reserved=random.Next(6)==0;
                var free=grid.Cells.Where(c=>!c.Reserved).ToArray();
                var folders=Enumerable.Range(0,48).Select(i=>new Folder{Name="tile"+i}).ToArray();
                var plan=grid.Snap(folders);
                for(int j=0;j<1000;j++){
                    var source=folders[random.Next(folders.Length)];var to=free[random.Next(free.Length)];
                    var next=grid.Insert(plan,source,to);
                    if(next[source]!=to||next.Count!=folders.Length||next.Values.Distinct().Count()!=folders.Length||
                        next.Values.Any(c=>c.Reserved||!screens[c.Screen].Contains(new Rect(c.At,new Size(Tile.W,Tile.H)))))
                        throw new Exception("bad grid at "+total);
                    plan=next;total++;
                }
            }
            Check(total==3000,"3000 seeded insertions across single, left and portrait work areas, no collisions or reserved cells");
        }
        static void Button(UIElement el,bool down)
        {
            el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=down?UIElement.MouseLeftButtonDownEvent:UIElement.MouseLeftButtonUpEvent,Source=el});
        }
        static void Click(Tile t){Button(t,true);Button(t,false);}
        static bool NoPreview(Organizer h)
        {
            return !h.Busy&&!h.InDrag&&!h.GridMoving&&Mouse.Captured==null&&
                !Application.Current.Windows.OfType<CellGuide>().Any(g=>g.IsVisible);
        }
        static void PressScenarios(string dir)
        {
            var lib=Open(dir);var a=Group(lib,"audio",5);var b=Group(lib,"files",2);
            b.X=a.X+75;lib.Save();
            var before=File.ReadAllBytes(lib.StateFile);
            var host=new Organizer(lib,false);
            foreach(var group in lib.Data.Folders){
                var t=new Tile(host,group){Left=group.X,Top=group.Y,Opacity=.03};
                host.Tiles.Add(t);t.Show();
            }
            var first=host.Tiles[0];var other=host.Tiles[1];
            host.WarmPanel();
            var panel=(Flyout)typeof(Organizer).GetField("shared",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);
            panel.Opacity=.03;
            var poll=new DesktopDrop(host){Suspended=true};
            try{
                Diagnostics.Pump(80);
                // Let a delayed MouseUp run inside Explorer's message loop.
                host.BeforeMoveReady=()=>{
                    Motion.After(110,()=>Button(first,false));
                    Diagnostics.Pump(160);
                };
                Button(first,true);first.MovePressed(new Vector(14,0));
                host.BeforeMoveReady=null;Diagnostics.Pump(60);
                Check(host.Popup==panel&&panel.Tile==first&&NoPreview(host),"release during delayed startup grid read toggles only once");
                host.ClosePopup(false);
                Button(first,true);host.CheckHeldInput(true,false);Diagnostics.Pump(190);host.CheckHeldInput(true,false);
                Check(first.IsMouseCaptured&&host.Popup==null&&!host.InDrag,"stationary long press remains captured while button is down");
                host.CheckHeldInput(false,false);Button(first,false);Diagnostics.Pump(44);
                Check(host.Popup==panel&&panel.Tile==first&&NoPreview(host),"queued mouse-up after long press still opens once");
                host.ClosePopup(false);
                Button(first,true);host.CheckHeldInput(true,true);
                Check(NoPreview(host)&&host.Popup==null,"Escape before drag cancels without opening a collection");
                if(first.IsMouseCaptured)first.ReleaseMouseCapture();
                poll.Start();Diagnostics.Pump(120);
                Button(first,true);first.MovePressed(new Vector(4,0));
                if(!first.IsMouseCaptured)throw new Exception("capture not acquired");
                Diagnostics.Pump(420);
                Check(NoPreview(host)&&host.Popup==null,"missed release before drag threshold clears capture and does not open");
                if(first.IsMouseCaptured)first.ReleaseMouseCapture();
                Click(other);Diagnostics.Pump(36);
                Check(host.Popup==panel&&panel.Tile==other&&panel.IsVisible&&NoPreview(host),"next tile opens normally");
                var cells=(List<Border>)typeof(Flyout).GetField("cells",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(panel);
                var entry=cells.First();Button(entry,true);
                if(!entry.IsMouseCaptured)throw new Exception("item capture not acquired");
                Diagnostics.Pump(420);
                Check(NoPreview(host)&&host.Popup==panel&&panel.IsVisible,"missed release of a shortcut inside open panel clears capture without launching");
                if(entry.IsMouseCaptured)entry.ReleaseMouseCapture();
                host.ClosePopup(false);
                int ok=0;
                for(int i=0;i<40;i++){
                    var t=host.Tiles[i%2];
                    Button(t,true);t.MovePressed(new Vector(i%9,0));Button(t,false);
                    Diagnostics.Pump(8);
                    if(host.Popup==panel&&panel.Tile==t&&panel.IsVisible&&panel.IsHitTestVisible&&
                        panel.AllowDrop&&NoPreview(host)&&cells.Count==t.Group.Items.Count&&
                        cells.Select(c=>c.Tag).SequenceEqual(t.Group.Items.Cast<object>()))ok++;
                    Click(t);
                    if(host.Popup!=null)throw new Exception("toggle did not close");
                    Diagnostics.Pump(8);
                }
                Diagnostics.Pump(420);
                Check(ok==40&&!panel.IsVisible&&NoPreview(host)&&Frames.Count==0,"40 interrupted open/close cycles reuse correct contents and leave no timer");
                Button(first,true);first.MovePressed(new Vector(75,0));host.CheckHeldInput(true,true);Diagnostics.Pump(270);
                Check(NoPreview(host)&&first.Left==a.X&&other.Left==b.X,"Escape cleanup followed by an immediate new click");
                Click(other);Diagnostics.Pump(100);
                Check(host.Popup!=null&&host.Popup.Tile==other&&NoPreview(host),"other tile still usable");
                host.ClosePopup(false);
                Check(File.ReadAllBytes(lib.StateFile).SequenceEqual(before),"interrupted input never mutates disk layout");
            }finally{
                if(Mouse.Captured!=null)Mouse.Capture(null);
                host.CancelHeldTile();host.ClosePopup(false);poll.Dispose();
                foreach(var t in host.Tiles)t.Close();
                lib.ShowDesktop();
            }
        }

        public static int Run(string station,bool ui)
        {
            if(ui)Trial("input",()=>PressScenarios(Path.Combine(station,"click")));
            else{
                Trial("batch1",()=>Bulk(Path.Combine(station,"batch1"),5,new[]{1,3},new[]{3,1},true));
                Trial("batch2",()=>Bulk(Path.Combine(station,"batch2"),3,new[]{0,1},new[]{1,0},false));
                Trial("batch3",()=>Bulk(Path.Combine(station,"batch3"),6,new[]{1,3,4},new[]{1,4,3},true));
                Trial("update-out",()=>UpdatingPair(Path.Combine(station,"pair1"),false));
                Trial("update-transfer",()=>UpdatingPair(Path.Combine(station,"pair2"),true));
                Trial("insert",()=>FailedEdit(Path.Combine(station,"insert")));
                Trial("rename",()=>ScanWriteConflict(Path.Combine(station,"rename")));
                Trial("transfer",()=>MoveAndSave(Path.Combine(station,"transfer")));
                Trial("cycles",()=>Rounds(Path.Combine(station,"cycles")));
                Trial("grid",RandomGrid);
                Trial("rewrite",()=>UpdateDuringLock(Path.Combine(station,"rewrite")));
                Trial("staggered",()=>Staggered(Path.Combine(station,"staggered"),false));
                Trial("expire",()=>Staggered(Path.Combine(station,"expire"),true));
                Trial("legacy",()=>LegacyOrder(Path.Combine(station,"legacy")));
                Trial("retry",()=>RetryPair(Path.Combine(station,"retry")));
                for(int mode=0;mode<3;mode++)
                    Trial("mixed"+mode,()=>MixedRecovery(Path.Combine(station,"mixed"+mode),mode));
            }
            Console.WriteLine("Checks: "+passed+" passed, "+failed+" failed");
            return failed==0?0:1;
        }
    }
}
