using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DieGe
{
    internal sealed partial class Organizer
    {
        QuickFind search;
        public void Search()
        {
            if(search!=null){search.Activate();return;}
            if(Busy||InDrag||GridMoving||closing)return;
            WaitAt(null,null);ClosePopup(false);
            var find=new QuickFind(Lib);
            find.Closed+=delegate{if(search==find){search=null;Busy=false;}};
            find.Picked+=delegate(Shortcut item,bool locate){
                if(closing)return;
                var group=Lib.Locate(item);
                if(group==null)return;
                if(!locate){Launch(item);return;}
                if(hidden)BringBack();
                var tile=Tiles.FirstOrDefault(t=>t.Group==group);
                if(tile==null)return;
                int index=group.Items.IndexOf(item);
                Open(tile,false,false,index);
                Popup.FocusAt(index);
            };
            search=find;Busy=true;
            try{find.Show();find.Activate();}
            catch{search=null;Busy=false;throw;}
        }
    }

    // A small view of the current library, not a second file index. Only
    // visible rows request icons, regardless of the number of search hits.
    internal sealed class QuickFind : Window
    {
        readonly Library lib;
        readonly TextBox field;
        readonly TextBlock counter,hint;
        readonly StackPanel rows;
        readonly int capacity;
        readonly Border empty;
        List<Shortcut> hits;
        int start,index;
        bool ended;
        public event Action<Shortcut,bool> Picked;
        internal static List<Shortcut> Match(Library lib,string text)
        {
            var words=(text??"").Trim().Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            var found=new List<KeyValuePair<int,Shortcut>>();
            foreach(var group in lib.Data.Folders)foreach(var item in group.Items){
                var label=item.Label;
                string other=group.Name+" "+Path.GetFileName(item.FileName)+" "+Path.GetFileName(item.Original);
                int rank=0;
                foreach(var word in words){
                    int offset=label.IndexOf(word,StringComparison.OrdinalIgnoreCase);
                    if(offset>=0){rank+=offset==0?(word.Length==label.Length?0:1):2;continue;}
                    if(other.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0){rank=-1;break;}
                    rank+=4;
                }
                if(rank>=0)found.Add(new KeyValuePair<int,Shortcut>(rank,item));
            }
            return found.OrderBy(x=>x.Key).Select(x=>x.Value).ToList();
        }
        public QuickFind(Library library)
        {
            lib=library;
            Design.Bare(this);Title="叠格 · 搜索所有集合";ShowActivated=true;
            var pos=Shell.CursorPosition;
            var area=Shell.WorkArea(pos.X,pos.Y);
            capacity=(int)Shell.Clamp(Math.Floor((area.Height-176)/53),2,7);
            Width=Math.Min(524,area.Width);Height=155+53*capacity;
            Left=Math.Round(area.Left+(area.Width-Width)/2);
            Top=Math.Round(area.Top+(area.Height-Height)*.36);
            var plate=Design.Plate(21);plate.Padding=new Thickness(14);
            var content=new DockPanel();
            plate.Child=content;Content=plate;
            var bar=new DockPanel{Height=44,Margin=new Thickness(9,0,3,10)};
            var cancel=Design.Tool("\uE711","关闭搜索",Close);
            Design.DockRight(bar,cancel);
            counter=Design.Text("",12,Design.Dim);counter.Margin=new Thickness(5,0,7,0);
            Design.DockRight(bar,counter);
            bar.Children.Add(Design.Glyph("\uE721",18,Design.Mint));
            field=new TextBox{FontSize=16,FontFamily=Design.Font,Foreground=Brushes.White,CaretBrush=Design.Mint,
                VerticalContentAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0),
                Background=Brushes.Transparent,Padding=new Thickness(0),MaxLength=150};
            System.Windows.Automation.AutomationProperties.SetName(field,"搜索项目、文件名或集合");
            hint=Design.Text("搜索项目、文件名或集合",16,Design.Dim);
            hint.Margin=new Thickness(2,0,0,0);hint.IsHitTestVisible=false;
            bar.Children.Add(new Grid{Margin=new Thickness(12,0,0,0),Children={hint,field}});
            DockPanel.SetDock(bar,Dock.Top);content.Children.Add(bar);
            var footer=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Design.Line,
                Margin=new Thickness(6,6,6,0),Height=35,Padding=new Thickness(5,6,5,0)};
            footer.Child=Design.Text("↑ ↓ 选择      Enter 打开      Ctrl + Enter 定位到集合      Esc 关闭",12,Design.Dim);
            DockPanel.SetDock(footer,Dock.Bottom);content.Children.Add(footer);
            rows=new StackPanel();
            var message=Design.Text("没有找到匹配项，换个名称试试",14,Design.Dim);
            message.HorizontalAlignment=HorizontalAlignment.Center;
            empty=new Border{Child=message};
            content.Children.Add(new Grid{Children={rows,empty}});
            field.TextChanged+=delegate{UpdateResults();};
            PreviewKeyDown+=KeyAction;
            PreviewMouseWheel+=delegate(object s,MouseWheelEventArgs e){
                if(hits.Count==0)return;
                start=(int)Shell.Clamp(start-Math.Sign(e.Delta)*3,0,Math.Max(0,hits.Count-capacity));
                index=(int)Shell.Clamp(index,start,Math.Min(hits.Count-1,start+capacity-1));
                RenderRows();e.Handled=true;
            };
            Loaded+=delegate{field.Focus();Keyboard.Focus(field);};
            Deactivated+=delegate{
                Dispatcher.BeginInvoke(new Action(()=>{if(!ended&&IsVisible&&!IsActive)Close();}),DispatcherPriority.Background);
            };
            Closed+=delegate{ended=true;};
            UpdateResults();
        }
        internal void Filter(string query){field.Text=query;}
        void UpdateResults()
        {
            hits=Match(lib,field.Text);
            hint.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            start=index=0;RenderRows();
        }
        void RenderRows()
        {
            empty.Visibility=hits.Count==0?Visibility.Visible:Visibility.Collapsed;
            counter.Text=hits.Count==0?"0":(index+1)+" / "+hits.Count;
            rows.Children.Clear();
            for(int k=start;k<Math.Min(hits.Count,start+capacity);k++){
                int id=k;
                var item=hits[id];var group=lib.Locate(item);
                var b=new Border{CornerRadius=new CornerRadius(11),Height=51,Margin=new Thickness(0,1,0,1),
                    Padding=new Thickness(12,0,10,0),Background=id==index?Design.Accent:Brushes.Transparent,
                    ToolTip=item.NeedsReview?item.Report.Title+"\n"+item.Report.Detail:item.FileName,Cursor=Cursors.Hand};
                var line=new DockPanel();b.Child=line;
                var jump=Design.Button(group.Name,()=>Pick(id,true));jump.MaxWidth=124;jump.Height=29;
                jump.Padding=new Thickness(10,0,10,0);jump.FontSize=12;jump.ToolTip="定位到集合";
                jump.Focusable=false;
                Design.DockRight(line,jump);
                line.Children.Add(Design.Picture(item,31));
                var label=Design.Text((item.NeedsReview?"!  ":"")+item.Label,14,item.NeedsReview?Design.Amber:null);
                label.Margin=new Thickness(13,0,9,0);
                line.Children.Add(label);
                System.Windows.Automation.AutomationProperties.SetName(b,item.Label+"，"+group.Name);
                b.MouseEnter+=delegate{if(id!=index)b.Background=Design.Hover;};
                b.MouseLeave+=delegate{b.Background=id==index?Design.Accent:Brushes.Transparent;};
                b.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;Pick(id,false);};
                rows.Children.Add(b);
            }
        }
        void KeyAction(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.Escape){e.Handled=true;Close();return;}
            if(e.Key==Key.Enter){e.Handled=true;Pick(index,(Keyboard.Modifiers&ModifierKeys.Control)!=0);return;}
            int delta=e.Key==Key.Down?1:e.Key==Key.Up?-1:e.Key==Key.PageUp?-capacity:e.Key==Key.PageDown?capacity:0;
            if(delta==0||hits.Count==0)return;
            e.Handled=true;
            index=(int)Shell.Clamp(index+delta,0,hits.Count-1);
            start=Math.Max(0,Math.Min(start,index));
            if(index>=start+capacity)start=index-capacity+1;
            RenderRows();
        }
        internal void Pick(int id,bool locate)
        {
            if(ended||id<0||id>=hits.Count)return;
            var item=hits[id];
            Close();
            if(Picked!=null)Picked(item,locate);
        }
    }
}
