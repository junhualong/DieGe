using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace DieGe
{
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink
    {
        [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder name,int length,IntPtr data,uint flags);
        void GetIDList();void SetIDList();void GetDescription();void SetDescription();
        void GetWorkingDirectory();void SetWorkingDirectory();void GetArguments();void SetArguments();
        void GetHotkey();void SetHotkey();void GetShowCommand();void SetShowCommand();
        [PreserveSig]int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder name,int size,out int index);
    }
    internal static partial class Art
    {
        const int Limit=128,Signature=0x33474449;
        static bool dirty;
        public static int Hits {get;private set;}
        static string CacheFile(Library lib){return Path.Combine(lib.StateDir,"icons-v1.bin");}
        public static void Prepare(Library lib)
        {
            Cache.Clear();Hits=0;dirty=false;
            try{
                string file=CacheFile(lib);
                if(!File.Exists(file)||new System.IO.FileInfo(file).Length>4000000)return;
                var items=lib.All.GroupBy(i=>i.Id).ToDictionary(g=>g.Key,g=>g.First());
                using(var r=new BinaryReader(File.OpenRead(file))){
                    if(r.ReadInt32()!=Signature)return;
                    int n=r.ReadInt32();
                    if(n<0||n>Limit)return;
                    for(int i=0;i<n;i++){
                        string id=r.ReadString();
                        long stamp=r.ReadInt64();
                        int width=r.ReadByte(),height=r.ReadByte();
                        if(width<1||width>96||height<1||height>96)return;
                        int len=width*height*4;
                        byte[] pixels=r.ReadBytes(len);
                        if(pixels.Length!=len)return;
                        Shortcut item;
                        if(!items.TryGetValue(id,out item)||!lib.Present(item)||
                            File.GetLastWriteTimeUtc(item.FileName).Ticks!=stamp)continue;
                        var b=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);
                        b.Freeze();Cache[item.FileName]=b;Hits++;
                    }
                }
            }catch(Exception){Cache.Clear();Hits=0;dirty=true;}
        }
        public static void SaveCache(Library lib)
        {
            if(!dirty)return;
            try{
                Directory.CreateDirectory(lib.StateDir);
                string path=CacheFile(lib),tmp=path+".tmp";
                var keep=lib.All.Where(i=>Cache.ContainsKey(i.FileName)&&lib.Present(i)).Take(Limit).ToList();
                using(var w=new BinaryWriter(File.Create(tmp))){
                    w.Write(Signature);w.Write(keep.Count);
                    foreach(var i in keep){
                        var image=(BitmapSource)Cache[i.FileName];
                        if(image.Format!=PixelFormats.Pbgra32)image=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
                        int width=image.PixelWidth,height=image.PixelHeight;
                        if(width>96||height>96)throw new InvalidDataException();
                        byte[] pixels=new byte[4*width*height];
                        image.CopyPixels(pixels,width*4,0);
                        w.Write(i.Id);w.Write(File.GetLastWriteTimeUtc(i.FileName).Ticks);
                        w.Write((byte)width);w.Write((byte)height);w.Write(pixels);
                    }
                }
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                dirty=false;
            }catch(Exception){ /* Missing art is re-read from the source next time. */ }
        }
    }
}
