using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DieGe
{
    // Suggestions only affect ordering and the optional selection button. Nothing is selected on open.
    internal sealed class Choice
    {
        public string Path, Name;
        public bool Public, Suggest, Selected, Visible=true;
        public Border Row, Tick, Image;
    }
    internal sealed class DesktopPicker : Window
    {
        readonly List<Choice> choices;
        readonly int minimum;
        readonly StackPanel list;
        readonly Button add, recommend;
        readonly TextBlock number, empty;
        readonly TextBox find;
        public string[] Files;
        public bool Browse;
        static readonly string[,] categories={
            {"游戏|游玩|电竞|单机|网游|娱乐游戏|game|steam|主机","steam|epic games|ubisoft|battle.net|暴雪|战网|wegame|游戏|启动器|加速器|模拟器|鸣潮|三角洲行动|无畏契约|英雄联盟|燕云十六声|逆水寒|原神|崩坏|绝区零|艾尔登法环|只狼|巫师|饥荒|暗黑|星露谷|怪物猎人|赛博朋克|生化危机|minecraft|valorant|monster hunter|elden ring|sekiro|dark souls|stardew valley|plants vs|honkai|genshin|wuthering"},
            {"影音|视频|音乐|音频|媒体|娱乐|剪辑|影像|创作|设计|media","音乐|视频|播放器|直播|必剪|剪映|哔哩哔哩|酷狗|爱奇艺|优酷|potplayer|player|vlc|audacity|spotify|youtube|bandiview|bilibili|mpv|obs studio|photoshop|adobe|davinci|blender|格式工厂"},
            {"聊天|社交|通讯|通信|联系|沟通|消息|会议|chat","微信|^qq$|qq频道|^tim$|飞书|钉钉|腾讯会议|邮箱|邮件|kook|^x$|telegram|discord|signal|skype|zoom|teams|slack|outlook|whatsapp|wechat|weixin"},
            {"开发|编程|代码|编译|code|dev|编写","visual studio|vs code|cursor|pycharm|intellij|webstorm|sublime|antigravity|android studio|git|docker|postman|vscode|codeblocks"},
            {"浏览器|上网|浏览|web|browser","microsoft edge|chrome|firefox|夸克|浏览器|opera|brave|vivaldi"},
            {"办公|文档|office","office|word|powerpoint|excel|wps|onenote|outlook|notion|印象笔记|有道|金山|腾讯文档|pdf"},
            {"实用|工具|系统|效率|应用|软件|tool","everything|wiztree|有道|网盘|工具|迅雷|远程|安全|翻译|^7-zip|winrar|cpu-z|gpu-z|hwinfo|g hub|toDesk|baidunetdisk|powertoys|quark|夸克|元宝|gemini|deepseek|chatgpt|压缩|截图|snipaste"}
        };
        public static bool Suggested(string group,string path)
        {
            string name=Path.GetFileNameWithoutExtension(path);
            for(int i=0;i<categories.GetLength(0);i++){
                if(!Regex.IsMatch(group,categories[i,0],RegexOptions.IgnoreCase))continue;
                if(Regex.IsMatch(name,"Wallpaper Engine|壁纸引擎|Lossless Scaling|无损缩放",RegexOptions.IgnoreCase))
                    return categories[i,0].Contains("实用");
                if(Regex.IsMatch(name,categories[i,1],RegexOptions.IgnoreCase))return true;
                if(i==0&&path.EndsWith(".url",StringComparison.OrdinalIgnoreCase))
                {
                    try{
                        return File.ReadLines(path).Take(30).Any(line=>line.StartsWith("URL=steam://rungameid/",StringComparison.OrdinalIgnoreCase));
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }
                return false;
            }
            return false;
        }
        public static List<Choice> Available(Library lib,string name,string common)
        {
            var known=new HashSet<string>(lib.All.Select(i=>i.FileName),StringComparer.OrdinalIgnoreCase);
            var results=new List<Choice>();
            foreach(string folder in new[]{lib.Desktop,common})
            {
                if(!Directory.Exists(folder))continue;
                string[] files;
                try{files=Directory.GetFileSystemEntries(folder);}
                catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                foreach(string file in files.Where(lib.CanCollect))
                {
                    if(!known.Add(file))continue;
                    results.Add(new Choice{Path=file,Name=Directory.Exists(file)?Path.GetFileName(file):Path.GetFileNameWithoutExtension(file),
                        Public=folder==common,Suggest=Suggested(name,file)});
                }
            }
            return results.OrderByDescending(x=>x.Suggest).ThenBy(x=>x.Name).ToList();
        }
        public DesktopPicker(Library lib,Folder group,bool create=false)
        {
            minimum=create?2:1;
            Design.Bare(this);Width=566;Height=Math.Min(692,Shell.Primary.Height-28);
            ShowActivated=true;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Title=create?"选择至少两个桌面项目":"添加到「"+group.Name+"」";
            choices=Available(lib,group.Name,lib.Common);
            var shell=Design.Plate(23);shell.Padding=new Thickness(22,17,22,20);Content=shell;
            var body=new DockPanel();shell.Child=body;
            var head=new StackPanel();DockPanel.SetDock(head,Dock.Top);body.Children.Add(head);
            var bar=new DockPanel{Margin=new Thickness(0,0,0,6)};
            Design.DockRight(bar,Design.Tool("\uE711","取消",Close));
            bar.Children.Add(Design.Text(Title,19,null,true));head.Children.Add(bar);
            bar.MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
            head.Children.Add(Design.Text("程序和文件夹原地隐藏，快捷方式移入收纳目录。退出叠格后恢复显示。",12,Design.Dim));
            var searchRow=new DockPanel{Margin=new Thickness(0,17,0,11)};
            head.Children.Add(searchRow);
            int suggested=choices.Count(x=>x.Suggest);
            recommend=Design.Button("勾选建议  "+suggested,SelectSuggested);
            recommend.Margin=new Thickness(10,0,0,0);
            if(suggested==0)recommend.Visibility=Visibility.Collapsed;
            Design.DockRight(searchRow,recommend);
            var field=new Border{CornerRadius=new CornerRadius(9),Background=Design.ColorOf("#80121C19"),BorderBrush=Design.Line,
                BorderThickness=new Thickness(1),Padding=new Thickness(12,0,8,0)};
            var search=new DockPanel();
            search.Children.Add(Design.Glyph("\uE721",15,Design.Dim));
            var inputBox=new Grid{Margin=new Thickness(10,0,0,0)};
            var hint=Design.Text("搜索名称",13,Design.Dim);hint.IsHitTestVisible=false;
            find=new TextBox{FontSize=13,FontFamily=Design.Font,Foreground=Brushes.White,CaretBrush=Design.Mint,
                BorderThickness=new Thickness(0),Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center};
            inputBox.Children.Add(hint);inputBox.Children.Add(find);search.Children.Add(inputBox);
            field.Child=search;searchRow.Children.Add(field);
            var foot=new DockPanel{Margin=new Thickness(0,16,0,0)};
            DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);
            add=Design.Button(create?"创建集合":"收纳所选",()=>{
                Files=choices.Where(x=>x.Selected).Select(x=>x.Path).ToArray();
                if(Files.Length>=minimum)Close();
            },true);
            Design.DockRight(foot,add);
            var clear=Design.Button("清空",()=>{foreach(var c in choices){c.Selected=false;UpdateRow(c);}UpdateSummary();});
            clear.Margin=new Thickness(0,0,10,0);
            Design.DockRight(foot,clear);
            var browse=Design.Button("浏览其他位置…",()=>{Browse=true;Close();});
            browse.Margin=new Thickness(0,0,14,0);DockPanel.SetDock(browse,Dock.Left);
            if(!create)foot.Children.Add(browse);
            number=Design.Text("",12,Design.Dim);foot.Children.Add(number);
            list=new StackPanel();
            var scroller=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            body.Children.Add(scroller);
            foreach(var entry in choices)list.Children.Add(MakeRow(entry));
            empty=Design.Text("没有匹配的桌面项目",14,Design.Dim);
            empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(0,38,0,0);list.Children.Add(empty);
            find.TextChanged+=delegate{
                hint.Visibility=find.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
                string key=find.Text.Trim();
                foreach(var entry in choices){
                    entry.Visible=entry.Name.IndexOf(key,StringComparison.CurrentCultureIgnoreCase)>=0;
                    entry.Row.Visibility=entry.Visible?Visibility.Visible:Visibility.Collapsed;
                }
                scroller.ScrollToTop();UpdateSummary();
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
            Loaded+=delegate{find.Focus();LoadNext(0);};
            UpdateSummary();
        }
        void LoadNext(int index)
        {
            if(index>=choices.Count||!IsVisible)return;
            Dispatcher.BeginInvoke(new Action(()=>{
                if(!IsVisible)return;
                var c=choices[index];
                c.Image.Child=Design.Picture(new Shortcut{FileName=c.Path},25);
                LoadNext(index+1);
            }),DispatcherPriority.Background);
        }
        public void SelectSuggested()
        {
            foreach(var c in choices.Where(c=>c.Visible&&c.Suggest)){c.Selected=true;UpdateRow(c);}
            UpdateSummary();
        }
        void UpdateSummary()
        {
            int n=choices.Count(x=>x.Selected);
            number.Text="已选 "+n+" 项";add.IsEnabled=n>=minimum;add.Opacity=n>=minimum?1:.48;
            empty.Visibility=choices.Any(c=>c.Visible)?Visibility.Collapsed:Visibility.Visible;
            int potential=choices.Count(c=>c.Visible&&c.Suggest);
            recommend.Content="勾选建议  "+potential;recommend.IsEnabled=potential>0;
        }
        void UpdateRow(Choice entry)
        {
            entry.Tick.Background=entry.Selected?Design.Mint:Brushes.Transparent;
            entry.Tick.Child=entry.Selected?Design.Glyph("\uE73E",11,Design.ColorOf("#172F23")):null;
            entry.Row.Background=entry.Selected?Design.Accent:entry.Row.IsMouseOver?Design.Hover:Brushes.Transparent;
        }
        FrameworkElement MakeRow(Choice entry)
        {
            var row=new Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(11,0,10,0),Height=43,
                Margin=new Thickness(0,1,5,1),Cursor=Cursors.Hand,Focusable=true,ToolTip=entry.Path};
            entry.Row=row;var content=new DockPanel();row.Child=content;
            var tick=new Border{Width=17,Height=17,VerticalAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(4),
                BorderThickness=new Thickness(1),BorderBrush=Design.ColorOf("#71948A")};
            entry.Tick=tick;content.Children.Add(tick);
            entry.Image=new Border{Width=26,Height=26,Margin=new Thickness(13,0,12,0)};
            content.Children.Add(entry.Image);
            var type=Design.Text(entry.Public?"公共桌面":Path.GetExtension(entry.Path).TrimStart('.').ToUpperInvariant(),11,Design.Dim);
            type.Margin=new Thickness(14,0,0,0);Design.DockRight(content,type);
            if(entry.Suggest)Design.DockRight(content,Design.Text("建议",11,Design.Mint));
            var label=Design.Text(entry.Name,13);label.Margin=new Thickness(0,0,8,0);
            content.Children.Add(label);
            Action toggle=()=>{entry.Selected=!entry.Selected;UpdateRow(entry);UpdateSummary();};
            row.MouseLeftButtonUp+=delegate{toggle();};row.MouseEnter+=delegate{UpdateRow(entry);};row.MouseLeave+=delegate{UpdateRow(entry);};
            row.KeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Space||e.Key==Key.Enter){e.Handled=true;toggle();}};
            row.GotKeyboardFocus+=delegate{row.Background=Design.Hover;};row.LostKeyboardFocus+=delegate{UpdateRow(entry);};
            UpdateRow(entry);return row;
        }
    }
}
