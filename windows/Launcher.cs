using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Batto {
    sealed partial class Launcher {
        readonly Window view = Overlay.Load("Launcher");
        readonly IntPtr handle;
        readonly TextBox query;
        readonly ListBox rows;
        readonly MemoryClips history = new MemoryClips();
        readonly WindowMoves moves = new WindowMoves();
        readonly Forms.NotifyIcon tray;
        readonly Voice voice;
        internal readonly Preferences Prefs;
        Owner previous;
        bool asking;
        Target browserTurn;
        int opening;
        int presentationGeneration;
        readonly DispatcherTimer expiryMenu = new DispatcherTimer { Interval = TimeSpan.FromSeconds(18) };
        string active, category = "All";
        readonly string[] filters = { "All", "Apps", "Websites", "Actions" };
        readonly string[] panels = { "Voice", "Alias", "Privacy", "Shortcuts", "Updates" };
        void Accent(string id, bool selected) {
            var b = Get<Button>(id);
            if (selected) b.SetResourceReference(Control.BackgroundProperty,"Selected");
            else b.Background=Brushes.Transparent;
            b.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            b.SetResourceReference(Control.ForegroundProperty,selected ? "Ink" : "Grey");
        }
        void Category(string value) {
            category = value;
            foreach (string id in filters) Accent(id, id == value);
            Refresh();
            query.Focus();
        }
        void Panel(string value) {
            ResetVoiceSetup();
            CancelRecording();
            foreach (string id in panels) {
                Accent(id + "Tab", id == value);
                Visible(id + "Panel", id == value);
            }
            VoiceOptions();
            Visible("Save", value != "Alias" && value != "Updates");
            Visible("SaveHint", value != "Updates");
        }
        const string SaveError = "Couldn’t save. Your previous settings are intact.";

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [STAThread] static int Main(string[] args) {
            SetCurrentProcessExplicitAppUserModelID("BATTO.Windows.Launcher");
            bool skip=args.Length==1 && args[0]=="--no-update";
            if(!skip && !BrowserPipe.Configure(args)) return 2;
            // Managed workspace launches must keep their original process and pipe.
            bool standalone=args.Length==0;
            var updates=StartupUpdates.Local();
            if(standalone && ForwardToUpdate(updates))return 0;
            bool first;
            using (var instance = new Mutex(true, @"Local\Batto.Windows.Launcher.1", out first)) {
                if (!first) { MessageBox.Show("BATTO is running. Use your launcher shortcut or the tray icon.", "BATTO"); return 0; }
                try {
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var launcher = new Launcher();
                    app.MainWindow = launcher.view;
                    launcher.WireUpdates(updates,standalone);
                    return app.Run(launcher.view);
                } catch (Exception ex) {
                    MessageBox.Show("BATTO couldn’t start. " + ex.GetBaseException().Message, "BATTO");
                    return 1;
                }
            }
        }

        T Get<T>(string name) where T : FrameworkElement { return (T)view.FindName(name); }
        bool Ask(string title, string detail, string action) {
            if (asking) return false;
            asking = true;
            try {
                var dialog = new Window {
                    Owner = view, Icon = view.Icon, Title = title, ShowInTaskbar = false,
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                    Width = 410, SizeToContent = SizeToContent.Height,
                    Background = Brushes.Transparent, AllowsTransparency = true,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    FontFamily = view.FontFamily, FontSize = 14
                };
                dialog.Resources.MergedDictionaries.Add(view.Resources);
                dialog.Foreground=view.Foreground;
                var panel = new StackPanel();
                var heading = new DockPanel();
                var crest = new Image { Source = view.Icon, Width = 28, Height = 28, Margin = new Thickness(0,0,10,0) };
                RenderOptions.SetBitmapScalingMode(crest, BitmapScalingMode.HighQuality);
                heading.Children.Add(crest);
                heading.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                panel.Children.Add(heading);
                panel.Children.Add(new TextBlock { Text = detail, Style = (Style)view.FindResource("Small"), Margin = new Thickness(0,10,0,24) });
                var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true, Style = (Style)view.FindResource(typeof(Button)), Margin = new Thickness(0,0,10,0) };
                var accept = new Button { Content = action, Style = (Style)view.FindResource("Primary"), Foreground=Brushes.White, Background = (Brush)view.FindResource("Seal") };
                accept.Click += (s, e) => dialog.DialogResult = true;
                actions.Children.Add(cancel); actions.Children.Add(accept); panel.Children.Add(actions);
                dialog.Content = new Border {
                    CornerRadius = new CornerRadius(16), Background = (Brush)view.FindResource("DialogGlass"), Padding = new Thickness(23),
                    BorderThickness = new Thickness(1), BorderBrush = (Brush)view.FindResource("Line"), Child = panel
                };
                dialog.ContentRendered += (s, e) => cancel.Focus();
                return dialog.ShowDialog() == true;
            } finally { asking = false; }
        }
        void Click(string name, Action handler) { Get<Button>(name).Click += (s, e) => handler(); }
        void Visible(string name, bool show) { Get<FrameworkElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
        public void Status(string text) { Text("Status", text); }

        Launcher() : this(Preferences.Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BATTO", "desktop.v1"))) {}
        Launcher(Preferences prefs) : this(prefs,null) {}
        Launcher(Preferences prefs, IVoiceHost host) {
            Prefs = prefs;
            handle = new WindowInteropHelper(view).EnsureHandle();
            HwndSource.FromHwnd(handle).AddHook(Hotkey);
            query = Get<TextBox>("Query");
            rows = Get<ListBox>("Results");
            SessionEvents = Win.WTSRegisterSessionNotification(handle, 0);
            voice = new Voice(host ?? this,view,moves);
            voice.hud.OpenPanel=origin=>{
                bool opening=!view.IsVisible;
                if(opening)view.Opacity=0;
                try {
                    ShowResults("",true);
                    if(!view.IsVisible || view.WindowState==WindowState.Minimized)return;
                    if(voice.ListeningNow)voice.hud.Dock(view);
                    if(opening)Morph(true,origin);
                } finally {view.Opacity=1;}
            };
            view.IsVisibleChanged+=(s,e)=>{if(!view.IsVisible)voice.hud.Undock();};
            shortcuts = new KeyRegistry(k => Win.RegisterHotKey(handle, k.Id, (uint)(0x4000 | k.Mod), (uint)k.Code),
                id => Win.UnregisterHotKey(handle,id));
            string startupError;
            shortcuts.Apply(Prefs,false,out startupError);
            using (var icon = typeof(Launcher).Assembly.GetManifestResourceStream("BattoIcon"))
                tray = new Forms.NotifyIcon { Text = "BATTO",
                    Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize) };
            var menu = tray.ContextMenu = new Forms.ContextMenu();
            menu.MenuItems.Add("Open BATTO", (s, e) => ShowResults(""));
            menu.MenuItems.Add("Settings", (s, e) => Settings());
            menu.MenuItems.Add("Start listening", (s, e) => ToggleListening());
            menu.MenuItems.Add("Stop", (s, e) => voice.Stop());
            menu.MenuItems.Add("Quit", (s, e) => view.Close());
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowResults(""); };
            voice.ListeningChanged=()=>{if(cancelMorph!=null)cancelMorph(); UpdateHints();};
            ConnectShortcuts();
            UpdateHints();
            tray.Visible = true;
            expiryMenu.Tick += (s, e) => ForgetMenu();
            view.Closing += (s, e) => {
                ResetVoiceSetup();
                ForgetMenu();
                voice.Stop();
                if (BrowserPipe.Connected && !Ask("Close the BATTO browser?",
                    "Quitting closes the temporary tabs too. Save any work you want to keep first.", "Close tabs")) {
                    e.Cancel = true;
                    return;
                }
                if (!DiscardChanges()) { e.Cancel = true; return; }
                voice.Trace.Stop();voice.Trace.Clear();
                speechSetupClosed=true; ++speechSetupGeneration;voice.Offline.Dispose();
                Intent.KeepReady(false);
                Win.WTSUnRegisterSessionNotification(handle);
                shortcuts.Close();
                var icon = tray.Icon;
                tray.Dispose();
                icon.Dispose();
            };
            view.Deactivated += (s, e) => { CancelMicCheck(); ForgetMenu(); voice.hud.Undock(); };
            view.ContentRendered += (s, e) => {
                query.Focus();
                // Prepare native query definitions without enumerating any window.
                Task.Run((Action)Page.Prepare);
            };
            Get<Grid>("TitleBar").MouseLeftButtonDown += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) view.DragMove(); };
            view.PreviewKeyDown += Keys;
            Click("Hide", Hide);
            Click("CollapsePill",()=>{
                if(cancelMorph!=null || !DiscardChanges())return;
                voice.PaletteChanged();
                if(voice.ListeningNow)voice.hud.Dock(view);
                voice.hud.Position();
                Morph(false);
            });
            view.StateChanged+=(s,e)=>{if(view.WindowState==WindowState.Minimized)Hide();};
            Click("Quit", view.Close);
            Click("Options", () => { if (active == "Settings") ShowResults(""); else Settings(); });
            Click("Back", () => ShowResults(""));
            Click("Alias", EditAlias);
            Click("Save", () => SaveSettings(false));
            Click("StartListening", () => SaveSettings(true));
            foreach (var id in new[] { "HoldMode", "WakeMode", "AlwaysMode" })
                Get<RadioButton>(id).Checked += (s, e) => VoiceOptions();
            Get<CheckBox>("EnableVoice").Checked += (s, e) => VoiceOptions();
            Get<CheckBox>("EnableVoice").Unchecked += (s, e) => VoiceOptions();
            Click("SaveAlias", SaveAlias);
            Click("Clear", () => { history.Clear(); Status("BATTO copy history cleared."); });
            Get<ListBox>("AliasItem").SelectionChanged += (s, e) => {
                var item = Get<ListBox>("AliasItem").SelectedItem as Item;
                Get<TextBox>("AliasValue").Text = item == null ? "" : item.Alias;
            };
            var talk = Get<Button>("Talk");
            talk.PreviewMouseLeftButtonDown += (s, e) => {
                if (Prefs.Voice && Prefs.Mode==ListenMode.Hold) { e.Handled = true; voice.Start(1, false); }
            };
            Click("Talk", () => {
                if (!Prefs.Voice) Settings();
                else if(Prefs.Mode!=ListenMode.Hold) ToggleListening();
                else Status("Hold " + Prefs.Keys[2] + " to speak.");
            });
            query.TextChanged += (s, e) => { ++presentationGeneration;Refresh(); };
            rows.SelectionChanged += (s, e) => { ++presentationGeneration;Get<Button>("Alias").IsEnabled = Selected != null && Prefs.Catalog.Items.Contains(Selected); };
            rows.MouseDoubleClick += (s, e) => {
                if (ItemsControl.ContainerFromElement(rows, e.OriginalSource as DependencyObject) is ListBoxItem) Run();
            };
            foreach (string id in filters) Click(id, () => Category(id));
            foreach (string id in panels) Click(id + "Tab", () => Panel(id));
            Category("All");
            ConnectLibrary();
            ConnectVoiceSetup();
            Click("DownloadWritingSpeech",DownloadWritingSpeech);
            Click("CheckWritingSpeech",CheckWriting);
            Get<CheckBox>("ScreenWriting").Click+=(s,e)=>ShowWritingStatus();
            Get<CheckBox>("EnableVoice").Click+=(s,e)=>ShowWritingStatus();
            if (BrowserPipe.Connected) Text("VoiceTitle", "Private browser   ·   Try “scroll down”");
            Switch("Home");
            Refresh();
            Status(ShortcutStatus());
        }

        ListenMode SelectedMode {
            get { return Get<RadioButton>("WakeMode").IsChecked == true ? ListenMode.Wake :
                Get<RadioButton>("AlwaysMode").IsChecked == true ? ListenMode.Always : ListenMode.Hold; }
        }
        void VoiceOptions() {
            bool wake = SelectedMode == ListenMode.Wake;
            bool ambient = SelectedMode != ListenMode.Hold;
            bool panel = Get<FrameworkElement>("VoicePanel").Visibility == Visibility.Visible;
            Visible("WakeRow", wake);
            Visible("StartListening", ambient && panel);
            Get<Button>("Save").Style = ambient && panel ? (Style)view.FindResource(typeof(Button)) : (Style)view.FindResource("Primary");
            Get<Button>("StartListening").IsEnabled = Get<CheckBox>("EnableVoice").IsChecked == true;
            Text("SaveHint", ambient && panel ? "Local only" : "Saved only on this PC");
            UpdateKeyButtons();
            Text("ListenHint", !ambient ? "Hold your shortcut and speak. Release to finish. The mic stays off between holds." :
                (wake ? "Say your phrase with a command, or wait for Ready. " :
                "Keeps listening in the tray. Nearby voices can trigger actions. ") +
                "Click the stop square or press Esc to stop listening.");
            Text("AutoHint","Clear requests to open an app or a new tab run directly. Closing a tab or an unclear request still asks.");
            RefreshVoiceSetup();
        }

        void ToggleListening() {
            CancelMicCheck();
            if (voice.Active) { voice.Stop("Listening stopped."); return; }
            if (!Prefs.Voice || Prefs.Mode == ListenMode.Hold) { Settings(); return; }
            if (view.IsVisible) { Hide(); if (view.IsVisible) return; }
            voice.Listen();
        }

        void ForgetMenu() {
            ++presentationGeneration;opening++;
            expiryMenu.Stop();
            previous = null;
            if (browserTurn != null) browserTurn.Dispose();
            browserTurn = null;
        }

        // A browser command typed after Ctrl+Space must use the tab from before
        // the palette opened. Only our own foreground transition is expected.
        async void OpenHere() {
            ForgetMenu();
            voice.PaletteChanged();
            var original = Owner.Current();
            Target bound = null;
            if (original != null && !original.Self) {
                int generation = opening;
                // Opening our own palette deliberately blurs the page. Capture
                // Windows tab identities for this path before changing focus.
                bound = new Target(original, true);
                var capture = Task.Run(new Func<bool>(bound.Pin));
                await Task.WhenAny(capture, Task.Delay(320));
                if (opening != generation || !original.Active) { bound.Dispose(); return; }
                if (!capture.IsCompleted || !capture.Result || !bound.Valid) {
                    bound.Dispose();
                    bound = null;
                } else bound.AllowPalette(handle);
            }
            ShowResults("");
            previous = original;
            browserTurn = bound;
            expiryMenu.Start();
        }

        public Target TakeBrowser() {
            if (!view.IsActive || active != "Home" || browserTurn == null) return null;
            var saved = browserTurn;
            browserTurn = null;
            Hide();
            saved.Resume();
            return saved;
        }

        IntPtr Hotkey(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) {
            if (msg==0x02B1 || (msg==0x0218 && w.ToInt32()==4)) {
                ResetVoiceSetup(); voice.Stop();
            }
            if (msg != 0x312 || asking) return IntPtr.Zero;
            handled = true;
            int token = w.ToInt32();
            if (token == 10) { voice.Stop(); return IntPtr.Zero; }
            if (voice.ConfirmHotkey(token,l.ToInt64())) return IntPtr.Zero;
            if (voice.HintKey(token,l.ToInt64())) return IntPtr.Zero;
            int action = shortcuts.Resolve(token,l.ToInt64());
            if (action!=0) CancelMicCheck();
            if (recording != 0) {
                if (action != 0) Choose(Prefs.Keys[action]);
                return IntPtr.Zero;
            }
            switch (action) {
                case 1:
                    if (view.IsActive) Hide();
                    else OpenHere();
                    break;
                case 2: voice.Start(Prefs.Keys[2].Code, false); break;
                case 3: voice.Start(Prefs.Keys[3].Code, true); break;
                case 4: voice.Start(0, false, "focus composer"); break;
                case 5: voice.Start(0, false, "focus search"); break;
                case 6: voice.Start(0, false, "scroll up"); break;
                case 7: voice.Start(0, false, "scroll down"); break;
                case 8: ToggleListening(); break;
            }
            return IntPtr.Zero;
        }

        void Switch(string panel) {
            ++presentationGeneration;ResetVoiceSetup();
            CancelRecording();
            active = panel;
            foreach (var name in new[] { "Home", "Settings", "Library" }) Visible(name, name == panel);
            Visible("Back", panel != "Home"); Visible("Keys", panel == "Home");
            Status(ShortcutStatus());
        }
        void Present() {
            if(cancelMorph!=null)cancelMorph();
            if(view.WindowState==WindowState.Minimized) view.WindowState=WindowState.Normal;
            if (!view.IsVisible) view.Show();
            view.Activate();
        }
        void Hide() {
            if(cancelMorph!=null)cancelMorph();
            ResetVoiceSetup();
            CancelRecording();
            voice.PaletteChanged(); ForgetMenu();
            if (!DiscardChanges()) return;
            view.Hide(); query.Clear(); ClearEditor();
        }
        public void ShowResults(string input, bool spoken = false, bool sites = false) {
            voice.PaletteChanged();
            if(spoken) ForgetMenu();
            if (!DiscardChanges()) return;
            ClearEditor();
            Switch("Home");
            Present();
            Category(sites ? "Websites" : "All");
            query.Text = input.Length > 128 ? "" : input;
            Refresh();
            query.Focus();
            query.SelectAll();
            if (spoken) {
                rows.SelectedIndex = -1;
                if(input=="" && voice.ListeningNow) Status(sites ? "Say a site, a subreddit, or paste a link." : "Say an app or website name, or type to search.");
                else Status(rows.Items.Count == 0 ? "Try a shorter name or type a new command." : "Choose with ↓, then press Enter.");
            }
        }

        Item Selected { get { return rows.SelectedItem as Item; } }
        void Refresh() {
            var result = Prefs.Catalog.Search(query.Text);
            if(category=="All" || category=="Actions") {
                var typed=Catalog.Clean(query.Text);
                foreach(string example in new[]{"Practice commands","What can I say here","Show numbers","Show grid","Show reply boxes",
                    "Show tabs","Go back","Go forward","Next tab","Previous tab","Scroll to top","Scroll to bottom","Scroll back",
                    "Find on page","Next match","Show timings","Voice preferences","Only this app","All apps again"}) {
                    if(typed=="" || (example.IndexOf(typed,StringComparison.OrdinalIgnoreCase)>=0 && !example.Equals(typed,StringComparison.OrdinalIgnoreCase)))
                        result.Add(new Item(Kind.Control,example,"Voice action · Enter","\uE721"));
                }
            }
            if((category=="All" || category=="Actions") && (Guided.Parse(query.Text)!=null || Voice.PersonalRequest(query.Text) ||
                EnglishRequest.Field(query.Text)!=FieldRole.None || EnglishRequest.Scroll(EnglishRequest.Body(query.Text))!=null) &&
                Prefs.Catalog.Exact(query.Text)==null)
                result.Insert(0,new Item(Kind.Control,query.Text,"Voice action · Enter","\uE721"));
            if (category == "Apps") result.RemoveAll(x => x.Kind != Kind.App);
            if (category == "Websites") result.RemoveAll(x => x.Kind != Kind.Website && x.Kind != Kind.Address);
            if (category == "Actions") result.RemoveAll(x => x.Launchable && x.Kind!=Kind.NewTab);
            rows.ItemsSource = result;
            rows.SelectedIndex = result.Count > 0 && !Prefs.Catalog.NeedsClarification(query.Text,result[0]) ? 0 : -1;
            if (Selected != null) rows.ScrollIntoView(Selected);
            Text("Section", String.IsNullOrWhiteSpace(query.Text) ? "" : result.Count + " found");
            Visible("NoResults", result.Count == 0);
            Text("NoResults",Catalog.WebRequest(Catalog.Clean(query.Text)) ? "Check the address, try r/python, or say “search the web for…”." :
                CanSuggest(query.Text) ?
                "Press Enter to find a control or app with the local model." : "No matches. Try a shorter name or a calculation like 24 × 3.");
            Visible("Placeholder", query.Text.Length == 0);
        }

        void Keys(object sender, KeyEventArgs e) {
            if (recording != 0) { RecordPress(e); return; }
            var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            if (ctrl && (e.Key==Key.OemPlus || e.Key==Key.Add || e.Key==Key.OemMinus || e.Key==Key.Subtract || e.Key==Key.D0)) {
                e.Handled=true;
                voice.ZoomLauncher(e.Key==Key.D0 ? 0 : e.Key==Key.OemMinus || e.Key==Key.Subtract ? -1 : 1);
                return;
            }
            if (e.Key == Key.Escape) {
                e.Handled = true;
                if (CancelMicCheck()) return;
                if (voice.Active) voice.Stop();
                else if (active != "Home") ShowResults("");
                else if (query.Text != "") { query.Clear(); query.Focus(); Status(ShortcutStatus()); }
                else Hide();
            } else if (voice.Busy) return;
            else if (ctrl && e.Key == Key.OemComma) { e.Handled = true; Settings(); }
            else if (active == "Library" && ctrl && e.Key == Key.S) { e.Handled = true; SaveText(); }
            else if (active == "Home") {
                if (ctrl && e.Key == Key.Tab) {
                    Category(filters[(Array.IndexOf(filters, category) + 1) % filters.Length]); e.Handled = true;
                }
                else if (ctrl && e.Key == Key.K) { EditAlias(); e.Handled = true; }
                else if (query.IsKeyboardFocused || rows.IsKeyboardFocusWithin) {
                    if (e.Key == Key.Enter) { e.Handled = true; if (!e.IsRepeat) Run(); }
                    else if (e.Key == Key.Down || e.Key == Key.Up) {
                        e.Handled = true;
                        int n = rows.Items.Count;
                        if (n == 0) return;
                        int current = rows.SelectedIndex;
                        rows.SelectedIndex = e.Key == Key.Down ? (current + 1) % n : current <= 0 ? n - 1 : current - 1;
                        rows.ScrollIntoView(Selected);
                    }
                }
            }
        }

        bool CanSuggest(string input) {
            string phrase=Catalog.Clean(input);
            return category=="All" && Intent.Eligible(phrase) &&
                (Prefs.CanMatch || (Prefs.CanNavigate && browserTurn!=null && browserTurn.IsBrowser && Needle.Eligible(phrase)));
        }

        void Run() {
            var item = Selected;
            if (voice.Busy || !view.IsActive) return;
            ++presentationGeneration;
            if (item == null) {
                if(Prefs.Catalog.NeedsClarification(query.Text,rows.Items.Count==0?null:rows.Items[0] as Item)) {
                    Status("Choose a result or rephrase as a command.");return;
                }
                if(rows.Items.Count==0 && !Catalog.WebRequest(Catalog.Clean(query.Text)) && CanSuggest(query.Text))
                    voice.Start(0,false,query.Text);
                return;
            }
            switch (item.Kind) {
                case Kind.Launcher: case Kind.Sites: ShowResults("",false,item.Kind==Kind.Sites); break;
                case Kind.Address: voice.Start(0,false,query.Text); break;
                case Kind.CloseTab: voice.Start(0,false,query.Text); break;
                case Kind.NewTab: case Kind.Control: voice.Start(0,false,item.Name); break;
                case Kind.Scroll: case Kind.SearchField: case Kind.Focus: case Kind.ReviewClose:
                    if (browserTurn == null) Status(item.Kind == Kind.ReviewClose ? "Open a GitHub pull request in Chrome or Edge first." : "Press " + item.Hint + " in the target window.");
                    else voice.Start(0, false, Catalog.Clean(item.Name));
                    break;
                case Kind.Website: case Kind.App: OpenApp(item,previous==null ? "" : previous.App); break;
                case Kind.Settings: Settings(); break;
                case Kind.Answer: CopyText(item.Name); break;
                case Kind.Left: case Kind.Right: case Kind.Restore:
                    Status(moves.Apply(previous, item.Kind)); break;
                default: Library(item.Kind); break;
            }
        }
        internal static Item BrowserHost(Catalog catalog, string app) {
            return BrowserLaunchPlan.Host(catalog,app);
        }
        internal static ProcessStartInfo Destination(Catalog catalog,Item item,string originalApp) {
            var plan=BrowserLaunchPlan.Resolve(catalog,item,originalApp);
            return plan==null?null:plan.StartInfo;
        }
        public async void OpenApp(Item item,string originalApp) {
            int ticket=++presentationGeneration,voiceTicket=voice.PresentationGeneration;
            var catalog=Prefs.Catalog;int revision=catalog.AliasRevision;
            var plan=BrowserLaunchPlan.Resolve(catalog,item,Preferred(originalApp));
            if (plan==null) { voice.Stop("That app or browser is unavailable."); return; }
            try {
                Func<bool> pending=()=>ticket==presentationGeneration&&voice.PresentationGeneration==voiceTicket&&
                    Object.ReferenceEquals(catalog,Prefs.Catalog)&&catalog.AliasRevision==revision&&!view.Dispatcher.HasShutdownStarted;
                var known=plan.StartInfo.FileName;
                IntPtr origin=Win.GetForegroundWindow();
                bool namedApp=item.Kind==Kind.App;
                NamedWindow window;
                var state=NamedWindowPresentation.Inspect(known,namedApp,out window);
                var action=NamedWindowPresentation.Decide(state,namedApp);
                if(origin==IntPtr.Zero || action==PresentationAction.Refuse){
                    Status(namedApp?"Can't verify a single app window. Nothing was opened.":"Can't verify a single browser window. Open the site in the intended browser.");return;
                }
                if(action==PresentationAction.BringForwardOnly||action==PresentationAction.RestoreAndOpenOnce) {
                    bool presented=await NamedWindowPresentation.PresentAsync(window,known,namedApp,pending);
                    if(!pending())return;
                    if(!presented){Status(namedApp?"Windows didn't confirm that app came forward.":"Windows didn't confirm the browser came forward. No site was opened.");return;}
                }
                if(!pending())return;
                if(action!=PresentationAction.BringForwardOnly) {
                    // Check the actual selected app, catalogue/prefs and desktop again.
                    // A browser handoff is not bound to an HWND: never dispatch into an
                    // app with several windows, even if its first window was foreground.
                    var fresh=BrowserLaunchPlan.Resolve(catalog,item,Preferred(originalApp));
                    IntPtr fg=Win.GetForegroundWindow();NamedWindow unused;
                    bool same=state==NamedWindowState.Absent ?
                        NamedWindowPresentation.Inspect(known,namedApp,out unused)==NamedWindowState.Absent :
                        NamedWindowPresentation.StillChosen(window,known,namedApp);
                    if(fresh==null||!String.Equals(fresh.StartInfo.FileName,known,StringComparison.OrdinalIgnoreCase)||
                       !String.Equals(fresh.StartInfo.Arguments,plan.StartInfo.Arguments,StringComparison.Ordinal)||!same||
                       fg==IntPtr.Zero||(fg!=origin&&(window==null||fg!=window.Handle))||
                       (action==PresentationAction.RestoreAndOpenOnce&&(fg!=window.Handle||Win.IsIconic(window.Handle)))){
                        Status("The window or destination changed. Nothing was opened.");return;
                    }
                    // One ordinary handoff of the already-validated catalog request.
                    // This is not a claim about which browser tab received it.
                    plan.Dispatch(request=>{using(Process.Start(request.StartInfo)){}});
                }
                if (view.IsVisible) Hide();
            } catch (Exception) { if(ticket==presentationGeneration)voice.Stop("App unavailable. Check its installation."); }
        }

        internal string Preferred(string app) {
            return Prefs.PreferredBrowser==1 ? "chrome" : Prefs.PreferredBrowser==2 ? "msedge" :
                Prefs.PreferredBrowser==3 ? "firefox" : Prefs.PreferredBrowser==4 ? "brave" : app;
        }
        void EditAlias() { if (Selected != null && Prefs.Catalog.Items.Contains(Selected)) Settings(Selected); }
        public void Settings(Item selected = null) {
            voice.Stop();
            if (!DiscardChanges()) return;
            ClearEditor();
            draftKeys = Prefs.Keys.Copy();
            Switch("Settings");
            Present();
            Get<RadioButton>(Prefs.Mode == ListenMode.Wake ? "WakeMode" : Prefs.Mode == ListenMode.Always ? "AlwaysMode" : "HoldMode").IsChecked = true;
            Get<TextBox>("WakePhrase").Text = Prefs.Wake;
            Get<CheckBox>("EnableVoice").IsChecked = Prefs.Voice;
            Get<CheckBox>("EnableAuto").IsChecked = Prefs.WantsAuto;
            Get<ComboBox>("BarTheme").SelectedIndex = Prefs.Theme;
            Get<ComboBox>("PreferredBrowser").SelectedIndex=Prefs.PreferredBrowser;
            Get<CheckBox>("UsePotion").IsChecked=Prefs.CanMatch;
            Get<CheckBox>("UseNeedle").IsChecked=Prefs.CanNavigate;
            Get<CheckBox>("UseOfflineVoice").IsChecked=Prefs.UseLocalSpeech;
            Get<CheckBox>("ScreenWriting").IsChecked=Prefs.ScreenWriting;
            CheckWriting();
            Get<ComboBox>("ScrollBy").SelectedIndex=Prefs.ScrollBy;
            Get<CheckBox>("PreviewTargets").IsChecked=Prefs.PreviewTargets;
            Get<ScrollViewer>("VoicePanel").ScrollToTop();
            Get<CheckBox>("EnableClips").IsChecked = Prefs.History;
            var list = Get<ListBox>("AliasItem");
            list.ItemsSource = Prefs.Catalog.Items;
            Panel(selected == null ? "Voice" : "Alias");
            list.SelectedItem = selected ?? Prefs.Catalog.Items[0];
            list.ScrollIntoView(list.SelectedItem);
            Get<TextBox>("AliasValue").Text = ((Item)list.SelectedItem).Alias;
            if (selected == null) Get<Button>("VoiceTab").Focus();
            else Get<TextBox>("AliasValue").Focus();
        }
        void SaveSettings(bool start) {
            ResetVoiceSetup();
            voice.Stop();
            if (recording != 0) { Status("Press a shortcut or Esc to cancel."); return; }
            var oldMode = Prefs.Mode;
            string oldWake = Prefs.Wake;
            bool enable = Get<CheckBox>("EnableVoice").IsChecked == true;
            var mode = enable ? SelectedMode : ListenMode.Hold;
            var word = mode == ListenMode.Wake ? Catalog.Clean(Get<TextBox>("WakePhrase").Text) : oldWake;
            if (!Listening.ValidWake(word, Prefs.Catalog)) {
                Panel("Voice"); Get<TextBox>("WakePhrase").Focus();
                Status("Choose 1–3 English words, at least 3 letters. Avoid commands."); return;
            }
            Prefs.Mode = mode;
            Prefs.Wake = word;
            bool wasVoice = Prefs.Voice, auto = Prefs.WantsAuto, clips = Prefs.History;
            Prefs.Voice = enable;
            Prefs.Auto = Get<CheckBox>("EnableAuto").IsChecked == true;
            Prefs.History = Get<CheckBox>("EnableClips").IsChecked == true;
            byte oldTheme = Prefs.Theme;
            byte oldBrowser=Prefs.PreferredBrowser,oldScroll=Prefs.ScrollBy;
            bool oldPreview=Prefs.PreviewTargets;
            bool oldPotion=Prefs.UsePotion, oldNeedle=Prefs.UseNeedle, oldSpeech=Prefs.UseLocalSpeech;
            bool oldWriting=Prefs.ScreenWriting;
            Prefs.ScreenWriting=Get<CheckBox>("ScreenWriting").IsChecked==true;
            Prefs.UseLocalSpeech=Get<CheckBox>("UseOfflineVoice").IsChecked==true;
            if(Intent.Available) Prefs.UsePotion=Get<CheckBox>("UsePotion").IsChecked==true;
            if(Needle.Available) Prefs.UseNeedle=Get<CheckBox>("UseNeedle").IsChecked==true;
            Prefs.PreferredBrowser=(byte)Get<ComboBox>("PreferredBrowser").SelectedIndex;
            Prefs.ScrollBy=(byte)Get<ComboBox>("ScrollBy").SelectedIndex;
            Prefs.PreviewTargets=Get<CheckBox>("PreviewTargets").IsChecked==true;
            Prefs.Theme = (byte)Get<ComboBox>("BarTheme").SelectedIndex;
            var previousKeys = Prefs.Keys;
            Prefs.Keys = draftKeys.Copy();
            string error;
            if (!shortcuts.Apply(Prefs,true,out error)) {
                Prefs.Keys = previousKeys;
                Prefs.Theme = oldTheme;
                Prefs.PreferredBrowser=oldBrowser;Prefs.ScrollBy=oldScroll;Prefs.PreviewTargets=oldPreview;
                Prefs.UsePotion=oldPotion;Prefs.UseNeedle=oldNeedle;Prefs.UseLocalSpeech=oldSpeech;
                Prefs.ScreenWriting=oldWriting;
                Prefs.Mode = oldMode; Prefs.Wake = oldWake;
                Prefs.Voice = wasVoice; Prefs.Auto = auto; Prefs.History = clips;
                Status(error); return;
            }
            ApplyBundledSpeech();
            Intent.KeepReady(Prefs.CanMatch);
            voice.RefreshTheme();
            if (!Prefs.History) history.Clear();
            UpdateHints();
            ShowResults("");
            Status("Saved.  " + ShortcutStatus());
            if (start && enable && mode != ListenMode.Hold) ToggleListening();
        }
        void SaveAlias() {
            var item = Get<ListBox>("AliasItem").SelectedItem as Item;
            if (item == null) return;
            string old = item.Alias;
            if (!Prefs.Catalog.SetAlias(item, Get<TextBox>("AliasValue").Text)) {
                Status("Choose an unused name. Start with a letter and use only letters or digits."); return;
            }
            if (!Prefs.Save()) { item.Alias = old; Status(SaveError); return; }
            Get<ListBox>("AliasItem").Items.Refresh();
            Status(item.Alias == "" ? "Removed alias." : "Saved “" + item.Alias + "” for " + item.Name + ".");
        }
    }
}
