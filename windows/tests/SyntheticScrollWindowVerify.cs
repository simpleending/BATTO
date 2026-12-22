using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using NativeUI;
using Page = Batto.Page;
using Batto;

internal static class SyntheticScrollWindowVerify {
    static int total;
    static void Assert(bool condition,string label){total++;if(!condition)throw new InvalidOperationException(label);}
    static ScrollViewer Pane(string id) {
        var content=new StackPanel();
        for(int i=0;i<65;i++){var row=new Button{Content="Fixture "+i,Height=28};AutomationProperties.SetAutomationId(row,id+"Row"+i);content.Children.Add(row);}
        var pane=new ScrollViewer{Height=144,Width=180,Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Visible};
        AutomationProperties.SetAutomationId(pane,id);return pane;
    }
    static IUIAutomationElement Find(IUIAutomationElement root,string id){return root.FindFirst(NativeUI.TreeScope.TreeScope_Descendants,Page.Client.CreatePropertyCondition(30011,id));}
    [STAThread] static int Main() {
        if(Win.GetForegroundWindow()!=IntPtr.Zero){Console.Error.WriteLine("An empty, private fixture desktop is required.");return 4;}
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var host=new StackPanel{Orientation=Orientation.Horizontal};ScrollViewer left=Pane("FixtureLeft"),right=Pane("FixtureRight");
        host.Children.Add(left);host.Children.Add(right);var window=new Window{Title="Synthetic BATTO scroll fixture",Width=450,Height=260,Content=host,ShowInTaskbar=false};
        window.ContentRendered+=async (sender,e)=>{
            try{
                var hwnd=new WindowInteropHelper(window).Handle;
                await Task.Delay(150);
                await Task.Run(()=>{
                    var u=Page.Client;var root=u.ElementFromHandle(hwnd);
                    var l=Find(root,"FixtureLeft");var r=Find(root,"FixtureRight");var lf=Find(root,"FixtureLeftRow0");var rf=Find(root,"FixtureRightRow0");
                    Assert(l!=null&&r!=null&&lf!=null&&rf!=null,"isolated real WPF UIA peers exist");
                    var pick=Page.ActiveScrollPane(root,1,lf);Assert(pick!=null&&u.CompareElements(pick,l)!=0,"left focused child selects only left pane");
                    pick=Page.ActiveScrollPane(root,1,rf);Assert(pick!=null&&u.CompareElements(pick,r)!=0,"right child selects only right pane");
                    Assert(Page.ActiveScrollPane(root,1,root)==null,"no focused choice among two scroll panes");
                    Assert(Page.ActiveScrollPane(root,-1,lf)==null,"cannot spill upward at the selected pane's top");
                    Assert(Page.ActiveScrollPane(root,1,null)==null,"missing focus cannot select a pane");
                    var sp=l.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                    var other=r.GetCurrentPattern(10004) as IUIAutomationScrollPattern;Assert(sp!=null&&other!=null,"both exposed real local scroll patterns");
                    double a=sp.CurrentVerticalScrollPercent,b=other.CurrentVerticalScrollPercent;
                    // Only target the just-verified WPF peer belonging to our private
                    // fixture. This is not a browser, account, or foreground desktop test.
                    sp.Scroll(ScrollAmount.ScrollAmount_NoAmount,ScrollAmount.ScrollAmount_LargeIncrement);
                    var clock=System.Diagnostics.Stopwatch.StartNew();while(clock.ElapsedMilliseconds<600&&sp.CurrentVerticalScrollPercent<=a)System.Threading.Thread.Sleep(10);
                    Assert(sp.CurrentVerticalScrollPercent>a&&other.CurrentVerticalScrollPercent==b,"only the pinned synthetic pane moved");
                });
                Console.WriteLine(total+" private WPF scroll checks passed");window.Close();app.Shutdown(0);
            }catch(Exception error){Console.Error.WriteLine(error.ToString());window.Close();app.Shutdown(1);}
        };return app.Run(window);
    }
}
