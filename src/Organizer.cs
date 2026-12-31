using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace DieGe
{
    internal sealed partial class Organizer
    {
        public readonly Library Lib;
        public readonly List<Tile> Tiles=new List<Tile>();
        public Flyout Popup;
        Flyout shared;
        public bool Busy,InDrag;
        public DesktopDrop Desktop {get;private set;}
#if TEST
        internal void StartTrial(){Desktop=new DesktopDrop(this);Desktop.Start();}
        internal void StartPositionTrial(){Desktop=new DesktopDrop(this);}
#endif
        readonly Forms.NotifyIcon tray;
        readonly TrayPopup trayPopup;
        readonly DispatcherTimer watch;
        bool activeDesktop,closing,hidden,ready,returned;
        Tile suppressed;
        DateTime until;
        public Organizer(Library library,bool live,bool login=false)
        {
            Lib=library;
            if(!live)return;
            Lib.Changed=DesktopView.Announce;
            Lib.AttributesChanged=DesktopView.AttributesChanged;
            Lib.Schedule=Motion.After;
            Lib.ReadDesktopHomes=DesktopPositions.AtStartup;
            var skipped=Lib.Resume();
            Lib.ReadDesktopHomes=DesktopPositions.Capture;
            Lib.Normalize();
            Art.Prepare(Lib);
            trayPopup=new TrayPopup();
            trayPopup.ExplorerReady+=ReconnectShell;
            tray=new Forms.NotifyIcon{Text="叠格 · 把两个桌面快捷方式叠在一起",Icon=System.Drawing.Icon.ExtractAssociatedIcon(
                System.Reflection.Assembly.GetExecutingAssembly().Location),Visible=true};
            tray.MouseDoubleClick+=delegate{BringBack();};
            tray.BalloonTipClicked+=delegate{if(reviewToast&&!Busy)ReviewLinks();};
            tray.MouseClick+=delegate(object s,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Right)TrayMenu();};
            // Let the saved tiles paint before attaching to Explorer. At logon
            // the desktop window and shell automation may not be ready yet.
            Rebuild();
            if(Tiles.Count>0)Tiles[Tiles.Count-1].ContentRendered+=FirstFrame;
            Desktop=new DesktopDrop(this);
            Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
                if(closing)return;
                Desktop.Start();InitializeGrid();ScheduleGridCheck();StartLinkChecks();
                if(skipped.Count>0)Notify("有项目未自动收纳","文件已变化或不可用，保留当前状态。"+String.Join("、",skipped.Take(4)));
                Motion.After(650,()=>{if(!closing&&Popup==null)WarmPanel();});
                Motion.After(1300,()=>{if(!closing)Art.SaveCache(Lib);});
            }),DispatcherPriority.Background);
            watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
            watch.Tick+=delegate{
                if(Busy||InDrag||GridMoving||hidden||closing)return;
                bool front=Shell.DesktopActive;
                CheckTileLayer(true);
                if(front)CheckDesktop(!activeDesktop);
                activeDesktop=front;
                if(Popup!=null&&Popup.FromHover&&(DateTime.Now-lastExternal).TotalSeconds>1.2)ClosePopup();
            };
            watch.Start();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;
            if(!login)Notify("叠格已就绪","把一个桌面快捷方式拖到另一个图标上，看到合并预览就能松手。");
        }
        void FirstFrame(object sender,EventArgs args)
        {
            if(ready)return;
            ready=true;
            ((Tile)sender).ContentRendered-=FirstFrame;
            try{
                using(var p=Process.GetCurrentProcess())
                    File.WriteAllText(Path.Combine(Lib.StateDir,"startup.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" pid="+p.Id+" firstFrameMs="+
                        Math.Round((DateTime.Now-p.StartTime).TotalMilliseconds)+" tiles="+Tiles.Count+" cached="+Art.Hits);
            }catch(Exception){}
        }
        // Reuse the existing input timer to catch the Z-order change, which may
        // come *after* the foreground change or without a focus change at all.
        // The slower watch also covers missed transitions and Explorer restarts.
        internal void CheckTileLayer(bool force)
        {
            if(Desktop==null||hidden||closing||Busy||GridMoving||InDrag||Tiles.Count==0)return;
            var shell=Desktop.DesktopWindow;
            if(shell==IntPtr.Zero||(!force&&Shell.Above(shell)==Tiles[0].Handle))return;
            Shell.StackTiles(Tiles,shell);
        }
        int shellChange;
        void ReconnectShell()
        {
            int observed=++shellChange;
            // The taskbar can appear before the icon list. Queue one reconnect
            // after a burst; the normal grid check retries if it is still busy.
            Motion.After(700,()=>{
                if(closing||observed!=shellChange||Desktop==null)return;
                if(InDrag||Busy||GridMoving){ReconnectShell();return;}
                lastGrid=null;Desktop.Reconnect();
                if(!hidden){activeDesktop=false;ScheduleGridCheck();}
            });
        }
        void DisplayChanged(object sender,EventArgs e)
        {
            Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
                if(closing)return;
                CancelGrid();ClosePopup(false);lastGrid=null;
                foreach(Tile t in Tiles)t.Place(t.Left,t.Top);
                ScheduleGridCheck();
            }));
        }
        public void Save(){Lib.Save();}
        public void Notify(string title,string body)
        {
            reviewToast=false;
            if(tray!=null)tray.ShowBalloonTip(2800,title,body,Forms.ToolTipIcon.Info);
        }
        public void Warn(string text)
        {
            bool previous=Busy;Busy=true;
            try{MessageBox.Show(text,"叠格",MessageBoxButton.OK,MessageBoxImage.Information);}
            finally{Busy=previous;}
        }
        public void Rebuild()
        {
            QueueLinkCheck();
            CancelGrid();
            ClosePopup(false);
            foreach(var old in Tiles.Where(t=>!Lib.Data.Folders.Contains(t.Group)).ToList())
            {
                Tiles.Remove(old);old.Retire();
            }
            var area=Shell.Primary;
            var lattice=CurrentGrid();
            if(lattice!=null){
                var plan=lattice.Snap(Lib.Data.Folders);
                if(plan.Count==Lib.Data.Folders.Count)StoreCells(plan);
            }
            int rows=Math.Max(1,(int)((area.Height-40)/Tile.H));
            int cols=Math.Max(1,(int)((area.Width-40)/Tile.W));
            foreach(var g in Lib.Data.Folders)
            {
                var tile=Tiles.FirstOrDefault(t=>t.Group==g);
                bool create=tile==null;
                if(create)tile=new Tile(this,g);
                if(Double.IsNaN(g.X)||Double.IsNaN(g.Y)||Double.IsInfinity(g.X)||Double.IsInfinity(g.Y))
                {
                    Point p=new Point();
                    for(int n=0;n<rows*cols;n++)
                    {
                        int c=(n/(rows*2))*2+n%2;
                        int row=n/2%rows;
                        p=Shell.FitTile(area.Right-22-(c+1)*Tile.W,area.Top+22+row*Tile.H,Tile.W,Tile.H);
                        if(!Lib.Data.Folders.Any(o=>o!=g&&Math.Abs(o.X-p.X)<Tile.W-1&&Math.Abs(o.Y-p.Y)<Tile.H-1))break;
                    }
                    g.X=p.X;g.Y=p.Y;
                }
                tile.Place(g.X,g.Y);
                if(create)Tiles.Add(tile);else tile.Redraw();
                if(create&&tray!=null)tile.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args){
                    if(!closing&&Tiles.Contains((Tile)sender)&&!Application.Current.Dispatcher.HasShutdownStarted){
                        args.Cancel=true;Application.Current.Dispatcher.BeginInvoke(new Action(Quit));
                    }
                };
                if(!hidden&&!tile.IsVisible){tile.Show();if(!Shell.DesktopActive)Shell.PutBehindApps(tile);}
            }
        }
        public void BringBack()
        {
            hidden=false;Desktop.Suspended=false;
            QueueLinkCheck(300);
            ScheduleGridCheck();
            foreach(Tile t in Tiles){t.WindowState=WindowState.Normal;t.Show();Shell.RaiseWithoutFocus(t);}
            if(Tiles.Count==0)Notify("拖动创建集合","将一个桌面快捷方式拖到另一个上，出现双图标预览后松手。");
        }
        public void SuppressToggle(Tile t){suppressed=t;until=DateTime.Now.AddMilliseconds(420);}
        public void Toggle(Tile t)
        {
            if(suppressed==t&&DateTime.Now<until){suppressed=null;return;}
            suppressed=null;
            if(Popup!=null&&Popup.Tile==t){ClosePopup();return;}
            Open(t,false,true);
        }
        internal void WarmPanel()
        {
            if(shared!=null)return;
            var panel=new Flyout(this);
            panel.Closed+=delegate{
                if(Popup==panel){Popup=null;panel.Tile.Highlight(false);}
                if(shared==panel)shared=null;
            };
            new System.Windows.Interop.WindowInteropHelper(panel).EnsureHandle();
            shared=panel;
            // Resolve styles and measure a real collection while hidden, once at
            // startup. Otherwise the first click pays for WPF template creation.
            if(Tiles.Count>0){
                panel.Bind(Tiles[0],true);
                var root=(FrameworkElement)panel.Content;
                var size=new Size(panel.Width,panel.Height);
                root.Measure(size);root.Arrange(new Rect(size));
                panel.Dismiss();
            }
        }
        internal Flyout PreparePanel(Tile t,bool hover)
        {
            WarmPanel();
            ClosePopup(false);
            shared.Bind(t,hover);
            t.Highlight(true);Popup=shared;
            return shared;
        }
        public void Open(Tile t,bool hover=false,bool animate=true,int scroll=-1)
        {
            if(!hover&&!checking&&pendingCheck!=null&&!pendingCheck.IsEnabled&&
               (DateTime.Now-checkedLinksAt).TotalSeconds>30)QueueLinkCheck(400);
            if(Popup==null&&animate&&scroll<0&&shared!=null&&shared.ReverseClose(t,hover)){
                Popup=shared;t.Highlight(true);return;
            }
            PreparePanel(t,hover);
            Popup.Reveal(animate);
            if(scroll>=0)Popup.ShowIndex(scroll);
        }
        public void ClosePopup(){ClosePopup(true);}
        public void ClosePopup(bool animate)
        {
            if(Popup==null)return;
            var curr=Popup;Popup=null;
            curr.Tile.Highlight(false);
            if(animate)curr.Collapse();else curr.Dismiss();
        }
        public void Refresh(Tile t,bool open,int focus=-1)
        {
            Rebuild();
            if(open&&t!=null&&Tiles.Contains(t))Open(t,false,false,focus);
        }
        static string TitleFor(IEnumerable<string> input)
        {
            var files=input.Take(2).ToArray();
            foreach(string title in new[]{"游戏收藏","聊天社交","影音娱乐","浏览器","开发工具","办公","实用工具"})
                if(files.Length==2&&files.All(p=>DesktopPicker.Suggested(title,p)))return title;
            return "收藏夹";
        }
        public void Pair(IconSpot target,string[] incoming,Shortcut carried,Point origin)
        {
            if(target==null||!Lib.DesktopObject(target.File)||!Lib.CanCollect(target.File))return;
            if(Desktop!=null&&!Desktop.Read().Any(s=>String.Equals(s.File,target.File,StringComparison.OrdinalIgnoreCase)&&(s.Center-target.Center).Length<8))
            {Notify("桌面位置已变化","请重新拖动快捷方式。");return;}
            if(incoming.Any(p=>!Lib.DesktopObject(p)||!Lib.CanCollect(p)))return;
            if(incoming.Contains(target.File,StringComparer.OrdinalIgnoreCase))return;
            var all=new[]{target.File}.Concat(incoming).ToList();
            var names=carried==null?all:all.Concat(new[]{carried.FileName});
            var folder=new Folder{Name=TitleFor(names),X=target.Center.X-Tile.W/2,Y=target.Center.Y-Tile.IconY};
            var motions=new List<Flight>();
            var firstIcon=Art.Icon(target.File);
            var movingIcon=Art.Icon(carried!=null?carried.FileName:incoming.FirstOrDefault()??target.File);
            ClosePopup(false);
            Lib.Insert(folder,all,0,carried);
            Rebuild();
            var t=Tiles.First(x=>x.Group==folder);
            t.Pulse();
            motions.Add(new Flight(firstIcon,target.Center,t.Slot(0),48,15));
            motions.Add(new Flight(movingIcon,origin,t.Slot(1),52,15));
            Motion.Fly(motions,278);
            RestorePositions(null,null);
        }
        void Rename(Tile t)
        {
            ClosePopup();
            var name=Sheet.AskName("集合名称",t.Group.Name);
            if(name==null)return;
            t.Group.Name=name;Save();t.Redraw();
        }
        public void Choose(Tile t)
        {
            ClosePopup();
            Busy=true;
            try
            {
                var select=new DesktopPicker(Lib,t!=null?t.Group:new Folder{Name="新集合"},t==null);
                select.ShowDialog();
                if(!select.Browse)
                {
                    if(select.Files!=null&&select.Files.Length>0)
                    {
                        if(t!=null)AddFiles(t,select.Files,t.Group.Items.Count,true);
                        else{
                            var first=Desktop.Read().FirstOrDefault(s=>s.File==select.Files[0]);
                            if(first==null){Warn("找不到选定图标的桌面位置。");return;}
                            hidden=false;Desktop.Suspended=false;
                            Pair(first,select.Files.Skip(1).ToArray(),null,first.Center);
                        }
                    }
                    else if(t!=null)Open(t);
                    return;
                }
                if(t==null)return;
                var picker=new Microsoft.Win32.OpenFileDialog{Title="添加到「"+t.Group.Name+"」",DereferenceLinks=false,
                    InitialDirectory=Lib.Desktop,Multiselect=true,Filter="快捷方式 (*.lnk, *.url)|*.lnk;*.url",CheckFileExists=true};
                if(picker.ShowDialog()==true)AddFiles(t,picker.FileNames,t.Group.Items.Count,true);
                else Open(t);
            }
            finally{Busy=false;}
        }
        public void AddFiles(Tile t,string[] files,int idx,bool show=false,Point? pointer=null)
        {
            var paths=files.Where(Lib.CanCollect).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(paths.Length==0)return;
            Point start=pointer??Shell.CursorPosition;
            var art=Art.Icon(paths[0]);
            ClosePopup(!show);
            var item=Lib.Insert(t.Group,paths,idx);
            int end=t.Group.Items.IndexOf(item);
            Refresh(t,show,end);
            if(!show)
            {
                Motion.Fly(new[]{new Flight(art,start,t.Slot(end),54,15)},248);
                t.Pulse();
            }
            RestorePositions(null,null);
        }
        public void Launch(Shortcut item)
        {
            ClosePopup();
            if(!Lib.Present(item)){
                QueueLinkCheck(100);
                Warn("项目已移动、被替换或不可用。可右键移除失效记录。\n\n"+item.FileName);return;
            }
            try{
                var start=new ProcessStartInfo(item.FileName){UseShellExecute=true};
                if(Lib.InPlace(item)&&Library.IsProgram(item.FileName)&&!item.LocalIcon.Directory)start.WorkingDirectory=Path.GetDirectoryName(item.FileName);
                var process=Process.Start(start);if(process!=null)process.Dispose();
            }
            catch(Exception e){QueueLinkCheck(100);Warn("无法启动「"+item.Label+"」。\n"+e.Message);}
        }
        public void RestorePositions(Shortcut dragged,Point? pointer)
        {
            if(Desktop!=null)DesktopView.RefreshReturnedIcons(Lib.Returns.Select(r=>r.Destination),false);
            var flights=new List<Flight>();
            var done=new HashSet<Folder>();
            foreach(var ret in Lib.Returns.ToList())
            {
                bool explicitDrop=ret.Item==dragged;
                var home=new Point(ret.From.X+Tile.W/2,ret.From.Y+Tile.IconY);
                if(explicitDrop&&!pointer.HasValue)continue;
                if(!explicitDrop&&(ret.From.Items.Count!=0||!done.Add(ret.From)))continue;
                Point target=explicitDrop?pointer.Value:home;
                string file=ret.Destination;
                if(Desktop!=null)Motion.After(100,()=>Desktop.Position(file,target));
                flights.Add(new Flight(Art.Icon(file),target,target,explicitDrop?58:14,48));
            }
            if(flights.Count>0)Motion.Fly(flights,252);
        }
        public void RemoveItem(Shortcut item,Point? drop=null)
        {
            bool missing=!Lib.Present(item);
            if(missing&&MessageBox.Show("原文件不可用。仅移除这条失效记录？","叠格",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            ClosePopup(false);
            Lib.Remove(item,missing);Rebuild();RestorePositions(item,drop);
        }
        public void TransferItem(Shortcut item,Tile target,int index,bool within,Point? start=null)
        {
            ClosePopup(false);
            var source=Lib.Locate(item);
            Lib.Transfer(item,target.Group,index);
            int end=target.Group.Items.IndexOf(item);
            Refresh(target,within,end);
            if(!within){
                target.Pulse();
                if(start.HasValue)Motion.Fly(new[]{new Flight(Art.Icon(item.FileName),start.Value,target.Slot(end),55,15)},230);
            }
            if(source!=target.Group)RestorePositions(null,null);
        }
        void RestoreAll(Folder folder=null)
        {
            ClosePopup();
            int n=(folder==null?Lib.All:folder.Items).Count();
            if(n==0){Notify("桌面已清空集合","拖动两个快捷方式即可重新组合。");return;}
            if(MessageBox.Show("解散"+(folder==null?"全部集合":"「"+folder.Name+"」")+"，恢复桌面项目并清除相应分组？公共桌面无法写入时，快捷方式会还原到个人桌面。同名文件自动加编号。",
                "叠格",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Lib.Dissolve(folder);Rebuild();RestorePositions(null,null);
        }
        void ShowMenu(ContextMenu menu,FrameworkElement target)
        {
            var owner=Popup;
            Busy=true;
            menu.StaysOpen=false;
            menu.Closed+=delegate{
                Busy=false;
                if(owner==null)return;
                owner.Dispatcher.BeginInvoke(new Action(()=>{
                    if(Popup==owner&&!Busy&&!InDrag&&!owner.IsActive&&!Shell.Over(owner))ClosePopup();
                }),DispatcherPriority.Background);
            };
            menu.PlacementTarget=target;
            menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen=true;
        }
        public void GroupMenu(Tile t,FrameworkElement anchor)
        {
            var m=new ContextMenu();
            m.Items.Add(Design.Item("添加桌面项目…",()=>Choose(t),"\uE710"));
            m.Items.Add(Design.Item("重命名集合",()=>Rename(t),"\uE8AC"));
            m.Items.Add(Design.Item("刷新图标",()=>{Art.Clear();Refresh(t,Popup!=null);}, "\uE72C"));
            m.Items.Add(Design.Item(CheckLabel(),ReviewAfterMenu,"\uE9D9"));
            m.Items.Add(new Separator());
            m.Items.Add(Design.Item("解散集合并还原…",()=>RestoreAll(t.Group)));
            m.Items.Add(Design.Item("退出叠格",Quit,"\uE7E8"));
            ShowMenu(m,anchor);
        }
        public void ShortcutMenu(Shortcut item,FrameworkElement anchor)
        {
            var m=new ContextMenu();var source=Lib.Locate(item);
            var tile=Tiles.First(t=>t.Group==source);
            m.Items.Add(Design.Item("打开",()=>Launch(item),"\uE8A7"));
            if(item.NeedsReview)m.Items.Add(Design.Item("查看失效项目…",ReviewAfterMenu,"\uE7BA"));
            m.Items.Add(Design.Item("修改显示名称",()=>{
                ClosePopup();var name=Sheet.AskName("修改显示名称",item.Label);
                if(name!=null){item.Alias=name;Save();}
                Open(tile,false,true,source.Items.IndexOf(item));
            },"\uE8AC"));
            var sub=new MenuItem{Header="移到其他集合",Padding=new Thickness(8,6,16,6)};
            foreach(var other in Tiles.Where(t=>t!=tile))
                sub.Items.Add(Design.Item(other.Group.Name,()=>TransferItem(item,other,other.Group.Items.Count,true)));
            sub.IsEnabled=sub.Items.Count>0;m.Items.Add(sub);
            m.Items.Add(new Separator());
            m.Items.Add(Design.Item(!Lib.Present(item)?"移除失效记录":Lib.Managed(item)?"还原到桌面":"移出集合，保留外部文件",()=>RemoveItem(item),"\uE8BB"));
            ShowMenu(m,anchor);
        }
        void TrayMenu()
        {
            if(review!=null){review.Activate();return;}
            if(closing||Busy||InDrag||GridMoving||trayPopup.IsOpen)return;
            ClosePopup(false);
            int command;
            Busy=true;
            try{
                command=trayPopup.Show(Forms.Cursor.Position,
                    "显示所有集合","从桌面批量创建集合…",hidden?"恢复收纳":"暂时隐藏并暂停收纳",
                    "重排到桌面右上角",null,"打开收纳目录","找回未列出的快捷方式",
                    "解散全部集合并还原…",null,"搜索所有集合…",CheckLabel(),"同步设置与最近移除…","退出叠格并显示桌面项目");
            }finally{Busy=false;}
            switch(command)
            {
                case 0: BringBack();break;
                case 1: Choose(null);break;
                case 2:
                    if(hidden)BringBack();
                    else{hidden=true;Desktop.Suspended=true;foreach(var tile in Tiles)tile.Hide();}
                    break;
                case 3:
                    foreach(var g in Lib.Data.Folders){g.X=g.Y=Double.NaN;}
                    hidden=false;Rebuild();Save();BringBack();break;
                case 5:
                    bool any=false;
                    foreach(var dir in new[]{Lib.Storage,Lib.PublicStore})if(Directory.Exists(dir)){
                        Process.Start("explorer.exe","\""+dir+"\"");any=true;
                    }
                    if(!any)Notify("暂无已收纳的文件","直接将一个快捷方式拖到另一个上即可。");
                    break;
                case 6:
                    int count=Lib.Recover();Rebuild();Save();
                    Notify("已检查收纳目录",count==0?"没有遗漏的快捷方式。":"已找回 "+count+" 项。");
                    break;
                case 7: RestoreAll();break;
                case 9: Search();break;
                case 10: ReviewLinks();break;
                case 11: SyncSettings();break;
                case 12: Quit();break;
            }
        }
        public void ReturnDesktop()
        {
            if(returned)return;
            Art.SaveCache(Lib);
            var failed=DesktopView.RestoreDesktop(Lib);
            returned=true;
            if(failed.Count>0)Warn("以下项目无法恢复显示，已保留分组和原件。\n"+String.Join("、",failed));
        }
        public void Quit()
        {
            if(closing)return;
            closing=true;
            if(search!=null)search.Close();
            WaitAt(null,null);CancelGrid();ClosePopup(false);
            if(shared!=null&&shared.IsVisible)shared.Dismiss();
            try{ReturnDesktop();}
            catch(Exception ex){closing=false;Warn("未能完成桌面还原，已暂停退出。\n"+ex.Message);return;}
            if(checkGrid!=null)checkGrid.Stop();
            StopLinkChecks();
            if(watch!=null)watch.Stop();if(Desktop!=null)Desktop.Dispose();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;
            if(tray!=null){tray.Visible=false;tray.Dispose();}
            if(trayPopup!=null)trayPopup.Dispose();
            Application.Current.Shutdown();
        }
    }
}
