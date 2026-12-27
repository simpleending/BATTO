using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace Batto {
    sealed partial class Voice {
        readonly WindowScale pillSize, launcherSize;
        Window annotation;
        bool markEscape;
        Target annotated;
        System.Drawing.Point pointer;
        const string WritePrefix="write on screen ";
        internal static readonly Dictionary<string,int> Sizes=SizePhrases();
        internal static readonly string[] Marks={"circle here","underline here","point here","clear annotations","clear screen notes"};

        static Dictionary<string,int> SizePhrases() {
            var phrases=new Dictionary<string,int>();
            foreach (var name in new[]{"pill","voice bar","launcher","interface","ui"}) {
                int kind=name=="pill" || name=="voice bar" ? 1 : 2;
                string key=name;
                foreach(var article in new[]{"","the "}) {
                    phrases.Add("make "+article+key+" bigger",kind);
                    phrases.Add("make "+article+key+" smaller",-kind);
                }
                phrases.Add("reset "+key+" size",kind*10);
            }
            return phrases;
        }

        internal void ZoomLauncher(int direction) { launcherSize.Step(direction); }

        void ClearMark() {
            if (markEscape) { app.Unregister(10); markEscape=false; }
            if (annotation!=null) { annotation.Close(); annotation=null; }
            if (annotated!=null) { annotated.Dispose(); annotated=null; }
        }

        bool ScreenCommand(Target current, string phrase, string spoken=null) {
            int change;
            if (Sizes.TryGetValue(phrase,out change)) {
                bool pill=Math.Abs(change)==1 || Math.Abs(change)==10;
                var surface=pill ? pillSize : launcherSize;
                if (surface==null) return false;
                int scale=surface.Step(Math.Abs(change)>=10 ? 0 : Math.Sign(change));
                End((pill ? "Voice bar " : "Launcher ")+scale+"%");
                return true;
            }
            string text=null;
            if (spoken!=null && spoken.StartsWith(WritePrefix,StringComparison.OrdinalIgnoreCase)) {
                if(!app.Prefs.ScreenWriting){End("To show notes, enable Screen writing in Settings > Voice.");return true;}
                text=spoken.Substring(WritePrefix.Length).Trim();
                if (text.Length==0 || text.Length>160) { End("Use a note of 1–160 characters."); return true; }
            } else if (Array.IndexOf(Marks,phrase)<0) return false;
            if (text==null && phrase.StartsWith("clear ")) {
                ClearMark(); End("Annotations cleared."); return true;
            }
            if (!current.Valid) { End(""); return true; }
            ClearMark();
            // Transfer the existing window and tab watcher, never choose a new target.
            turn=null;
            End("Screen mark · Esc to clear");
            if (!current.Valid) { current.Dispose(); return true; }
            annotated=current;
            if (!handsFree) markEscape=app.Register(10,0x4000,27);
            annotation=DrawMark(pointer,phrase,text);
            tick.Start();
            return true;
        }

        Window DrawMark(System.Drawing.Point point,string phrase,string text) {
            var window=new Window {
                Title="BATTO · Annotation", WindowStyle=WindowStyle.None, AllowsTransparency=true,
                ResizeMode=ResizeMode.NoResize, Background=Brushes.Transparent, ShowActivated=false,
                ShowInTaskbar=false, Focusable=false, Topmost=true, IsHitTestVisible=false
            };
            var hwnd=new WindowInteropHelper(window).EnsureHandle();
            Win.SetWindowLong(hwnd,-20,Win.GetWindowLong(hwnd,-20) | 0x08000000 | 0x80 | 0x20);
            var units=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformFromDevice;
            var screen=Forms.Screen.FromPoint(point).WorkingArea;
            var area=new Rect(units.Transform(new Point(screen.Left,screen.Top)),
                              units.Transform(new Point(screen.Right,screen.Bottom)));
            var anchor=units.Transform(new Point(point.X,point.Y));
            double x=anchor.X, y=anchor.Y;
            if (text!=null) {
                var note=new Border {
                    CornerRadius=new CornerRadius(12),
                    BorderBrush=hud.NoteEdge, BorderThickness=new Thickness(1), Padding=new Thickness(16,10,16,11),
                    MaxWidth=Math.Min(390,area.Width), Child=new TextBlock { Text=text, TextWrapping=TextWrapping.Wrap,
                    Foreground=hud.NoteText,FontFamily=new FontFamily("Segoe UI"),FontSize=19,FontWeight=FontWeights.Medium }
                };
                note.Measure(new Size(area.Width,area.Height));
                window.Width=Math.Ceiling(note.DesiredSize.Width); window.Height=Math.Ceiling(note.DesiredSize.Height);
                note.Background=hud.NotePaper();
                window.Content=note; x+=12; y+=16;
            } else {
                var ink=new SolidColorBrush(Color.FromRgb(221,68,26));
                window.Width=154; window.Height=84; x-=77; y-=42;
                string path="M 149,42 A 72,36 0 1 1 5,42 A 72,36 0 1 1 149,42";
                if (phrase=="underline here") path="M 6,54 Q 65,49 148,53";
                if (phrase=="point here") { path="M 12,74 L 121,11 M 90,9 L 121,11 108,40"; x-=44; y+=31; }
                var drawing=new Canvas();
                var line=Geometry.Parse(path);
                foreach(int width in new[]{8,4}) drawing.Children.Add(new Path {
                    Data=line,Stroke=width==8 ? Brushes.White : (Brush)ink,StrokeThickness=width,
                    StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
                });
                window.Content=drawing;
            }
            window.Left=Math.Max(area.Left,Math.Min(x,area.Right-window.Width));
            window.Top=Math.Max(area.Top,Math.Min(y,area.Bottom-window.Height));
            window.Show();
            return window;
        }
    }
}
