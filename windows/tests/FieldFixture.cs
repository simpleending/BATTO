// Synthetic Win32 edit and generated bitmap on the private desktop only.
using System;
using System.Diagnostics;

using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Text;
using NativeUI;
using Batto;

sealed class FieldFixture : IWindowScope {

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowEx(int ex,string cls,string txt,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr data);
    [DllImport("user32.dll")]static extern IntPtr SetFocus(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr GetFocus();
    [DllImport("user32.dll")]static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,int w,int l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder b,int n);
    public bool Browser {get{return false;}}
    public bool Self {get{return false;}}
    public int Pid {get{return Process.GetCurrentProcess().Id;}}
    public IntPtr Hwnd {get;private set;}
    public bool Active {get{return Win.GetForegroundWindow()==IntPtr.Zero && Win.IsWindowVisible(Hwnd);}}
    public string App {get{return "test";}}
    public bool Focused(IUIAutomationElement a,IUIAutomationElement b){return false;}
    static string Text(IntPtr h){var b=new StringBuilder(100);GetWindowText(h,b,100);return b.ToString();}
    internal static async Task Run() {
        if(Win.GetForegroundWindow()!=IntPtr.Zero)throw new Exception("Private desktop required");
        using(var f=new Form()) {
            f.Show();
            await Task.Delay(120);
            await new FieldFixture().Test(f);
        }
    }
    async Task Test(Form f) {
        Hwnd=f.Handle;
        if(!Active)throw new Exception("Not a private desktop");
        using(var b=new Bitmap(600,100,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(b)){g.Clear(Color.White);g.DrawString("Sample text",new Font("Arial",36),Brushes.Black,10,10);}
            var view=b.LockBits(new Rectangle(0,0,600,100),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            var pixels=new byte[600*100*4];
            Marshal.Copy(view.Scan0,pixels,0,pixels.Length);b.UnlockBits(view);
            string recognized=await Task.Run(()=>Voice.LocalText(pixels,600,100));
            if(recognized!="Sample text")throw new Exception("Check the Windows English OCR language pack.");
            Console.WriteLine("PASS Windows OCR on generated pixels");
            if(Array.Exists(pixels,x=>x!=0))throw new Exception("Buffer not cleared");
        }
        var edit=CreateWindowEx(0,"EDIT","hello",0x50000000,10,10,260,35,Hwnd,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        var password=CreateWindowEx(0,"EDIT","",0x50000020,10,70,260,35,Hwnd,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(edit==IntPtr.Zero || password==IntPtr.Zero)throw new Exception("Owned edit fixture missing");
        using(var t=new Target(this)) {
            SetFocus(password);
            if(await Task.Run(()=>ReviewField.Bind(t))!=null)throw new Exception("Password available");
            SetFocus(edit);SendMessage(edit,0xb1,5,5);await Task.Delay(100);
            Console.WriteLine("Own field focus="+(GetFocus()==edit)+" active="+(GetActiveWindow()==Hwnd)+" style="+Win.GetWindowLong(edit,-16).ToString("x")+" sel="+SendMessage(edit,0xb0,0,0));
            await Task.Run(()=>{var node=Page.Client.ElementFromHandle(edit);Console.WriteLine("UIA provider focus="+node.CurrentHasKeyboardFocus+" offscreen="+node.CurrentIsOffscreen+" enabled="+node.CurrentIsEnabled+" password="+node.CurrentIsPassword);});
            var before=await Task.Run(()=>ReviewField.Bind(t));
            if(before==null)throw new Exception("No verified plain field on this desktop");
            SetFocus(password);
            if(await Task.Run(()=>before.Replace("no")))throw new Exception("Wrong focus");
            SetFocus(edit);SendMessage(edit,0xb1,1,1);
            if(await Task.Run(()=>before.Replace("no")))throw new Exception("Wrong selection");
            SendMessage(edit,0xb1,5,5);
            if(!await Task.Run(()=>before.Replace(" world")) || Text(edit)!="hello world")throw new Exception("Insertion unavailable");
            if(await Task.Run(()=>before.Replace(" again")))throw new Exception("Duplicate action");
            SendMessage(edit,0x304,0,0);
            if(Text(edit)!="hello")throw new Exception("Undo failed");
            Console.WriteLine("PASS original Win32 Edit, undo, password and selection change, single use");
        }
    }
}
