using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DieGe
{
    public sealed class SyncOptions
    {
        public bool OriginalPaths=true,Deleted=true,Uninstalled=true,Steam=true,Notify;
    }

    public sealed class SyncRemoval
    {
        public Shortcut Item,Sibling;
        public string FolderId,Name,Reason;
        public int Index,FolderIndex;
        // Rank includes earlier removals still recoverable for this group.
        // Older layouts only store the index within the original batch.
        public int Rank=-1;
        public double X,Y;
        public DateTime AtUtc;
        public bool Archived;
    }

    internal sealed class Observation
    {
        internal LinkReport Report;
        internal string Path,Identity,Hash,Product;
        internal bool Missing,LongWait;
    }

    // All filesystem discovery and installation lookups run on the scanner
    // thread. Only the dispatcher may commit results to the active layout.
    internal sealed class SyncScan
    {
        readonly ShortcutCheck check;
        readonly Func<string,string,string> lookup;
        InstallEvidence evidence;
        readonly Dictionary<string,Dictionary<string,string>> byFolder=
            new Dictionary<string,Dictionary<string,string>>(StringComparer.OrdinalIgnoreCase);
        internal SyncScan(ShortcutCheck check=null,Func<string,string,string> lookup=null)
        {
            this.check=check??new ShortcutCheck();this.lookup=lookup;
        }
        internal string Product(string target,string previous)
        {
            if(lookup!=null)return lookup(target,previous);
            if(evidence==null)evidence=new InstallEvidence();
            return evidence.Lookup(target,previous);
        }
        string FindRename(string file,string key)
        {
            var dir=Path.GetDirectoryName(file);
            Dictionary<string,string> names;
            if(!byFolder.TryGetValue(dir,out names)){
                names=new Dictionary<string,string>();
                foreach(string path in Directory.EnumerateFiles(dir).Where(Library.Supported)){
                    var id=Library.Identity(path);
                    if(id!=null)names[id]=path;
                }
                byFolder.Add(dir,names);
            }
            string found;
            return !String.IsNullOrEmpty(key)&&names.TryGetValue(key,out found)&&
                String.Equals(Path.GetExtension(file),Path.GetExtension(found),StringComparison.OrdinalIgnoreCase)?found:null;
        }
        internal static bool Related(string expected,string next)
        {
            if(String.IsNullOrEmpty(expected)||String.IsNullOrEmpty(next))return false;
            if(String.Equals(expected,next,StringComparison.OrdinalIgnoreCase))return true;
            if(!Library.Local(expected)||!Library.Local(next))return false;
            // Some updaters embed a version in one folder component.
            const string version=@"(?<=\\)(?:app-|v)?\d+(?:\.\d+){1,4}(?=\\)";
            return String.Equals(Regex.Replace(expected,version,"#",RegexOptions.IgnoreCase),
                Regex.Replace(next,version,"#",RegexOptions.IgnoreCase),StringComparison.OrdinalIgnoreCase);
        }
        internal Observation Read(Shortcut item)
        {
            var o=new Observation{Path=item.FileName,Report=check.Check(item)};
            try{
                var old=item.LocalIcon;
                if(old==null||!old.Link||item.OnExit!=null||!Library.Supported(o.Path))return o;
                if(o.Report.State==LinkState.MissingLink){
                    if(check.Inspect(Path.GetDirectoryName(o.Path))!=ShortcutCheck.Presence.Directory)return o;
                    var renamed=FindRename(o.Path,old.Identity);
                    if(renamed==null){
                        o.Missing=!String.IsNullOrEmpty(old.Identity)&&!String.IsNullOrEmpty(old.Hash);
                        if(Library.Local(old.Target)){
                            var status=check.Inspect(old.Target);
                            o.LongWait=status==ShortcutCheck.Presence.Missing;
                            if(status==ShortcutCheck.Presence.Unknown)o.Missing=false;
                        }
                        return o;
                    }
                    o.Path=renamed;
                }
                if(check.Inspect(o.Path)!=ShortcutCheck.Presence.File||
                    (File.GetAttributes(o.Path)&FileAttributes.ReparsePoint)!=0)return o;
                string id=Library.Identity(o.Path);
                if(id==null||new FileInfo(o.Path).Length>1024*1024)return o;
                string hash=Library.Digest(o.Path);
                if(id!=old.Identity||o.Path!=item.FileName){
                    var next=check.Check(new Shortcut{FileName=o.Path});
                    if(id!=old.Identity&&hash!=old.Hash&&
                       !(next.State==LinkState.Exists&&Related(old.Target,next.Target)))return o;
                    o.Report=next;
                }
                if(o.Report.State==LinkState.Replaced||o.Report.State==LinkState.BrokenLink)return o;
                if(o.Report.State==LinkState.Unknown&&hash!=old.Hash)return o;
                if(o.Report.State==LinkState.MissingTarget&&hash!=old.Hash)return o;
                if(o.Report.State==LinkState.Exists||o.Report.State==LinkState.MissingTarget){
                    if(Library.Local(o.Report.Target)&&Library.IsProgram(o.Report.Target))
                        o.Product=Product(o.Report.Target,Related(old.Target,o.Report.Target)?old.Product:null);
                    else if(o.Report.State==LinkState.Exists&&o.Path.EndsWith(".url",StringComparison.OrdinalIgnoreCase)&&
                        Regex.IsMatch(o.Report.Target??"",@"^\d+$"))o.Product="Steam/"+o.Report.Target;
                }
                o.Identity=id;o.Hash=hash;
            }catch(Exception){o.Report=LinkReport.Unknown("正在写入或暂时无法核实，保留原项目。");o.Missing=false;o.Identity=null;}
            return o;
        }
    }

    public sealed partial class Library
    {
        sealed class PendingLoss
        {
            internal string Key;
            internal DateTime Since,Last;
            internal int Count;
        }
        readonly Dictionary<string,PendingLoss> pendingLoss=new Dictionary<string,PendingLoss>();
        internal bool PendingSync {get{return pendingLoss.Count>0;}}
        internal const int RetentionDays=30;
        string SnapshotPath(string id,bool archived=false)
        {
            Guid key;
            if(!Guid.TryParseExact(id,"N",out key))throw new IOException("快捷方式标识无效。");
            return Path.Combine(StateDir,"同步副本",key.ToString("N")+(archived?".removed":".bin"));
        }
        // Hold on to the previous recovery bytes until the corresponding
        // layout update is durable. Track only files written by this edit.
        sealed class CopyChange
        {
            internal string Id,Backup,Hash;
        }
        List<CopyChange> editCopies;
        void FinishCopies(List<CopyChange> copies,bool commit)
        {
            for(int n=copies.Count-1;n>=0;n--){
                var change=copies[n];
                try{
                    if(commit){
                        if(change.Backup!=null)File.Delete(change.Backup);
                    }else if(change.Backup==null)RemoveSnapshot(change.Id,change.Hash);
                    else{
                        string path=SnapshotPath(change.Id);
                        if(Identity(path)!=null&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0&&Digest(path)==change.Hash)
                            File.Replace(change.Backup,path,null);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            copies.Clear();
        }
        string SnapshotLink(string id,string file,List<CopyChange> copies=null,string expected=null)
        {
            string path=SnapshotPath(id);
            if(new FileInfo(file).Length>1024*1024)return null;
            string hash=Digest(file);
            if(expected!=null&&hash!=expected)return null;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var input=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    input.CopyTo(output);output.Flush(true);
                }
                if(Digest(temp)!=hash)throw new IOException("快捷方式正在变化。");
                string rollback=null;
                if(File.Exists(path)){
                    if(copies!=null)rollback=temp+".prev";
                    File.Replace(temp,path,rollback);
                }else File.Move(temp,path);
                if(copies!=null)copies.Add(new CopyChange{Id=id,Backup=rollback,Hash=hash});
                return hash;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        void RemoveSnapshot(string id,string hash,bool archived=false)
        {
            try{
                string file=SnapshotPath(id,archived);
                if(File.Exists(file)&&Identity(file)!=null&&
                    (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0&&Digest(file)==hash)
                    File.Delete(file);
            }catch(Exception){}
        }
        static int RankAtRemoval(int index,IEnumerable<int> priorRanks)
        {
            foreach(int rank in priorRanks)if(rank<=index)index++;
            return index;
        }
        // Older versions only recorded visible indices. Reconstruct the gaps
        // in removal order, always considering a batch as a single operation.
        // Opening an old layout never writes to it or restores a shortcut.
        void InitializeRecoveryRanks()
        {
            if(!Data.Recent.Any(r=>r.Rank<0))return;
            foreach(var group in Data.Recent.GroupBy(r=>r.FolderId)){
                var prior=new List<int>();
                foreach(var batch in group.OrderBy(r=>r.AtUtc).GroupBy(r=>r.AtUtc)){
                    foreach(var r in batch)if(r.Rank<0)r.Rank=RankAtRemoval(r.Index,prior);
                    prior.AddRange(batch.Select(r=>r.Rank));
                    prior.Sort();
                }
            }
        }
        internal void Expire(DateTime now)
        {
            var past=Data.Recent.Where(r=>(now-r.AtUtc).TotalDays>=RetentionDays).ToList();
            if(past.Count==0)return;
            var prior=Data.Recent;
            Data.Recent=prior.Except(past).ToList();
            var ranks=Data.Recent.Where(r=>r.Rank>=0).ToDictionary(r=>r,r=>r.Rank);
            foreach(var pair in ranks)
                pair.Key.Rank-=past.Count(r=>r.FolderId==pair.Key.FolderId&&r.Rank>=0&&r.Rank<pair.Value);
            try{Save();}catch{
                Data.Recent=prior;
                foreach(var pair in ranks)pair.Key.Rank=pair.Value;
                throw;
            }
            foreach(var r in past){
                if(All.Any(i=>i.Id==r.Item.Id)||Data.Recent.Any(a=>a.Item.Id==r.Item.Id))continue;
                RemoveSnapshot(r.Item.Id,r.Item.LocalIcon.Hash);
                if(r.Archived)RemoveSnapshot(r.Item.Id,r.Item.LocalIcon.Hash,true);
            }
        }
        bool Due(Shortcut item,Observation o,DateTime now)
        {
            var local=item.LocalIcon;
            bool deleted=o.Missing&&Data.Sync.Deleted&&o.Report.State==LinkState.MissingLink;
            bool uninstall=o.Identity==local.Identity&&o.Hash==local.Hash&&
                Same.Equals(local.Target,o.Report.Target)&&!String.IsNullOrEmpty(local.Product)&&
                ((Data.Sync.Uninstalled&&o.Report.State==LinkState.MissingTarget&&o.Product==""&&
                    !local.Product.StartsWith("Steam/",StringComparison.Ordinal))||
                 (Data.Sync.Steam&&o.Report.State==LinkState.SteamMissing&&local.Product=="Steam/"+local.Target));
            if(!deleted&&!uninstall){pendingLoss.Remove(item.Id);return false;}
            string key=o.Report.State+"|"+o.Path+"|"+local.Identity+"|"+local.Hash+"|"+local.Target+"|"+o.LongWait;
            PendingLoss pending;
            // Do not credit a restart, sleep, clock jump, or an interrupted
            // sequence of observations towards the grace period.
            if(!pendingLoss.TryGetValue(item.Id,out pending)||pending.Key!=key||now<pending.Last||
                now-pending.Last>TimeSpan.FromMinutes(6)){
                pendingLoss[item.Id]=new PendingLoss{Key=key,Since=now,Last=now,Count=1};return false;
            }
            if((now-pending.Last).TotalSeconds>=5){pending.Count++;pending.Last=now;}
            return pending.Count>=3&&(now-pending.Since).TotalMinutes>=(deleted&&!o.LongWait?2:15);
        }
        internal void ResetGrace(){pendingLoss.Clear();}
        // Revalidate immediately before committing. A replacement at the last
        // moment must not inherit a stale uninstallation verdict.
        bool StillGone(Shortcut item,Observation prior,SyncScan final)
        {
            var o=final.Read(item);
            if(!o.Report.Matches(prior.Report)||o.Path!=item.FileName)return false;
            if(prior.Missing)return o.Missing&&o.LongWait==prior.LongWait;
            return o.Identity!=null&&o.Identity==prior.Identity&&o.Hash==prior.Hash&&o.Product==prior.Product;
        }
        internal bool ApplySync(Shortcut[] items,Observation[] results,DateTime now,Func<SyncScan> verify=null)
        {
            if(exposed)return false;
            Returns.Clear();
            Expire(now);
            bool dirty=false,redraw=false;
            var undo=new List<Action>();
            var copies=new List<CopyChange>();
            var ready=new Dictionary<Shortcut,Observation>();
            var live=new HashSet<Shortcut>(All);
            foreach(var id in pendingLoss.Keys.Where(k=>!live.Any(i=>i.Id==k)).ToList())pendingLoss.Remove(id);
            for(int n=0;n<items.Length;n++){
                var item=items[n];var o=results[n];
                if(o==null||!live.Contains(item)||!IsLink(item))continue;
                var old=item.LocalIcon;
                try{
                    if(o.Identity!=null){
                        if(!OnDesktop(o.Path)||Identity(o.Path)!=o.Identity||
                            live.Any(i=>i!=item&&Same.Equals(i.FileName,o.Path))){pendingLoss.Remove(item.Id);continue;}
                        bool rename=!Same.Equals(item.FileName,o.Path);
                        bool replace=o.Identity!=old.Identity;
                        bool changed=o.Hash!=old.Hash;
                        string product=old.Product,target=old.Target;
                        if(o.Report.State==LinkState.Exists){
                            if(!Same.Equals(target,o.Report.Target))product=null;
                            target=o.Report.Target;
                            if(o.Product!=null)product=o.Product.Length==0?null:o.Product;
                        }
                        if(replace||rename||changed||product!=old.Product||target!=old.Target||!File.Exists(SnapshotPath(item.Id))){
                            if((File.GetAttributes(o.Path)&FileAttributes.ReparsePoint)!=0||Digest(o.Path)!=o.Hash)continue;
                            if((changed||!File.Exists(SnapshotPath(item.Id)))&&SnapshotLink(item.Id,o.Path,copies,o.Hash)!=o.Hash)continue;
                            string priorPath=item.FileName,priorOriginal=item.Original;
                            undo.Add(()=>{item.FileName=priorPath;item.Original=priorOriginal;item.LocalIcon=old;});
                            if(rename||replace||changed){
                                Art.Forget(item.FileName);Art.Forget(o.Path);redraw=true;
                                pendingLoss.Remove(item.Id);
                            }
                            if(rename){item.Original=o.Path;item.FileName=o.Path;}
                            item.LocalIcon=new LocalIcon{Link=true,Identity=o.Identity,Added=old.Added,
                                Target=target,Product=product,Hash=o.Hash};
                            dirty=true;
                        }
                        if(!replace&&!rename)SetVisibility(item,true,false);
                    }
                    if(Due(item,o,now))ready.Add(item,o);
                }catch(Exception){pendingLoss.Remove(item.Id);}
            }
            if(dirty){
                try{Save();}
                catch{
                    foreach(var restore in undo)restore();
                    FinishCopies(copies,false);
                    ResetGrace();
                    throw;
                }
                FinishCopies(copies,true);
                foreach(var i in items.Where(i=>live.Contains(i)&&IsLink(i))){
                    try{if(Present(i))SetVisibility(i,true,false);}catch(Exception){}
                }
            }
            if(ready.Count>0){
                var final=verify==null?new SyncScan():verify();
                foreach(var group in ready.Keys.Select(Locate).Distinct().ToList()){
                    var candidates=group.Items.Where(i=>ready.ContainsKey(i)&&StillGone(i,ready[i],final)).ToList();
                    foreach(var i in group.Items.Where(ready.ContainsKey).Except(candidates))pendingLoss.Remove(i.Id);
                    var left=group.Items.Except(candidates).ToList();
                    if(candidates.Count==0||left.Count==1&&!Present(left[0]))continue;
                    foreach(var i in candidates)pendingLoss.Remove(i.Id);
                    var priorRanks=Data.Recent.Where(r=>r.FolderId==group.Id).Select(r=>r.Rank).OrderBy(rank=>rank).ToArray();
                    var batch=candidates.Select(i=>new SyncRemoval{Item=i,Name=group.Name,FolderId=group.Id,
                        Index=group.Items.IndexOf(i),Rank=RankAtRemoval(group.Items.IndexOf(i),priorRanks),
                        FolderIndex=Data.Folders.IndexOf(group),X=group.X,Y=group.Y,
                        AtUtc=now,Sibling=left.Count==1?left[0]:null,Archived=!ready[i].Missing,
                        Reason=ready[i].Missing?"桌面快捷方式已删除":ready[i].Report.State==LinkState.SteamMissing?"Steam 游戏已卸载":"软件已卸载"}).ToList();
                    Edit(()=>{
                        foreach(var r in batch){
                            var i=r.Item;
                            string backup=SnapshotPath(i.Id);
                            if(!File.Exists(backup)||Digest(backup)!=i.LocalIcon.Hash)
                                throw new IOException("快捷方式副本未通过校验，已暂停同步移除。");
                            if(r.Archived){
                                if(!Present(i)||Digest(i.FileName)!=i.LocalIcon.Hash)throw new IOException("文件已变化。");
                                string dest=SnapshotPath(i.Id,true);
                                Move(i.FileName,dest);
                                if(Digest(dest)!=i.LocalIcon.Hash)throw new IOException("文件已变化。");
                            }else if(new ShortcutCheck().Inspect(i.FileName)!=ShortcutCheck.Presence.Missing)
                                throw new IOException("快捷方式已恢复。");
                            group.Items.Remove(i);Data.Recent.Insert(0,r);
                        }
                    });
                    redraw=true;
                }
            }
            return redraw;
        }
    }
}
