using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Batto {
    static class Backdrop {
        [StructLayout(LayoutKind.Sequential)]
        struct Margins { internal int Left, Right, Top, Bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left,int top,int right,int bottom,int width,int height);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr window,IntPtr region,bool redraw);

        internal static bool Effects {
            get {
                if (SystemParameters.HighContrast) return false;
                try {
                    return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1)!=0;
                } catch (Exception) { return false; }
            }
        }

        internal static void Attach(Window view,double inset,double radius) {
            if(!Effects) return;
            int build;
            try {
                string version=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","") as string;
                if(!Int32.TryParse(version,out build) || build<22621) return;
            } catch (Exception) { return; }

            // DWM composites acrylic on non-layered HWNDs. Preserve the original hit area
            // with a rounded window region, including when the user changes zoom.
            view.AllowsTransparency=false;
            view.SourceInitialized+=(s,e)=>{
                var hwnd=new WindowInteropHelper(view).Handle;
                var source=HwndSource.FromHwnd(hwnd);
                var margins=new Margins {Left=-1,Right=-1,Top=-1,Bottom=-1};
                int acrylic=3; // DWMSBT_TRANSIENTWINDOW
                if(DwmExtendFrameIntoClientArea(hwnd,ref margins)==0 &&
                   DwmSetWindowAttribute(hwnd,38,ref acrylic,sizeof(int))==0)
                    source.CompositionTarget.BackgroundColor=Colors.Transparent;
                else view.Background=SystemColors.WindowBrush;
                int lastW=0,lastH=0;
                Action clip=()=>{
                    Win.Rect bounds;
                    if (!Win.GetWindowRect(hwnd,out bounds)) return;
                    int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
                    if(width<=0 || height<=0 || (width==lastW && height==lastH))return;
                    double zoom=((FrameworkElement)view.Content).LayoutTransform.Value.M11;
                    double scale=zoom*source.CompositionTarget.TransformToDevice.M11;
                    int m=(int)Math.Round(inset*scale),d=(int)Math.Round(2*radius*scale);
                    if(width<=2*m || height<=2*m)return;
                    IntPtr region=CreateRoundRectRgn(m,m,width-m+1,height-m+1,d,d);
                    if(region==IntPtr.Zero)return;
                    if(SetWindowRgn(hwnd,region,true)==0) DeleteObject(region);
                    else { lastW=width; lastH=height; } // Windows owns a successfully applied region.
                };
                view.SizeChanged+=(sender,args)=>clip();
                view.Loaded+=(sender,args)=>clip();
                clip();
            };
        }
    }
}
