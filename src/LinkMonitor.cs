using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace DieGe
{
    public sealed partial class Library
    {
        internal string LinkBackups {get{return Path.Combine(StateDir,"已移出的快捷方式");}}

        // Only an explicit selection can enter this transaction. Never move
        // the target, external links, or an in-place file with a reused name.
        internal int ArchiveLinks(IEnumerable<Shortcut> selection)
        {
            var items=selection.Distinct().ToList();
            if(items.Count==0)return 0;
            var scan=new ShortcutCheck();
            foreach(var i in items){
                if(Locate(i)==null||!i.NeedsReview||!i.Report.Matches(scan.Check(i)))
                    throw new IOException("「"+i.Label+"」的状态已变化，请重新检查后再选择。");
            }
            foreach(var g in items.Select(Locate).Distinct()){
                var left=g.Items.Except(items).ToList();
                if(left.Count==1&&!Present(left[0]))
                    throw new IOException("「"+g.Name+"」剩余的项目暂时无法还原。请先检查该项目。");
            }
            int archived=0;
            string dir=Path.Combine(LinkBackups,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Edit(()=>{
                foreach(var i in items){
                    if((Stored(i)||IsLink(i)&&Present(i))&&i.Report.State!=LinkState.MissingLink){
                        Directory.CreateDirectory(dir);
                        string dest=FreeName(Path.Combine(dir,Path.GetFileName(i.FileName)));
                        Move(i.FileName,dest);
                        archived++;
                    }
                    Locate(i).Items.Remove(i);
                }
            });
            if(archived>0)foreach(var p in Directory.GetFiles(dir)){
                try{File.SetAttributes(p,File.GetAttributes(p)&~(FileAttributes.Hidden|FileAttributes.System));}
                catch(Exception){}
            }
            return archived;
        }
    }

    internal sealed partial class Organizer
    {
        DispatcherTimer periodicCheck,pendingCheck;
        readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
        int eventQueued;
        void WatchLinks()
        {
            var ui=Dispatcher.CurrentDispatcher;
            Action post=()=>{
                if(ui.HasShutdownStarted||Interlocked.Exchange(ref eventQueued,1)!=0)return;
                ui.BeginInvoke(new Action(()=>{
                    Interlocked.Exchange(ref eventQueued,0);
                    if(!closing&&pendingCheck!=null)QueueLinkCheck(1000);
                }),DispatcherPriority.Background);
            };
            foreach(string dir in new[]{Lib.Desktop,Lib.Common,Lib.Storage,Lib.PublicStore}.Distinct(StringComparer.OrdinalIgnoreCase)){
                if(!Directory.Exists(dir)||watchers.Any(w=>w.Path==dir))continue;
                try{
                    var watcher=new FileSystemWatcher(dir){
                        NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.Attributes
                    };
                    FileSystemEventHandler changed=(s,e)=>{if(Library.Supported(e.Name))post();};
                    watcher.Changed+=changed;watcher.Created+=changed;watcher.Deleted+=changed;
                    watcher.Renamed+=(s,e)=>{if(Library.Supported(e.Name)||Library.Supported(e.OldName))post();};
                    watcher.Error+=(s,e)=>post();
                    watchers.Add(watcher);watcher.EnableRaisingEvents=true;
                }catch(Exception){} // The periodic pass also covers dropped events.
            }
        }
        LinkReview review;
        bool checking,checkAgain,reviewToast;
        DateTime checkedLinksAt;
        internal bool CheckingLinks {get{return checking;}}
        internal DateTime LastLinkCheck {get{return checkedLinksAt;}}
#if TEST
        internal void StartTrialChecks()
        {
            StartLinkChecks();
            periodicCheck.Interval=TimeSpan.FromMilliseconds(450);
            QueueLinkCheck(30);
        }
        internal void EndTrialChecks(){StopLinkChecks();}
        internal void WatchOnly(){StartLinkChecks();periodicCheck.Stop();pendingCheck.Stop();}
#endif

        void StartLinkChecks()
        {
            periodicCheck=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(5)};
            periodicCheck.Tick+=delegate{if(!checking&&review==null){WatchLinks();CheckLinks();}};
            pendingCheck=new DispatcherTimer(DispatcherPriority.Background);
            pendingCheck.Tick+=delegate{pendingCheck.Stop();CheckLinks();};
            WatchLinks();periodicCheck.Start();
            QueueLinkCheck(3200);
        }
        void QueueLinkCheck(int delay=1400)
        {
            if(pendingCheck==null||closing)return;
            pendingCheck.Stop();
            pendingCheck.Interval=TimeSpan.FromMilliseconds(delay);
            pendingCheck.Start();
        }
        void StopLinkChecks()
        {
            foreach(var watcher in watchers)watcher.Dispose();
            watchers.Clear();
            if(periodicCheck!=null){periodicCheck.Stop();periodicCheck=null;}
            if(pendingCheck!=null){pendingCheck.Stop();pendingCheck=null;}
            if(review!=null)review.Close();
        }

        internal void CheckLinks()
        {
            if(closing)return;
            if(checking){checkAgain=true;return;}
            if(pendingCheck!=null)pendingCheck.Stop();
            var items=Lib.All.ToArray();
            var snapshots=items.Select(i=>new Shortcut{FileName=i.FileName,LocalIcon=i.LocalIcon,OnExit=i.OnExit}).ToArray();
            var results=new Observation[items.Length];
            var ui=Dispatcher.CurrentDispatcher;
            checking=true;
            if(review!=null)review.SetChecking();
            var thread=new Thread(new ThreadStart(delegate{
                var scan=new SyncScan();
                for(int i=0;i<snapshots.Length;i++){
                    if(ui.HasShutdownStarted)return;
                    results[i]=scan.Read(snapshots[i]);
                }
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(()=>{
                    checking=false;
                    if(closing)return;
                    var live=new HashSet<Shortcut>(Lib.All);
                    int added=0;
                    for(int i=0;i<items.Length;i++){
                        var item=items[i];
                        if(!live.Contains(item)||item.FileName!=snapshots[i].FileName||
                           item.LocalIcon!=snapshots[i].LocalIcon||item.OnExit!=snapshots[i].OnExit){results[i]=null;continue;}
                        if(results[i].Report.Warning&&!results[i].Report.Matches(item.Report))added++;
                        item.Report=results[i].Report;
                    }
                    checkedLinksAt=DateTime.Now;
                    if(checkAgain){checkAgain=false;CheckLinks();return;}
                    if(!Busy&&!InDrag&&!GridMoving&&!hidden&&Popup==null&&review==null&&search==null){
                        int prior=Lib.Data.Recent.Count;
                        try{
                            bool redraw=Lib.ApplySync(items,results,DateTime.UtcNow);
                            redraw|=Lib.Reconnect();
                            if(redraw){Rebuild();RestorePositions(null,null);}
                            if(Lib.PendingSync)QueueLinkCheck(30000);
                            if(Lib.Data.Sync.Notify&&Lib.Data.Recent.Count>prior)
                                Notify("叠格 · 同步完成","已移出 "+(Lib.Data.Recent.Count-prior)+" 项。可在「同步设置与最近移除」中恢复。");
                        }catch(Exception ex){
                            Lib.ResetGrace();
                            try{File.WriteAllText(Path.Combine(Lib.StateDir,"sync-error.txt"),DateTime.Now+" "+ex.Message);}catch(Exception){}
                        }
                        live=new HashSet<Shortcut>(Lib.All);
                    }else if(!hidden&&review==null)QueueLinkCheck(15000);
                    int count=live.Count(i=>i.NeedsReview);
                    if(tray!=null)tray.Text=count==0?"叠格 · 把两个桌面快捷方式叠在一起":"叠格 · "+count+" 项需检查";
                    foreach(var tile in Tiles)tile.UpdateHint();
                    if(Popup!=null)Popup.UpdateChecks();
                    if(review!=null)review.RenderResults();
                    else if(Lib.Data.Sync.Notify&&added>0&&count>0&&!hidden&&!Busy&&!InDrag&&!GridMoving&&tray!=null){
                        Notify("叠格 · "+count+" 项需检查","发现目标缺失或未安装的项目。点击查看详情。");
                        reviewToast=true;
                    }
                }),DispatcherPriority.Background);
            })){IsBackground=true,Name="DieGe shortcut check",Priority=ThreadPriority.BelowNormal};
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        string CheckLabel()
        {
            int n=Lib.All.Count(i=>i.NeedsReview);
            return n==0?"检查失效快捷方式…":"检查失效快捷方式（"+n+" 项）…";
        }
        void ReviewAfterMenu()
        {
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(ReviewLinks),DispatcherPriority.Background);
        }
        internal void ReviewLinks()
        {
            if(review!=null){review.Activate();return;}
            if(Busy||closing||InDrag||GridMoving||search!=null)return;
            WaitAt(null,null);ClosePopup(false);
            Busy=true;
            try{
                review=new LinkReview(this);
                if(!checking)CheckLinks();else review.SetChecking();
                review.ShowDialog();
            }finally{review=null;Busy=false;QueueLinkCheck();}
        }
        internal void ArchiveChecked(Shortcut[] items)
        {
            if(checking||closing||items.Length==0||review==null)return;
            int dissolved=items.Select(Lib.Locate).Where(g=>g!=null).Distinct().Count(g=>g.Items.Except(items).Count()==1);
            string message="从集合移出选中的 "+items.Length+" 项？\n\n可确认身份的桌面和收纳目录快捷方式会移到「已移出的快捷方式」备份目录。原件丢失或已被替换的项目只移除记录。不会删除目标程序、游戏或文件夹。";
            if(dissolved>0)message+="\n\n有 "+dissolved+" 个集合将只剩一项，叠格会解散这些集合并还原剩余项目。";
            if(MessageBox.Show(review,message,"叠格 · 确认移出",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{
                int count=Lib.ArchiveLinks(items);
                Rebuild();RestorePositions(null,null);
                review.AfterArchive(items.Length,count);
            }catch(Exception e){MessageBox.Show(review,e.Message,"未能完成移出",MessageBoxButton.OK,MessageBoxImage.Information);}
            CheckLinks();
        }
    }
}
