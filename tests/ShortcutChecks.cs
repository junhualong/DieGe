using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace DieGe
{
    static class ShortcutChecks
    {
        static int passed;
        static void Check(bool value,string text)
        {
            if(!value)throw new Exception("FAILED "+text);
            Console.WriteLine("PASS "+text);
            passed++;
        }
        internal static string MakeLink(string filename,string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filename));
            dynamic app=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link=app.CreateShortcut(filename);
            try{
                link.TargetPath=target;
                link.IconLocation=typeof(ShortcutChecks).Assembly.Location+",0";
                link.Save();
                return filename;
            }finally{Marshal.FinalReleaseComObject(link);Marshal.FinalReleaseComObject(app);}
        }
        static Shortcut Url(string folder,string name,string url)
        {
            string f=Path.Combine(folder,name+".url");
            File.WriteAllText(f,"[InternetShortcut]\r\nURL="+url+"\r\n",System.Text.Encoding.Unicode);
            return new Shortcut{FileName=f};
        }
        static void WaitForScan(Organizer host)
        {
            var sw=Stopwatch.StartNew();
            while(host.CheckingLinks&&sw.ElapsedMilliseconds<6000)Diagnostics.Pump(30);
            Check(!host.CheckingLinks&&host.LastLinkCheck>DateTime.MinValue,"STA check completed and returned to UI thread");
        }
        static Library Sandbox(string root)
        {
            var lib=new Library(Path.Combine(root,"state"),Path.Combine(root,"desk"),Path.Combine(root,"store"),Path.Combine(root,"common"));
            lib.Data.Sync.OriginalPaths=false;
            Directory.CreateDirectory(lib.Desktop);Directory.CreateDirectory(lib.Common);
            return lib;
        }
        public static int Run(string station)
        {
            var scan=new ShortcutCheck();
            string target=Path.Combine(station,"模拟应用.exe");
            var app=new Shortcut{FileName=MakeLink(Path.Combine(station,"app.lnk"),target)};
            File.WriteAllText(target,"not an executable");
            var saved=File.ReadAllBytes(app.FileName);
            Check(scan.Check(app).State==LinkState.Exists,"resolve real link without executing its target");
            File.Delete(target);
            Check(scan.Check(app).State==LinkState.MissingTarget&&scan.Check(app).Target==target,
                "uninstall detected even with valid independent icon");
            Check(saved.SequenceEqual(File.ReadAllBytes(app.FileName)),"checking never rewrites a link");
            File.WriteAllText(target,"restored");
            Check(scan.Check(app).State==LinkState.Exists,"reinstall clears warning");
            Check(scan.Check(new Shortcut{FileName=MakeLink(Path.Combine(station,"folder.lnk"),station)}).State==LinkState.Exists,
                "directory target accepted");
            Check(scan.Check(new Shortcut{FileName=Path.Combine(station,"absent.lnk")}).State==LinkState.MissingLink,
                "lost link distinguished from missing program");
            var shortFile=Path.Combine(station,"short.lnk");File.WriteAllText(shortFile,"invalid");
            Check(scan.Check(new Shortcut{FileName=shortFile}).State==LinkState.BrokenLink,"incomplete shell link");
            Check(scan.Check(new Shortcut{FileName=@"\\example.invalid\unavailable\a.lnk"}).State==LinkState.Unknown,
                "non-local sources not contacted");
            var unused=Enumerable.Range(68,23).Select(n=>((char)n)+@":\").FirstOrDefault(d=>!Directory.GetLogicalDrives().Contains(d));
            if(unused!=null)
                Check(scan.Check(new Shortcut{FileName=unused+"sample.lnk"}).State==LinkState.Unknown,"unavailable drive is not an uninstall");
            Check(scan.Check(new Shortcut{FileName=app.FileName,OnExit=new DesktopReturn()}).State==LinkState.Unknown,
                "preserve links edited while closed");
            var web=Url(station,"web","https://example.invalid/");
            Check(scan.Check(web).State==LinkState.Unknown,"web address not contacted or classified as dead");
            Check(scan.Check(Url(station,"custom","sample://item/1")).State==LinkState.Unknown,"special protocol retained");
            Check(scan.Check(Url(station,"empty","")).State==LinkState.BrokenLink,"empty InternetShortcut detected");
            var local=Url(station,"local",new Uri(target).AbsoluteUri);
            Check(scan.Check(local).State==LinkState.Exists,"UTF-16 encoded file URL, Unicode path");
            File.Delete(target);
            Check(scan.Check(local).State==LinkState.MissingTarget,"file URL target removed");
            var steam=Url(station,"steam","steam://rungameid/12345");
            string folder=Path.Combine(station,"steamapps");
            Directory.CreateDirectory(folder);
            var libraries=new[]{folder};
            var fake=new ShortcutCheck(id=>scan.SteamGame(id,libraries,true,0));
            Check(fake.Check(steam).State==LinkState.SteamMissing&&fake.Check(steam).Target=="12345",
                "Steam uninstall with explicit registry flag and no manifest");
            Check(scan.SteamGame("12345",libraries,true,1).State==LinkState.Unknown,"conflicting Steam evidence");
            Check(scan.SteamGame("12345",libraries,false,0).State==LinkState.Unknown,"incomplete Steam library list");
            Check(scan.SteamGame("12345",new[]{folder,Path.Combine(station,"offline")},true,0).State==LinkState.Unknown,
                "one missing Steam library suppresses warning");
            File.WriteAllText(Path.Combine(folder,"appmanifest_12345.acf"),"\"installdir\" \"Example\"");
            Check(fake.Check(steam).State==LinkState.Unknown,"partial Steam installation");
            Directory.CreateDirectory(Path.Combine(folder,"common","Example"));
            Check(fake.Check(steam).State==LinkState.Exists,"Steam manifest and game folder both present");
            var lib=Sandbox(Path.Combine(station,"test"));
            var group=new Folder{Name="工具",X=20,Y=80};
            string first=MakeLink(Path.Combine(lib.Desktop,"Sample.lnk"),target);
            string second=MakeLink(Path.Combine(lib.Common,"Sample.lnk"),target);
            string normal=Diagnostics.Make(lib.Desktop,"valid.lnk");
            lib.Insert(group,new[]{first,second,normal},0);
            var a=group.Items[0];var b=group.Items[1];var c=group.Items[2];
            var host=new Organizer(lib,false);
            var oldXml=File.ReadAllBytes(lib.StateFile);
            host.CheckLinks();host.CheckLinks();WaitForScan(host);
            Check(a.NeedsReview&&b.NeedsReview&&!c.NeedsReview,"scan personal and public links together");
            Check(lib.Present(a)&&lib.Present(b)&&lib.All.Count()==3&&oldXml.SequenceEqual(File.ReadAllBytes(lib.StateFile)),
                "flagging never edits storage or layout");
            bool refused=false;
            try{lib.ArchiveLinks(new[]{c});}catch(IOException){refused=true;}
            Check(refused&&lib.All.Count()==3,"cannot archive healthy item");
            File.WriteAllText(target,"back");
            refused=false;try{lib.ArchiveLinks(new[]{a,b});}catch(IOException){refused=true;}
            Check(refused&&lib.All.Count()==3&&File.Exists(a.FileName),"revalidate before archive after reinstall");
            host.CheckLinks();WaitForScan(host);
            Check(!a.NeedsReview&&!b.NeedsReview,"fresh check removes previous warnings");
            File.Delete(target);
            host.CheckLinks();WaitForScan(host);
            var view=new LinkReview(host);view.RenderResults();
            Check(view.Selected().Length==0,"review begins with nothing selected");
            view.SelectAll();
            Check(view.Selected().Length==2&&view.Selected().Contains(a)&&!view.Selected().Contains(c),"select only warnings");
            view.SelectAll();Check(view.Selected().Length==0,"deselect all");view.Close();
            var tile=new Tile(host,group){Left=12,Top=60};
            var popup=new Flyout(host,tile,true);
            popup.UpdateChecks();Diagnostics.Draw(popup,"check-badges");popup.Close();tile.Close();
            using(var held=File.Open(b.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){
                refused=false;
                try{lib.ArchiveLinks(new[]{a,b});}catch(IOException){refused=true;}
            }
            Check(refused&&File.Exists(a.FileName)&&File.Exists(b.FileName)&&group.Items.Count==3&&
                oldXml.SequenceEqual(File.ReadAllBytes(lib.StateFile)),"failed batch rolls back earlier moves and layout");
            var originals=new[]{File.ReadAllBytes(a.FileName),File.ReadAllBytes(b.FileName)};
            int archived=lib.ArchiveLinks(new[]{a,b});
            Check(archived==2&&lib.Data.Folders.Count==0&&File.Exists(normal)&&!File.Exists(first)&&!File.Exists(second),
                "only selected links backed up, last item restored and group dissolved");
            var copies=Directory.GetFiles(lib.LinkBackups,"*.lnk",SearchOption.AllDirectories);
            Check(copies.Length==2&&originals.All(data=>copies.Any(path=>File.ReadAllBytes(path).SequenceEqual(data))),
                "same-name links retained byte for byte");
            Check(lib.Recover()==0,"backup not imported by automatic recovery");
            var next=new Folder{Name="另一组"};
            lib.Insert(next,new[]{normal,Diagnostics.Make(lib.Desktop,"missing.lnk")},0);
            var missing=next.Items.Last();File.Delete(missing.FileName);
            missing.Report=scan.Check(missing);
            Check(lib.ArchiveLinks(new[]{missing})==0&&File.Exists(normal)&&!lib.All.Any(),"lost record removed without moving a file");
            var inplace=Path.Combine(lib.Desktop,"portable.exe");
            File.WriteAllText(inplace,"first");
            var more=new Folder{Name="原位"};
            lib.Insert(more,new[]{normal,inplace},0);
            var original=more.Items.Last();
            Check(scan.Check(original).State==LinkState.Exists,"hidden in-place program recognized");
            File.Move(inplace,inplace+".old");File.WriteAllText(inplace,"replacement");
            original.Report=scan.Check(original);
            Check(original.Report.State==LinkState.Replaced,"different file using same path distinguished");
            Check(lib.ArchiveLinks(new[]{original})==0&&File.ReadAllText(inplace)=="replacement"&&File.Exists(normal),
                "replacement file never touched");
            Monitor(station);
            FakeReview(station);
            Console.WriteLine("Total "+passed+" shortcut checks");
            return 0;
        }
        static void Monitor(string station)
        {
            var lib=Sandbox(Path.Combine(station,"monitor"));
            var host=new Organizer(lib,false);
            var group=new Folder{Name="测试集合"};
            var target=Path.Combine(station,"launch file.exe");
            File.WriteAllText(target,"first");
            lib.Insert(group,new[]{MakeLink(Path.Combine(lib.Desktop,"Test.lnk"),target),
                Url(lib.Desktop,"Sample","https://example.invalid").FileName},0);
            var first=group.Items.First();
            host.StartTrialChecks();
            try{
                var t=Stopwatch.StartNew();
                while(first.Report==null&&t.ElapsedMilliseconds<3500)Diagnostics.Pump(25);
                Check(first.Report!=null&&first.Report.State==LinkState.Exists,"automatic initial scan");
                File.Delete(target);
                t.Restart();
                while(!first.NeedsReview&&t.ElapsedMilliseconds<3500)Diagnostics.Pump(25);
                Check(first.NeedsReview,"scheduled scan detected uninstall without opening UI");
                var view=new LinkReview(host);
                view.RenderResults();view.SelectAll();
                Check(view.Selected().Length==1&&view.Selected()[0]==first,"unverified links cannot be selected");
                view.Close();
                File.WriteAllText(target,"next");
                t.Restart();
                while(first.NeedsReview&&t.ElapsedMilliseconds<3500)Diagnostics.Pump(25);
                Check(first.Report.State==LinkState.Exists,"periodic scan clears warning after reinstall");
            }finally{host.EndTrialChecks();}
            var previous=host.LastLinkCheck;Diagnostics.Pump(570);
            Check(host.LastLinkCheck==previous,"checking stops at shutdown");
            bool shown=false;
            Motion.After(450,()=>{
                var dialog=Application.Current.Windows.OfType<LinkReview>().FirstOrDefault(v=>v.IsVisible);
                if(dialog!=null){shown=host.Busy;dialog.Close();}
            });
            var manual=Stopwatch.StartNew();
            host.ReviewLinks();
            bool released=shown&&!host.Busy;
            Console.WriteLine("review close_ms="+manual.ElapsedMilliseconds+" shown="+shown+
                " busy="+host.Busy+" pending="+host.CheckingLinks);
            // Rescan runs on a background STA. Closing the dialog must restore
            // input immediately, even if the scan completes after the dialog.
            while(host.CheckingLinks&&manual.ElapsedMilliseconds<6000)Diagnostics.Pump(30);
            Console.WriteLine("review total_ms="+manual.ElapsedMilliseconds);
            Check(released&&!host.CheckingLinks&&host.LastLinkCheck>previous,"manual review rescans and releases input on close");
            var warning=group.Items[0];
            File.Delete(target);host.CheckLinks();
            var folder=new Folder{Name="other"};
            lib.Data.Folders.Clear();lib.Data.Folders.Add(folder);
            WaitForScan(host);
            Check(warning.Report.State==LinkState.Exists&&!lib.All.Any(),"background completion cannot resurrect removed entries");
        }
        static void FakeReview(string station)
        {
            var lib=Sandbox(Path.Combine(station,"sample"));
            var host=new Organizer(lib,false);
            int n=0;
            foreach(var title in new[]{"常用工具","影音娱乐","Steam 游戏"}){
                var group=new Folder{Name=title};lib.Data.Folders.Add(group);
                for(int i=0;i<4;i++){
                    var item=new Shortcut{Alias=new[]{"图片编辑器","压缩工具","笔记","浏览器","音乐播放器","剪辑工具","视频播放器","播客","星际漫游","森林之旅","飞行模拟","乐园"}[n++],
                        FileName=Path.Combine(station,"mock"+n+".lnk")};
                    item.Report=i>=2?new LinkReport(LinkState.Exists,""):title=="Steam 游戏"?
                        new LinkReport(LinkState.SteamMissing,"Steam 未标记为已安装，所有可用库均无安装清单。可保留链接用于重装。"):
                        new LinkReport(LinkState.MissingTarget,@"D:\Apps\"+item.Label+@"\app.exe");
                    group.Items.Add(item);
                }
            }
            var dialog=new LinkReview(host);dialog.RenderResults();
            Diagnostics.Draw(dialog,"check-review");dialog.Close();
        }
    }
}
