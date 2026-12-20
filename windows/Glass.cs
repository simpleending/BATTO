using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Batto {
    sealed partial class Overlay {
        static readonly ImageBrush hand = Hand();
        static ImageBrush Hand() {
            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("Thumb")) {
                var png = new BitmapImage();
                png.BeginInit();
                png.CacheOption = BitmapCacheOption.OnLoad;
                png.StreamSource = file;
                png.DecodePixelWidth = 108;
                png.EndInit();
                var brush = new ImageBrush(png);
                brush.Freeze();
                return brush;
            }
        }

        bool? darkBar;
        internal Brush NoteText { get { return state.Foreground; } }
        internal Brush NotePaper { get { return SystemParameters.HighContrast ? (Brush)SystemColors.WindowBrush :
            new SolidColorBrush(darkBar==true ? Color.FromRgb(36,36,38) : Color.FromRgb(249,249,250)); } }
        internal Brush NoteEdge { get { return SystemParameters.HighContrast ? (Brush)SystemColors.WindowTextBrush :
            new SolidColorBrush(darkBar==true ? Color.FromRgb(65,65,67) : Color.FromRgb(220,220,222)); } }
        internal void Theme(int choice) {
            bool dark = choice == 2;
            if (choice == 0) {
                try { dark = (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) == 0; }
                catch (Exception) { dark = false; }
            }
            if (darkBar == dark) return;
            darkBar = dark;
            var high = SystemParameters.HighContrast;
            var ink = high ? SystemColors.WindowTextBrush : dark ? Brushes.WhiteSmoke : Brushes.Black;
            var glass = (System.Windows.Controls.Border)View.FindName("Glass");
            glass.Background = high ? (Brush)SystemColors.WindowBrush : Lens(dark);
            state.Foreground = detail.Foreground = ink;
            detail.Opacity = high ? 1 : .78;
            foreach (var name in new[] { "Accept","Reject" }) {
                var shape = (System.Windows.Shapes.Rectangle)View.FindName(name);
                RenderOptions.SetBitmapScalingMode(shape, BitmapScalingMode.HighQuality);
                shape.Fill = ink;
                shape.OpacityMask = hand;
            }
            ((System.Windows.Shapes.Path)View.FindName("Dismiss")).Stroke = ink;
        }

        // Refract a local light field through a rounded rim. Never sample the desktop.
        static ImageBrush Lens(bool dark) {
            const int w=956, h=148, r=64;
            byte[] pixels=new byte[w*h*4];
            double[] indices = {1.54,1.51,1.48};
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                double u=x+.5-w/2, v=y+.5-h/2;
                double dx=u-Math.Min(w/2-r,Math.Max(r-w/2,u));
                double dy=v-Math.Min(h/2-r,Math.Max(r-h/2,v));
                double d=Math.Max(.001,Math.Sqrt(dx*dx+dy*dy));
                double z=Math.Max(0,r-d), nx=dx/d, ny=dy/d;
                double slope=Math.Max(0,1-z/20);
                double incidence=Math.Asin(slope);
                double glint=Math.Pow(Math.Abs(nx*.55+ny*.83),4);
                double rim=Math.Exp(-z*.66)*(.24+.76*glint);
                int p=(y*w+x)*4;
                for(int c=0;c<3;c++) {
                    double shift=34*Math.Tan(incidence-Math.Asin(slope/indices[c]));
                    double sx=x-shift*nx, sy=y-shift*ny;
                    double light=Math.Sin(sx*.015+sy*.022+c*.35);
                    double band=Math.Sin(sx*.042-sy*.079+c*.78);
                    double baseTone=dark ? 36+c : 247-2*c;
                    double color=baseTone+light*5+(dark?1:-1)*(rim*158+slope*(19+band*23+light*14));
                    pixels[p+c]=(byte)Math.Max(0,Math.Min(255,color));
                }
                pixels[p+3]=(byte)(242-40*slope);
            }
            var brush=new ImageBrush(BitmapSource.Create(w,h,192,192,PixelFormats.Bgra32,null,pixels,w*4));
            brush.Freeze();
            return brush;
        }
    }
}
