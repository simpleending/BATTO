using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Batto {
    sealed partial class Launcher {
        Action cancelMorph;

        void ReturnToPill() {
            Hide();
            if(!view.IsVisible && !voice.Active)
                voice.hud.Show("Mic off","Double-click to open BATTO",resting:true);
        }

        void Morph(bool opening) {
            var pill=voice.hud.View;
            var from=new Rect(pill.Left,pill.Top,pill.Width,pill.Height);
            var to=new Rect(view.Left,view.Top,view.Width,view.Height);
            // Never stretch a transparent window across two monitors or different DPI scales.
            if(!SystemParameters.ClientAreaAnimation || !SystemParameters.UIEffects ||
                Forms.Screen.FromHandle(handle).DeviceName!=Forms.Screen.FromHandle(new WindowInteropHelper(pill).Handle).DeviceName) {
                if(!opening)ReturnToPill();
                return;
            }
            var root=(FrameworkElement)view.Content;
            var panel=Get<Border>("PanelSurface");
            var glass=Get<Border>("Transition");
            var area=Rect.Union(from,to);
            double scale=root.LayoutTransform.Value.M11;
            Func<Rect,Thickness> inset=r=>new Thickness((r.Left-area.Left)/scale,(r.Top-area.Top)/scale,
                (area.Right-r.Right)/scale,(area.Bottom-r.Bottom)/scale);
            Action<Rect> bounds=r=>{view.Left=r.Left; view.Top=r.Top; view.Width=r.Width; view.Height=r.Height;};
            // Only resize the native window at the endpoints. Keep text at its final size throughout.
            var timer=new DispatcherTimer(DispatcherPriority.Render);
            cancelMorph=()=>{
                timer.Stop();
                cancelMorph=null;
                glass.Visibility=Visibility.Collapsed;
                panel.Margin=new Thickness();
                panel.Opacity=1;
                root.IsHitTestVisible=true;
                Visible("ScaleGrip",true);
                bounds(to);
            };
            Action<double> draw=t=>{
                double p=t*t*(3-2*t);
                double fade=Math.Max(0,(p-.77)/.23);
                panel.Opacity=fade;
                glass.Opacity=1-fade;
                glass.CornerRadius=new CornerRadius(23+(1-p)*9);
                glass.Margin=inset(new Rect(from.Left+(to.Left-from.Left)*p,from.Top+(to.Top-from.Top)*p,
                    from.Width+(to.Width-from.Width)*p,from.Height+(to.Height-from.Height)*p));
            };
            root.IsHitTestVisible=false;
            Visible("ScaleGrip",false);
            Visible("TransitionLive",voice.ListeningNow);
            glass.Visibility=Visibility.Visible;
            panel.Margin=inset(to);
            bounds(area);
            draw(opening ? 0 : 1);
            var clock=Stopwatch.StartNew();
            timer.Interval=TimeSpan.FromMilliseconds(12);
            timer.Tick+=(s,e)=>{
                double t=clock.Elapsed.TotalMilliseconds/(opening ? 255 : 220);
                if(t<1) {draw(opening ? t : 1-t);return;}
                cancelMorph();
                if(!opening)ReturnToPill();
            };
            timer.Start();
        }
    }
}
