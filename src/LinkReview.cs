using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DieGe
{
    internal sealed class LinkReview : Window
    {
        readonly Organizer host;
        readonly StackPanel rows=new StackPanel();
        readonly TextBlock summary,subtitle,empty,notice;
        readonly Button refresh,select,archive,backups;
        readonly ScrollViewer scroll;
        readonly Dictionary<Shortcut,CheckBox> choices=new Dictionary<Shortcut,CheckBox>();
        bool selecting;
        const string Hint="检查不会启动程序。查看期间暂停自动移除，可在托盘中设置同步。";
        string resultNote;
        internal LinkReview(Organizer organizer)
        {
            host=organizer;
            Design.Bare(this);
            Title="叠格 · 快捷方式检查";ShowActivated=true;
            var pt=Shell.CursorPosition;
            var area=Shell.WorkArea(pt.X,pt.Y);
            Width=Math.Min(638,area.Width);Height=Math.Min(676,area.Height);
            Left=Math.Round(area.Left+(area.Width-Width)/2);
            Top=Math.Round(area.Top+(area.Height-Height)/2);
            var shell=Design.Plate(20);shell.Padding=new Thickness(21,17,21,18);
            var content=new DockPanel();shell.Child=content;Content=shell;

            var title=new DockPanel{Height=36,LastChildFill=true};
            Design.DockRight(title,Design.Tool("\uE711","关闭",Close));
            var heading=Design.Text("快捷方式检查",20,null,true);
            heading.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            title.Children.Add(heading);
            DockPanel.SetDock(title,Dock.Top);content.Children.Add(title);

            var bar=new DockPanel{Margin=new Thickness(0,13,0,14)};
            refresh=Design.Button("重新检查",()=>{resultNote=null;host.CheckLinks();});
            refresh.Height=32;refresh.Margin=new Thickness(12,0,0,0);Design.DockRight(bar,refresh);
            var head=new StackPanel();
            summary=Design.Text("正在检查…",15,Design.Mint,true);
            subtitle=Design.Text("正在读取集合中的项目",12,Design.Dim);
            subtitle.Margin=new Thickness(0,6,0,0);
            head.Children.Add(summary);head.Children.Add(subtitle);bar.Children.Add(head);
            DockPanel.SetDock(bar,Dock.Top);content.Children.Add(bar);

            var foot=new StackPanel{Margin=new Thickness(0,12,0,0)};
            notice=Design.Text(Hint,12,Design.Dim);
            notice.Margin=new Thickness(2,0,0,12);
            notice.ToolTip="手动确认移出后，叠格管理的快捷方式会另存备份。目标程序和文件夹保持原样。";
            foot.Children.Add(notice);
            var actions=new Grid();
            actions.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            actions.ColumnDefinitions.Add(new ColumnDefinition());
            actions.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            select=Design.Button("全选",SelectAll);select.MinWidth=84;
            backups=Design.Button("查看备份",ShowBackups);
            backups.Margin=new Thickness(8,0,0,0);backups.HorizontalAlignment=HorizontalAlignment.Left;
            archive=Design.Button("移出所选",()=>host.ArchiveChecked(Selected()),true);
            archive.MinWidth=128;
            Design.AddAt(actions,select,0,0);Design.AddAt(actions,backups,0,1);Design.AddAt(actions,archive,0,2);
            foot.Children.Add(actions);
            DockPanel.SetDock(foot,Dock.Bottom);content.Children.Add(foot);
            empty=Design.Text("",15,Design.Dim);
            empty.HorizontalAlignment=HorizontalAlignment.Center;
            scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            content.Children.Add(new Grid{Children={scroll,empty}});
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Escape){e.Handled=true;Close();}
                if(e.Key==Key.F5&&refresh.IsEnabled){e.Handled=true;resultNote=null;host.CheckLinks();}
            };
            SetChecking();
        }
        void ShowBackups()
        {
            if(!Directory.Exists(host.Lib.LinkBackups))return;
            try{
                using(Process.Start(new ProcessStartInfo(host.Lib.LinkBackups){UseShellExecute=true})){}
            }catch(Exception e){MessageBox.Show(this,e.Message,"未能打开备份目录");}
        }
        internal void SetChecking()
        {
            summary.Text="正在检查…";subtitle.Text="正在读取快捷方式和本机安装清单";
            summary.Foreground=Design.Mint;empty.Text="";
            Enabled(refresh,false);Enabled(select,false);Enabled(archive,false);
            Enabled(backups,Directory.Exists(host.Lib.LinkBackups));scroll.IsEnabled=false;
        }
        static void Enabled(Button button,bool enable)
        {
            button.IsEnabled=enable;button.Opacity=enable?1:.46;
        }
        internal void AfterArchive(int removed,int saved)
        {
            resultNote="已移出 "+removed+" 项"+(saved>0?"，已备份 "+saved+" 个快捷方式。":"，仅修改了集合记录。");
        }
        internal void RenderResults()
        {
            choices.Clear();rows.Children.Clear();
            var items=host.Lib.All.ToList();
            var warnings=items.Where(i=>i.NeedsReview).OrderBy(i=>i.Report.State==LinkState.SteamMissing).ToList();
            int ok=items.Count(i=>i.Report!=null&&i.Report.State==LinkState.Exists);
            int unknown=items.Count-warnings.Count-ok;
            summary.Text=warnings.Count==0?(unknown==0?"未发现失效项目":"没有确认失效的项目"):warnings.Count+" 项需检查";
            summary.Foreground=warnings.Count>0?Design.Amber:Design.Mint;
            subtitle.Text="共 "+items.Count+" 项   ·   目标存在 "+ok+"   ·   未核实 "+unknown+"   ·   "+
                (host.LastLinkCheck==DateTime.MinValue?"刚刚":host.LastLinkCheck.ToString("HH:mm"))+" 检查";
            foreach(var item in warnings)AddItem(item,true);
            if(unknown>0){
                var text=Design.Text("未核实  ·  这些项目不会被选中",12,Design.Dim);
                text.Margin=new Thickness(4,10,0,8);rows.Children.Add(text);
                foreach(var item in items.Where(i=>i.Report!=null&&i.Report.State==LinkState.Unknown))AddItem(item,false);
            }
            empty.Text=items.Count==0?"还没有收纳项目":"所有项目都找到了本机目标";
            empty.Visibility=rows.Children.Count==0?Visibility.Visible:Visibility.Collapsed;
            scroll.IsEnabled=true;scroll.ScrollToTop();Enabled(refresh,true);
            Enabled(backups,Directory.Exists(host.Lib.LinkBackups));
            notice.Text=resultNote??Hint;
            notice.Foreground=resultNote==null?Design.Dim:Design.Mint;
            UpdateActions();
        }
        void AddItem(Shortcut item,bool eligible)
        {
            var report=item.Report;
            string group=host.Lib.Locate(item).Name;
            var row=new Border{CornerRadius=new CornerRadius(10),Height=65,Background=Design.ColorOf("#0EFFFFFF"),
                Margin=new Thickness(0,0,2,5),Padding=new Thickness(13,4,12,4),ToolTip=item.Label+" · "+group+"\n"+report.Detail};
            var line=new DockPanel();row.Child=line;
            if(eligible){
                var check=new CheckBox{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,13,0),
                    Cursor=Cursors.Hand};
                System.Windows.Automation.AutomationProperties.SetName(check,item.Label+"，"+group+"，"+report.Title);
                check.Checked+=delegate{UpdateActions();};check.Unchecked+=delegate{UpdateActions();};
                choices.Add(item,check);line.Children.Add(check);
                row.Cursor=Cursors.Hand;
                row.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
                    if(!check.IsMouseOver){check.IsChecked=check.IsChecked!=true;e.Handled=true;}
                };
                row.MouseEnter+=delegate{row.Background=Design.Hover;};
                row.MouseLeave+=delegate{row.Background=Design.ColorOf("#0EFFFFFF");};
            }
            var symbol=eligible?Design.Picture(item,32):Design.Glyph("\uE9CE",22,Design.Dim);
            symbol.Margin=new Thickness(0,0,12,0);symbol.VerticalAlignment=VerticalAlignment.Center;
            line.Children.Add(symbol);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var first=new DockPanel();
            var marker=Design.Text(report.Title,12,eligible?Design.Amber:Design.Dim);
            marker.Margin=new Thickness(12,0,0,0);Design.DockRight(first,marker);
            var title=Design.Text(item.Label+"   ·   "+group,14,null,true);
            first.Children.Add(title);info.Children.Add(first);
            var detail=Design.Text(report.Detail,12,Design.Dim);detail.Margin=new Thickness(0,5,0,0);
            info.Children.Add(detail);line.Children.Add(info);rows.Children.Add(row);
        }
        internal Shortcut[] Selected(){return choices.Where(k=>k.Value.IsChecked==true).Select(k=>k.Key).ToArray();}
        internal void SelectAll()
        {
            bool all=choices.Values.Any(x=>x.IsChecked!=true);
            selecting=true;
            try{foreach(var box in choices.Values)box.IsChecked=all;}
            finally{selecting=false;UpdateActions();}
        }
        void UpdateActions()
        {
            if(selecting)return;
            int n=Selected().Length;
            select.Content=choices.Count>0&&n==choices.Count?"取消全选":"全选";
            archive.Content=n>0?"移出所选（"+n+"）":"移出所选";
            Enabled(select,choices.Count>0);Enabled(archive,n>0);
        }
    }
}
