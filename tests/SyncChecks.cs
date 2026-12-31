using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows;

namespace DieGe
{
    internal static class SyncChecks
    {
        static int count;
        static void Check(bool ok,string label)
        {
            if(!ok)throw new Exception("FAILED "+label);
            Console.WriteLine("PASS  "+label);count++;
        }
        static bool Hidden(string path){return (File.GetAttributes(path)&FileAttributes.Hidden)!=0;}
        static Library Open(string root)
        {
            foreach(var d in new[]{"personal","public","store"})Directory.CreateDirectory(Path.Combine(root,d));
            return new Library(Path.Combine(root,"state"),Path.Combine(root,"personal"),Path.Combine(root,"store"),Path.Combine(root,"public"));
        }
        static readonly DateTime start=new DateTime(2026,12,1,10,0,0,DateTimeKind.Utc);
        static bool Tick(Library lib,double min,string product="registered",Func<SyncScan> final=null,
            Func<string,LinkReport> steam=null)
        {
            Func<SyncScan> create=()=>new SyncScan(new ShortcutCheck(steam),(target,prior)=>product);
            var scan=create();var items=lib.All.ToArray();
            var observed=items.Select(scan.Read).ToArray();
            for(int i=0;i<items.Length;i++)items[i].Report=observed[i].Report;
            return lib.ApplySync(items,observed,start.AddMinutes(min),final??create);
        }
        static void Migration(string root)
        {
            var lib=Open(root);
            var a=Diagnostics.Make(lib.Desktop,"local.lnk");
            var b=Diagnostics.Make(lib.Common,"global.url");
            var c=Directory.CreateDirectory(Path.Combine(lib.Desktop,"folder")).FullName;
            var group=new Folder{Name="我的收藏",X=225,Y=360};
            var bytes=File.ReadAllBytes(a);
            lib.Data.Sync.OriginalPaths=false;
            lib.Insert(group,new[]{a,b,c},0);group.Items[1].Alias="旧名字";lib.Save();
            var ids=lib.All.Select(i=>i.Id).ToArray();
            Check(!File.Exists(a)&&!File.Exists(b)&&Hidden(c),"2.5 physical store fixture");
            Check(lib.ShowDesktop().Count==0&&File.Exists(b),"2.5 exit before migration");
            // Remove 2.6 fields to exercise the same schema as the old release.
            var xml=new System.Xml.XmlDocument();xml.Load(lib.StateFile);
            foreach(System.Xml.XmlNode n in xml.SelectNodes("/Layout/Sync|/Layout/Recent|//Folder/Id|//LocalIcon/Link"))
                n.ParentNode.RemoveChild(n);
            xml.Save(lib.StateFile);
            lib=Open(root);
            Check(lib.Data.Sync.OriginalPaths&&lib.Data.Sync.Deleted&&lib.Data.Sync.Uninstalled&&
                lib.Data.Sync.Steam&&!lib.Data.Sync.Notify,"old layout loads conservative sync defaults");
            Check(!lib.Resume().Any()&&lib.All.All(lib.InPlace)&&lib.All.All(lib.Present),"migrate personal and public shortcuts in place");
            group=lib.Data.Folders.Single();
            Check(group.Name=="我的收藏"&&group.X==225&&group.Y==360&&group.Items[1].Alias=="旧名字"&&
                group.Items.Select(i=>i.Id).SequenceEqual(ids),"positions, aliases, order and item IDs preserved");
            Check(Hidden(a)&&Hidden(b)&&Hidden(c)&&File.ReadAllBytes(a).SequenceEqual(bytes),"exact desktop bytes and folder retained");
            Check(lib.All.All(i=>i.OnExit==null)&&lib.All.Count(lib.IsLink)==2&&group.Items[0].FileName==a&&
                group.Items[1].FileName==b,"no pending return or temporary alias");
            Check(!lib.CanCollect(a)&&!DesktopPicker.Available(lib,"新增",lib.Common).Any(),"no duplicate collection via picker");
            string identity=Library.Identity(a);
            for(int n=0;n<2;n++){
                Check(lib.ShowDesktop().Count==0&&!Hidden(a)&&!Hidden(b)&&!Hidden(c),"exit restores attributes without moving links");
                lib=Open(root);Check(!lib.Resume().Any()&&Hidden(a)&&Library.Identity(a)==identity,"restart reuses exact file identity");
            }
            var host=new Organizer(lib,false);
            host.Launch(lib.All.First());
            var marker=Path.Combine(Directory.GetParent(root).FullName,"probe-ok");
            for(int n=0;n<50&&!File.Exists(marker);n++)Diagnostics.Pump(50);
            Check(File.Exists(marker),"launch in-place .lnk keeps embedded arguments and working directory");
            lib.Remove(lib.All.ElementAt(1));
            Check(!Hidden(b)&&Hidden(a)&&Hidden(c),"drag out only removes the selected link flags");
            lib.Dissolve();
            Check(!Hidden(a)&&!Hidden(c)&&lib.All.Count()==0,"normal dissolution unhides remaining items");
            lib.Data.Sync.OriginalPaths=false;
            lib.Insert(new Folder{Name="旧收纳"},new[]{a,b},0);
            lib.Data.Sync.OriginalPaths=true;lib.Save();
            lib=Open(root);lib.Resume();
            Check(lib.All.All(lib.IsLink)&&Hidden(a)&&Hidden(b),"interrupted 2.5 exit also migrates when paths are free");
            lib.ShowDesktop();
        }
        static void Updates(string root)
        {
            var lib=Open(root);
            var group=new Folder{Name="升级",X=75,Y=144};
            var app=Path.Combine(root,"app-1.2.3","upgrade.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(app));File.WriteAllText(app,"exe");
            var a=ShortcutChecks.MakeLink(Path.Combine(lib.Desktop,"软件.lnk"),app);
            var b=Diagnostics.Make(lib.Desktop,"链接.url");
            var c=Diagnostics.Make(lib.Common,"other.url");
            lib.Insert(group,new[]{a,b,c},0);
            var item=group.Items[0];item.Alias="自定义名称";lib.Save();
            var first=item.LocalIcon.Identity;
            Tick(lib,0);
            Check(item.LocalIcon.Target==app&&item.LocalIcon.Product=="registered","healthy target and product recorded");
            File.Delete(app);
            for(int t=1;t<=21;t+=4)Tick(lib,t);
            Check(lib.All.Count()==3&&!lib.PendingSync&&File.Exists(a),"missing target alone never deletes even after 20 minutes");
            Tick(lib,22,"");Tick(lib,27,"");Tick(lib,32,"");Tick(lib,36.9,"");
            Check(lib.PendingSync&&File.Exists(a)&&lib.Data.Recent.Count==0,"uninstall evidence stays reversible during 15 minute grace");
            File.WriteAllText(app,"new exe");Tick(lib,37);
            Check(!lib.PendingSync&&!item.NeedsReview&&lib.Locate(item)==group,"update replaces executable and clears suspicion");
            File.Delete(app);File.Move(a,Path.Combine(root,"installer-held.lnk"));
            Tick(lib,38,"");Tick(lib,40,"");Tick(lib,43,"");
            Check(lib.All.Contains(item)&&lib.PendingSync,"both files absent during update gets extended protection");
            var v2=Path.Combine(root,"app-1.2.4","upgrade.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(v2));File.WriteAllText(v2,"new");
            File.WriteAllText(a,"incomplete");Tick(lib,44);
            Check(lib.All.Contains(item)&&!Hidden(a)&&!lib.PendingSync,"partial installer write is never adopted or deleted");
            File.Delete(a);ShortcutChecks.MakeLink(a,v2);Tick(lib,45);
            Check(item.LocalIcon.Identity!=first&&item.LocalIcon.Target==v2&&lib.Present(item)&&Hidden(a),
                "updated version folder and new shortcut file ID rebind");
            Check(item.Label=="自定义名称"&&group.Items.IndexOf(item)==0&&group.X==75&&group.Y==144,"update preserves name and slot");
            File.SetAttributes(a,FileAttributes.Normal);Tick(lib,46);
            Check(Hidden(a),"repair of visibility flags after an update");
            var renamed=Path.Combine(lib.Desktop,"改名.lnk");
            File.Move(a,renamed);Tick(lib,47);
            Check(item.FileName==renamed&&item.Original==renamed&&Hidden(renamed)&&item.Label=="自定义名称","same identity renamed in folder");
            File.Move(renamed,Path.Combine(root,"keep.lnk"));ShortcutChecks.MakeLink(renamed,typeof(SyncChecks).Assembly.Location);
            Tick(lib,48);Tick(lib,49);Tick(lib,51);
            Check(!lib.Present(item)&&!Hidden(renamed)&&lib.All.Contains(item)&&item.Report.State==LinkState.Replaced,
                "unrelated replacement kept visible and untouched");
            File.Delete(renamed);File.Move(Path.Combine(root,"keep.lnk"),renamed);Tick(lib,52);
            File.Delete(v2);
            Tick(lib,53,"");Tick(lib,58,"");Tick(lib,63,"");Tick(lib,68,"",()=>new SyncScan(null,(p,previous)=>"new installer"));
            Check(lib.All.Contains(item)&&File.Exists(renamed),"last-moment replacement registration cancels removal");
            Tick(lib,69,"");Tick(lib,74,"");Tick(lib,79,null);
            Check(!lib.PendingSync&&lib.All.Count()==3,"unreadable installer records cancel the entire grace sequence");
            Tick(lib,80,"");Tick(lib,85,"");Tick(lib,90,"");Tick(lib,95,"");
            Check(lib.All.Count()==2&&!File.Exists(renamed)&&lib.Data.Recent.Single().Archived,"verified uninstall moves only link into recovery");
            Check(File.Exists(b)&&File.Exists(c)&&File.Exists(Path.Combine(root,"installer-held.lnk")),"other links and external files untouched");
            lib=Open(root);
            var entry=lib.Data.Recent.Single();
            Check(lib.RestoreRecent(entry)&&Hidden(renamed)&&lib.All.First().Id==item.Id&&lib.All.First().Label==item.Label,
                "restore after restart recovers ID, index and alias");
            Tick(lib,96,"");Tick(lib,101,"");Tick(lib,106,"");Tick(lib,111,"");
            Check(!lib.PendingSync&&lib.All.Count()==3&&lib.Data.Recent.Count==0,"manually restored link cannot be immediately re-archived");
            var original=lib.All.First();original.Report=new ShortcutCheck().Check(original);
            Check(lib.ArchiveLinks(new[]{original})==1&&!File.Exists(renamed)&&
                !Hidden(Directory.GetFiles(lib.LinkBackups,"*.lnk",SearchOption.AllDirectories).Single()),"manual archive leaves accessible backup");
            lib.ShowDesktop();
        }
        static void Deletions(string root)
        {
            var lib=Open(root);
            var group=new Folder{Name="一组",X=90,Y=180};
            string a=Diagnostics.Make(lib.Desktop,"delete.lnk"),b=Diagnostics.Make(lib.Common,"pair.url");
            var bytes=File.ReadAllBytes(a);
            lib.Insert(group,new[]{a,b},0);Tick(lib,0);var item=lib.All.First();
            File.Delete(a);
            Tick(lib,1);Tick(lib,2);Tick(lib,2.99);
            Check(lib.PendingSync&&lib.All.Count()==2,"desktop deletion waits at least two minutes");
            File.WriteAllBytes(a,bytes);Tick(lib,3);
            Check(Hidden(a)&&lib.Present(item)&&!lib.PendingSync&&lib.Data.Recent.Count==0,"returned identical bytes reset countdown");
            lib.ShowDesktop();File.Delete(a);lib=Open(root);lib.Resume();
            lib.Data.Sync.Deleted=false;
            Tick(lib,4);Tick(lib,5);Tick(lib,7);
            Check(lib.All.Count()==2&&!lib.PendingSync,"desktop deletion can be disabled independently");
            lib.Data.Sync.Deleted=true;Tick(lib,8);Tick(lib,9);Tick(lib,130);
            Check(lib.All.Count()==2&&lib.PendingSync,"sleep and time jumps restart validation");
            Tick(lib,131);Tick(lib,132);
            Check(!lib.All.Any()&&!Hidden(b)&&lib.Data.Recent.Count==1,"deleted while closed, automatic 2 to 1 dissolution");
            Check(lib.RestoreRecent(lib.Data.Recent.Single())&&Hidden(a)&&Hidden(b)&&File.ReadAllBytes(a).SequenceEqual(bytes),
                "restore missing bytes and collect previous sibling");
            Check(lib.All.First().Id==item.Id&&lib.Data.Folders.Single().Id==group.Id&&lib.Data.Folders.Single().Y==180,
                "former pair restored in the same grid cell");
            File.Delete(a);Tick(lib,133);Tick(lib,134);Tick(lib,135);
            File.WriteAllText(a,"occupied");
            Check(!lib.Reconnect()&&File.ReadAllText(a)=="occupied"&&!Hidden(a),"do not overwrite an unrelated new file");
            File.Delete(a);File.WriteAllBytes(a,bytes);
            Check(lib.Reconnect()&&Hidden(a)&&lib.All.Count()==2&&!lib.Data.Recent.Any(),"late installer recreation returns to original pair");
            File.Delete(a);Tick(lib,136);Tick(lib,137);Tick(lib,138);
            var when=lib.Data.Recent.Single().AtUtc;
            lib.Expire(when.AddDays(29));Check(lib.Data.Recent.Count==1,"recovery remains available before 30 days");
            var sheet=new Organizer(lib,false).BuildSyncSettings();
            sheet.Body.Measure(new Size(410,Double.PositiveInfinity));sheet.Height=sheet.Body.DesiredSize.Height+72;
            Diagnostics.Draw(sheet,"sync-settings");sheet.Close();
            lib.Expire(when.AddDays(30));
            Check(!lib.Data.Recent.Any()&&File.Exists(b)&&!Hidden(b),"expiry removes only the app's saved copy");
        }
        static void Steam(string root)
        {
            var lib=Open(root);
            string a=Path.Combine(lib.Desktop,"Game.url");
            File.WriteAllText(a,"[InternetShortcut]\r\nURL=steam://rungameid/12345\r\n");
            var b=Diagnostics.Make(lib.Common,"web.url");
            lib.Insert(new Folder{Name="游戏"},new[]{a,b},0);
            var state=LinkState.Exists;
            Action<int> tick=t=>Tick(lib,t,null,null,id=>new LinkReport(state,"simulation",id));
            tick(0);state=LinkState.SteamMissing;tick(1);tick(6);tick(11);
            state=LinkState.Unknown;tick(16);
            Check(!lib.PendingSync&&File.Exists(a),"Steam library offline cancels countdown");
            lib.Data.Sync.Steam=false;state=LinkState.SteamMissing;tick(17);tick(22);tick(27);tick(32);
            Check(!lib.PendingSync&&File.Exists(a),"Steam removal independently disabled");
            lib.Data.Sync.Steam=true;tick(33);tick(38);tick(43);tick(48);
            Check(!File.Exists(a)&&!lib.All.Any()&&lib.Data.Recent.Single().Archived,"Steam positive evidence confirmed over 15 minutes");
            Check(!Hidden(b),"web link retained even when Steam neighbour removed");
        }
        static void Watch(string root)
        {
            var lib=Open(root);var host=new Organizer(lib,false);
            string a=Diagnostics.Make(lib.Desktop,"one.url"),b=Diagnostics.Make(lib.Common,"two.url");
            lib.Insert(new Folder{Name="监听"},new[]{a,b},0);
            host.WatchOnly();
            try{
                var t=Stopwatch.StartNew();
                File.SetAttributes(a,FileAttributes.Normal);
                while(!Hidden(a)&&t.ElapsedMilliseconds<5000)Diagnostics.Pump(40);
                Check(Hidden(a)&&host.LastLinkCheck>DateTime.MinValue,"real file watcher without polling repairs personal icon, ms="+t.ElapsedMilliseconds);
                var moved=Path.Combine(lib.Common,"renamed.url");File.Move(b,moved);t.Restart();
                while(lib.All.Last().FileName!=moved&&t.ElapsedMilliseconds<5000)Diagnostics.Pump(40);
                Check(lib.All.Last().FileName==moved&&Hidden(moved),"public desktop watcher handles rename, ms="+t.ElapsedMilliseconds);
            }finally{
                host.EndTrialChecks();foreach(var tile in host.Tiles.ToList())tile.Close();lib.ShowDesktop();
            }
        }
        static void Protection(string root)
        {
            Check(InstallEvidence.IconExecutable(@"""C:\Apps\Example.exe"",0")==@"C:\Apps\Example.exe"&&
                InstallEvidence.IconExecutable(@"""C:\Apps\Example.exe"" /launch ""data.dll""")==null&&
                InstallEvidence.IconExecutable(@"C:\Tools\<invalid>.exe")==null,"malformed DisplayIcon cannot interrupt subsequent registry checks");
            Check(InstallEvidence.UninstallDirectory(@"D:\Tools\<invalid>\uninst.exe")==null&&
                InstallEvidence.UninstallDirectory(@"C:\Tools\unins001.exe")==@"C:\Tools\","invalid installer command safely ignored before next entry");
            Check(InstallEvidence.UninstallDirectory(@"""D:\Games\Client\uninst.exe"" /s")==@"D:\Games\Client\",
                "dedicated uninstaller path with options, never execute");
            Check(InstallEvidence.UninstallDirectory(@"C:\Program Files\Tools\Uninstall Example.exe /quiet")==@"C:\Program Files\Tools\",
                "unquoted path with spaces");
            Check(InstallEvidence.UninstallDirectory(@"D:\Steam\Steam.exe steam://uninstall/1234")==null&&
                InstallEvidence.UninstallDirectory(@"C:\Windows\System32\msiexec.exe /x {123}")==null&&
                InstallEvidence.UninstallDirectory(@"C:\Program Files\uninst.exe")==null&&
                InstallEvidence.UninstallDirectory(@"\\nas\share\uninst.exe")==null,"ignore generic, shared and network uninstall commands");
            var lib=Open(root);string a=Diagnostics.Make(lib.Desktop,"first.url"),b=Diagnostics.Make(lib.Common,"second.url");
            lib.Insert(new Folder{Name="同步删除"},new[]{a,b},0);
            var item=lib.All.First();
            string cache=Path.Combine(lib.StateDir,"同步副本",item.Id+".bin");
            File.Delete(cache);Tick(lib,0);
            Check(File.Exists(cache)&&Library.Digest(cache)==Library.Digest(a),"missing recovery copy rebuilt from healthy original");
            File.Delete(a);Tick(lib,1);File.Delete(b);Tick(lib,2);Tick(lib,3);
            Check(lib.All.Count()==2&&lib.PendingSync,"staggered pair deletions wait for the second confirmation");
            Tick(lib,4);
            Check(!lib.All.Any()&&lib.Data.Recent.Count==2,"staggered losses committed together without discarding either copy");
            var win=new Organizer(lib,false).BuildSyncSettings();win.Close();
            var next=lib.Data.Recent.First(r=>r.Item.Id==item.Id);
            Check(!lib.RestoreRecent(next)&&File.Exists(a)&&!Hidden(a),"when no group survives, restore to desktop");
            var c=Diagnostics.Make(lib.Desktop,"other.url");
            var app=Path.Combine(root,"portable.exe");File.WriteAllText(app,"test");
            var path=ShortcutChecks.MakeLink(Path.Combine(lib.Desktop,"portable.lnk"),app);
            lib.Insert(new Folder{Name="便携软件"},new[]{c,path},0);
            Tick(lib,5,"");File.Delete(app);
            for(int t=6;t<=26;t+=5)Tick(lib,t,"");
            Check(!lib.PendingSync&&Hidden(path),"portable app without an install record is never auto-removed on target absence");
            File.WriteAllText(app,"test");Tick(lib,27);File.Delete(app);lib.Data.Sync.Uninstalled=false;
            for(int t=28;t<=48;t+=5)Tick(lib,t,"");
            Check(!lib.PendingSync&&Hidden(path),"turning off software uninstalls prevents recovery moves");
            lib.Data.Sync.Uninstalled=true;Tick(lib,49,"");Tick(lib,54,"");Tick(lib,59,"");
            var scan=new SyncScan(null,(p,k)=>"");var batch=lib.All.ToArray();
            var stale=batch.Select(scan.Read).ToArray();
            File.WriteAllText(app,"returned right before disk change");
            lib.ApplySync(batch,stale,start.AddMinutes(64),()=>new SyncScan(null,(p,k)=>""));
            Check(File.Exists(app)&&Hidden(path)&&lib.All.Count()==2,"late executable replacement detected after background results");
            lib.ShowDesktop();
        }
        internal static int Run(string root)
        {
            Migration(Path.Combine(root,"migrate"));
            Updates(Path.Combine(root,"updates"));
            Deletions(Path.Combine(root,"delete"));
            Steam(Path.Combine(root,"games"));
            Protection(Path.Combine(root,"protection"));
            Watch(Path.Combine(root,"watch"));
            Console.WriteLine("Total "+count+" sync checks");return 0;
        }
    }
}
