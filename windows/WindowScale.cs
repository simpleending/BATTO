using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Batto {
    // Per-window session zoom. Resizing never commits unrelated edits in Settings.
    sealed class WindowScale {
        readonly Window view;
        readonly double width, baseHeight;
        double height;
        readonly bool pill;
        double scale=1;
        bool mini;
        internal WindowScale(Window window, bool isPill) {
            view=window; width=view.Width; height=baseHeight=view.Height; pill=isPill;
            var grip=(Thumb)view.FindName("ScaleGrip");
            grip.DragDelta+=(s,e)=>Set(scale*(1+e.HorizontalChange/width*(pill ? 2 : 1)));
            grip.MouseDoubleClick+=(s,e)=>Step(0);
            view.PreviewMouseWheel+=(s,e)=>{
                if (Keyboard.Modifiers!=ModifierKeys.Control || e.Delta==0) return;
                e.Handled=true;
                Step(Math.Sign(e.Delta));
            };
        }

        internal void Expand(double extra) {
            double next=baseHeight+extra;
            if(next==height)return;
            if(view.IsVisible && !mini)view.Top+=scale*(height-next);
            height=next;
            if(!mini)view.Height=scale*height;
            if(view.IsVisible)Clamp();
        }

        internal void Move(double x,double y) {
            view.Left+=scale*x;
            view.Top+=scale*y;
        }
        internal void Clamp() { Set(scale,true); }
        internal void Compact(bool value) {
            if(mini==value)return;
            mini=value;
            Clamp();
        }

        internal int Step(int delta) {
            Set(delta==0 ? 1 : scale+.1*delta);
            return (int)Math.Round(scale*100);
        }

        void Set(double requested,bool reposition=false) {
            var handle=new WindowInteropHelper(view).Handle;
            var src=HwndSource.FromHwnd(handle);
            var screen=Forms.Screen.FromHandle(handle).WorkingArea;
            var units=src.CompositionTarget.TransformFromDevice;
            var area=new Rect(units.Transform(new Point(screen.Left,screen.Top)),
                              units.Transform(new Point(screen.Right,screen.Bottom)));
            double max=Math.Min(pill ? 2 : 1.6, Math.Min(area.Width/width,(area.Height-30)/height));
            double next=Math.Min(max,Math.Max(.8,requested));
            if (next<=0 || (!reposition && Math.Abs(scale-next)<.0001)) return;
            double w=(mini ? 54 : width)*next, h=(mini ? 54 : height)*next;
            double left=view.Left+(pill && !reposition ? (view.Width-w)/2 : 0);
            double top=view.Top+(pill ? (view.Height-h)*(reposition ? .5 : 1) : 0);
            scale=next;
            ((FrameworkElement)view.Content).LayoutTransform=new ScaleTransform(next,next);
            view.Width=w;
            view.Height=h;
            if(!Double.IsNaN(left)) view.Left=Math.Max(area.Left,Math.Min(left,area.Right-view.Width));
            if(!Double.IsNaN(top)) view.Top=Math.Max(area.Top,Math.Min(top,area.Bottom-view.Height));
        }
    }
}
