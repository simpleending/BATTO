using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Batto {
    static class Motion {
        internal static bool Enabled { get { return SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects; } }

        // One update per WPF render frame, including on high-refresh displays.
        internal static Action Run(int milliseconds,Action<double> draw,Action settle,Action finished=null) {
            TimeSpan? start=null,last=null;
            EventHandler render=null;
            Action cancel=()=>{
                CompositionTarget.Rendering-=render;
                settle();
            };
            render=(sender,args)=>{
                var now=((RenderingEventArgs)args).RenderingTime;
                if(last==now)return;
                last=now;
                if(!start.HasValue)start=now;
                double t=(now-start.Value).TotalMilliseconds/milliseconds;
                if(t<1) {draw(t*t*(3-2*t));return;}
                cancel();
                if(finished!=null)finished();
            };
            draw(0);
            CompositionTarget.Rendering+=render;
            return cancel;
        }
    }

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
            if(!Motion.Enabled ||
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
            Action settle=()=>{
                cancelMorph=null;
                glass.Visibility=Visibility.Collapsed;
                panel.Margin=new Thickness();
                panel.Opacity=1;
                root.IsHitTestVisible=true;
                Visible("ScaleGrip",true);
                bounds(to);
            };
            Action<double> draw=t=>{
                double p=opening ? t : 1-t;
                double fade=Math.Max(0,(p-.64)/.36);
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
            cancelMorph=Motion.Run(opening ? 300 : 265,draw,settle,()=>{if(!opening)ReturnToPill();});
        }
    }
}
