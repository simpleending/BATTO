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
        internal Brush NotePaper(double width,double height) {
            return SystemParameters.HighContrast ? (Brush)SystemColors.WindowBrush :
                Lens(darkBar==true, (int)width*2, (int)height*2, 24);
        }
        internal Brush NoteEdge { get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Brushes.Transparent; } }

        internal void PanelTheme(Window panel) {
            bool dark=darkBar==true;
            bool high=SystemParameters.HighContrast;
            var colors=panel.Resources;
            // Reuse the frozen lens on every page, including while zooming the launcher.
            int mode=high ? 2 : dark ? 1 : 0;
            if (Equals(colors["LensMode"],mode)) return;
            colors["LensMode"]=mode;
            colors["PanelGlass"]=high ? (Brush)SystemColors.WindowBrush : Lens(dark,1440,1088,46);
            colors["DialogGlass"]=high ? (Brush)SystemColors.WindowBrush : Lens(dark,820,412,32);
            colors["Ink"]=NoteText;
            colors["Grey"]=high ? NoteText : Tone(dark ? "#C1C1C6" : "#55565C");
            colors["Line"]=high ? NoteText : Tone(dark ? "#42FFFFFF" : "#26000000");
            colors["Field"]=high ? SystemColors.WindowBrush : Tone(dark ? "#CC36363B" : "#DFFFFFFF");
            colors["Inset"]=high ? SystemColors.WindowBrush : Tone(dark ? "#16FFFFFF" : "#0E16161A");
            colors["Selected"]=high ? SystemColors.WindowBrush : Tone(dark ? "#25FFFFFF" : "#15141A24");
            colors["Accent"]=high ? NoteText : Tone(dark ? "#FFAE90" : "#983919");
            colors["Tint"]=high ? SystemColors.WindowBrush : Tone(dark ? "#43372E" : "#F9E9DF");
            colors["PrimaryFill"]=high ? SystemColors.HighlightBrush : Tone(dark ? "#ECECF0" : "#29292B");
            colors["PrimaryText"]=high ? SystemColors.HighlightTextBrush : Tone(dark ? "#202023" : "#FFFFFF");
            colors["Track"]=high ? NoteText : Tone(dark ? "#65666B" : "#D0D0D3");
        }

        static Brush Tone(string hex) {
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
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
        static ImageBrush Lens(bool dark,int w=956,int h=148,int r=64) {
            byte[] pixels=new byte[w*h*4];
            double[] indices = {1.54,1.51,1.48};
            double depth=Math.Min(22,r*.49);
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                int p=(y*w+x)*4;
                // The flat center has zero deflection. Keep expensive optics on the rim.
                if (x>=r && x<w-r && y>=r && y<h-r) {
                    double tone=(dark ? 36 : 247)+4.0*(1.0-x/(double)w-y/(double)h);
                    pixels[p]=(byte)(tone+(dark?3:0)); pixels[p+1]=(byte)tone; pixels[p+2]=(byte)(tone-(dark?0:2));
                    pixels[p+3]=248;
                    continue;
                }
                double u=x+.5-w/2, v=y+.5-h/2;
                double dx=u-Math.Min(w/2-r,Math.Max(r-w/2,u));
                double dy=v-Math.Min(h/2-r,Math.Max(r-h/2,v));
                double d=Math.Max(.001,Math.Sqrt(dx*dx+dy*dy));
                double z=Math.Max(0,r-d), nx=dx/d, ny=dy/d;
                double slope=Math.Max(0,1-z/depth);
                double incidence=Math.Asin(slope);
                double glint=Math.Pow(Math.Abs(nx*.55+ny*.83),4);
                double rim=Math.Exp(-z*.66)*(.24+.76*glint);
                for(int c=0;c<3;c++) {
                    double shift=34*Math.Tan(incidence-Math.Asin(slope/indices[c]));
                    double sx=x-shift*nx, sy=y-shift*ny;
                    double light=Math.Sin(sx*.009+sy*.011+c*.35);
                    double band=Math.Sin(sx*.017-sy*.014+1.4*light+c*.72);
                    double baseTone=(dark ? (c==0?39:36) : (c==2?245:247))+4.0*(1.0-x/(double)w-y/(double)h);
                    double color=baseTone+(dark?1:-1)*(rim*158+slope*(22+band*27+light*14));
                    pixels[p+c]=(byte)Math.Max(0,Math.Min(255,color));
                }
                pixels[p+3]=(byte)(248-42*slope);
            }
            var brush=new ImageBrush(BitmapSource.Create(w,h,192,192,PixelFormats.Bgra32,null,pixels,w*4));
            brush.Freeze();
            return brush;
        }
    }
}
