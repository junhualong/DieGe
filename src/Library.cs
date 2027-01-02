using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace DieGe
{
    public class Shortcut
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string FileName, Original, Alias;
        public LocalIcon LocalIcon;
        public DesktopReturn OnExit;
        public DesktopHome Home;
        // A check describes the current machine and session, never the saved layout.
        internal LinkReport Report;
        internal bool NeedsReview {get{return Report!=null&&Report.Warning;}}
        [XmlIgnore] public string Label
        {
            get
            {
                if (!String.IsNullOrWhiteSpace(Alias)) return Alias;
                if(LocalIcon!=null&&LocalIcon.Directory)return Path.GetFileName(FileName);
                string name=Path.GetFileNameWithoutExtension(Original??FileName)??"";
                if(name.EndsWith(" - 快捷方式"))name=name.Substring(0,name.Length-" - 快捷方式".Length);
                if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=Path.GetFileNameWithoutExtension(name);
                return name;
            }
        }
    }
    public class Folder
    {
        public string Id=Guid.NewGuid().ToString("N");
        public string Name;
        public double X=Double.NaN,Y=Double.NaN;
        public List<Shortcut> Items=new List<Shortcut>();
    }
    public class Layout
    {
        public List<Folder> Folders=new List<Folder>();
        public SyncOptions Sync=new SyncOptions();
        public List<SyncRemoval> Recent=new List<SyncRemoval>();
    }
    public sealed class Restored
    {
        public Shortcut Item;
        public string Destination;
        public Folder From;
    }
    public sealed partial class Library
    {
        public readonly string StateDir,Desktop,Common,Storage,PublicStore,StateFile;
        public Layout Data;
        static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
        static readonly XmlSerializer Serializer=new XmlSerializer(typeof(Layout));
        public Action<string,bool> Changed;
        public List<Restored> Returns=new List<Restored>();
        readonly List<KeyValuePair<string,string>> moved=new List<KeyValuePair<string,string>>();
        public Library(string stateDir,string desktop,string storage,string common=null)
        {
            StateDir=Path.GetFullPath(stateDir);
            Desktop=Path.GetFullPath(desktop);
            Storage=Path.GetFullPath(storage);
            Common=Path.GetFullPath(common??Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            PublicStore=Path.Combine(StateDir,"公共快捷方式");
            StateFile=Path.Combine(StateDir,"layout.xml");
            if (File.Exists(StateFile))
            {
                try{Data=Read(StateFile);}
                catch(Exception){
                    if(!File.Exists(StateFile+".bak"))throw;
                    Data=Read(StateFile+".bak");
                    File.Copy(StateFile, StateFile+"."+DateTime.Now.Ticks+".invalid");
                }
            }
            else Data=new Layout();
            InitializeRecoveryRanks();
        }
        static Layout Read(string file)
        {
            using (var r=System.Xml.XmlReader.Create(file,
                  new System.Xml.XmlReaderSettings { DtdProcessing=System.Xml.DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=8000000 }))
                return (Layout)Serializer.Deserialize(r);
        }
        public void Save()
        {
            Directory.CreateDirectory(StateDir);
            string temp=StateFile+".tmp";
            using(var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                Serializer.Serialize(stream,Data);stream.Flush(true);
            }
            if(File.Exists(StateFile))File.Replace(temp,StateFile,StateFile+".bak");
            else File.Move(temp,StateFile);
        }
        public static bool Supported(string path)
        {
            if(String.IsNullOrWhiteSpace(path))return false;
            string extension=Path.GetExtension(path);
            return Same.Equals(extension,".lnk")||Same.Equals(extension,".url");
        }
        public static bool Local(string path)
        {
            return !String.IsNullOrEmpty(path)&&path.Length>2&&Char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\';
        }
        static bool InFolder(string path,string folder)
        {
            return Local(path)&&Same.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),folder);
        }
        public bool Personal(string path){return InFolder(path,Desktop)&&Supported(path);}
        public bool Shared(string path){return InFolder(path,Common)&&Supported(path);}
        public bool OnDesktop(string path){return Personal(path)||Shared(path);}
        public bool Managed(Shortcut item){return Stored(item)||InPlace(item);}
        public bool Stored(Shortcut item)
        {
            return ((InFolder(item.FileName,Storage)&&Personal(item.Original))||
                   (InFolder(item.FileName,PublicStore)&&Shared(item.Original)))&&Supported(item.FileName)
                   &&Same.Equals(Path.GetExtension(item.FileName),Path.GetExtension(item.Original));
        }
        public Folder Locate(Shortcut item){return Data.Folders.FirstOrDefault(f=>f.Items.Contains(item));}
        public IEnumerable<Shortcut> All {get{return Data.Folders.SelectMany(f=>f.Items);}}
        string FreeName(string path,bool reserveStored=false)
        {
            string candidate=path;
            for(int n=2;File.Exists(candidate)||Directory.Exists(candidate)||
                (reserveStored&&All.Any(i=>Same.Equals(i.FileName,candidate)));n++)
            {
                if(n>10000)throw new IOException("这个名称下已有太多同名文件。");
                candidate=Path.Combine(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path)+" ("+n+")"+Path.GetExtension(path));
            }
            return candidate;
        }
        void Move(string oldPath,string newPath)
        {
            File.Move(oldPath,newPath);
            moved.Add(new KeyValuePair<string,string>(oldPath,newPath));
        }
        // Roll back all earlier moves when a shortcut in the same gesture is unavailable.
        void Edit(Action action,Folder pending=null)
        {
            var groups=Data.Folders.ToList();
            var before=groups.ToDictionary(g=>g,g=>g.Items.ToList());
            if(pending!=null&&!before.ContainsKey(pending))before.Add(pending,pending.Items.ToList());
            var paths=All.Distinct().ToDictionary(x=>x,x=>new[]{x.FileName,x.Original});
            var pendingReturns=paths.Keys.ToDictionary(x=>x,x=>x.OnExit);
            var tracked=paths.Keys.ToDictionary(x=>x,x=>x.LocalIcon);
            var recent=Data.Recent.ToList();
            moved.Clear();Returns.Clear();visibilityEdits.Clear();hideAfterSave.Clear();
            bool persisted=false;
            editCopies=new List<CopyChange>();
            try
            {
                action();
                foreach(var g in Data.Folders.ToList())
                {
                    if(g.Items.Count==1){
                        // An updater can briefly remove the other item in a pair.
                        // Do not silently discard that record and its recovery copy.
                        var last=g.Items[0];
                        if(before.ContainsKey(g)&&before[g].Count>1&&InPlace(last)&&!Present(last))
                            throw new IOException("「"+g.Name+"」的剩余项目正在更新或暂时不可用。本次操作已取消，原集合已保留。");
                        Release(g,last);
                    }
                    if(g.Items.Count==0)Data.Folders.Remove(g);
                }
                Save();
                persisted=true;
                foreach(var entry in hideAfterSave){
                    visibilityEdits.Add(new KeyValuePair<Shortcut,bool>(entry,false));
                    SetVisibility(entry,true);
                }
                FinishCopies(editCopies,true);
                foreach(var i in paths.Keys.Where(i=>IsLink(i)&&Locate(i)==null&&
                    !Data.Recent.Any(r=>r.Item.Id==i.Id)))RemoveSnapshot(i.Id,i.LocalIcon.Hash);
            }
            catch(Exception ex)
            {
                var failed=new List<string>();
                foreach(var undo in visibilityEdits.AsEnumerable().Reverse()){
                    try{SetVisibility(undo.Key,undo.Value);}
                    catch(Exception){failed.Add(undo.Key.FileName);}
                }
                foreach(var p in moved.AsEnumerable().Reverse())
                {
                    try{File.Move(p.Value,p.Key);}
                    catch(Exception){
                        if(Shared(p.Key)){
                            try{
                                string personal=FreeName(Path.Combine(Desktop,Path.GetFileName(p.Key)));
                                File.Move(p.Value,personal);
                                if(Changed!=null)Changed(personal,true);
                                failed.Add(personal);
                                continue;
                            }catch(Exception){}
                        }
                        failed.Add(p.Value);
                    }
                }
                Data.Folders=groups;
                Data.Recent=recent;
                foreach(var g in before.Keys)g.Items=before[g];
                foreach(var pair in paths){pair.Key.FileName=pair.Value[0];pair.Key.Original=pair.Value[1];pair.Key.OnExit=pendingReturns[pair.Key];pair.Key.LocalIcon=tracked[pair.Key];}
                Returns.Clear();
                if(persisted)Save();
                FinishCopies(editCopies,false);
                if(failed.Count>0)throw new IOException("操作中止。以下快捷方式没能回到原路径，文件保存在这里。\n"+String.Join("\n",failed),ex);
                throw;
            }
            finally
            {
                editCopies=null;
                if(Changed!=null)
                {
                    foreach(var p in moved)
                    {
                        try{
                            if(OnDesktop(p.Key))Changed(p.Key,File.Exists(p.Key));
                            if(OnDesktop(p.Value))Changed(p.Value,File.Exists(p.Value));
                        }catch(Exception){}
                    }
                }
                moved.Clear();
                visibilityEdits.Clear();
                hideAfterSave.Clear();
            }
        }
        public void Normalize()
        {
            if(!Data.Folders.Any(f=>f.Items.Count<2)&&!All.Any(i=>i.LocalIcon==null&&OnDesktop(i.FileName)&&File.Exists(i.FileName)))return;
            Edit(()=>{
                foreach(var g in Data.Folders.Where(f=>f.Items.Count>1))
                foreach(var item in g.Items)
                    if(item.LocalIcon==null&&OnDesktop(item.FileName)&&File.Exists(item.FileName))Collect(item);
            });
        }
        void Collect(Shortcut item)
        {
            string src=item.FileName;
            if(DesktopObject(src)&&(Directory.Exists(src)||IsProgram(src))){
                if(item.LocalIcon==null)Track(item);
                return;
            }
            if(!OnDesktop(src))return;
            if(item.LocalIcon!=null)return;
            if(Data.Sync.OriginalPaths&&CanTrackLink(src)){Track(item);return;}
            string store=Shared(src)?PublicStore:Storage;
            Directory.CreateDirectory(store);
            string dest=FreeName(Path.Combine(store,Path.GetFileName(src)),true);
            Move(src,dest);item.Original=src;item.FileName=dest;
        }
        void Release(Folder source,Shortcut item)
        {
            if(InPlace(item)){
                if(Present(item)){
                    SetVisibility(item,false);
                    visibilityEdits.Add(new KeyValuePair<Shortcut,bool>(item,true));
                    Returns.Add(new Restored{Item=item,Destination=item.FileName,From=source});
                }
            }
            else if(Stored(item))
            {
                if(item.OnExit!=null&&!File.Exists(item.FileName)){
                    // The user may have edited a returned link. Keep that copy
                    // where it is when dissolving the old collection.
                    source.Items.Remove(item);return;
                }
                if(!File.Exists(item.FileName))throw new FileNotFoundException("未找到收纳文件，已保留原集合。\n"+item.FileName);
                string dest=FreeName(item.Original);
                try{Move(item.FileName,dest);}
                catch(UnauthorizedAccessException){
                    if(!Shared(item.Original))throw;
                    dest=FreeName(Path.Combine(Desktop,Path.GetFileName(item.Original)));
                    Move(item.FileName,dest);
                }
                Returns.Add(new Restored{Item=item,Destination=dest,From=source});
            }
            source.Items.Remove(item);
        }
        void Place(Shortcut item,Folder target,int index)
        {
            var src=Locate(item);
            if(src!=null)
            {
                int prior=src.Items.IndexOf(item);
                if(src==target&&prior<index)index--;
                src.Items.RemoveAt(prior);
            }
            target.Items.Insert(Math.Max(0,Math.Min(index,target.Items.Count)),item);
        }
        public Shortcut Insert(Folder target,IEnumerable<string> files,int index,Shortcut carried=null)
        {
            var input=files.Distinct(Same).ToList();
            bool fresh=!Data.Folders.Contains(target);
            if(fresh&&input.Count+(carried==null?0:1)<2)throw new InvalidOperationException("将两个不同的快捷方式叠在一起即可创建集合。");
            foreach(var file in input)if(!CanCollect(file)||(fresh&&!DesktopObject(file)))
                throw new FileNotFoundException("快捷方式不可用，已取消本次收纳。\n"+file);
            var homes=ReadHomes(input.Where(DesktopObject));
            Shortcut last=null;
            Edit(()=>{
                if(fresh)Data.Folders.Add(target);
                foreach(var filename in input)
                {
                    var path=Path.GetFullPath(filename);
                    var item=All.FirstOrDefault(x=>x.OnExit!=null&&Same.Equals(x.OnExit.Path,path)&&Stored(x)&&
                        !File.Exists(x.FileName)&&OnDesktop(path)&&Same.Equals(Path.GetExtension(x.FileName),Path.GetExtension(path)));
                    if(item!=null){
                        // The user explicitly dragged back a link that had
                        // changed while closed. Reuse its original slot and ID.
                        if(Data.Sync.OriginalPaths&&CanTrackLink(path)){item.FileName=path;Track(item);}
                        else Move(path,item.FileName);
                        item.OnExit=null;
                    }else{
                        item=All.FirstOrDefault(x=>Same.Equals(x.FileName,path))??new Shortcut{FileName=path};
                        Collect(item);
                    }
                    Remember(item,path,homes);
                    Place(item,target,index);
                    index=target.Items.IndexOf(item)+1;
                    last=item;
                }
                if(carried!=null){Place(carried,target,index);last=carried;}
            },target);
            return last;
        }
        public void Transfer(Shortcut item,Folder target,int index)
        {
            Edit(()=>Place(item,target,index));
        }
        public void Remove(Shortcut item,bool forgetMissing=false)
        {
            var g=Locate(item);
            if(g==null)return;
            Edit(()=>{
                if(forgetMissing&&!Present(item))g.Items.Remove(item);
                else Release(g,item);
            });
        }
        public void Dissolve(Folder folder=null)
        {
            Edit(()=>{
                foreach(var g in Data.Folders.Where(g=>folder==null||g==folder).ToList())
                foreach(var item in g.Items.ToList())Release(g,item);
            });
        }
        public int Recover()
        {
            var listed=new HashSet<string>(All.Select(i=>i.FileName),Same);
            var found=new List<Shortcut>();
            foreach(string dir in new[]{Storage,PublicStore})
            {
                if(!Directory.Exists(dir))continue;
                foreach(var p in Directory.GetFiles(dir).Where(p=>Supported(p)&&!listed.Contains(p)))
                    found.Add(new Shortcut{FileName=p,Original=Path.Combine(dir==Storage?Desktop:Common,Path.GetFileName(p))});
            }
            if(found.Count>0)Edit(()=>Data.Folders.Add(new Folder{Name="找回的快捷方式",Items=found.ToList()}));
            return found.Count;
        }
    }
}
