using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DieGe
{
    internal sealed partial class Organizer
    {
        DateTime lastExternal;
        DispatcherTimer dwell;
        Tile waiting;
        public void WaitAt(Tile t,Action callback)
        {
            if(waiting==t&&t!=null)return;
            if(dwell!=null){dwell.Stop();dwell=null;}
            waiting=t;
            if(t==null)return;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(385)};
            dwell=timer;
            timer.Tick+=delegate{
                timer.Stop();
                if(dwell==timer&&waiting==t){dwell=null;callback();}
            };
            timer.Start();
        }
        public static string[] Paths(DragEventArgs e)
        {
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return new string[0];
            return e.Data.GetData(DataFormats.FileDrop) as string[]??new string[0];
        }
        public static DragDropEffects Effect(DragEventArgs e)
        {
            if((e.AllowedEffects&DragDropEffects.Link)!=0)return DragDropEffects.Link;
            if((e.AllowedEffects&DragDropEffects.Copy)!=0)return DragDropEffects.Copy;
            return DragDropEffects.None;
        }
        public void HoverCollection(Tile t)
        {
            lastExternal=DateTime.Now;
            t.Highlight(true);
            WaitAt(t,()=>{
                if(t.Bounds.Contains(Shell.CursorPosition)&&!InDrag&&
                    (Popup==null||Popup.Tile!=t))Open(t,true,true);
            });
        }
        public void LeaveCollection(Tile t)
        {
            if(waiting==t)WaitAt(null,null);
            if(Popup==null||Popup.Tile!=t)t.Highlight(false);
        }
        public bool CollectAtTile(string[] files,DragDropKeyStates keys,Point p,Point center)
        {
            if(!MatchesNative(files)||Library.Supported(files[0]))return true;
            return (keys&DragDropKeyStates.ShiftKey)==0&&p.Y<=center.Y+Tile.Face/2&&
                Lib.CanCollect(files[0]);
        }
        public void HookExternal(Window window,Tile source,Flyout panel)
        {
            window.AllowDrop=true;
            DragEventHandler over=delegate(object sender,DragEventArgs e){
                var t=panel==null?source:panel.Tile;
                e.Handled=true;e.Effects=DragDropEffects.None;
                if(InDrag||Busy)return;
                var files=Paths(e);
                if(panel==null&&!CollectAtTile(files,e.KeyStates,Shell.CursorPosition,source.Slot(4))){
                    LeaveCollection(source);
                    e.Effects=Effect(e);
                    if(e.Effects!=DragDropEffects.None)AimNativeTile(source);
                    return;
                }
                ClearNativePreview();
                if(!files.Any(Lib.CanCollect))return;
                lastExternal=DateTime.Now;
                e.Effects=Effect(e);
                if(e.Effects==DragDropEffects.None)return;
                if(panel!=null)
                {
                    WaitAt(null,null);
                    panel.Mark(Shell.CursorPosition,true);
                }
                else HoverCollection(t);
            };
            window.PreviewDragEnter+=over;window.PreviewDragOver+=over;
            window.PreviewDragLeave+=delegate{
                LeaveNative();
                WaitAt(null,null);
                if(panel!=null)panel.ClearMark();
                else LeaveCollection(source);
            };
            window.PreviewDrop+=delegate(object sender,DragEventArgs e){
                var t=panel==null?source:panel.Tile;
                e.Handled=true;
                WaitAt(null,null);
                string[] paths=Paths(e);
                if(!InDrag&&!Busy&&panel==null&&!CollectAtTile(paths,e.KeyStates,Shell.CursorPosition,source.Slot(4))){
                    e.Effects=Effect(e);
                    if(e.Effects!=DragDropEffects.None){AimNativeTile(source);EndNativeMove(true);}
                    return;
                }
                EndNativeMove(false);
                if(InDrag||Busy||!paths.Any(Lib.CanCollect))
                {e.Effects=DragDropEffects.None;return;}
                e.Effects=Effect(e);
                if(e.Effects==DragDropEffects.None)return;
                int index=panel==null?t.Group.Items.Count:panel.Mark(Shell.CursorPosition,false);
                t.Highlight(false);
                Point pointer=Shell.CursorPosition;
                window.Dispatcher.BeginInvoke(new Action(()=>AddFiles(t,paths,index,false,pointer)),DispatcherPriority.Background);
            };
        }
        public void BeginDrag(Shortcut item)
        {
            if(InDrag || Busy || Popup==null)return;
            InDrag=true;
            try{
                Popup.Fade(item);
                var drag=new MoveLayer(this,item);
                drag.Begin();
            }
            catch{InDrag=false;if(Popup!=null)Popup.Fade(null);throw;}
        }
    }

    internal sealed class MoveLayer : Window
    {
        readonly Organizer host;
        readonly Shortcut item;
        readonly FrameworkElement ghost;
        readonly Border returnBox;
        readonly Rect target;
        readonly Tile from;
        readonly bool managed;
        readonly DispatcherTimer scroll;
        readonly System.Collections.Generic.List<IconSpot> singles;
        readonly Border pair;
        readonly TranslateTransform dragTranslation=new TranslateTransform();
        IconSpot native;
        DateTime departed;
        bool finished;
        int pos;
        Tile hover;
        public MoveLayer(Organizer host,Shortcut item)
        {
            this.host=host;this.item=item;
            from=host.Popup.Tile;
            managed=host.Lib.Managed(item);
            Design.Bare(this);
            SourceInitialized+=delegate{Motion.ToolWindow(this);};
            var r=Shell.Virtual;
            Left=r.X;Top=r.Y;Width=r.Width;Height=r.Height;
            ShowActivated=true;Topmost=true;Cursor=Cursors.Hand;
            var surface=new Canvas{Background=Design.ColorOf("#01000000")};Content=surface;
            ghost=Design.Picture(item,58);ghost.Effect=Design.Shadow(12,4,.45);
            ghost.RenderTransform=dragTranslation;
            ghost.CacheMode=new BitmapCache();
            var p=Shell.CursorPosition;
            Rect area=Shell.WorkArea(p.X,p.Y);
            bool top=host.Popup.Bounds.Bottom>area.Bottom-100 && host.Popup.Bounds.Top>area.Top+85;
            target=new Rect(area.Left+(area.Width-290)/2,top?area.Top+24:area.Bottom-80,290,50);
            returnBox=new Border{CornerRadius=new CornerRadius(17),Width=target.Width,Height=target.Height,
                BorderBrush=Design.Line,BorderThickness=new Thickness(1),Effect=Design.Shadow(12,4,.35)};
            var line=Design.Row();line.HorizontalAlignment=HorizontalAlignment.Center;
            line.Children.Add(Design.Glyph("\uE7F4",17,Design.Mint));
            var info=Design.Text(managed?"移回桌面":"移出分组",14,null,true);
            info.Margin=new Thickness(9,0,14,0);line.Children.Add(info);
            line.Children.Add(Design.Text("Esc 取消",12,Design.Dim));
            returnBox.Child=line;
            Canvas.SetTop(returnBox,target.Y-r.Y);Canvas.SetLeft(returnBox,target.X-r.X);
            pair=new Border{Width=66,Height=66,BorderBrush=Design.Mint,BorderThickness=new Thickness(2),Background=Design.Accent,
                CornerRadius=new CornerRadius(18),Visibility=Visibility.Collapsed,RenderTransformOrigin=new Point(.5,.5)};
            surface.Children.Add(pair);surface.Children.Add(returnBox);surface.Children.Add(ghost);
            singles=host.Desktop!=null?host.Desktop.Read():new System.Collections.Generic.List<IconSpot>();
            scroll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
            scroll.Tick+=delegate{if(!finished)Track(true);};
            MouseMove+=delegate{Track(false);};
            MouseLeftButtonUp+=delegate{Finish(true);};
            MouseRightButtonDown+=delegate{Finish(false);};
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){Finish(false);e.Handled=true;}};
            LostMouseCapture+=delegate{Finish(false);};
            Deactivated+=delegate{Finish(false);};
        }
        public void Begin()
        {
            Show();Activate();Focus();
            if(!host.CapturePress(this)||Mouse.LeftButton!=MouseButtonState.Pressed){Finish(false);return;}
            scroll.Start();Track(false);
        }
        void Track(bool autoscroll)
        {
            if(finished)return;
            var p=Shell.CursorPosition;
            dragTranslation.X=p.X-Left-29;dragTranslation.Y=p.Y-Top-29;
            returnBox.Background=Design.ColorOf(target.Contains(p)?"#FD22674E":"#F51B2724");
            var pop=host.Popup;
            bool onPanel=pop!=null&&pop.ContainsPoint(p);
            if(onPanel){departed=DateTime.MinValue;pos=pop.Mark(p,autoscroll);}
            else if(pop!=null){
                pop.ClearMark();
                if(departed==DateTime.MinValue)departed=DateTime.Now;
                if((DateTime.Now-departed).TotalMilliseconds>185&&!pop.FromHover)host.ClosePopup();
            }
            var t=onPanel?null:host.Tiles.FirstOrDefault(s=>s.Bounds.Contains(p));
            var spot=onPanel||t!=null||target.Contains(p)?null:singles.FirstOrDefault(s=>s.Hit.Contains(p));
            if(spot!=native){
                native=spot;pair.Visibility=spot==null?Visibility.Collapsed:Visibility.Visible;
                if(spot!=null){
                    Canvas.SetLeft(pair,spot.Center.X-Left-33);Canvas.SetTop(pair,spot.Center.Y-Top-33);
                    Motion.Scale(pair,.74,1,165,true);
                }
            }
            if(hover!=t)
            {
                if(hover!=null)hover.Highlight(pop!=null&&hover==pop.Tile);
                hover=t;
                if(t!=null)t.Highlight(true);
                host.WaitAt(t,()=>{
                    if(finished||hover!=t)return;
                    if(host.Popup==null||host.Popup.Tile!=t){
                        host.Open(t,true,true);host.Popup.Fade(item);
                    }
                });
            }
        }
        void Finish(bool commit)
        {
            if(finished)return;
            Track(false);
            finished=true;scroll.Stop();
            host.WaitAt(null,null);
            var p=Shell.CursorPosition;
            var current=host.Popup;
            var inPanel=current!=null&&current.ContainsPoint(p);
            var destination=inPanel?current.Tile:hover;
            if(hover!=null)hover.Highlight(false);
            if(IsMouseCaptured)ReleaseMouseCapture();
            Close();
            host.InDrag=false;
            if(commit&&target.Contains(p)){host.RemoveItem(item);return;}
            if(commit&&destination!=null)
                host.TransferItem(item,destination,inPanel?pos:destination.Group.Items.Count,inPanel,p);
            else if(commit&&Shell.OverDesktop()){
                if(native!=null)host.Pair(native,new string[0],item,p);
                else host.RemoveItem(item,p);
            }
            else host.Refresh(from,true,from.Group.Items.IndexOf(item));
        }
    }
}
