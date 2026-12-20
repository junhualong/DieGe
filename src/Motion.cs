using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace DieGe
{
    internal class Flight
    {
        public ImageSource Image;
        public Point From,To;
        public double Start,End;
        public Flight(ImageSource image,Point from,Point to,double start,double end)
        {Image=image;From=from;To=to;Start=start;End=end;}
    }
    internal static class Motion
    {
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetStyle(IntPtr h,int i);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetStyle(IntPtr h,int i,IntPtr style);
        public static bool Enabled {get{return SystemParameters.ClientAreaAnimation;}}
        public static void After(int ms,Action callback)
        {
            var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(ms)};
            timer.Tick+=delegate{timer.Stop();callback();};timer.Start();
        }
        public static DoubleAnimation Curve(double from,double to,int milliseconds,bool easeBack=false,int delay=0)
        {
            IEasingFunction ease=easeBack?(IEasingFunction)new BackEase{Amplitude=.16,EasingMode=EasingMode.EaseOut}:
                new CubicEase{EasingMode=EasingMode.EaseOut};
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds)){EasingFunction=ease,
                BeginTime=TimeSpan.FromMilliseconds(delay),FillBehavior=FillBehavior.HoldEnd};
        }
        public static void Scale(FrameworkElement view,double from,double to,int ms,bool bounce)
        {
            var scale=new ScaleTransform(to,to);view.RenderTransform=scale;
            if(!Enabled)return;
            var a=Curve(from,to,ms,bounce);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,a);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
        }
        public static void Glide(FrameworkElement el,double x,double y,int ms)
        {
            var t=el.RenderTransform as TranslateTransform;
            if(t==null){t=new TranslateTransform();el.RenderTransform=t;}
            if(!Enabled){t.X=x;t.Y=y;return;}
            t.BeginAnimation(TranslateTransform.XProperty,Curve(t.X,x,ms));
            t.BeginAnimation(TranslateTransform.YProperty,Curve(t.Y,y,ms));
        }
        // WPF's ShowInTaskbar=false alone leaves a borderless window in
        // Alt+Tab. Preserve the layered style and normal mouse/keyboard input.
        public static void ToolWindow(Window window)
        {
            const int exStyle=-20;
            const long tool=0x80,app=0x40000;
            var h=new WindowInteropHelper(window).Handle;
            if(h==IntPtr.Zero)return;
            long before=GetStyle(h,exStyle).ToInt64(),after=(before|tool)&~app;
            if(before!=after)SetStyle(h,exStyle,new IntPtr(after));
        }
        public static void PassThrough(Window window)
        {
            var h=new WindowInteropHelper(window).Handle;
            if(h!=IntPtr.Zero)SetStyle(h,-20,new IntPtr(GetStyle(h,-20).ToInt64() | 0x080000a0));
        }
        public static void SetMouseTransparent(Window window,bool on)
        {
            var h=new WindowInteropHelper(window).Handle;
            if(h==IntPtr.Zero)return;
            long style=GetStyle(h,-20).ToInt64();
            SetStyle(h,-20,new IntPtr(on?style|0x20L:style&~0x20L));
        }
        public static void Fly(IEnumerable<Flight> flights,int ms)
        {
            if(!Enabled)return;
            var list=flights.Where(f=>f.Image!=null).Take(12).ToList();
            if(list.Count==0)return;
            var bounds=Rect.Empty;
            foreach(var f in list){bounds.Union(f.From);bounds.Union(f.To);}
            bounds.Inflate(50,50);
            var w=new Window();Design.Bare(w);
            w.Left=bounds.Left;w.Top=bounds.Top;w.Width=bounds.Width;w.Height=bounds.Height;
            w.ShowActivated=false;w.IsHitTestVisible=false;w.Focusable=false;
            var canvas=new Canvas{IsHitTestVisible=false};w.Content=canvas;
            w.SourceInitialized+=delegate{PassThrough(w);};
            int n=0;
            foreach(var f in list)
            {
                var img=new Image{Width=f.End,Height=f.End,Source=f.Image,
                    RenderTransformOrigin=new Point(.5,.5),Opacity=0};
                RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
                var scale=new ScaleTransform(1,1);
                var offset=new TranslateTransform();
                var transforms=new TransformGroup();transforms.Children.Add(scale);transforms.Children.Add(offset);
                img.RenderTransform=transforms;
                Canvas.SetLeft(img,f.To.X-w.Left-f.End/2);Canvas.SetTop(img,f.To.Y-w.Top-f.End/2);
                canvas.Children.Add(img);
                int delay=n++*6;
                img.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimationUsingKeyFrames{
                    KeyFrames=new DoubleKeyFrameCollection{
                        new DiscreteDoubleKeyFrame(0,TimeSpan.Zero),
                        new DiscreteDoubleKeyFrame(1,TimeSpan.FromMilliseconds(delay)),
                        new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(ms+delay-52)),
                        new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(ms+delay))}});
                offset.BeginAnimation(TranslateTransform.XProperty,Curve(f.From.X-f.To.X,0,ms,false,delay));
                offset.BeginAnimation(TranslateTransform.YProperty,Curve(f.From.Y-f.To.Y,0,ms,false,delay));
                var a=Curve(f.Start/f.End,1,ms,true,delay);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,a);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
            }
            w.Show();Shell.RaiseWithoutFocus(w);
            After(ms+60+n*6,()=>{if(w.IsVisible)w.Close();});
        }
    }

    // Scale a single cached surface around the source tile. Reversing
    // uses the current animated values without recreating the window.
    internal sealed class PanelMotion
    {
        readonly Border panel;
        readonly ScaleTransform zoom;
        readonly double folded;
        readonly int duration;
        AnimationClock clock;
        public PanelMotion(Border panel,Rect plate,Point source)
        {
            this.panel=panel;
            folded=58/Math.Max(plate.Width,plate.Height);
            var distance=source-new Point(plate.Left+plate.Width/2,plate.Top+plate.Height/2);
            // Choose the pivot that maps the centre of the folded panel to the
            // centre of the source tile, including a left-side or distant flyout.
            zoom=new ScaleTransform(1,1,plate.Width/2+distance.X/(1-folded),
                plate.Height/2+distance.Y/(1-folded));
            duration=(int)Shell.Clamp(232+distance.Length*.14,260,332);
        }
        public void Prepare()
        {
            // Set the initial base values before Show can submit its first frame.
            zoom.ScaleX=zoom.ScaleY=folded;
            panel.RenderTransform=zoom;
            panel.Opacity=0;
            Cache();
        }
        void Cache()
        {
            if(panel.CacheMode==null)
                panel.CacheMode=new BitmapCache{SnapsToDevicePixels=false,EnableClearType=false};
        }
        static DoubleAnimationUsingKeyFrames Tween(double start,double end,int ms,KeySpline curve)
        {
            return new DoubleAnimationUsingKeyFrames{
                Duration=TimeSpan.FromMilliseconds(ms),
                KeyFrames=new DoubleKeyFrameCollection{
                    new DiscreteDoubleKeyFrame(start,TimeSpan.Zero),
                    new SplineDoubleKeyFrame(end,TimeSpan.FromMilliseconds(ms),curve)
                }};
        }
        void Travel(double from,double to,int ms,KeySpline curve,Action done)
        {
            var next=Tween(from,to,ms,curve).CreateClock();
            clock=next;
            next.Completed+=delegate{
                if(clock!=next)return;
                clock=null;done();
            };
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,next);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,next);
        }
        public void Expand()
        {
            double from=zoom.ScaleX,opacity=panel.Opacity;
            int remaining=(int)Math.Round(duration*Shell.Clamp((1-from)/(1-folded),.36,1));
            Cache();
            panel.BeginAnimation(UIElement.OpacityProperty,Tween(opacity,1,Math.Min(130,remaining),new KeySpline(.22,.33,.25,1)));
            Travel(from,1,remaining,new KeySpline(.23,.14,.23,1),Stop);
        }
        public void Fold(Action done)
        {
            // A click can reverse the transition midway. Continue from the actual
            // visible pose rather than restarting from the fully expanded size.
            double scale=panel.RenderTransform==zoom?zoom.ScaleX:1;
            double opacity=panel.Opacity;
            clock=null;
            if(opacity<.01||scale<=folded+.002){done();return;}
            int ms=(int)(88+115*(scale-folded)/(1-folded));
            zoom.ScaleX=zoom.ScaleY=scale;
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,null);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);
            panel.RenderTransform=zoom;
            Cache();
            panel.Opacity=opacity;
            panel.BeginAnimation(UIElement.OpacityProperty,Tween(opacity,0,ms,new KeySpline(.54,0,.74,.57)));
            Travel(scale,folded,ms,new KeySpline(.33,.04,.43,1),done);
        }
        public void Stop()
        {
            clock=null;
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,null);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,null);
            panel.RenderTransform=Transform.Identity;
            panel.BeginAnimation(UIElement.OpacityProperty,null);
            panel.Opacity=1;
            panel.CacheMode=null;
        }
    }
}
