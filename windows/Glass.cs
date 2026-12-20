using System;
using System.Reflection;
using System.IO;
using System.IO.Compression;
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
        internal Brush NotePaper() {
            return SystemParameters.HighContrast ? (Brush)SystemColors.WindowBrush :
                Lens(darkBar==true,"Note");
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
            colors["PanelGlass"]=high ? (Brush)SystemColors.WindowBrush : Lens(dark,"Panel");
            colors["DialogGlass"]=high ? (Brush)SystemColors.WindowBrush : Lens(dark,"Dialog");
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
            glass.Background = high ? (Brush)SystemColors.WindowBrush : Lens(dark,"Pill");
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

        static ImageBrush Lens(bool dark,string surface) {
            string name=surface+(dark ? "Night" : "Day");
            using (var asset=typeof(Overlay).Assembly.GetManifestResourceStream(name))
            using (var reader=new BinaryReader(new DeflateStream(asset,CompressionMode.Decompress))) {
                int width=reader.ReadInt32(), height=reader.ReadInt32();
                if(width<=0 || height<=0 || width>1440 || height>1088) throw new InvalidDataException(name);
                var data=reader.ReadBytes(width*height*4);
                if(data.Length!=width*height*4) throw new EndOfStreamException(name);
                if(!Backdrop.Effects) for(int i=3;i<data.Length;i+=4) data[i]=255;
                var brush=new ImageBrush(BitmapSource.Create(width,height,192,192,PixelFormats.Bgra32,null,data,width*4));
                brush.Freeze();
                return brush;
            }
        }
    }
}
