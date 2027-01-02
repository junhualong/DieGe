using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace DieGe
{
    public sealed class LocalIcon
    {
        public string Identity;
        public int Added;
        public bool Directory;
        public bool Link;
        public string Hash,Target,Product;
    }
    public sealed class DesktopReturn
    {
        public string Path,Hash,Identity;
    }
    public sealed class DesktopHome
    {
        public double X,Y,StepX,StepY;
        public int Icon;
    }
    public sealed partial class Library
    {
        // Positions are hints only. An unavailable Explorer must never prevent
        // a file transaction or make an unrelated desktop item eligible.
        public Func<string[],Dictionary<string,DesktopHome>> ReadDesktopHomes;
        Dictionary<string,DesktopHome> ReadHomes(IEnumerable<string> files)
        {
            if(ReadDesktopHomes==null)return null;
            try{
                var batch=files.Where(Local).Distinct(Same).ToArray();
                return batch.Length==0?null:ReadDesktopHomes(batch);
            }catch(Exception){return null;}
        }
        static bool Remember(Shortcut item,string path,Dictionary<string,DesktopHome> homes)
        {
            DesktopHome pos;
            if(homes==null||!homes.TryGetValue(path,out pos)||pos==null)return false;
            item.Home=pos;
            return true;
        }
        internal bool JustReturned(Shortcut item)
        {
            if(InPlace(item))return Present(item);
            var s=item.OnExit;
            return s!=null&&Stored(item)&&OnDesktop(s.Path)&&!String.IsNullOrEmpty(s.Identity)
                &&s.Identity==Identity(s.Path);
        }
        public Action<string,bool> AttributesChanged;
        public Action<int,Action> Schedule;
        int session;
        bool exposed;
        readonly List<Shortcut> hideAfterSave=new List<Shortcut>();
        readonly List<KeyValuePair<Shortcut,bool>> visibilityEdits=new List<KeyValuePair<Shortcut,bool>>();
        const FileAttributes Visibility=FileAttributes.Hidden|FileAttributes.System;
        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh;
            public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
        internal static string Identity(string path)
        {
            // Read only the directory entry itself. Never follow a junction or
            // change visibility for a different file that reused an old name.
            using(var h=CreateFile(path,0,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero)){
                Info info;
                if(h.IsInvalid||!GetFileInformationByHandle(h,out info)||info.Links>1||
                    (info.IndexHigh==0&&info.IndexLow==0))return null;
                return info.Volume.ToString("X8")+info.IndexHigh.ToString("X8")+info.IndexLow.ToString("X8");
            }
        }
        static bool CanWriteFolder(string path)
        {
            using(var h=CreateFile(path,2,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero))return !h.IsInvalid;
        }
        public static bool IsProgram(string path){return Same.Equals(Path.GetExtension(path),".exe");}
        public bool DesktopObject(string path)
        {
            return Local(path)&&(InFolder(path,Desktop)||InFolder(path,Common));
        }
        public bool CanCollect(string path)
        {
            if(!Local(path))return false;
            if(Supported(path)&&File.Exists(path))return !All.Any(i=>i.LocalIcon!=null&&Same.Equals(i.FileName,path));
            if(!DesktopObject(path)||(!Directory.Exists(path)&&!(IsProgram(path)&&File.Exists(path))))return false;
            try{
                var flags=File.GetAttributes(path);
                if((flags&(FileAttributes.ReparsePoint|FileAttributes.System))!=0)return false;
                return !All.Any(i=>i.LocalIcon!=null&&Same.Equals(i.FileName,path));
            }catch(Exception){return false;}
        }
        public bool InPlace(Shortcut item)
        {
            return item.LocalIcon!=null&&DesktopObject(item.FileName)&&
                (item.LocalIcon.Directory||IsProgram(item.FileName)||IsLink(item));
        }
        internal bool IsLink(Shortcut i)
        {
            return i.LocalIcon!=null&&i.LocalIcon.Link&&!i.LocalIcon.Directory&&OnDesktop(i.FileName);
        }
        bool CanTrackLink(string file)
        {
            if(!OnDesktop(file)||!File.Exists(file))return false;
            using(var h=CreateFile(file,0x100,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero))
                return !h.IsInvalid&&Identity(file)!=null&&
                    (File.GetAttributes(file)&(FileAttributes.ReparsePoint|FileAttributes.System))==0&&
                    !(ShowHidden("Hidden",1)&&ShowHidden("ShowSuperHidden",1));
        }
        public bool Present(Shortcut item)
        {
            if(item.LocalIcon==null)return Local(item.FileName)&&Supported(item.FileName)&&File.Exists(item.FileName);
            if(!InPlace(item)||String.IsNullOrEmpty(item.LocalIcon.Identity))return false;
            if(item.LocalIcon.Directory?!Directory.Exists(item.FileName):!File.Exists(item.FileName))return false;
            return Identity(item.FileName)==item.LocalIcon.Identity;
        }
        static bool ShowHidden(string setting,int value)
        {
            object settingValue=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",setting,0);
            return settingValue is int&&(int)settingValue==value;
        }
        void Track(Shortcut item)
        {
            string file=item.FileName;
            var flags=File.GetAttributes(file);
            bool needSystem=ShowHidden("Hidden",1);
            if(needSystem&&ShowHidden("ShowSuperHidden",1))
                throw new IOException("Windows 已设置显示受保护的系统文件，本次未隐藏桌面项目。");
            string key=Identity(file);
            if(key==null||(flags&(FileAttributes.ReparsePoint|FileAttributes.System))!=0)
                throw new IOException("无法安全识别此桌面项目，已保持原状。");
            var bits=needSystem?Visibility:FileAttributes.Hidden;
            bool link=OnDesktop(file)&&File.Exists(file);
            var local=new LocalIcon{Identity=key,Directory=Directory.Exists(file),Added=(int)(bits&~flags),Link=link};
            if(link){
                if(String.IsNullOrEmpty(item.Original))item.Original=file;
                local.Hash=SnapshotLink(item.Id,file,editCopies);
            }
            item.LocalIcon=local;
            hideAfterSave.Add(item);
        }
        void SetVisibility(Shortcut item,bool hide,bool review=true)
        {
            if(!Present(item))throw new IOException("桌面项目已移动或被替换，保持原状。");
            var flags=File.GetAttributes(item.FileName);
            if((flags&FileAttributes.ReparsePoint)!=0)throw new IOException("跳过链接目录。");
            var bits=(FileAttributes)item.LocalIcon.Added&Visibility;
            var next=hide?flags|bits:flags&~bits;
            if(next!=flags){
                File.SetAttributes(item.FileName,next);
                if(AttributesChanged!=null)AttributesChanged(item.FileName,hide);
            }
            if(!hide||!review||Schedule==null||item.LocalIcon.Link)return;
            // A freshly synced folder may receive its default flags a moment
            // later. Recheck briefly, but never follow a rename or a release.
            int generation=session;
            foreach(int delay in new[]{900,3100,7400}){
                Schedule(delay,()=>{
                    if(exposed||session!=generation||Locate(item)==null||!Present(item))return;
                    try{SetVisibility(item,true,false);}catch(IOException){}catch(UnauthorizedAccessException){}
                });
            }
        }
        internal static string Digest(string file)
        {
            using(var sha=SHA256.Create())
            using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                return Convert.ToBase64String(sha.ComputeHash(stream));
        }
        string ReturnName(Shortcut item,HashSet<string> planned,bool sharedWritable)
        {
            string where=Shared(item.Original)&&sharedWritable?Common:Desktop;
            var filename=Path.GetFileNameWithoutExtension(item.Original);
            var ext=Path.GetExtension(item.Original);
            for(int n=1;n<=10000;n++){
                string name=filename+(n==1?"":" ("+n+")")+ext;
                if(planned.Contains(name))continue;
                if(new[]{Desktop,Common}.Any(dir=>File.Exists(Path.Combine(dir,name))||Directory.Exists(Path.Combine(dir,name))))continue;
                planned.Add(name);
                return Path.Combine(where,name);
            }
            throw new IOException("没有可用的桌面名称。");
        }
        static void Relocate(string source,string destination)
        {
            if(!File.Exists(source)||File.Exists(destination)||Directory.Exists(destination))
                throw new IOException("快捷方式的源或目标已发生变化。");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Move(source,destination);
        }
        // Write the return paths first. A power loss during a batch can then
        // leave a link at either end without losing its group or identity.
        public List<string> ShowDesktop()
        {
            var errors=new List<string>();
            var planned=new HashSet<string>(Same);
            var ready=new List<Shortcut>();
            bool publicWritable=CanWriteFolder(Common);
            foreach(var item in All.Where(Stored)){
                if(item.OnExit!=null||!File.Exists(item.FileName))continue;
                try{
                    var path=ReturnName(item,planned,publicWritable);
                    item.OnExit=new DesktopReturn{Path=path,Hash=Digest(item.FileName)};
                    ready.Add(item);
                }catch(Exception){errors.Add(item.Label);}
            }
            if(ready.Count>0){
                try{Save();}
                catch{foreach(var i in ready)i.OnExit=null;throw;}
            }
            exposed=true;session++;
            foreach(var item in All.Where(InPlace)){
                try{if(Present(item))SetVisibility(item,false);}
                catch(Exception){errors.Add(item.Label);}
            }
            foreach(var item in ready){
                var change=item.OnExit;
                try{
                    Relocate(item.FileName,change.Path);
                    change.Identity=Identity(change.Path);
                    if(Changed!=null)Changed(change.Path,true);
                }catch(Exception){
                    if(File.Exists(item.FileName))item.OnExit=null;
                    errors.Add(item.Label);
                }
            }
            if(ready.Count>0)Save();
            return errors;
        }
        // Upgrade a layout left in a 2.5 store after an interrupted session.
        // Record the exact destination before moving, just as on normal exit.
        void PrepareUpgrade()
        {
            if(!Data.Sync.OriginalPaths)return;
            var plan=All.Where(i=>Stored(i)&&i.OnExit==null&&File.Exists(i.FileName)&&
                !File.Exists(i.Original)&&!Directory.Exists(i.Original)&&
                CanWriteFolder(Path.GetDirectoryName(i.Original))).ToList();
            foreach(var item in plan){
                try{item.OnExit=new DesktopReturn{Path=item.Original,Hash=Digest(item.FileName)};}
                catch(Exception){}
            }
            if(plan.Count==0)return;
            Save();
            foreach(var item in plan.Where(i=>i.OnExit!=null)){
                try{Relocate(item.FileName,item.Original);item.OnExit.Identity=Identity(item.Original);}
                catch(Exception){}
            }
        }
        public List<string> Resume()
        {
            exposed=false;session++;
            var errors=new List<string>();
            bool dirty=false;
            PrepareUpgrade();
            var homes=ReadHomes(All.Where(Managed).Select(i=>InPlace(i)?i.FileName:
                i.OnExit==null?null:i.OnExit.Path));
            foreach(var i in All.Where(Stored)){
                var state=i.OnExit;
                if(state==null)continue;
                if(File.Exists(i.FileName)){i.OnExit=null;dirty=true;continue;}
                try{
                    if(!OnDesktop(state.Path)||!Same.Equals(Path.GetExtension(state.Path),Path.GetExtension(i.FileName))||
                        !File.Exists(state.Path)||String.IsNullOrEmpty(state.Hash)||
                        (File.GetAttributes(state.Path)&FileAttributes.ReparsePoint)!=0||
                        (!String.IsNullOrEmpty(state.Identity)&&state.Identity!=Identity(state.Path))||
                        state.Hash!=Digest(state.Path)){
                        errors.Add(i.Label);continue;
                    }
                    if(Data.Sync.OriginalPaths&&CanTrackLink(state.Path)){
                        string old=i.FileName;
                        i.FileName=state.Path;
                        try{Track(i);}catch{i.FileName=old;throw;}
                        i.OnExit=null;dirty=true;
                        continue;
                    }
                    Relocate(state.Path,i.FileName);
                    Remember(i,state.Path,homes);
                    i.OnExit=null;dirty=true;
                    if(Changed!=null)Changed(state.Path,false);
                }catch(Exception){errors.Add(i.Label);}
            }
            if(hideAfterSave.Count>0){Save();hideAfterSave.Clear();dirty=false;}
            foreach(var i in All.Where(InPlace)){
                try{SetVisibility(i,true);dirty|=Remember(i,i.FileName,homes);}
                catch(Exception){if(!IsLink(i)||Present(i))errors.Add(i.Label);}
            }
            if(dirty)Save();
            return errors;
        }
    }
}
