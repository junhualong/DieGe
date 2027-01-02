using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Linq;
using System.Collections.Generic;

namespace DieGe
{
    internal sealed class Tile : Window
    {
        public static double W=74,H=90,IconY=26,Face=48;
        static double Mini {get{return (Face-6)/3;}}
        public static void SetMetrics(double pitchX,double pitchY,double icon)
        {
            // Explorer has one icon-size preference for the desktop. Match the
            // native picture centre even in the compact and large-icon modes.
            W=Math.Max(24,Math.Min(Math.Max(74,icon+16),Math.Floor(pitchX)-1));
            H=Math.Max(38,Math.Min(icon+42,Math.Floor(pitchY)-1));
            IconY=Math.Min(H-16,icon/2+2);
            Face=Math.Max(16,Math.Min(Math.Min(icon,96),Math.Min(W-4,2*(H-20-IconY))));
        }
        public readonly Folder Group;
        readonly Organizer host;
        readonly Border frame;
        readonly StackPanel panel;
        readonly TextBlock label;
        Point origin,at;
        bool lit,lifted;
        int pressId;
        IntPtr native;
        internal IntPtr Handle {get{return native;}}
        public Rect Bounds {get{return new Rect(Left,Top,W,H);}}
        public Tile(Organizer host,Folder g)
        {
            this.host=host; Group=g;
            Design.Bare(this);Width=W;Height=H;
            SourceInitialized+=delegate{
                native=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                Motion.ToolWindow(this);
            };
            panel=new StackPanel();
            frame=new Border{Width=48,Height=48,CornerRadius=new CornerRadius(12), BorderThickness=new Thickness(1),
                Padding=new Thickness(2),Effect=Design.Shadow(5,2,.28)};
            panel.Children.Add(frame);
            label=Design.Text("",12.5);label.HorizontalAlignment=HorizontalAlignment.Center;
            label.Effect=Design.Shadow(4,1,1);label.Margin=new Thickness(2,4,2,0);label.MaxWidth=W-5;
            panel.Children.Add(label);
            var outer=new Border{Child=panel,Background=Brushes.Transparent,CornerRadius=new CornerRadius(9)};
            Content=outer;
            MouseEnter+=delegate{if(!lifted)outer.Background=Design.Hover;};
            MouseLeave+=delegate{outer.Background=Brushes.Transparent;};
            MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                // A fresh press cannot be the continuation of an old move.
                host.CancelHeldTile();
                if(host.Busy||host.InDrag)return;
                host.FinishSlides();
                pressId++;origin=Shell.CursorPosition;at=new Point(Left,Top);
                e.Handled=host.CapturePress(this);
            };
            MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                MovePressed(Shell.CursorPosition-origin);
            };
            MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                pressId++;
                if(!IsMouseCaptured)return;
                e.Handled=true;
                bool drag=host.HoldsTile(this);
                try{
                    if(drag){
                        host.TrackTile(at+(Shell.CursorPosition-origin));
                        if(host.HoldsTile(this))host.EndTileMove(true);
                    }
                }finally{
                    if(host.HoldsTile(this))host.EndTileMove(false);
                    if(IsMouseCaptured)ReleaseMouseCapture();
                    Cursor=null;
                }
                if(!drag)host.Toggle(this);
            };
            LostMouseCapture+=delegate{
                pressId++;Cursor=null;
                if(host.HoldsTile(this))host.EndTileMove(false);
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Escape&&IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;}
            };
            MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(IsMouseCaptured){ReleaseMouseCapture();e.Handled=true;return;}
                host.ClosePopup();host.GroupMenu(this,this);e.Handled=true;
            };
            host.HookExternal(this,this,null);
            ResizeToGrid();
            Redraw();
        }
        internal void MovePressed(Vector delta)
        {
            if(!IsMouseCaptured)return;
            if(!host.HoldsTile(this)){
                // Ignore slight movement during a click, especially while the
                // shell is starting and several mouse messages arrive together.
                if(Math.Abs(delta.X)<Math.Max(9,SystemParameters.MinimumHorizontalDragDistance)&&
                   Math.Abs(delta.Y)<Math.Max(9,SystemParameters.MinimumVerticalDragDistance))return;
                int press=pressId;
                if(!host.BeginTileMove(this,()=>press==pressId&&IsMouseCaptured))return;
                Cursor=Cursors.SizeAll;
                ((Border)Content).Background=Brushes.Transparent;
            }
            try{host.TrackTile(at+delta);}
            catch{if(host.HoldsTile(this))host.EndTileMove(false);throw;}
        }
        public void ResizeToGrid()
        {
            Width=W;Height=H;
            panel.Margin=new Thickness(0,Math.Max(0,IconY-Face/2),0,0);
            frame.Width=frame.Height=Face;
            frame.CornerRadius=new CornerRadius(Face/4);
            label.MaxWidth=Math.Max(18,W-5);
        }
        public void Place(double x,double y)
        {
            Point p=Shell.FitTile(x,y,W,H);Left=p.X;Top=p.Y;
        }
        public void MoveTo(Point position)
        {
            if(!IsVisible||!Shell.MoveWindowTo(native,position)){
                Left=position.X;Top=position.Y;
            }
        }
        public void Lift(bool on)
        {
            lifted=on;
            ToolTipService.SetIsEnabled(this,!on);
            Highlight(on);
            if(Motion.Enabled)label.BeginAnimation(OpacityProperty,Motion.Curve(label.Opacity,on?0:1,125));
            else label.Opacity=on?0:1;
        }
        public void Highlight(bool on)
        {
            if(lit==on&&frame.BorderBrush!=null)return;
            lit=on;
            frame.BorderBrush=on?Design.Mint:Design.ColorOf("#78FFFFFF");
            frame.Background=on?Design.Glass("#DF41705E","#F3285143"):Design.Glass("#B5626E69","#B3212D28");
            frame.RenderTransformOrigin=new Point(.5,.5);
            var was=frame.RenderTransform as ScaleTransform;
            Motion.Scale(frame,was==null?1:was.ScaleX,on?1.08:1,190,true);
        }
        public Point Slot(int index)
        {
            index=Math.Min(8,Math.Max(0,index));
            return new Point(Left+W/2+(index%3-1)*Mini,Top+IconY+(index/3-1)*Mini);
        }
        public void Pulse()
        {
            Motion.Scale(frame,1.24,1,325,true);
            var grid=frame.Child as Grid;
            if(grid==null||!Motion.Enabled)return;
            int n=0;
            foreach(FrameworkElement img in grid.Children)
            {
                img.RenderTransformOrigin=new Point(.5,.5);
                Motion.Scale(img,.54,1,270+n++*11,true);
            }
        }
        public void Retire()
        {
            if(!IsVisible||!Motion.Enabled){Close();return;}
            IsHitTestVisible=false;AllowDrop=false;
            Motion.Scale(frame,1,.44,162,false);
            BeginAnimation(OpacityProperty,Motion.Curve(1,0,165));
            Motion.After(172,()=>{if(IsVisible)Close();});
        }
        internal void UpdateHint()
        {
            int marked=Group.Items.Count(i=>i.NeedsReview);
            ToolTip=Group.Name+"  ·  "+Group.Items.Count+" 项"+(marked==0?"":"  ·  "+marked+" 项需检查")+
                "\n单击打开，拖动插入网格，Esc 取消，右键管理";
        }
        public void Redraw()
        {
            Title="叠格 · "+Group.Name;label.Text=Group.Name;Highlight(false);
            UpdateHint();
            var grid=new Grid();
            for(int i=0;i<3;i++){grid.ColumnDefinitions.Add(new ColumnDefinition());grid.RowDefinitions.Add(new RowDefinition());}
            int n=0;
            foreach(var item in Group.Items.Take(9)){
                Design.AddAt(grid,Design.Picture(item,Mini),n/3,n%3);n++;
            }
            if(n==0)
            {
                var outline=Design.FolderIcon(31);
                Grid.SetColumnSpan(outline,3);Grid.SetRowSpan(outline,3);grid.Children.Add(outline);
            }
            frame.Child=grid;
        }
    }

    internal sealed class Flyout : Window
    {
        const double RowHeight=94;
        readonly Organizer host;
        public Tile Tile {get;private set;}
        ScrollViewer scroller;
        System.Windows.Controls.Primitives.UniformGrid grid;
        Border shell,backdrop;
        TextBlock name,count;
        Grid surfaceRoot;
        static readonly Brush edge=Design.ColorOf("#4BFFFFFF");
        bool folding,scrolling;
        double scrollFrom,scrollTarget,scrollStart;
        Rect anchor;
        int generation;
        PanelMotion motion;
        readonly List<Border> cells=new List<Border>();
        Shortcut carried;
        int lastMark=-1;
        public bool FromHover;
        public Folder Group {get{return Tile.Group;}}
        public Rect Bounds {get{
            var inset=shell.Margin;
            return new Rect(Left+inset.Left-2,Top+inset.Top-2,
                Width-inset.Left-inset.Right+4,Height-inset.Top-inset.Bottom+4);
        }}
        public bool ContainsPoint(Point screen)
        {
            var local=TranslatePoint(new Point(screen.X-Left,screen.Y-Top),shell);
            return new Rect(0,0,shell.ActualWidth,shell.ActualHeight).Contains(local);
        }
        public Flyout(Organizer host)
        {
            this.host=host;
            Design.Bare(this);Width=388;Height=196;
            SourceInitialized+=delegate{Motion.ToolWindow(this);};
            PreviewMouseWheel+=Wheel;
            Closed+=delegate{StopScroll();if(motion!=null)motion.Stop();};
            Deactivated+=delegate{
                var previous=motion;int token=generation;
                Dispatcher.BeginInvoke(new Action(()=> {
                    if(motion==previous&&token==generation&&host.Popup==this&&!IsActive&&!host.Busy&&!host.InDrag&&!FromHover){
                        if(Shell.Over(Tile))host.SuppressToggle(Tile);
                        host.ClosePopup();
                    }
                }),DispatcherPriority.Background);
            };
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){
                if(e.Key==Key.Escape){host.ClosePopup();e.Handled=true;}
                else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;host.Search();}
            };
            PreviewMouseDown+=delegate{if(FromHover){FromHover=false;Activate();}};
            host.HookExternal(this,null,this);
        }
        public Flyout(Organizer host,Tile tile,bool hover):this(host){Bind(tile,hover);}
        // Keep just one set of cells, rebinding actions through Tag. Empty
        // groups use their own placeholder and do not retain a second tree.
        public void Bind(Tile tile,bool hover)
        {
            if(motion!=null)Dismiss();
            Tile=tile;FromHover=hover;anchor=tile.Bounds;
            carried=null;lastMark=-1;
            const double panelWidth=388;
            Title="叠格 · "+Group.Name;
            var area=Shell.WorkArea(tile.Left+Tile.W/2,tile.Top+Tile.H/2);
            int maxRows=Math.Max(1,Math.Min(4,(int)((area.Height-110)/RowHeight)));
            int rows=(Group.Items.Count+2)/3;
            bool empty=rows==0;
            double panelHeight=empty?308:102+Math.Min(maxRows,rows)*RowHeight;
            if(surfaceRoot==null||empty||scroller==null)BuildSurface(empty);
            name.Text=Group.Name;name.ToolTip=Group.Name;
            count.Text=Group.Items.Count.ToString();
            if(!empty){
                scroller.ScrollToTop();
                while(cells.Count>Group.Items.Count){
                    int last=cells.Count-1;
                    var spare=cells[last];cells.RemoveAt(last);
                    if(last>=12)grid.Children.RemoveAt(last);
                    else{
                        spare.Visibility=Visibility.Collapsed;
                        spare.Tag=null;spare.ToolTip=null;
                    }
                }
                for(int i=0;i<Group.Items.Count;i++){
                    if(i==cells.Count){
                        if(i==grid.Children.Count)grid.Children.Add(Cell());
                        var slot=(Border)grid.Children[i];slot.Visibility=Visibility.Visible;cells.Add(slot);
                    }
                    Fill(cells[i],Group.Items[i]);
                }
            }
            backdrop.BorderBrush=edge;
            var panelSize=new Size(panelWidth,panelHeight);
            Point pos=Shell.FitPanel(anchor,panelSize,area,host.Tiles.Select(t=>t.Bounds));
            var destination=new Rect(pos,panelSize);
            var surface=Rect.Union(destination,anchor);
            var plate=Rect.Inflate(destination,-14,-14);
            Shell.PositionPanel(this,surface);
            shell.Margin=new Thickness(plate.Left-Left,plate.Top-Top,
                surface.Right-plate.Right,surface.Bottom-plate.Bottom);
            motion=new PanelMotion(shell,plate,tile.Slot(4));
            Content=surfaceRoot;
        }
        void BuildSurface(bool empty)
        {
            cells.Clear();scroller=null;grid=null;
            shell=new Border();
            backdrop=Design.Plate(22);backdrop.Margin=new Thickness(0);
            var content=new DockPanel{Margin=new Thickness(15)};
            shell.Child=new Grid{Children={backdrop,content}};
            var bar=new DockPanel{Height=34,Margin=new Thickness(9,0,2,10)};
            var actions=Design.Row();
            actions.Children.Add(Design.Tool("\uE721","搜索所有集合  Ctrl + F",host.Search));
            actions.Children.Add(Design.Tool("\uE710","选择桌面项目",()=>host.Choose(Tile)));
            actions.Children.Add(Design.Tool("\uE712","管理集合",()=>host.GroupMenu(Tile,this)));
            actions.Children.Add(Design.Tool("\uE711","收起",host.ClosePopup));
            Design.DockRight(bar,actions);
            var title=Design.Row();
            name=Design.Text("",17,null,true);name.MaxWidth=144;
            count=Design.Text("",13,Design.Dim);count.Margin=new Thickness(9,2,0,0);
            title.Children.Add(name);title.Children.Add(count);bar.Children.Add(title);
            DockPanel.SetDock(bar,Dock.Top);content.Children.Add(bar);
            if(!empty){
                scroller=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                    CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
                grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
                scroller.Content=grid;content.Children.Add(scroller);
            }else{
                var placeholder=new Border{CornerRadius=new CornerRadius(14),Margin=new Thickness(3,4,3,2),Background=Design.ColorOf("#0DFFFFFF")};
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                stack.Children.Add(Design.FolderIcon(41));
                var text=Design.Text("把桌面项目拖到这里",15,null,true);
                text.HorizontalAlignment=HorizontalAlignment.Center;text.Margin=new Thickness(0,13,0,4);
                stack.Children.Add(text);
                var sub=Design.Text("支持快捷方式、程序和文件夹",12,Design.Dim);
                sub.HorizontalAlignment=HorizontalAlignment.Center;stack.Children.Add(sub);
                var button=Design.Button("选择桌面项目",()=>host.Choose(Tile),true);
                button.HorizontalAlignment=HorizontalAlignment.Center;button.Margin=new Thickness(0,18,0,0);
                stack.Children.Add(button);placeholder.Child=stack;content.Children.Add(placeholder);
            }
            surfaceRoot=new Grid{Children={shell}};
        }
        void Fill(Border b,Shortcut item)
        {
            b.Tag=item;
            b.BorderBrush=Brushes.Transparent;b.BorderThickness=new Thickness(2,0,2,0);
            b.Background=Brushes.Transparent;b.Opacity=1;
            b.RenderTransform=Transform.Identity;
            var stack=(StackPanel)b.Child;
            var holder=(Grid)stack.Children[0];
            var img=holder.Children[0] as Image;
            var art=Art.Icon(item.FileName);
            if(img!=null&&art!=null)img.Source=art;
            else{holder.Children.RemoveAt(0);holder.Children.Insert(0,Design.Picture(item,49));}
            ((TextBlock)stack.Children[1]).Text=item.Label;
            UpdateCheck(b,item);
        }
        static void UpdateCheck(Border b,Shortcut item)
        {
            bool flagged=item.NeedsReview;
            var stack=(StackPanel)b.Child;
            var holder=(Grid)stack.Children[0];
            if(flagged&&holder.Children.Count==1){
                var mark=Design.Text("!",12,Design.ColorOf("#302111"),true);
                mark.HorizontalAlignment=HorizontalAlignment.Center;
                holder.Children.Add(new Border{Width=18,Height=18,CornerRadius=new CornerRadius(9),
                    BorderThickness=new Thickness(1.5),BorderBrush=Design.ColorOf("#282E2E"),
                    Background=Design.Amber,Margin=new Thickness(0,-2,-5,0),IsHitTestVisible=false,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Child=mark});
            }else if(!flagged&&holder.Children.Count>1)holder.Children.RemoveAt(1);
            ((TextBlock)stack.Children[1]).Foreground=flagged?Design.Amber:Brushes.White;
            b.ToolTip=flagged?item.Label+" · "+item.Report.Title+"\n"+item.Report.Detail+"\n右键查看失效项目":
                item.Label+"\n"+item.FileName;
            System.Windows.Automation.AutomationProperties.SetName(b,item.Label+(flagged?"，"+item.Report.Title:""));
        }
        internal void UpdateChecks()
        {
            foreach(var b in cells)if(b.Tag is Shortcut)UpdateCheck(b,(Shortcut)b.Tag);
        }
        public void Reveal(bool animate)
        {
            bool moving=animate&&Motion.Enabled;
            if(moving)motion.Prepare();
            Show();Shell.RaiseWithoutFocus(this);
            if(!FromHover){Activate();Focus();}
            if(moving)motion.Expand();
        }
        public bool ReverseClose(Tile tile,bool hover)
        {
            if(!Motion.Enabled||!folding||!IsVisible||motion==null||tile!=Tile||anchor!=tile.Bounds||
               name.Text!=Group.Name||carried!=null||lastMark>=0||cells.Count!=Group.Items.Count)return false;
            for(int k=0;k<cells.Count;k++)if(cells[k].Tag!=Group.Items[k]||
                ((TextBlock)((StackPanel)cells[k].Child).Children[1]).Text!=Group.Items[k].Label)return false;
            EnableInput();FromHover=hover;generation++;
            motion.Expand();
            Shell.RaiseWithoutFocus(this);
            if(!hover){Activate();Focus();}
            return true;
        }
        public void Collapse()
        {
            StopScroll();
            if(!Motion.Enabled||!IsVisible){Dismiss();return;}
            folding=true;IsHitTestVisible=false;AllowDrop=false;
            Motion.SetMouseTransparent(this,true);
            motion.Fold(Dismiss);
        }
        void EnableInput()
        {
            if(!folding)return;
            folding=false;Motion.SetMouseTransparent(this,false);
            IsHitTestVisible=true;AllowDrop=true;
        }
        public void Dismiss()
        {
            generation++;StopScroll();
            if(IsVisible)Hide();
            if(motion!=null)motion.Stop();
            EnableInput();
            motion=null;
            Content=null;
            if(cells.Count>48){
                surfaceRoot=null;cells.Clear();shell=backdrop=null;grid=null;scroller=null;
                name=count=null;
            }
        }
        void Wheel(object sender,MouseWheelEventArgs e)
        {
            if(e.Handled||scroller==null||scroller.ScrollableHeight<=0||!Motion.Enabled||
                host.InDrag||folding||Keyboard.Modifiers!=ModifierKeys.None)return;
            int lines=SystemParameters.WheelScrollLines;
            if(lines==0)return;
            double amount=lines<0?scroller.ViewportHeight:Math.Min(scroller.ViewportHeight,lines*RowHeight/3);
            SmoothScroll(-e.Delta*amount/120.0);e.Handled=true;
        }
        internal void SmoothScroll(double delta)
        {
            double current=scroller.VerticalOffset;
            scrollTarget=Shell.Clamp((scrolling?scrollTarget:current)+delta,0,scroller.ScrollableHeight);
            scrollFrom=current;scrollStart=Frames.Now;
            scrolling=true;Frames.Start(ScrollFrame);
        }
        void ScrollFrame(double now)
        {
            double left=Shell.Clamp(1-(now-scrollStart)/138,0,1);
            scroller.ScrollToVerticalOffset(scrollTarget+(scrollFrom-scrollTarget)*left*left*left);
            if(left==0)StopScroll();
        }
        void StopScroll()
        {
            if(scrolling)Frames.Stop(ScrollFrame);
            scrolling=false;
        }
        Border Cell()
        {
            var b=new Border{Height=RowHeight,CornerRadius=new CornerRadius(11),Cursor=Cursors.Hand,Focusable=true};
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(1)};
            var img=new Image{Width=49,Height=49,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
            stack.Children.Add(new Grid{Width=49,Height=49,Children={img}});
            var caption=Design.Text("",12.5);caption.HorizontalAlignment=HorizontalAlignment.Center;
            caption.MaxWidth=98;caption.Margin=new Thickness(0,7,0,0);stack.Children.Add(caption);b.Child=stack;
            b.MouseEnter+=delegate{b.Background=Design.Hover;};
            b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
            b.GotKeyboardFocus+=delegate{b.Background=Design.Hover;};
            b.LostKeyboardFocus+=delegate{b.Background=Brushes.Transparent;};
            Point origin=new Point();
            b.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                origin=Shell.CursorPosition;e.Handled=host.CapturePress(b);
            };
            b.MouseMove+=delegate(object s,MouseEventArgs e){
                if(!b.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed||(Shell.CursorPosition-origin).Length<5)return;
                b.ReleaseMouseCapture();b.Background=Brushes.Transparent;
                host.BeginDrag((Shortcut)b.Tag);
            };
            b.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
                if(!b.IsMouseCaptured)return;
                b.ReleaseMouseCapture();e.Handled=true;host.Launch((Shortcut)b.Tag);
            };
            b.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Return||e.Key==Key.Space){e.Handled=true;host.Launch((Shortcut)b.Tag);}};
            b.MouseRightButtonUp+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;host.ShortcutMenu((Shortcut)b.Tag,b);};
            return b;
        }
        public void Fade(Shortcut item)
        {
            carried=item;
            foreach(Border b in cells){b.BeginAnimation(UIElement.OpacityProperty,null);b.Opacity=b.Tag==item ? .12 : 1;}
        }
        public void ClearMark()
        {
            if(lastMark<0)return;
            lastMark=-1;
            foreach(var b in cells){b.BorderBrush=Brushes.Transparent;Motion.Glide(b,0,0,180);}
            if(backdrop!=null)backdrop.BorderBrush=edge;
        }
        public int Mark(Point p,bool autoScroll)
        {
            StopScroll();
            if(cells.Count==0){backdrop.BorderBrush=Design.Mint;return 0;}
            var local=TranslatePoint(new Point(p.X-Left,p.Y-Top),scroller);
            double y=local.Y;
            if(autoScroll&&scroller.ScrollableHeight>0)
            {
                if(y<14)scroller.ScrollToVerticalOffset(scroller.VerticalOffset-11);
                else if(y>scroller.ActualHeight-20)scroller.ScrollToVerticalOffset(scroller.VerticalOffset+11);
            }
            double colW=Math.Max(1,grid.ActualWidth/3);
            int row=Math.Max(0,(int)Math.Floor((y+scroller.VerticalOffset)/RowHeight));
            int col=(int)Shell.Clamp(Math.Floor(local.X/colW+.5),0,3);
            int idx=Math.Min(cells.Count,row*3+col);
            if(idx==lastMark)return idx;
            lastMark=idx;
            int from=cells.FindIndex(c=>c.Tag==carried);
            int hole=idx-(from>=0&&idx>from?1:0);
            for(int k=0;k<cells.Count;k++)
            {
                var b=cells[k];b.BorderBrush=Brushes.Transparent;
                int next=k;
                if(k!=from){
                    if(from>=0&&k>from)next--;
                    if(next>=hole)next++;
                }
                if(next>=(cells.Count+2)/3*3)next=k;
                Motion.Glide(b,(next%3-k%3)*colW,(next/3-k/3)*RowHeight,188);
            }
            var selected=cells[Math.Min(idx,cells.Count-1)];
            if(from<0){selected.BorderBrush=Design.Mint;
                selected.BorderThickness=idx==cells.Count?new Thickness(0,0,3,0):new Thickness(3,0,0,0);}
            return idx;
        }
        internal void FocusAt(int idx)
        {
            if(idx<0||idx>=cells.Count)return;
            var cell=cells[idx];
            cell.Focus();cell.BringIntoView();
            cell.BorderBrush=Design.Mint;cell.BorderThickness=new Thickness(1);
            cell.Background=Design.Accent;
        }
        public void ShowIndex(int idx)
        {
            StopScroll();
            if(idx>=0&&idx<cells.Count)
                scroller.ScrollToVerticalOffset(Math.Max(0,(idx/3+1)*RowHeight-scroller.ViewportHeight));
        }
    }
}
