using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;

namespace DieGe
{
    // Test-only icons and example data. Do not enumerate the user's desktop.
    internal static partial class Art
    {
        internal static void SampleIcon(string path,int n)
        {
            string[] glyphs={"\uE91B","\uE8C6","\uE768","\uE722","\uE790","\uE720",
                "\uE8EF","\uE787","\uE749","\uE774","\uE70B",
                "\uE70F","\uE8B7","\uE91B","\uE80F","\uE8B1","\uE721","\uE91C","\uE8D4","\uE8EF"};
            string[,] colors={
                {"#658DFF","#454FC3"},{"#F69662","#DA4258"},{"#6ADDBA","#03876C"},
                {"#6CCBFA","#1172C6"},{"#CD8CF9","#8752DB"},{"#F9BB4E","#EA7819"}};
            int i=n%6;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                dc.DrawRoundedRectangle(Design.Glass(colors[i,0],colors[i,1]),null,new Rect(0,0,64,64),14,14);
                var text=new FormattedText(glyphs[n],CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                    new Typeface(Design.GlyphFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),34,Brushes.White,1);
                dc.DrawText(text,new Point((64-text.Width)/2,(64-text.Height)/2));
            }
            var image=new RenderTargetBitmap(96,96,144,144,PixelFormats.Pbgra32);
            image.Render(visual);image.Freeze();Cache[path]=image;
        }
    }

    internal static class SampleUi
    {
        internal static Library Fixtures(string station)
        {
            var lib=new Library(Path.Combine(station,"state"),Path.Combine(station,"desk"),
                Path.Combine(station,"links"),Path.Combine(station,"common"));
            string[][] samples={
                new[]{"创作工具","画册","剪辑台","播放器","相机","调色板","录音"},
                new[]{"日常办公","计算器","日历","打印","浏览器","笔记本"},
                new[]{"项目资料","草稿","参考","计划","工作室","版本","索引","排期","素材","归档"}};
            int k=0;
            foreach(var labels in samples){
                var group=new Folder{Name=labels[0]};
                for(int j=1;j<labels.Length;j++){
                    var file=Path.Combine(station,"item-"+k+".lnk");
                    Art.SampleIcon(file,k++);
                    group.Items.Add(new Shortcut{FileName=file,Alias=labels[j]});
                }
                lib.Data.Folders.Add(group);
            }
            return lib;
        }
        static void Draw(DrawingContext dc,Window window,double x,double y)
        {
            var root=(FrameworkElement)window.Content;
            var size=new Size(window.Width,window.Height);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            var brush=new VisualBrush(root){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size),Stretch=Stretch.Fill};
            dc.DrawRectangle(brush,null,new Rect(x,y,size.Width,size.Height));
        }
        static void RenderSync(Organizer host,string output)
        {
            var items=host.Lib.All.ToArray();
            foreach(var item in items)item.Report=new LinkReport(LinkState.Exists,"");
            items[1].Report=new LinkReport(LinkState.MissingTarget,@"D:\Apps\剪辑台\editor.exe");
            items[7].Report=new LinkReport(LinkState.MissingLink,@"桌面\日历.lnk");
            items[10].Report=new LinkReport(LinkState.Unknown,"网页链接，只读取地址，不联网检查。");
            items[15].Report=new LinkReport(LinkState.Unknown,"目标所在磁盘、同步状态或权限暂时无法核实。");
            var at=new DateTime(2026,12,28,15,20,0,DateTimeKind.Local);
            host.Lib.Data.Recent.Add(new SyncRemoval{Item=new Shortcut{Alias="速记板"},Name="日常办公",
                AtUtc=at.ToUniversalTime(),Reason="桌面快捷方式已删除"});
            host.Lib.Data.Recent.Add(new SyncRemoval{Item=new Shortcut{Alias="截图助手"},Name="创作工具",
                AtUtc=at.AddDays(-1).AddHours(-4).ToUniversalTime(),Reason="软件已卸载"});
            host.Lib.Data.Recent.Add(new SyncRemoval{Item=new Shortcut{Alias="森林之旅"},Name="游戏",
                AtUtc=at.AddDays(-2).AddHours(5).ToUniversalTime(),Reason="Steam 游戏已卸载"});
            var review=new LinkReview(host);
            review.RenderResults();
            var sync=host.BuildSyncSettings();
            var body=(FrameworkElement)sync.Content;
            body.Measure(new Size(sync.Width,Double.PositiveInfinity));
            sync.Height=Math.Ceiling(body.DesiredSize.Height);
            const int w=1180,h=718;
            var scene=new DrawingVisual();
            using(var dc=scene.RenderOpen()){
                dc.DrawRectangle(Design.Glass("#19443F","#152336"),null,new Rect(0,0,w,h));
                dc.DrawGeometry(Design.Glass("#0D9980","#174060"),null,
                    Geometry.Parse("M0,0 L0,630 C309,399 365,23 945,0Z"));
                dc.DrawGeometry(Design.Glass("#239B87","#346C93"),null,
                    Geometry.Parse("M0,718 C425,670 462,43 1180,0 L1180,718Z"));
                dc.DrawGeometry(Design.Glass("#14685D","#15374F"),null,
                    Geometry.Parse("M224,718 C661,546 762,212 1180,320 L1180,718Z"));
                Draw(dc,review,22,Math.Floor((h-review.Height)/2));
                Draw(dc,sync,w-sync.Width-22,Math.Floor((h-sync.Height)/2));
            }
            var image=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);
            image.Render(scene);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var file=File.Create(Path.Combine(output,"sync.png")))png.Save(file);
            review.Close();sync.Close();
        }
        public static int Render(string station,string output)
        {
            var lib=Fixtures(station);
            var host=new Organizer(lib,false);
            for(int j=0;j<3;j++){
                var tile=new Tile(host,lib.Data.Folders[j]){Left=20,Top=100+100*j};
                host.Tiles.Add(tile);
            }
            var panel=new Flyout(host,host.Tiles[0],true);
            var find=new QuickFind(lib);
            find.Filter("创作工具");
            var scene=new DrawingVisual();
            const int w=1060,h=566;
            using(var dc=scene.RenderOpen()){
                dc.DrawRectangle(Design.Glass("#19443F","#152336"),null,new Rect(0,0,w,h));
                dc.DrawGeometry(Design.Glass("#0D9980","#174060"),null,
                    Geometry.Parse("M0,0 L0,490 C369,338 316,21 786,0Z"));
                dc.DrawGeometry(Design.Glass("#239B87","#346C93"),null,
                    Geometry.Parse("M0,566 C478,506 343,50 1060,0 L1060,566Z"));
                dc.DrawGeometry(Design.Glass("#14685D","#15374F"),null,
                    Geometry.Parse("M233,566 C617,436 697,193 1060,255 L1060,566Z"));
                for(int j=0;j<3;j++)Draw(dc,host.Tiles[j],26,142+100*j);
                var plate=panel.Bounds;
                Draw(dc,panel,122-plate.Left+panel.Left,(h-plate.Height)/2-plate.Top+panel.Top);
                Draw(dc,find,507,(h-find.Height)/2);
            }
            var bmp=new RenderTargetBitmap(w*2,h*2,192,192,PixelFormats.Pbgra32);
            bmp.Render(scene);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(Path.Combine(output,"sample.png")))png.Save(file);
            find.Close();panel.Close();
            foreach(var tile in host.Tiles)tile.Close();
            RenderSync(host,output);
            return 0;
        }
    }
}
