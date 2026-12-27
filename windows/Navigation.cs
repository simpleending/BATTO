using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using NativeUI;
using Box=System.Drawing.Rectangle;
using Display=System.Windows.Forms.Screen;

namespace Batto {
    sealed partial class Voice {
        sealed class Hints {
            internal Guided Query;
            internal List<Hit> All;
            internal int Offset, Selected=-1;
            internal Box Grid;
            internal Target Source;
            internal Stopwatch Age=Stopwatch.StartNew();
            internal Window View;
            internal long Checked;
            internal bool Checking;
            internal int Count { get {return Grid.IsEmpty ? Math.Min(9,All.Count-Offset) : 9;} }
        }
        Hints hints;
        readonly SoundGate interruption=new SoundGate();
        bool interruptible;
        string lockedApp="";
        int endpoint;
        readonly Stopwatch completionClock=new Stopwatch();
        string timing="Try a command first.";
        bool Allowed(IWindowScope owner,string q) {
            return lockedApp=="" || owner.App==lockedApp || q=="all apps again";
        }
        void ClearHints() {
            if(hints==null)return;
            for(int id=21;id<=29;id++)app.Unregister(id);
            if(hints.View!=null)hints.View.Close();
            hints.Source.Dispose();hints=null;
        }
        void CheckHints() {
            bool keepReadGrid=hints!=null && pending!=null && pending.ReadGrid==hints && CurrentApproval(pending);
            if(hints!=null && ((hints.Age.ElapsedMilliseconds>=10000 && !keepReadGrid) || !hints.Source.Valid || app.Down(27)))ClearHints();
            if(hints!=null && !Busy && !hints.Checking && hints.All!=null &&
                hints.Age.ElapsedMilliseconds-hints.Checked>450)ValidateHints(hints);
        }
        async void ValidateHints(Hints shown) {
            shown.Checking=true;
            bool same=await Task.Run(()=>{
                try {
                    for(int i=shown.Offset;i<shown.Offset+shown.Count;i++) {
                        var h=shown.All[i];
                        var r=h.Node.CurrentBoundingRectangle;
                        if(h.Node.CurrentIsOffscreen!=0 || h.Node.CurrentIsPassword!=0 ||
                            h.Box!=Box.FromLTRB(r.left,r.top,r.right,r.bottom) || (h.Node.CurrentName??"").Trim()!=h.Label)return false;
                    }
                    return shown.Source.Valid;
                }catch(Exception){return false;}
            });
            shown.Checking=false;shown.Checked=shown.Age.ElapsedMilliseconds;
            if(!same && hints==shown)ClearHints();
        }
        internal bool HintKey(int id,long chord) {
            if(id<21 || id>29)return false;
            CheckHints();
            int n=id-20;
            if(!Busy && hints!=null && n<=hints.Count && ((chord>>16)&65535)=='0'+n && (chord&0xbfff)==1)
                Start(0,false,(hints.Grid.IsEmpty ? "focus " : "grid ")+n);
            return true;
        }
        // A free Windows pane name can suggest a review. Only a complete
        // local command or a matching independent name may retain Auto.
        internal static bool GuideConfidence(Guided action,bool clear,bool final,bool paneMatched) {
            return clear && action!=null && (action.Verb!="pane" || final || paneMatched);
        }
        bool TryGuide(Target current,string input,bool keyboard,bool clear,bool final=true,bool paneMatched=false) {
            if(String.IsNullOrWhiteSpace(input))return false;
            var phrase=Catalog.Clean(input);
            if(PersonalAction(current,input,keyboard,clear))return true;
            var exact=app.Prefs.Catalog.Exact(phrase);
            if(exact!=null && !(exact.Kind==Kind.Focus && (!current.HasEditor || app.Prefs.PreviewTargets)) &&
                !(exact.Kind==Kind.SearchField && (!current.HasSearch || app.Prefs.PreviewTargets)))return false;
            // Inferred fields and amounts get a review. Existing exact controls keep
            // their current confirmation policy, including the half-page shortcut.
            if(exact==null) {
                var field=EnglishRequest.Field(input);
                if(field!=FieldRole.None) {
                    if(!final || !clear){End("Please repeat the field request.");return true;}
                    var choice=FieldReview(field,current.HasEditor,current.HasSearch);
                    if(choice==null) {
                        Mark(CommandTrace.Code.FieldMissingOrAmbiguous);
                        End(field==FieldRole.Search?"Use a window with one search box.":"Use a window with one message composer.");
                    } else OfferApproval(current,choice);
                    return true;
                }
                var motion=EnglishRequest.Scroll(EnglishRequest.Body(input));
                if(motion!=null) {
                    var pane=PaneRequest.Parse(Catalog.CommandText(phrase).TrimEnd('.','!'));
                    bool legacyHalf=pane!=null && pane.Name=="" && !pane.Endpoint && !pane.Back && !pane.WholePage;
                    if(!legacyHalf) {
                        if(!final || !clear){End("Please repeat the scroll request.");return true;}
                        ReviewMovement(current,motion);return true;
                    }
                }
            }
            var a=Guided.Parse(input);
            if(a==null)return false;
            clear=GuideConfidence(a,clear,final,paneMatched);
            a.ExactLocal=clear || keyboard;
            if(a.Browser!="" && (!current.IsBrowser || current.AppName!=a.Browser)) {
                End("Choose a tab in "+Catalog.BrowserLabel(a.Browser)+" first.");return true;
            }
            if(a.Verb=="clear") { ClearHints();End("Numbers cleared.");return true; }
            if(a.Verb=="timing") { End(timing);return true; }
            if(a.Verb=="help") {
                var text=current.IsBrowser ? "Show links · Find on page … · Next tab" :
                    current.HasEditor ? "Focus reply · Show numbers · Draft a reply saying …" :
                    "Show numbers · Show grid · Practice commands";
                End(text,true);return true;
            }
            if(a.Verb=="lock") {
                if(!clear || (current.IsLauncher && phrase!="all apps again")){End("Choose the app first.");return true;}
                lockedApp=phrase=="only this app" ? current.AppName : "";
                End(lockedApp=="" ? "App restriction removed." : "Only "+lockedApp+" · Say “all apps again”");return true;
            }
            if(a.Verb=="practice" || a.Verb=="preferences") {
                End("");app.Library(a.Verb=="practice" ? Kind.Practice : Kind.Profile);return true;
            }
            if(a.Verb=="again") {
                var repeat=RepeatScroll(current,lastScroll,direction,sinceScroll.ElapsedMilliseconds);
                if(repeat==null){Mark(CommandTrace.Code.PreviousScrollMismatch);Forget();End("Scroll once first.");}
                else Route(current,repeat,clear);
                return true;
            }
            var item=new Item(Kind.Control,a.Text,"Voice action",""){Guide=a};
            if(a.Preview || (keyboard && a.Verb!="read") || a.Verb=="monitor" || a.Verb=="more" || a.Verb=="point" || a.Verb=="match" || a.Verb=="open" ||
                (a.Verb=="describe" || a.Verb=="mark"))
                Execute(current,item,true);
            else Route(current,item,clear && a.Verb!="read" && a.Verb!="open" && (a.Verb!="browser" || SafeZoom(a.Text)) &&
                (a.Verb!="switch" || (!a.Reference && !app.Prefs.PreviewTargets)));
            return true;
        }

        // “Repeat that” is a continuation of the exact verified previous scroll,
        // not a new command for whichever pane happens to have focus now.
        internal static Item RepeatScroll(Target current,Target previous,int direction,long ageMs) {
            if(current==null || previous==null || (direction!=1 && direction!=-1) ||
                ageMs<0 || ageMs>10000 || !current.SameDocument(previous))return null;
            int step=previous.VerifiedScrollStep;
            if(Math.Sign(step)!=direction)return null;
            return new Item(Kind.Scroll,"Repeat scroll","",""){Step=step,ScrollSource=previous};
        }
        internal static bool SafeZoom(string text){return text=="zoom in" || text=="zoom out" || text=="reset zoom";}
        static Box Cell(Box area,int n) {
            int x=(n-1)%3,y=(n-1)/3;
            return Box.FromLTRB(area.Left+area.Width*x/3,area.Top+area.Height*y/3,
                area.Left+area.Width*(x+1)/3,area.Top+area.Height*(y+1)/3);
        }
        static bool SameList(List<Hit> a,List<Hit> b) {
            return a!=null && b!=null && a.Count==b.Count && a.Zip(b,(x,y)=>x.Same(y)).All(x=>x);
        }
        async Task Navigate(Target current,Guided a) {
            Phase(4200);
            interruptible=handsFree;
            try {
                if(a.Verb=="routine"){await Routine(current,a.Text);return;}
                var old=hints;
                if(a.Verb=="browser") {
                    var result=await Task.Run(()=>current.BrowserMove(a.Text));
                    if(current==turn)End(result);
                    return;
                }
                if(a.Verb=="pane") {
                    scrollAttempt=current;
                    var scrollPoint=System.Windows.Forms.Cursor.Position;
                    bool moved=await Task.Run(()=>current.MovePaneAtPointer(a.Text,lastScroll,scrollPoint));
                    if(current!=turn)return;
                    if(!moved){End(current.ScrollFailure ?? "Check the pane name or scroll position.");return;}
                    scrollAttempt=null;Forget();current.ReleaseGuard();lastScroll=current;turn=null;sinceScroll.Restart();
                    direction=current.VerifiedScrollDirection;
                    End("Scrolled · Say “scroll back”",true);return;
                }
                if(a.Verb=="monitor" || a.Verb=="grid" || a.Verb=="read" || a.Verb=="point" ||
                   (a.Reference && old!=null && !old.Grid.IsEmpty)) {
                    var screens=Display.AllScreens.OrderBy(x=>x.Bounds.Left).ThenBy(x=>x.Bounds.Top).ToArray();
                    Box area=Display.FromPoint(pointer).WorkingArea;
                    if(a.Verb=="monitor") {
                        if(a.Index<1 || a.Index>screens.Length){End("That display is unavailable.");return;}
                        area=screens[a.Index-1].WorkingArea;
                    } else if(a.Index>0 || a.Verb=="read" || a.Verb=="point") {
                        if(old==null || old.Grid.IsEmpty || !current.SameDocument(old.Source)) { End("Say “show grid” first.");return; }
                        area=old.Grid;
                        if(a.Verb=="read"){await ReadArea(current,area);return;}
                        if(a.Verb=="point") {
                            pointer=new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2);
                            ScreenCommand(current,"circle here");return;
                        }
                        if(area.Width<90 || area.Height<90){End("Say “point there” to mark this area.",true);return;}
                        area=Cell(area,a.Index);
                    }
                    PresentHints(current,new Hints{Grid=area,Query=a});return;
                }
                bool follow=a.Reference || a.Verb=="more" || a.Verb=="match";
                if(follow && (old==null || !current.SameDocument(old.Source) || !old.Grid.IsEmpty)) {
                    End("Say “show numbers” again.");return;
                }
                var query=follow ? old.Query : a;
                var hits=await Task.Run(()=>current.Locate(query));
                if(turn!=current)return;
                if(!follow && hits!=null && hits.Count==0 && a.Label!="" && a.Scope=="" && a.Index==0 && a.Role==0 &&
                    (a.Verb=="focus" || a.Verb=="show") && app.Prefs.CanMatch && Intent.Eligible(a.Text)) {
                    var suggestion=await Task.Run(()=>Intent.Suggest(a.Text,app.Prefs.Catalog,current,current.Cancellation));
                    if(turn!=current)return;
                    if(suggestion!=null && suggestion.Kind==Kind.Control) {
                        query=new Guided{Verb="show",Label=Catalog.Clean(suggestion.Hint)};
                        hits=await Task.Run(()=>current.Locate(query));
                        if(turn!=current)return;
                        a=query;
                    }
                }
                if(!current.Valid || hits==null || (follow && (old!=hints || !SameList(old.All,hits)))) {
                    ClearHints();End("The view changed. Show numbers again.");return;
                }
                if(hits.Count==0){End("No visible match. Try “show grid”.");return;}
                int offset=follow ? old.Offset : 0;
                var subset=hits.Select((h,i)=>i).ToList();
                if(follow && a.Scope!="") {
                    var narrow=new Guided{Scope=a.Scope,Role=query.Role,Label=query.Label,Verb=query.Verb};
                    var matches=await Task.Run(()=>current.Locate(narrow));
                    if(turn!=current)return;
                    subset=subset.Where(i=>matches!=null && matches.Any(m=>m.Same(hits[i]))).ToList();
                    if(subset.Count!=1){End("Name one row or use its number.");return;}
                }
                int index=a.Index>0 ? offset+a.Index-1 : follow && a.Scope=="" ? old.Selected : -1;
                if(a.Verb=="more"){offset=offset+9>=hits.Count ? 0 : offset+9;index=-1;}
                else if(a.Verb=="match" || a.Verb=="find") {
                    int prior=follow ? old.Selected : -1;
                    if(!follow && a.Text=="next heading" && old!=null && old.Query.Role==50020 && current.SameDocument(old.Source) && SameList(old.All,hits))prior=old.Selected;
                    index=(prior+(a.Text=="previous match" ? -1 : 1)+hits.Count)%hits.Count;
                    offset=index/9*9;
                } else if(a.Verb=="switch" && a.Label=="" && !a.Reference && a.Index==0) {
                    int selected=hits.FindIndex(h=>((IUIAutomationSelectionItemPattern)h.Node.GetCurrentPattern(10010)).CurrentIsSelected!=0);
                    if(selected<0 || hits.Count<2){End("No other visible tab.");return;}
                    index=a.Text=="last tab" ? hits.Count-1 : (selected+hits.Count+(a.Text=="next tab" ? 1 : -1))%hits.Count;
                } else if(subset.Count==1 && a.Index==0)index=subset[0];
                if(index>=hits.Count){End("That number is unavailable.");return;}
                if(a.Verb=="show" || a.Verb=="more" || a.Verb=="find" || a.Verb=="match" || index<0 ||
                    (a.Verb=="focus" && app.Prefs.PreviewTargets && !follow)) {
                    PresentHints(current,new Hints{Query=query,All=hits,Selected=index,Offset=offset});return;
                }
                Hit chosen=hits[index];
                if(a.Verb=="describe") {
                    string role=chosen.Role==50005 ? "Link" : chosen.Role==50004 ? "Text field" : chosen.Role==50000 ? "Button" :
                        chosen.Role==50019 ? "Tab" : "Control";
                    End(role+" · "+chosen.Label,true);return;
                }
                if(a.Verb=="mark") {
                    pointer=new System.Drawing.Point(chosen.Box.Left+chosen.Box.Width/2,chosen.Box.Top+chosen.Box.Height/2);
                    ScreenCommand(current,"circle here");return;
                }
                Func<bool> check=()=> {
                    try {
                        var now=current.Locate(query);
                        return now!=null && now.Count==hits.Count && chosen.Same(now[index]) && current.Valid;
                    }catch(Exception){return false;}
                };
                if(a.Verb=="open" && chosen.Role==50005) {
                    var link=await Task.Run(()=>check() ? current.Link(chosen) : null);
                    if(current!=turn)return;
                    if(link==null){End("Destination unavailable. Try “focus it”.",true);return;}
                    link.Guard=()=>{try{var now=check()?current.Link(chosen):null;return now!=null && now.Path==link.Path;}catch(Exception){return false;}};
                    OfferApproval(current,link);return;
                }
                bool tab=chosen.Role==50019 && (a.Verb=="switch" || a.Verb=="open" || a.Verb=="focus");
                if(tab && a.Verb=="open") {
                    var confirm=new Guided{Verb="switch",Role=50019,Reference=true,Index=index-offset+1,Text="Switch to "+chosen.Label};
                    if(!follow){End("Show tabs first.");return;}
                    if(a.ExactLocal && app.Prefs.Auto && !app.Prefs.PreviewTargets &&
                        await Task.Run(()=>check() && current.NativeSiblingTab(chosen))){
                        if(current!=turn)return;
                        bool saw=await Task.Run(()=>check() && current.NativeSiblingTab(chosen) && current.SwitchTab(chosen));
                        if(current==turn){ClearHints();End(saw ? "Tab selected." : "Tab changed or unavailable.");}
                        return;
                    }
                    OfferApproval(current,new Item(Kind.Control,confirm.Text,"Tab",""){Guide=confirm});return;
                }
                if(a.Verb=="open" && !tab){End("Only verified links and tabs can open.");return;}
                bool ok=await Task.Run(()=>check() && (tab ? current.SwitchTab(chosen) : current.FocusHit(chosen)));
                if(turn!=current)return;
                ClearHints();
                End(ok ? (tab ? "Tab selected." : "Control focused.") : "Target changed or unavailable.");
            } catch(Exception) { if(turn==current)End("View unavailable. Try “show grid”."); }
        }

        void PresentHints(Target current,Hints next) {
            if(!current.Valid){End("View changed.");return;}
            ClearHints();
            current.ReleaseGuard();turn=null;
            End(current.BrowserName+" · "+(!next.Grid.IsEmpty ? "Say “grid two” or “point there”" :
                next.Selected>=0 ? "Highlighted "+(next.Selected-next.Offset+1)+" · Say “focus it”" :
                "Say “focus two” or press Alt + 2"+(next.All.Count>9 ? " · More numbers" : "")),true);
            next.Source=current;hints=next;
            for(int i=1;i<=next.Count;i++)app.Register(20+i,0x4001,(uint)('0'+i));
            tick.Start();
            var w=next.View=new Window{Title="BATTO · Targets",WindowStyle=WindowStyle.None,AllowsTransparency=true,
                ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,
                Focusable=false,Topmost=true,IsHitTestVisible=false};
            var handle=new WindowInteropHelper(w).EnsureHandle();
            Win.SetWindowLong(handle,-20,Win.GetWindowLong(handle,-20)|0x08000000|0x80|0x20);
            var units=HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
            var bounds=System.Windows.Forms.SystemInformation.VirtualScreen;
            w.Left=bounds.Left*units.M11;w.Top=bounds.Top*units.M22;w.Width=bounds.Width*units.M11;w.Height=bounds.Height*units.M22;
            var canvas=new Canvas{ClipToBounds=true};w.Content=canvas;
            for(int i=0;i<next.Count;i++) {
                int k=next.Offset+i;
                var box=next.Grid.IsEmpty ? next.All[k].Box : Cell(next.Grid,i+1);
                double left=(box.Left-bounds.Left)*units.M11,top=(box.Top-bounds.Top)*units.M22;
                if(next.Selected==k || !next.Grid.IsEmpty) {
                    var ring=new Border{BorderBrush=hud.NoteText,BorderThickness=new Thickness(next.Selected==k ? 3 : 1),
                        Width=box.Width*units.M11,Height=box.Height*units.M22,CornerRadius=new CornerRadius(6)};
                    Canvas.SetLeft(ring,left);Canvas.SetTop(ring,top);canvas.Children.Add(ring);
                }
                var badge=new Border{Background=hud.NotePaper(),BorderBrush=hud.NoteEdge,BorderThickness=new Thickness(1),
                    CornerRadius=new CornerRadius(7),Padding=new Thickness(7,3,7,3),Child=new TextBlock{Text=(i+1).ToString(),
                    FontWeight=FontWeights.Bold,FontSize=15,Foreground=hud.NoteText}};
                Canvas.SetLeft(badge,Math.Max(0,left-10));Canvas.SetTop(badge,Math.Max(0,top-10));canvas.Children.Add(badge);
            }
            w.Show();
        }
    }
}
