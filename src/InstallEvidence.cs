using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DieGe
{
    // Built once per check, off the UI thread. Only match a real installation
    // directory or executable, never a display name or publisher substring.
    internal sealed class InstallEvidence
    {
        readonly Dictionary<string,string> paths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> uninstallers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool complete=true;
        // A number of installers record only a command. Never run or resolve
        // that command. A dedicated uninstaller in a unique app directory is
        // useful evidence. Generic launchers, MSI and shared roots are not.
        internal static string UninstallDirectory(string command)
        {
            if(String.IsNullOrWhiteSpace(command)||command.Length>4096)return null;
            var match=Regex.Match(command.Trim(),@"^""?([A-Za-z]:\\[^""]+?\.exe)(?:""|\s|$)",RegexOptions.IgnoreCase);
            if(!match.Success)return null;
            string file=match.Groups[1].Value;
            if(file.IndexOfAny(Path.GetInvalidPathChars())>=0)return null;
            if(!Regex.IsMatch(Path.GetFileName(file),@"^(?:unins\d*|uninst|.*uninstall[^\\]*|.*卸载)\.exe$",RegexOptions.IgnoreCase))return null;
            string dir=Path.GetDirectoryName(file);
            if(dir==null||dir.Length<=3||dir.IndexOf('%')>=0||dir.Contains("..")||
                Regex.IsMatch(dir,@"\\(?:Users|Windows|System32|Program Files(?: \(x86\))?|ProgramData|AppData|Local|Roaming|Temp|Downloads|Desktop|Programs|Common Files|桌面|下载)$",RegexOptions.IgnoreCase))return null;
            return dir+"\\";
        }
        internal static string IconExecutable(string field)
        {
            if(String.IsNullOrWhiteSpace(field)||field.Length>4096)return null;
            int comma=field.LastIndexOf(','),index;
            if(comma>=0&&Int32.TryParse(field.Substring(comma+1),out index))field=field.Substring(0,comma);
            field=field.Trim().Trim('"');
            // DisplayIcon sometimes contains a complete command with quotes,
            // arguments or a resource ID. Never feed those to Path.GetExtension.
            if(!Library.Local(field)||field.IndexOfAny(Path.GetInvalidPathChars())>=0||
                !field.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
            return field;
        }
        internal InstallEvidence()
        {
            foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry32,RegistryView.Registry64}){
                try{
                    using(var root=RegistryKey.OpenBaseKey(hive,view))
                    using(var branch=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")){
                        if(branch==null)continue;
                        foreach(string name in branch.GetSubKeyNames()){
                            string key=hive+"/"+view+"/"+name;
                            keys.Add(key);
                            try{using(var entry=branch.OpenSubKey(name)){
                                if(entry==null){complete=false;continue;}
                                var location=entry.GetValue("InstallLocation") as string;
                                var icon=IconExecutable(entry.GetValue("DisplayIcon") as string);
                                if(!String.IsNullOrWhiteSpace(location)){
                                    location=location.Trim().Trim('"').TrimEnd('\\');
                                    if(Library.Local(location)&&location.Length>3)paths[location+"\\"]=key;
                                }
                                var home=UninstallDirectory(entry.GetValue("UninstallString") as string);
                                if(home!=null){
                                    string other;
                                    if(!uninstallers.TryGetValue(home,out other))uninstallers[home]=key;
                                    else if(other!=null&&other.Replace("/Registry32/","/Registry64/")!=
                                        key.Replace("/Registry32/","/Registry64/"))uninstallers[home]=null;
                                }
                                if(icon!=null)paths[icon]=key;
                            }}catch(Exception){complete=false;}
                        }
                    }
                }catch(Exception){complete=false;}
            }
        }
        // null means we could not verify a disappearance, "" means both
        // the prior product key and any matching replacement are absent.
        internal string Lookup(string exe,string previous)
        {
            string product;
            if(paths.TryGetValue(exe,out product))return product;
            string dir=Path.GetDirectoryName(exe);
            while(!String.IsNullOrEmpty(dir)&&dir.Length>3){
                if(paths.TryGetValue(dir+"\\",out product))return product;
                if(uninstallers.TryGetValue(dir+"\\",out product))return product;
                dir=Path.GetDirectoryName(dir);
            }
            if(!String.IsNullOrEmpty(previous)&&keys.Contains(previous))return previous;
            return complete?"":null;
        }
    }
}
