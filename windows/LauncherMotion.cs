using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Batto {
    static class Motion {
        internal static bool Enabled { get { return SystemParameters.ClientAreaAnimation && SystemParameters.UIEffects; } }

        // Keep the layout fixed and compensate for the stretch so corners stay round.
        internal static Action<Rect,double> Surface(Border glass,double width,double height) {
            var stretch=new MatrixTransform();
            var clip=new RectangleGeometry(new Rect(0,0,width,height));
            glass.CornerRadius=new CornerRadius();
            glass.RenderTransform=stretch;
            glass.Clip=clip;
            return (rect,radius)=>{
                double x=rect.Width/width,y=rect.Height/height;
                stretch.Matrix=new Matrix(x,0,0,y,rect.Left,rect.Top);
                clip.RadiusX=radius/x;
                clip.RadiusY=radius/y;
            };
        }

        internal static void Reset(Border glass) {
            glass.RenderTransform=Transform.Identity;
            glass.Clip=null;
        }

        internal static double Ease(double t) {return t*t*(3-2*t);}

        // Keep normal cadence, even on a slow display. Smooth an isolated late frame in proportion to the preceding cadence, not a fixed 60 Hz step.
        internal static double FrameStep(double gap,double previous) {
            if(previous<=0)return Math.Min(gap,1000.0/60);
            if(gap<=Math.Max(1000.0/60,previous*1.5))return gap;
            return Math.Max(1000.0/120,previous);
        }

        internal static double AdvanceFrame(double gap,double previous,double duration,ref double held) {
            // One missed callback may be softened. Recurring hitches must not add unbounded
            // time while the launcher is noninteractive. Spend at most a quarter-duration
            // after the first render timestamp, then follow the real rendering clock.
            double late=gap-FrameStep(gap,previous);
            double defer=Math.Min(late,Math.Max(0,duration*.25-held));
            held+=defer;
            return gap-defer;
        }
        // One update per WPF render frame, including on high-refresh displays.
        internal static Action Run(int milliseconds,Action<double> draw,Action settle,Action finished=null) {
            TimeSpan? last=null;
            double elapsed=0,previous=0,held=0;
            bool active=true;
            EventHandler render=null;
            Action cancel=()=>{
                if(!active)return;
                active=false;
                CompositionTarget.Rendering-=render;
                settle();
            };
            render=(sender,args)=>{
                // Unsubscription cannot remove a callback from an event already in flight.
                if(!active)return;
                var now=((RenderingEventArgs)args).RenderingTime;
                if(!last.HasValue) {last=now;return;}
                double gap=(now-last.Value).TotalMilliseconds;
                if(gap<=0)return;
                last=now;
                elapsed+=AdvanceFrame(gap,previous,milliseconds,ref held);
                previous=gap;
                if(gap<milliseconds && elapsed<milliseconds) {draw(elapsed/milliseconds);return;}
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

        void Morph(bool opening,Rect from=default(Rect)) {
            var pill=voice.hud.View;
            if(!opening)from=new Rect(pill.Left,pill.Top,pill.Width,pill.Height);
            var to=new Rect(view.Left,view.Top,view.Width,view.Height);
            // Never stretch a transparent window across two monitors or different DPI scales.
            if(!Motion.Enabled ||
                Forms.Screen.FromHandle(handle).DeviceName!=Forms.Screen.FromHandle(new WindowInteropHelper(pill).Handle).DeviceName) {
                if(!opening)ReturnToPill();
                return;
            }
            var root=(FrameworkElement)view.Content;
            var panel=Get<Border>("PanelSurface");
            var body=panel.Child;
            var badge=Get<Border>("Transition");
            var logo=new MatrixTransform();
            badge.RenderTransform=logo;
            var area=Rect.Union(from,to);
            double scale=root.LayoutTransform.Value.M11;
            double zoom=((FrameworkElement)pill.Content).LayoutTransform.Value.M11/scale;
            double cap=from.Height/(2*scale);
            double size=(from.Width==from.Height ? 42 : 34)*zoom;
            var corner=panel.CornerRadius;
            var paint=Motion.Surface(panel,to.Width/scale,to.Height/scale);
            Action<Rect> bounds=r=>{view.Left=r.Left; view.Top=r.Top; view.Width=r.Width; view.Height=r.Height;};
            // Only resize the native window at the endpoints. Keep text at its final size throughout.
            Action settle=()=>{
                cancelMorph=null;
                badge.Visibility=Visibility.Collapsed;
                Motion.Reset(panel);
                panel.CornerRadius=corner;
                panel.Margin=new Thickness();
                body.Opacity=1;
                root.IsHitTestVisible=true;
                Visible("ScaleGrip",true);
                bounds(to);
            };
            double lastPosition=-1;
            Action<double> draw=t=>{
                // Move one pane. Reveal its text only after the pane is in place.
                double phase=opening ? t : 1-t;
                double p=Motion.Ease(Math.Min(1,phase/.72)),q=1-p;
                double opacity=Motion.Ease(Math.Max(0,(phase-.72)/.28));
                if(body.Opacity!=opacity || lastPosition<0) {
                    body.Opacity=opacity;
                    badge.Opacity=1-opacity;
                }
                if(p==lastPosition)return;
                lastPosition=p;
                paint(new Rect((from.Left-to.Left)*q/scale,(from.Top-to.Top)*q/scale,
                    (from.Width*q+to.Width*p)/scale,(from.Height*q+to.Height*p)/scale),
                    cap*q+corner.TopLeft*p);
                double side=size*q+32*p;
                logo.Matrix=new Matrix(side/38,0,0,side/38,
                    (from.Left*q+to.Left*p-area.Left)/scale+cap*q+42*p-side/2,
                    (from.Top*q+to.Top*p-area.Top)/scale+cap*q+31*p-side/2);
            };
            root.IsHitTestVisible=false;
            Visible("ScaleGrip",false);
            Visible("TransitionLive",voice.ListeningNow);
            badge.Visibility=Visibility.Visible;
            panel.Margin=new Thickness((to.Left-area.Left)/scale,(to.Top-area.Top)/scale,
                (area.Right-to.Right)/scale,(area.Bottom-to.Bottom)/scale);
            bounds(area);
            cancelMorph=Motion.Run(opening ? 300 : 265,draw,settle,()=>{if(!opening)ReturnToPill();});
        }
    }
}
