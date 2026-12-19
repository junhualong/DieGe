using System;
using System.IO;
using System.Reflection;

class LaunchProbe
{
    static int Main()
    {
        string exe=Assembly.GetExecutingAssembly().Location;
        string root=Path.GetDirectoryName(exe);
        if(Path.GetFileName(root)!="desktop"||!Directory.GetParent(root).Name.StartsWith("tmp-")||
            !File.Exists(Path.Combine(root,"My.folder.v1","untouched.txt")))return 1;
        File.WriteAllLines(Path.Combine(root,"launched.txt"),new[]{exe,Environment.CurrentDirectory});
        return 0;
    }
}
