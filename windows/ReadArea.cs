using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using NativeUI;

namespace Batto {
    sealed partial class Target {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        internal byte[] ReadPixels(Rectangle area) {
            Win.Rect rect;
            if(area.Width<15 || area.Height<15 || area.Width>900 || area.Height>650 || !Recheck() ||
               !Win.GetWindowRect(owner.Hwnd,out rect) || !rect.Bounds.Contains(area))return null;
            var u=Page.Client;
            var secrets=u.ElementFromHandle(owner.Hwnd).FindAll(TreeScope.TreeScope_Descendants,u.CreatePropertyCondition(30019,true));
            if(secrets.Length!=0)return null;
            for(int x=area.Left;x<area.Right;x+=12)for(int y=area.Top;y<area.Bottom;y+=12)
                if(Win.GetAncestor(WindowFromPoint(new Point(x,y)),2)!=owner.Hwnd)return null;
            if(!Valid)return null;
            using(var bitmap=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppArgb)) {
                using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(area.Location,Point.Empty,area.Size);
                if(!Valid)return null;
                var data=bitmap.LockBits(new Rectangle(Point.Empty,area.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try {
                    var pixels=new byte[area.Width*area.Height*4];
                    Marshal.Copy(data.Scan0,pixels,0,pixels.Length);return pixels;
                }finally{bitmap.UnlockBits(data);}
            }
        }
    }
    sealed partial class Voice {
        internal static async Task<string> LocalText(byte[] pixels,int width,int height) {
            try {
                var engine=OcrEngine.TryCreateFromUserProfileLanguages();
                if(engine==null || width>OcrEngine.MaxImageDimension || height>OcrEngine.MaxImageDimension)return "";
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(),BitmapPixelFormat.Bgra8,width,height,BitmapAlphaMode.Ignore)) {
                    return (await engine.RecognizeAsync(bitmap)).Text;
                }
            }finally{Array.Clear(pixels,0,pixels.Length);}
        }
        async Task ReadArea(Target current,Rectangle area) {
            ClearHints();
            await Task.Delay(70);
            if(turn!=current)return;
            var pixels=await Task.Run(()=>current.ReadPixels(area));
            string text=pixels==null ? "" : await Task.Run(()=>LocalText(pixels,area.Width,area.Height));
            if(turn!=current)return;
            if(!current.Valid || String.IsNullOrWhiteSpace(text)) {End("Choose a smaller visible area with text.");return;}
            End("");app.Library(Kind.Draft,text.Substring(0,Math.Min(4096,text.Length)));
        }
    }
}
