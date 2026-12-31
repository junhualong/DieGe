using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DieGe
{
    internal enum LinkState
    {
        Exists, Unknown, MissingLink, MissingTarget, MissingItem, Replaced, BrokenLink, SteamMissing
    }

    internal sealed class LinkReport
    {
        public readonly LinkState State;
        public readonly string Detail,Target;
        public bool Warning {get{return State!=LinkState.Exists&&State!=LinkState.Unknown;}}
        public string Title
        {
            get{
                switch(State){
                    case LinkState.MissingLink:return "快捷方式已丢失";
                    case LinkState.MissingTarget:return "目标不存在";
                    case LinkState.MissingItem:return "原项目已丢失";
                    case LinkState.Replaced:return "原项目已被替换";
                    case LinkState.BrokenLink:return "快捷方式损坏";
                    case LinkState.SteamMissing:return "未检测到安装";
                    case LinkState.Unknown:return "未核实";
                    default:return "目标存在";
                }
            }
        }
        public LinkReport(LinkState state,string detail,string target=null)
        {State=state;Detail=detail;Target=target;}
        public static LinkReport Unknown(string reason){return new LinkReport(LinkState.Unknown,reason);}
        public bool Matches(LinkReport other)
        {
            return other!=null&&State==other.State&&String.Equals(Target,other.Target,StringComparison.OrdinalIgnoreCase);
        }
    }

    // Resolve a snapshot off the UI thread. A missing target must not change
    // Library.Present: the .lnk itself still needs to be restored on exit.
    internal sealed class ShortcutCheck
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
        static extern uint GetFileAttributesW(string path);
        internal enum Presence {File,Directory,Missing,Unknown}
        const uint Offline=0x1000,RecallOnOpen=0x40000,RecallOnDataAccess=0x400000;
        readonly Dictionary<char,bool> drives=new Dictionary<char,bool>();
        readonly Func<string,LinkReport> steamLookup;
        SteamInstalls steam;
        internal ShortcutCheck(Func<string,LinkReport> steamLookup=null){this.steamLookup=steamLookup;}

        internal Presence Inspect(string path)
        {
            if(!Library.Local(path)||path.Length>=32760)return Presence.Unknown;
            char letter=Char.ToUpperInvariant(path[0]);
            bool online;
            if(!drives.TryGetValue(letter,out online)){
                var disk=new DriveInfo(path.Substring(0,3));
                online=disk.DriveType==DriveType.Fixed&&disk.IsReady;
                drives[letter]=online;
            }
            if(!online)return Presence.Unknown;
            uint attr=GetFileAttributesW(path);
            if(attr==UInt32.MaxValue){
                int error=Marshal.GetLastWin32Error();
                // Access denied, missing network providers, invalid names etc.
                // are not evidence that a program was removed.
                return error==2||error==3?Presence.Missing:Presence.Unknown;
            }
            if((attr&(Offline|RecallOnOpen|RecallOnDataAccess))!=0)return Presence.Unknown;
            return (attr&16)!=0?Presence.Directory:Presence.File;
        }

        internal LinkReport Check(Shortcut item)
        {
            try{
                string file=item.FileName;
                if(item.OnExit!=null)return LinkReport.Unknown("退出时还原的文件尚未重新收纳，已保留。");
                var source=Inspect(file);
                if(source==Presence.Unknown)return LinkReport.Unknown("磁盘、同步状态或权限暂时无法核实。");
                if(source==Presence.Missing)
                    return new LinkReport(item.LocalIcon==null||item.LocalIcon.Link?LinkState.MissingLink:LinkState.MissingItem,file,file);
                if(item.LocalIcon!=null){
                    var id=Library.Identity(file);
                    if(id==null||String.IsNullOrEmpty(item.LocalIcon.Identity))
                        return LinkReport.Unknown("无法确认原项目的文件身份。");
                    if(item.LocalIcon.Identity!=id||item.LocalIcon.Directory!=(source==Presence.Directory))
                        return new LinkReport(LinkState.Replaced,"同名项目已经变化，保留现有文件。",file);
                    if(!item.LocalIcon.Link)return new LinkReport(LinkState.Exists,file,file);
                }
                if(source!=Presence.File||!Library.Supported(file))
                    return LinkReport.Unknown("无法识别此类型的快捷方式。");
                long len=new FileInfo(file).Length;
                if(len==0)return new LinkReport(LinkState.BrokenLink,"快捷方式文件为空。",file);
                if(len>1024*1024)return LinkReport.Unknown("文件过大，已跳过。");
                if(file.EndsWith(".url",StringComparison.OrdinalIgnoreCase))return InternetLink(file);
                if(len<76)return new LinkReport(LinkState.BrokenLink,"快捷方式文件不完整。",file);
                int unused;
                string target=Art.LinkPath(file,false,out unused);
                if(String.IsNullOrWhiteSpace(target)||target.Length>=1023)
                    return LinkReport.Unknown("系统、商店应用或其他特殊快捷方式无法直接核实。");
                return Target(Environment.ExpandEnvironmentVariables(target.Trim().Trim('"')));
            }catch(Exception){
                return LinkReport.Unknown("暂时无法读取或解析快捷方式。");
            }
        }
        LinkReport Target(string path)
        {
            if(!Library.Local(path)||path.IndexOf('%')>=0)
                return LinkReport.Unknown("网络位置、变量或特殊目标无法在本机核实。");
            var where=Inspect(path);
            if(where==Presence.Missing)return new LinkReport(LinkState.MissingTarget,path,path);
            if(where==Presence.Unknown)return LinkReport.Unknown("目标所在磁盘、同步状态或权限暂时无法核实。");
            return new LinkReport(LinkState.Exists,path,path);
        }
        LinkReport InternetLink(string file)
        {
            string value=null;
            using(var input=new StreamReader(file,Encoding.Default,true)){
                string line;
                while((line=input.ReadLine())!=null){
                    int equal=line.IndexOf('=');
                    if(equal>0&&line.Substring(0,equal).Trim().Equals("URL",StringComparison.OrdinalIgnoreCase)){
                        value=line.Substring(equal+1).Trim();break;
                    }
                }
            }
            if(String.IsNullOrWhiteSpace(value))return new LinkReport(LinkState.BrokenLink,"没有找到 URL 地址。",file);
            var app=Regex.Match(value,@"^steam://(?:rungameid|run|launch)/([1-9][0-9]{0,9})(?:/.*)?$",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            if(app.Success){
                string id=app.Groups[1].Value;
                if(steamLookup!=null)return steamLookup(id);
                if(steam==null)steam=new SteamInstalls(this);
                return steam.Check(id);
            }
            Uri url;
            if(!Uri.TryCreate(value,UriKind.Absolute,out url))
                return LinkReport.Unknown("无法可靠解析此链接。");
            if(url.IsFile&&!url.IsUnc)return Target(url.LocalPath);
            return LinkReport.Unknown(url.Scheme=="http"||url.Scheme=="https"?
                "网页链接，只读取地址，不联网检查。":"协议或网络链接，未尝试启动。");
        }

        // A steam:// shortcut can open the client even after a game is
        // uninstalled. The library index alone can contain stale app IDs.
        sealed class SteamInstalls
        {
            readonly List<string> folders=new List<string>();
            readonly bool complete;
            readonly ShortcutCheck disk;
            public SteamInstalls(ShortcutCheck disk)
            {
                this.disk=disk;
                string root=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
                if(String.IsNullOrWhiteSpace(root))return;
                root=root.Replace('/','\\');
                if(!Library.Local(root))return;
                var main=Path.Combine(root,"steamapps");
                folders.Add(main);
                var config=Path.Combine(main,"libraryfolders.vdf");
                if(disk.Inspect(config)!=Presence.File||new FileInfo(config).Length>2097152)return;
                foreach(string line in File.ReadLines(config)){
                    var m=Regex.Match(line,"^\\s*\"path\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase);
                    if(!m.Success)continue;
                    var folder=Path.Combine(m.Groups[1].Value.Replace(@"\\",@"\").Replace('/','\\'),"steamapps");
                    if(!folders.Contains(folder,StringComparer.OrdinalIgnoreCase))folders.Add(folder);
                    complete=true;
                }
            }
            public LinkReport Check(string id)
            {
                object installed=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\Apps\"+id,"Installed",null);
                return disk.SteamGame(id,folders,complete,installed is int?(int)installed:-1);
            }
        }
        internal LinkReport SteamGame(string id,IEnumerable<string> folders,bool complete,int registered)
        {
            bool reachable=complete,any=false;
            foreach(string folder in folders){
                any=true;
                if(Inspect(folder)!=Presence.Directory){reachable=false;continue;}
                string manifest=Path.Combine(folder,"appmanifest_"+id+".acf");
                var status=Inspect(manifest);
                if(status==Presence.Missing)continue;
                if(status!=Presence.File||new FileInfo(manifest).Length>2097152){reachable=false;continue;}
                var raw=File.ReadAllText(manifest);
                var dir=Regex.Match(raw,"\"installdir\"\\s+\"([^\"]+)\"",RegexOptions.IgnoreCase);
                if(dir.Success&&dir.Groups[1].Value.IndexOfAny(new[]{'/','\\',':'})<0&&
                   dir.Groups[1].Value!=".."&&dir.Groups[1].Value!="."&&
                   Inspect(Path.Combine(folder,"common",dir.Groups[1].Value))==Presence.Directory)
                    return new LinkReport(LinkState.Exists,"已找到 Steam 安装清单和游戏目录。",id);
                reachable=false;
            }
            if(any&&reachable&&registered==0)
                return new LinkReport(LinkState.SteamMissing,"Steam 未标记为已安装，所有可用库均无安装清单。可保留链接用于重装。",id);
            return LinkReport.Unknown("Steam 库未连接、正在更新或安装状态无法核实。");
        }
    }
}
