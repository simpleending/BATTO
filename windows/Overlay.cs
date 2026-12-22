using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Batto {
    sealed partial class Overlay {
        internal readonly Window View = Load("Overlay");
        Window expanded;
        internal bool Visible { get {
            return (View.IsVisible && View.WindowState != WindowState.Minimized) ||
                (expanded!=null && expanded.IsVisible && expanded.WindowState!=WindowState.Minimized);
        } }
        internal void Dock(Window panel) {
            FinishResize();
            expanded=panel;
            View.Hide();
        }
        internal void Undock() {
            if(expanded==null)return;
            expanded=null;
            Reveal();
        }
        internal Action Cancel { get; set; }
        internal Action Approve { get; set; }
        internal Action<Rect> OpenPanel { get; set; }
        readonly Thumb move;
        bool compact, pinnedOpen, positioned, idle, shrinking;
        readonly Button confirm, stop;
        readonly TextBlock state, detail;
        readonly ScrollViewer destination;
        internal readonly WindowScale SizeControl;
        static readonly BitmapFrame Crest = LoadCrest();
        static BitmapFrame LoadCrest() {
            // The default ICO frame is only 16px. Use the largest for scaled headers.
            using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("BattoIcon"))
                return new IconBitmapDecoder(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                    .Frames.OrderByDescending(frame => frame.PixelWidth).First();
        }
        internal static Window Load(string name) {
            using (var xml = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                var window = (Window)XamlReader.Load(xml);
                window.Icon = Crest;
                ((Image)window.FindName("Crest")).Source = Crest;
                return window;
            }
        }
        readonly bool displayWindow;
        readonly double naturalWidth,baseHeight;
        internal Overlay(bool displayWindow=true) {
            this.displayWindow=displayWindow;
            naturalWidth=View.Width;baseHeight=View.Height;
            state = (TextBlock)View.FindName("State");
            destination=(ScrollViewer)View.FindName("Destination");
            SizeControl=new WindowScale(View,true);
            detail = (TextBlock)View.FindName("Detail");
            confirm = (Button)View.FindName("Confirm");
            confirm.Click += (s, e) => { if (confirm.IsEnabled && Approve != null) Approve(); };
            stop = (Button)View.FindName("Stop");
            move=(Thumb)View.FindName("MovePill");
            var emblem=(Border)View.FindName("Emblem");
            bool dragged=false, onLogo=false, wasCompact=false;
            move.PreviewMouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==1)wasCompact=compact;};
            move.DragStarted+=(s,e)=>{
                dragged=false;
                var p=move.TranslatePoint(new Point(e.HorizontalOffset,e.VerticalOffset),emblem);
                onLogo=compact || new Rect(emblem.RenderSize).Contains(p);
            };
            move.DragDelta+=(s,e)=>{
                if(!dragged && Math.Abs(e.HorizontalChange)<SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(e.VerticalChange)<SystemParameters.MinimumVerticalDragDistance)return;
                FinishResize();
                dragged=true;
                SizeControl.Move(e.HorizontalChange,e.VerticalChange);
            };
            move.DragCompleted+=(s,e)=>{
                if(dragged)SizeControl.Clamp();
                else if(!e.Canceled && onLogo && !pinnedOpen) {
                    compact=!compact;
                    LayoutPill();
                }
            };
            move.MouseDoubleClick+=(s,e)=>{
                e.Handled=true;
                if(!pinnedOpen && OpenPanel!=null) {
                    onLogo=false;
                    // A first click on the crest may have already started shrinking the pill.
                    var surface=((Border)View.FindName("Glass")).RenderTransform.Value;
                    double height=View.Height*surface.M22;
                    var bounds=new Rect(View.Left,View.Top+(View.Height-height)/2,View.Width*surface.M11,height);
                    compact=wasCompact;
                    LayoutPill();
                    FinishResize();
                    OpenPanel(bounds);
                }
            };
            move.MouseRightButtonUp+=(s,e)=>{if(compact && !pinnedOpen && Cancel!=null)Cancel();};
            Theme(0);
            stop.Click += (s, e) => { if (Cancel != null) Cancel(); };
            var h = new WindowInteropHelper(View).EnsureHandle();
            Win.SetWindowLong(h, -20, Win.GetWindowLong(h, -20) | 0x08000000 | 0x80); // NOACTIVATE | TOOLWINDOW
            HwndSource.FromHwnd(h).AddHook(NoActivate);
            // Build the text and button templates once without showing the HUD.
            state.Text = "Listening for a command";
            detail.Text = "Release to finish";
            confirm.Visibility=Visibility.Hidden;
            View.Measure(new Size(View.Width, View.Height));
            View.Arrange(new Rect(0, 0, View.Width, View.Height));
            View.UpdateLayout();
            confirm.Visibility=Visibility.Collapsed;
        }
        static IntPtr NoActivate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) {
            if (msg == 0x21) { handled = true; return new IntPtr(3); } // WM_MOUSEACTIVATE: MA_NOACTIVATE
            return IntPtr.Zero;
        }
        Action finishResize;
        void FinishResize() { if(finishResize!=null)finishResize(); }

        void LayoutPill() {
            bool small=compact && !pinnedOpen;
            move.ToolTip=small ? state.Text+" · Click to expand · Double-click to open BATTO · Right-click to "+(idle ? "dismiss" : "stop") :
                pinnedOpen ? "Drag to move" : "Drag to move · Click logo to shrink · Double-click to open BATTO";
            var mini=(FrameworkElement)View.FindName("Mini");
            if(small==shrinking)return;
            FinishResize();
            shrinking=small;
            var bar=(FrameworkElement)View.FindName("Bar");
            var glass=(Border)View.FindName("Glass");
            var grip=(UIElement)View.FindName("ScaleGrip");
            if(!small)SizeControl.Compact(false);
            mini.Visibility=bar.Visibility=Visibility.Visible;
            bar.IsHitTestVisible=!small;
            grip.Visibility=Visibility.Collapsed;
            Action settle=()=>{
                finishResize=null;
                Motion.Reset(glass);
                glass.CornerRadius=new CornerRadius(small ? 27 : 37);
                mini.Visibility=small ? Visibility.Visible : Visibility.Collapsed;
                bar.Visibility=small ? Visibility.Collapsed : Visibility.Visible;
                mini.Opacity=bar.Opacity=1;
                if(small)SizeControl.Compact(true);
                else grip.Visibility=Visibility.Visible;
            };
            if(!Motion.Enabled || !View.IsVisible || pinnedOpen) { settle();return; }
            double scale=((FrameworkElement)View.Content).LayoutTransform.Value.M11;
            double dx=View.Width/scale-54,dy=(View.Height/scale-54)/2;
            var paint=Motion.Surface(glass,View.Width/scale,View.Height/scale);
            finishResize=Motion.Run(210,t=>{
                double p=Motion.Ease(small ? t : 1-t);
                paint(new Rect(0,dy*p,54+dx*(1-p),54+2*dy*(1-p)),37-10*p);
                mini.Opacity=Math.Min(1,p*3);
                bar.Opacity=Math.Max(0,1-p*5);
            },settle);
        }

        static void Fade(UIElement part,bool show) {
            double target=show ? 1 : 0;
            if(part.Visibility==Visibility.Collapsed && !show)return;
            double from=part.Visibility==Visibility.Collapsed ? 0 : part.Opacity;
            if(part.Visibility==Visibility.Visible && (double)part.GetAnimationBaseValue(UIElement.OpacityProperty)==target)return;
            part.Opacity=target;
            part.Visibility=Visibility.Visible;
            if(!Motion.Enabled || from==target) {
                part.BeginAnimation(UIElement.OpacityProperty,null);
                if(!show)part.Visibility=Visibility.Collapsed;
                return;
            }
            var fade=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(155)) {
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop
            };
            if(!show)fade.Completed+=(s,e)=>{
                if((double)part.GetAnimationBaseValue(UIElement.OpacityProperty)==0)part.Visibility=Visibility.Collapsed;
            };
            part.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        bool wasAutoReview;
        static void HideApprovalPart(UIElement part){
            part.BeginAnimation(UIElement.OpacityProperty,null);part.Opacity=0;part.Visibility=Visibility.Collapsed;
        }
        internal void Show(string headline, string hint, bool prompt = false, bool receipt = false, bool address = false, bool notice=false, bool resting=false,bool autoReview=false) {
            idle=resting;
            ((UIElement)View.FindName("LiveDot")).Visibility=idle ? Visibility.Collapsed : Visibility.Visible;
            state.Text = headline;
            detail.Text = hint;
            detail.TextWrapping=prompt ? TextWrapping.Wrap : TextWrapping.NoWrap;
            detail.TextTrimming=prompt ? TextTrimming.None : TextTrimming.CharacterEllipsis;
            pinnedOpen=prompt || receipt || address || notice;
            if(pinnedOpen)FinishResize();
            LayoutPill();
            destination.IsHitTestVisible=address;
            // A reviewed URL must stay readable all the way to the fragment.
            if(address || state.TextWrapping==TextWrapping.Wrap) {
                state.TextWrapping=address ? TextWrapping.Wrap : TextWrapping.NoWrap;
                state.TextTrimming=address ? TextTrimming.None : TextTrimming.CharacterEllipsis;
                destination.VerticalScrollBarVisibility=address ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
                destination.MaxHeight=address ? Math.Max(48,Math.Min(260,SystemParameters.WorkArea.Height/2-90)) : Double.PositiveInfinity;
                if(address)destination.ScrollToTop();
            }
            string label = receipt || idle ? "Dismiss" : prompt ? "Decline and stop" : "Stop listening";
            stop.ToolTip = label + (idle ? "" : " (Esc)");
            System.Windows.Automation.AutomationProperties.SetName(stop, label);
            bool focused=autoReview && prompt;
            ((UIElement)View.FindName("AutoReviewHeading")).Visibility=focused ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)View.FindName("AutoConfirmLabel")).Visibility=focused ? Visibility.Visible : Visibility.Collapsed;
            ((UIElement)View.FindName("Accept")).Visibility=focused ? Visibility.Collapsed : Visibility.Visible;
            Fade((UIElement)View.FindName("Dismiss"),receipt || idle || focused);
            confirm.IsEnabled=prompt;
            Fade((UIElement)View.FindName("StopMark"),!prompt && !receipt && !idle);
            if(wasAutoReview && !prompt)HideApprovalPart(confirm);else Fade(confirm,prompt);
            var reject=(UIElement)View.FindName("Reject");
            if(focused || (wasAutoReview && !prompt))HideApprovalPart(reject);else Fade(reject,prompt);
            wasAutoReview=focused;
            // Measure the actual heading, buttons, destination and localized shortcut
            // together. A fixed single line cuts off long spoken phrases at normal size.
            if(prompt || address) {
                var bar=(FrameworkElement)View.FindName("Bar");
                bar.Measure(new Size(naturalWidth,Double.PositiveInfinity));
                SizeControl.Expand(Math.Max(0,Math.Ceiling(bar.DesiredSize.Height+18)-baseHeight));
            }else SizeControl.Expand(0);
            if(expanded!=null && !prompt && !address && !receipt) {
                if(notice) ((TextBlock)expanded.FindName("Status")).Text=hint;
                return;
            }
            expanded=null;
            Reveal();
        }
        internal void Position() {
            FinishResize();
            if(!positioned) {
                var area = SystemParameters.WorkArea;
                View.Left = area.Left + (area.Width - View.Width) / 2;
                View.Top = area.Bottom - View.Height - 26;
                positioned=true;
            } else SizeControl.Clamp();
        }
        void Reveal() {
            if(!displayWindow || View.IsVisible)return;
            Position();
            View.Show();
        }
        internal void Receipt(string message) {
            Show(message, "Microphone off", receipt: true);
        }
        internal void Hide() { FinishResize(); expanded=null; View.Hide(); state.Text = detail.Text = ""; }
    }
}
