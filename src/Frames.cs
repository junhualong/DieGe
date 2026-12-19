using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Media;

namespace DieGe
{
    // All clients live on the WPF dispatcher. Defer additions made during
    // a frame to the next tick and ignore duplicate WPF layout callbacks.
    internal static class Frames
    {
        static readonly List<Action<double>> active=new List<Action<double>>();
        static readonly List<Action<double>> batch=new List<Action<double>>();
        static bool drawing,subscribed;
        static TimeSpan last=TimeSpan.MinValue;
        public static double Now { get{return Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency);} }
        public static int Count { get{return active.Count;} }
        public static void Start(Action<double> step)
        {
            if(!active.Contains(step))active.Add(step);
            if(subscribed)return;
            subscribed=true;
            CompositionTarget.Rendering+=Draw;
        }
        public static void Stop(Action<double> step)
        {
            active.Remove(step);
            if(active.Count!=0||!subscribed)return;
            CompositionTarget.Rendering-=Draw;
            subscribed=false;
            last=TimeSpan.MinValue;
        }
        static void Draw(object sender,EventArgs args)
        {
            var stamp=((RenderingEventArgs)args).RenderingTime;
            if(drawing||stamp==last)return;
            drawing=true;last=stamp;
            try{
                batch.AddRange(active);
                double now=Now;
                foreach(var step in batch){
                    if(!active.Contains(step))continue;
                    try{step(now);}catch{Stop(step);throw;}
                }
            }finally{batch.Clear();drawing=false;}
        }
    }
}
