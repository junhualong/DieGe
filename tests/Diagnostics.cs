using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace DieGe
{
    internal static class Diagnostics
    {
        static string root,station;
        static int passed;
        static void Test(bool value,string name)
        {
            if(!value)throw new Exception("FAILED "+name);
            Console.WriteLine("PASS  "+name);passed++;
        }
        internal static void Pump(int ms)
        {
            var frame=new DispatcherFrame();Motion.After(ms,()=>frame.Continue=false);
            Dispatcher.PushFrame(frame);
        }
        internal static void Draw(Window w,string name)
        {
            var el=(FrameworkElement)w.Content;
            var size=new Size(w.Width,w.Height);
            el.Measure(size);el.Arrange(new Rect(size));el.UpdateLayout();
            var target=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
            target.Render(el);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(target));
            using(var stream=File.Create(Path.Combine(root,name+".png")))encoder.Save(stream);
        }
        internal static string Make(string dir,string filename)
        {
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,filename);
            if(File.Exists(file))throw new IOException("fixture exists");
            if(file.EndsWith(".lnk")){
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic link=shell.CreateShortcut(file);
                link.TargetPath=Assembly.GetExecutingAssembly().Location;
                link.Arguments="--probe";link.WorkingDirectory=station;link.WindowStyle=7;link.Save();
                Marshal.ReleaseComObject(link);Marshal.ReleaseComObject(shell);
            }else File.WriteAllText(file,"[InternetShortcut]\r\nURL=about:blank\r\n");
            return file;
        }
        internal static DragDropEffects Raise(Window owner,RoutedEvent evt,Point location,params string[] files)
        {
            var raw=new System.Collections.Specialized.StringCollection();raw.AddRange(files);
            var obj=new DataObject();obj.SetFileDropList(raw);
            var ctor=typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance).First(c=>c.GetParameters().Length==5);
            var args=(DragEventArgs)ctor.Invoke(new object[]{obj,DragDropKeyStates.LeftMouseButton,DragDropEffects.Link|DragDropEffects.Copy,owner,location});
            args.RoutedEvent=evt;owner.RaiseEvent(args);return args.Effects;
        }
        static Folder New(string name){return new Folder{Name=name,X=840,Y=430};}
        static void Basics()
        {
            string d=Path.Combine(station,"个人桌面"),c=Path.Combine(station,"公共桌面"),s=Path.Combine(station,"收藏"),r=Path.Combine(station,"记录");
            var lib=new Library(r,d,s,c);lib.Data.Sync.OriginalPaths=false;lib.Save();lib.Normalize();
            Test(lib.Data.Folders.Count==0,"no placeholders on clean install");
            var a=Make(d,"游戏1.lnk");var b=Make(c,"游戏2.lnk");var x=Make(d,"游戏3.url");var y=Make(c,"应用4.url");
            var bytes=File.ReadAllBytes(a);
            var single=New("旧版");single.Items.Add(new Shortcut{FileName=b});
            lib.Data.Folders.Add(single);lib.Data.Folders.Add(New("空"));
            lib.Normalize();
            Test(!lib.Data.Folders.Any()&&File.Exists(b),"legacy singleton reference kept on desktop, empty tiles gone");
            var g=New("游戏收藏");bool blocked=false;
            try{lib.Insert(g,new[]{a,a},0);}catch(InvalidOperationException){blocked=true;}
            Test(blocked&&!lib.Data.Folders.Any()&&File.Exists(a),"self-drop cannot create a group");
            blocked=false;
            using(var locked=File.Open(b,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                try{lib.Insert(g,new[]{a,b},0);}catch(IOException){blocked=true;}catch(UnauthorizedAccessException){blocked=true;}
            }
            Test(blocked&&File.Exists(a)&&File.Exists(b)&&!lib.Data.Folders.Any(),"second move fails, first rolled back");
            lib.Insert(g,new[]{a,b},0);
            Test(!File.Exists(a)&&!File.Exists(b)&&g.Items.All(lib.Managed),"personal and common files actually moved");
            Test(File.ReadAllBytes(g.Items[0].FileName).SequenceEqual(bytes),"preserve original shortcut bytes");
            Test(g.Items[1].FileName.StartsWith(lib.PublicStore),"common shortcuts use separate store");
            var game=lib.Insert(g,new[]{x},1);
            Test(!File.Exists(x)&&g.Items[1]==game,"add to the middle without prompt");
            lib.Transfer(game,g,3);Test(g.Items[2]==game,"same-group reorder");
            lib=new Library(r,d,s,c);lib.Normalize();g=lib.Data.Folders.Single();
            Test(g.Items.Count==3&&g.Items.All(i=>lib.Managed(i)&&File.Exists(i.FileName))&&g.X==840,"persistence after restart");
            var host=new Organizer(lib,false);
            host.Launch(g.Items[0]);
            for(int k=0;k<90&&!File.Exists(Path.Combine(station,"probe-ok"));k++)Thread.Sleep(40);
            Test(File.Exists(Path.Combine(station,"probe-ok")),"launch by stored shortcut path with working dir and argument");
            lib.Remove(g.Items[1]);Test(g.Items.Count==2&&File.Exists(b),"3 to 2 remains a group, common path restored");
            File.WriteAllText(a,"unrelated new file");
            lib.Remove(g.Items[1]);
            Test(!lib.Data.Folders.Any()&&File.Exists(x)&&lib.Returns.Count==2,"2 to 1 auto-dissolves and restores both");
            Test(File.ReadAllText(a)=="unrelated new file"&&File.ReadAllBytes(Path.Combine(d,"游戏1 (2).lnk")).SequenceEqual(bytes),"collision-safe restoration");
            var h=New("聊天社交");
            lib.Insert(g,new[]{b,x},0);
            var z=Make(d,"辅助.url");
            lib.Insert(h,new[]{y,z},0);
            var first=g.Items.First();lib.Transfer(first,h,1);
            Test(lib.Data.Folders.Count==1&&h.Items.Count==3&&h.Items[1]==first&&File.Exists(x),"moving to another group dissolves the old pair");
            lib.Dissolve();Test(!lib.Data.Folders.Any()&&File.Exists(b)&&File.Exists(y)&&File.Exists(z),"restore all");
            var orphan=Make(s,"散落.url");
            Test(lib.Recover()==1&&!lib.Data.Folders.Any()&&!File.Exists(orphan)&&File.Exists(Path.Combine(d,"散落.url")),"single orphan recovered to desktop");
            var external=Make(station,"外部.url");
            lib.Insert(g,new[]{b,z},0);lib.Insert(g,new[]{external},0);
            Test(File.Exists(external)&&!lib.Managed(g.Items.First()),"external file outside both desktops remains untouched");
            lib.Dissolve();
            string invalid=Make(d,"备注.txt");
            blocked=false;try{lib.Insert(g,new[]{a,invalid},0);}catch(FileNotFoundException){blocked=true;}
            Test(blocked&&File.Exists(invalid)&&File.Exists(a),"reject non-shortcuts");
            Test(!DesktopPicker.Suggested("游戏收藏","Wallpaper Engine.url")&&DesktopPicker.Suggested("实用工具","壁纸引擎.url"),"steam utility categorized separately");
            var candidates=DesktopPicker.Available(lib,"游戏收藏",c);
            Test(candidates.All(choice=>!choice.Selected),"no automatic bulk selection");
            var area=new Rect(-1700,-103,1280,768);
            foreach(double l in new[]{area.Left,area.Right-Tile.W})
                foreach(double t in new[]{area.Top,area.Bottom-Tile.H}){
                    var p=Shell.FitPanel(new Rect(l,t,Tile.W,Tile.H),new Size(388,478),area);
                    Test(area.Contains(new Rect(p,new Size(388,478))),"fit popup at "+l+","+t);
                }
            lib.Data.Sync.OriginalPaths=true;
            var target=new IconSpot{Center=new Point(970,570),File=b,Hit=new Rect(940,540,60,60)};
            var win=new DropSurface(host,new List<IconSpot>{target});
            win.Show();Pump(110);
            var local=new Point(target.Center.X-win.Left,target.Center.Y-win.Top);
            Test(Raise(win,UIElement.PreviewDragEnterEvent,local,b)==DragDropEffects.None,"drag onto itself rejected");
            Test(Raise(win,UIElement.PreviewDragEnterEvent,local,x)==DragDropEffects.Link,"native icon target accepts another shortcut");
            Pump(155);Draw(win,"merge-hover");
            Test(Raise(win,UIElement.PreviewDropEvent,local,x)==DragDropEffects.Link,"drop onto desktop icon");
            Pump(420);
            Test(host.Tiles.Count==1&&host.Popup==null&&Hidden(x)&&Hidden(b),"one tile at destination, both links hidden at origin, no forced popup");
            var tile=host.Tiles.Single();
            Test(tile.Slot(4)==target.Center,"tile anchored on target icon");
            Test(Raise(tile,UIElement.PreviewDropEvent,new Point(22,24),z)==DragDropEffects.Link,"existing tile accepts .url");
            Pump(400);Test(tile.Group.Items.Count==3&&Hidden(z)&&host.Popup==null,"drop to tile stays collapsed");
            host.Open(tile,true,true);Pump(75);
            Test(host.Popup!=null&&host.Popup.IsVisible,"flyout opening");
            Draw(host.Popup,"phase-1");Pump(250);Draw(host.Popup,"phase-2");
            var plate=host.Popup.Bounds;
            Test(host.Popup.Mark(new Point(plate.Left+23,plate.Top+98),false)==0,"insert at start");
            Test(host.Popup.Mark(new Point(plate.Left+113,plate.Top+98),false)==1,"insert at second position");
            host.Popup.ClearMark();
            host.ClosePopup();Pump(275);
            Test(host.Popup==null,"flyout collapsed");
            host.RemoveItem(tile.Group.Items.Last());
            host.RemoveItem(tile.Group.Items.First());Pump(350);
            Test(host.Tiles.Count==0&&!Hidden(x)&&!Hidden(z)&&!Hidden(b),"last pair disappears from view and all links become visible");
            win.Close();
            Test(!new Library(r,d,s,c).Data.Folders.Any(),"empty state persists");
        }
        static bool Hidden(string file){return (File.GetAttributes(file)&FileAttributes.Hidden)!=0;}
        static void Recovery()
        {
            // Model a public desktop that allows collection but won't accept files back.
            // The access rule applies only to an empty directory in this run's private fixture.
            string d=Path.Combine(station,"mine"),c=Path.Combine(station,"shared");
            string s=Path.Combine(station,"shelf"),r=Path.Combine(station,"layout-test");
            var lib=new Library(r,d,s,c);
            lib.Data.Sync.OriginalPaths=false;
            var a=Make(d,"personal.url");var b=Make(c,"shared.lnk");var bytes=File.ReadAllBytes(b);
            var g=New("测试"); lib.Insert(g,new[]{a,b},0);
            var conflict=Make(d,"shared.lnk");
            File.WriteAllText(conflict,"keep this file");
            lib.Save();
            File.WriteAllText(lib.StateFile,"<interrupted>");
            lib=new Library(r,d,s,c);
            Test(lib.All.Count()==2&&lib.All.All(i=>File.Exists(i.FileName))&&Directory.GetFiles(r,"*.invalid").Length==1,
                "corrupt layout preserved, backup reloaded");
            lib.Save();
            var locked=Directory.GetAccessControl(c,AccessControlSections.Access);
            FileSystemAccessRule deny;
            using(var identity=WindowsIdentity.GetCurrent()){
                deny=new FileSystemAccessRule(identity.User,FileSystemRights.CreateFiles,AccessControlType.Deny);
                locked.AddAccessRule(deny);
            }
            try{
                Directory.SetAccessControl(c,locked);
                lib.Dissolve();
                string restored=Path.Combine(d,"shared (2).lnk");
                Test(!File.Exists(b)&&File.Exists(restored)&&File.ReadAllBytes(restored).SequenceEqual(bytes)
                    &&File.ReadAllText(conflict)=="keep this file"&&File.Exists(a)&&!lib.All.Any(),
                    "public desktop write denied, restored to personal desktop avoiding name collision");
            }finally{
                locked.RemoveAccessRuleSpecific(deny);
                Directory.SetAccessControl(c,locked);
            }
            var canWrite=Make(c,"write-test.url");
            Test(File.Exists(canWrite),"test directory writable again");
            var one=Make(s,"one.url");var two=Make(lib.PublicStore,"two.url");
            Test(lib.Recover()==2&&lib.Recover()==0&&lib.Data.Folders.Count==1&&lib.All.All(lib.Managed),
                "recover both stores once without duplicates");
            File.Delete(one);
            var missing=lib.All.Single(i=>i.FileName==one);
            lib.Remove(missing,true);
            Test(!lib.All.Any()&&!File.Exists(two)&&File.Exists(Path.Combine(c,"two.url")),
                "forget missing record, return remaining shortcut and dissolve");
        }
        static void SwitchGroup()
        {
            string d=Path.Combine(station,"switch-desktop");
            var lib=new Library(Path.Combine(station,"switch-state"),d,Path.Combine(station,"switch-shelf"),Path.Combine(station,"switch-common"));
            var a=New("一组");var b=New("二组");b.X+=98;
            lib.Insert(a,new[]{Make(d,"a.url"),Make(d,"b.url")},0);
            lib.Insert(b,new[]{Make(d,"c.url"),Make(d,"d.url")},0);
            var host=new Organizer(lib,false);
            host.Rebuild();host.WarmPanel();
            var first=host.Tiles.Single(t=>t.Group==a);
            var second=host.Tiles.Single(t=>t.Group==b);
            host.Open(first,true);Pump(96);
            var panel=host.Popup;
            host.ClosePopup();Pump(28);
            host.Open(second,true);Pump(360);
            Test(host.Popup==panel&&panel.Group==b&&panel.IsVisible&&panel.IsHitTestVisible&&panel.AllowDrop,
                "switch during fold retains the new group and input");
            ContextMenu open=null;
            EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,
                new RoutedEventHandler((sender,e)=>open=(ContextMenu)sender));
            host.ShortcutMenu(b.Items.First(),panel);Pump(100);
            bool menuVisible=open!=null&&open.IsOpen&&host.Busy;
            var sub=menuVisible?(MenuItem)open.Items[2]:null;
            bool correct=menuVisible&&sub.Items.Count==1&&(string)((MenuItem)sub.Items[0]).Header==a.Name;
            if(open!=null)open.IsOpen=false;
            Pump(85);
            Test(correct&&!host.Busy,"item menu lists the right destination after switching and releases focus");
            host.Open(second,true,false);Pump(60);
            string extra=Make(d,"new.url");
            var effect=Raise(host.Popup,UIElement.PreviewDropEvent,new Point(160,130),extra);
            Pump(420);
            Test(effect==DragDropEffects.Link&&b.Items.Count==3&&b.Items.Count(i=>i.Original==extra)==1&&
                a.Items.Count==2&&Hidden(extra),"drop after repeated opens goes to the new group exactly once");
            host.Open(first,true,true);Pump(365);
            var p=host.Popup.Bounds;
            Test(host.Popup.Group==a&&host.Popup.Mark(new Point(p.Left+34,p.Top+92),false)==0,
                "subsequent group resets drag and insertion state");
            host.ClosePopup(false);
            foreach(var t in host.Tiles)t.Close();
            lib.Dissolve();
            Test(Directory.GetFiles(d).Length==5&&!lib.All.Any(),"switch test restored all temporary shortcuts");
        }
        public static int Run(Application app,string[] args)
        {
            root=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if(args.Length==1&&args[0]=="--probe")
            {
                var here=Path.GetFullPath(Directory.GetCurrentDirectory());
                if(Path.GetDirectoryName(here)==root&&Path.GetFileName(here).StartsWith("tmp-")){
                    File.WriteAllText(Path.Combine(here,"probe-ok"),"ok");return 0;
                }
                return 2;
            }
            station=Path.Combine(root,"tmp-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(station);
            try{
                switch(args.Length==1?args[0]:""){
                    case "--storage": Basics();Recovery();return 0;
                    case "--session": return SessionChecks.Run(station);
                    case "--check-grid": return GridChecks.Run();
                    case "--check-switch": SwitchGroup();return 0;
                    case "--check-motion": return TransitionChecks.Run(station);
                    case "--upgrade": return UpgradeChecks.Run(station);
                    case "--check-links": return ShortcutChecks.Run(station);
                    case "--check-sync": return SyncChecks.Run(station);
                    case "--check-input": return InputChecks.Run(station);
                    case "--daily": return DailyChecks.Run(station,false);
                    case "--daily-ui": return DailyChecks.Run(station,true);
                    case "--tray": TrayChecks.Run(Test);return 0;
                    case "--sample": return SampleUi.Render(station,root);
                    default:
                        Console.WriteLine("Select --storage, --session, --check-grid, --check-switch, --check-motion, --upgrade, --check-links, --check-sync, --check-input, --daily, --daily-ui, --tray or --sample");
                        return 2;
                }
            }
            catch(Exception ex){Console.WriteLine(ex);return 1;}
            finally{
                if(Path.GetDirectoryName(Path.GetFullPath(station))==root&&Path.GetFileName(station).StartsWith("tmp-"))
                    Directory.Delete(station,true);
            }
        }
    }
}
