using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace DieGe
{
    internal static class Design
    {
        static readonly System.Collections.Generic.Dictionary<string,Brush> palette=
            new System.Collections.Generic.Dictionary<string,Brush>();
        public static readonly FontFamily Font=new FontFamily("Microsoft YaHei UI");
        public static readonly FontFamily GlyphFont=new FontFamily("Segoe MDL2 Assets");
        public static readonly Brush Mint=ColorOf("#B9F7DA");
        public static readonly Brush Amber=ColorOf("#FFD18C");
        public static readonly Brush Dim=ColorOf("#B0BFB9");
        public static readonly Brush Hover=ColorOf("#1DFFFFFF");
        public static readonly Brush Accent=ColorOf("#3649E19F");
        public static readonly Brush Line=ColorOf("#2BFFFFFF");
        public static Brush ColorOf(string color)
        {
            Brush brush;
            if(palette.TryGetValue(color,out brush))return brush;
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(color);
            b.Freeze();
            if(palette.Count<96)palette[color]=b;
            return b;
        }
        public static LinearGradientBrush Glass(string a,string b)
        {
            var gradient=new LinearGradientBrush(((SolidColorBrush)ColorOf(a)).Color,((SolidColorBrush)ColorOf(b)).Color,75);
            gradient.Freeze();return gradient;
        }
        public static DropShadowEffect Shadow(double blur,double depth,double opacity)
        {
            return new DropShadowEffect{BlurRadius=blur,ShadowDepth=depth,Direction=270,Opacity=opacity,Color=Colors.Black};
        }
        public static TextBlock Text(string value,double size,Brush brush=null,bool bold=false)
        {
            return new TextBlock{Text=value,FontSize=size,FontFamily=Font,Foreground=brush??Brushes.White,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,
                FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
        }
        public static TextBlock Glyph(string code,double size,Brush brush=null)
        {
            var t=Text(code,size,brush);t.FontFamily=GlyphFont;
            t.HorizontalAlignment=HorizontalAlignment.Center;
            return t;
        }
        public static FrameworkElement FolderIcon(double size)
        {
            return new System.Windows.Shapes.Path {
                Data=Geometry.Parse("M 2,7 Q 2,4 5,4 L 12,4 Q 13,4 14,5 L 17,8 H 27 Q 30,8 30,11 V 25 Q 30,28 27,28 H 5 Q 2,28 2,25 Z M 12,18 H 20 M 16,14 V 22"),
                Width=size, Height=size*.86, Stretch=Stretch.Fill, Stroke=Mint, StrokeThickness=2,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center};
        }
        public static FrameworkElement Picture(Shortcut item,double size)
        {
            var source=Art.Icon(item.FileName);
            if(source==null)return new Border{Width=size, Height=size, Background=Hover,CornerRadius=new CornerRadius(size*.2),
                Child=Glyph("\uE7BA",size*.54,Dim)};
            var im=new Image{Width=size, Height=size,Source=source,Stretch=Stretch.Uniform, SnapsToDevicePixels=true};
            RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);
            return im;
        }
        static readonly ControlTemplate ButtonTemplate=(ControlTemplate)XamlReader.Parse(
            @"<ControlTemplate TargetType=""Button"" xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"">
              <Border Name=""plate"" Background=""{TemplateBinding Background}"" CornerRadius=""8"" Padding=""{TemplateBinding Padding}"">
                <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""plate"" Property=""Opacity"" Value=""0.77""/></Trigger>
                <Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""plate"" Property=""Opacity"" Value=""0.55""/></Trigger>
                <Trigger Property=""IsKeyboardFocused"" Value=""True""><Setter TargetName=""plate"" Property=""BorderBrush"" Value=""#B9F7DA""/><Setter TargetName=""plate"" Property=""BorderThickness"" Value=""1""/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>");
        public static Button Button(string label,Action action,bool accent=false)
        {
            var b=new Button{Template=ButtonTemplate,Cursor=Cursors.Hand,Content=label,Height=36,FontSize=13,Padding=new Thickness(16,0,16,0),
                Background=accent?Mint:Hover,Foreground=accent?ColorOf("#142C22"):Brushes.White,
                FontFamily=Font,FontWeight=accent?FontWeights.SemiBold:FontWeights.Normal};
            b.Click+=delegate{action();};return b;
        }
        public static Button Tool(string code,string tip,Action action)
        {
            var b=Button(null,action);b.Width=30;b.Height=30;
            b.Background=Brushes.Transparent;b.Padding=new Thickness(0);
            b.Content=Glyph(code,14,ColorOf("#E3EDE8"));b.ToolTip=tip;
            b.MouseEnter+=delegate{b.Background=Hover;};b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
            System.Windows.Automation.AutomationProperties.SetName(b,tip);
            return b;
        }
        public static MenuItem Item(string title,Action action,string glyph=null)
        {
            var mi=new MenuItem{Header=title,Padding=new Thickness(8,6,16,6), FontFamily=Font, FontSize=13};
            if(glyph!=null)mi.Icon=Glyph(glyph,14,ColorOf("#304940"));
            mi.Click+=delegate{action();};return mi;
        }
        public static void Bare(Window w)
        {
            w.AllowsTransparency=true;w.WindowStyle=WindowStyle.None;w.ResizeMode=ResizeMode.NoResize;
            w.Background=Brushes.Transparent;w.ShowInTaskbar=false;w.ShowActivated=false;
            w.FontFamily=Font;w.UseLayoutRounding=true;w.SnapsToDevicePixels=true;
            TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(w,TextRenderingMode.Grayscale);
        }
        public static Border Plate(double radius=20)
        {
            return new Border{Background=Glass("#F62F3936","#F31C2323"),CornerRadius=new CornerRadius(radius),
                BorderBrush=ColorOf("#4BFFFFFF"),BorderThickness=new Thickness(1),Margin=new Thickness(14),
                Effect=Shadow(16,4,.34)};
        }
        public static StackPanel Row()
        {
            return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        }
        public static void DockRight(DockPanel line,UIElement element)
        {
            DockPanel.SetDock(element,Dock.Right);line.Children.Add(element);
        }
        public static void AddAt(Grid grid,UIElement el,int row,int column)
        {
            Grid.SetRow(el,row);Grid.SetColumn(el,column);grid.Children.Add(el);
        }
    }

    internal sealed class Sheet : Window
    {
        public readonly StackPanel Body=new StackPanel();
        public Sheet(string heading,string detail)
        {
            Design.Bare(this);Title=heading;Width=448;
            ShowActivated=true;
            SizeToContent=SizeToContent.Height;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var plate=Design.Plate();plate.Padding=new Thickness(23,20,23,22);plate.Child=Body;Content=plate;
            var titleBar=new DockPanel();
            Design.DockRight(titleBar,Design.Tool("\uE711","关闭",()=>Close()));
            titleBar.Children.Add(Design.Text(heading,19,null,true));Body.Children.Add(titleBar);
            titleBar.MouseLeftButtonDown+=delegate(object o, MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
            if(!String.IsNullOrEmpty(detail))
            {
                var sub=Design.Text(detail,13,Design.Dim);sub.TextWrapping=TextWrapping.Wrap;
                sub.LineHeight=21;sub.Margin=new Thickness(0,9,0,4);Body.Children.Add(sub);
            }
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
        }
        public static string AskName(string title,string value)
        {
            var win=new Sheet(title,null);
            var field=new TextBox{Text=value,MaxLength=48,Padding=new Thickness(10,8,10,8),FontSize=15,
                Background=Design.ColorOf("#16221F"),BorderBrush=Design.Line,Foreground=Brushes.White,
                CaretBrush=Design.Mint,Margin=new Thickness(0,16,0,18)};
            win.Body.Children.Add(field);
            string result=null;
            Action confirm=()=>{
                if(String.IsNullOrWhiteSpace(field.Text)){field.Focus();return;}
                result=field.Text.Trim();win.Close();
            };
            var line=Design.Row();line.HorizontalAlignment=HorizontalAlignment.Right;
            line.Children.Add(Design.Button("取消",()=>win.Close()));
            var ok=Design.Button("确定",confirm,true);ok.Margin=new Thickness(10,0,0,0);ok.IsDefault=true;
            line.Children.Add(ok);win.Body.Children.Add(line);
            win.Loaded+=delegate{field.Focus();field.SelectAll();};
            win.ShowDialog();return result;
        }
    }
}
