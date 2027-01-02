using System;
using System.IO;
using System.Linq;

namespace DieGe
{
    public sealed partial class Library
    {
        static Shortcut CopyItem(Shortcut item,string path)
        {
            return new Shortcut{Id=item.Id,Alias=item.Alias,FileName=path,Original=item.Original,Home=item.Home};
        }
        bool EligibleSibling(Shortcut sibling)
        {
            if(sibling==null||!InPlace(sibling)||!Present(sibling)||
                All.Any(x=>x.Id==sibling.Id||Same.Equals(x.FileName,sibling.FileName)))return false;
            if(IsLink(sibling)&&Digest(sibling.FileName)!=sibling.LocalIcon.Hash)return false;
            return (File.GetAttributes(sibling.FileName)&(FileAttributes.ReparsePoint|FileAttributes.System))==0;
        }
        internal bool CanReconnect(SyncRemoval entry)
        {
            if(!IsLink(entry.Item)||!File.Exists(entry.Item.FileName))return false;
            if(!Data.Folders.Any(g=>g.Id==entry.FolderId)&&!EligibleSibling(entry.Sibling))return false;
            if(entry.Archived)return entry.Item.LocalIcon.Product!=null&&
                (entry.Item.LocalIcon.Product.StartsWith("Steam/")?Data.Sync.Steam:Data.Sync.Uninstalled);
            return Data.Sync.Deleted;
        }
        internal bool RestoreRecent(SyncRemoval entry,bool automatic=false)
        {
            if(!Data.Recent.Contains(entry)||!IsLink(entry.Item))throw new IOException("记录已变化。");
            var old=entry.Item;
            var group=Data.Folders.FirstOrDefault(g=>g.Id==entry.FolderId);
            bool withSibling=group==null&&EligibleSibling(entry.Sibling);
            string path=old.FileName;
            bool exists=File.Exists(path);
            if(automatic&&(!exists||group==null&&!withSibling))return false;
            if(!exists&&Shared(path)&&!CanWriteFolder(Common))path=Path.Combine(Desktop,Path.GetFileName(path));
            if(All.Any(x=>x.Id==old.Id||Same.Equals(x.FileName,path))||Directory.Exists(path)||
                !exists&&File.Exists(path))throw new IOException("原位置已有同名项目，已保留现有文件。");
            string copy=SnapshotPath(old.Id,entry.Archived);
            if(exists){
                if(!CanTrackLink(path))throw new IOException("无法安全确认现有的快捷方式。");
                var report=new ShortcutCheck().Check(new Shortcut{FileName=path});
                if(Digest(path)!=old.LocalIcon.Hash&&!(report.State==LinkState.Exists&&
                    SyncScan.Related(old.LocalIcon.Target,report.Target)))
                    throw new IOException("同名快捷方式指向不同目标，已保留两个版本。");
                if(automatic&&entry.Archived&&report.State!=LinkState.Exists)return false;
            }else{
                if(!File.Exists(copy)||(File.GetAttributes(copy)&FileAttributes.ReparsePoint)!=0||
                    Digest(copy)!=old.LocalIcon.Hash)throw new IOException("找不到通过校验的副本。");
                using(var stream=File.OpenRead(copy))
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    stream.CopyTo(output);
                if(Changed!=null)Changed(path,true);
            }
            var restored=CopyItem(old,path);
            // If a former neighbour was moved or deleted, leave the link on the
            // desktop instead of taking it from a different collection.
            if(withSibling)group=new Folder{Id=entry.FolderId,Name=entry.Name,X=entry.X,Y=entry.Y};
            Edit(()=>{
                if(withSibling){
                    var sibling=CopyItem(entry.Sibling,entry.Sibling.FileName);
                    Track(sibling);group.Items.Add(sibling);
                    Data.Folders.Insert(Math.Max(0,Math.Min(Data.Folders.Count,entry.FolderIndex)),group);
                }
                if(group!=null){
                    if(!CanTrackLink(path))throw new IOException("无法在原路径隐藏，已保留桌面快捷方式。");
                    Track(restored);
                    // Missing earlier neighbours have no visible slot yet. They
                    // will push this shortcut forward when they return.
                    var pending=Data.Recent.Where(r=>r.FolderId==entry.FolderId);
                    int index=entry.Rank>=0
                        ?entry.Rank-pending.Count(r=>r.Rank>=0&&r.Rank<entry.Rank)
                        :entry.Index-pending.Count(r=>r.AtUtc==entry.AtUtc&&r.Index<entry.Index);
                    group.Items.Insert(Math.Max(0,Math.Min(group.Items.Count,index)),restored);
                }
                Data.Recent.Remove(entry);
            },group);
            if(entry.Archived)RemoveSnapshot(old.Id,old.LocalIcon.Hash,true);
            if(group==null)RemoveSnapshot(old.Id,old.LocalIcon.Hash);
            return group!=null;
        }
        internal bool Reconnect()
        {
            bool changed=false;
            foreach(var entry in Data.Recent.ToList()){
                try{if(CanReconnect(entry)&&RestoreRecent(entry,true))changed=true;}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return changed;
        }
    }
}
