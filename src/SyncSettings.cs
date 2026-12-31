using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DieGe
{
    internal sealed partial class Organizer
    {
        void SyncSettings()
        {
            if(Busy||closing||InDrag||GridMoving||search!=null)return;
            WaitAt(null,null);ClosePopup(false);Busy=true;
            try{
                Lib.Expire(DateTime.UtcNow);
                BuildSyncSettings().ShowDialog();
            }finally{Busy=false;QueueLinkCheck(80);}
        }
        internal Sheet BuildSyncSettings()
        {
            var options=Lib.Data.Sync;
            var win=new Sheet("同步设置与最近移除","检测到变化后复查，平时每 5 分钟巡检。磁盘离线、权限不足或仅目标暂时缺失时保留原项目。"){Width=486};
            var body=win.Body;
            Func<string,bool,CheckBox> add=(label,value)=>{
                var choice=new CheckBox{Content=label,IsChecked=value,Foreground=Brushes.White,FontSize=13,
                    Margin=new Thickness(0,11,0,1),VerticalContentAlignment=VerticalAlignment.Center};
                body.Children.Add(choice);return choice;
            };
            var original=add("新收纳的快捷方式优先留在桌面原路径",options.OriginalPaths);
            var deleted=add("同步桌面删除，至少等待 2 分钟",options.Deleted);
            var programs=add("卸载记录和程序均消失后复查 15 分钟",options.Uninstalled);
            var steam=add("Steam 确认游戏已卸载后复查 15 分钟",options.Steam);
            var notify=add("显示检查和移除通知",options.Notify);
            var title=Design.Text("",15,Design.Mint,true);title.Margin=new Thickness(0,22,0,10);
            body.Children.Add(title);
            var rows=new StackPanel();
            body.Children.Add(new ScrollViewer{Content=rows,MaxHeight=Math.Min(212,Math.Max(78,SystemParameters.WorkArea.Height-460)),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            Action render=null;
            render=()=>{
                rows.Children.Clear();title.Text="最近移除   ·   "+Lib.Data.Recent.Count+" 项";
                if(Lib.Data.Recent.Count==0)rows.Children.Add(Design.Text("近 30 天没有自动移除的快捷方式",13,Design.Dim));
                foreach(var entry in Lib.Data.Recent.ToArray()){
                    var row=new DockPanel{Margin=new Thickness(0,3,5,9),ToolTip=entry.Item.FileName};
                    var restore=Design.Button("恢复",()=>{
                        try{
                            bool grouped=Lib.RestoreRecent(entry);
                            Rebuild();render();
                            if(!grouped)MessageBox.Show(win,"原集合已解散，已将快捷方式还原到桌面。","叠格");
                        }catch(Exception e){MessageBox.Show(win,e.Message,"无法恢复");}
                    });
                    Design.DockRight(row,restore);
                    var info=new StackPanel();
                    info.Children.Add(Design.Text(entry.Item.Label+"  ·  "+entry.Name,13,null,true));
                    var when=entry.AtUtc.ToLocalTime().ToString("MM/dd HH:mm");
                    info.Children.Add(Design.Text(when+"    "+entry.Reason,12,Design.Dim));
                    row.Children.Add(info);rows.Children.Add(row);
                }
            };
            render();
            var foot=Design.Text("副本保留 30 天。恢复快捷方式不会重新安装程序。",12,Design.Dim);
            foot.Margin=new Thickness(0,10,0,18);body.Children.Add(foot);
            var buttons=Design.Row();buttons.HorizontalAlignment=HorizontalAlignment.Right;
            buttons.Children.Add(Design.Button("取消",()=>win.Close()));
            var save=Design.Button("保存",()=>{
                Lib.Data.Sync=new SyncOptions{OriginalPaths=original.IsChecked==true,Deleted=deleted.IsChecked==true,
                    Uninstalled=programs.IsChecked==true,Steam=steam.IsChecked==true,Notify=notify.IsChecked==true};
                try{Lib.Save();Lib.ResetGrace();win.Close();}
                catch(Exception e){Lib.Data.Sync=options;MessageBox.Show(win,e.Message,"未能保存");}
            },true);
            save.Margin=new Thickness(10,0,0,0);buttons.Children.Add(save);body.Children.Add(buttons);
            return win;
        }
    }
}
