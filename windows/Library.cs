using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Batto {
    sealed partial class Launcher {
        Kind page;
        TextBox filter, name, body;
        ListBox entries;
        readonly DispatcherTimer expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        List<string> displayed = new List<string>();
        string lastName, lastText;
        bool clearing, dirty;
        string initialBody = "";
        bool browsingClips { get { return page == Kind.Clips; } }

        void ConnectLibrary() {
            Click("PracticeVoice",()=>Library(Kind.Practice));
            Click("EditProfile",()=>Library(Kind.Profile));
            Get<TextBox>("TryCommand").KeyDown+=(s,e)=>{
                if(e.Key!=Key.Enter)return;
                e.Handled=true;
                var box=Get<TextBox>("TryCommand");
                ReviewCommand(box.Text);box.Clear();
            };
            Click("Shorten",()=>ReviewCommand("make it shorter"));
            Click("DraftUndo",()=>ReviewCommand("undo that change"));
            Click("InsertDraft",InsertDraft);
            filter = Get<TextBox>("Filter"); name = Get<TextBox>("TextName"); body = Get<TextBox>("Body");
            entries = Get<ListBox>("Texts");
            body.TextChanged += (s, e) => {
                dirty = !clearing && !browsingClips && body.Text != initialBody;
                if (page == Kind.Snippets) entries.IsEnabled = filter.IsEnabled = !dirty;
            };
            body.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (s, e) => {
                e.Handled = true; CopyText(body.SelectedText);
            }, (s, e) => { e.CanExecute = body.SelectionLength > 0; e.Handled = true; }));
            body.CommandBindings.Add(new CommandBinding(ApplicationCommands.Cut, (s, e) => {
                e.Handled = true;
                if (CopyText(body.SelectedText)) body.SelectedText = "";
            }, (s, e) => { e.CanExecute = !body.IsReadOnly && body.SelectionLength > 0; e.Handled = true; }));
            Click("Copy", () => CopyText(body.Text));
            Click("Store", SaveText);
            Click("New", () => Library(Kind.NewSnippet));
            Click("Remove", RemoveText);
            Click("Undo", UndoText);
            entries.SelectionChanged += (s, e) => {
                int i = entries.SelectedIndex;
                if (i < 0 || i >= displayed.Count) { name.Clear(); initialBody = ""; body.Clear(); return; }
                var selected = displayed[i];
                name.Text = browsingClips ? "" : selected;
                initialBody = browsingClips ? selected : Prefs.Snippets[selected];
                body.Text = initialBody;
            };
            filter.TextChanged += (s, e) => { if (!clearing) RefreshLibrary(); };
            expiry.Tick += (s, e) => {
                var live = history.Read(DateTime.UtcNow);
                if (active == "Library" && browsingClips && displayed.Any(x => !live.Contains(x))) RefreshLibrary();
            };
            expiry.Start();
        }

        bool CopyText(string text) {
            bool copied = history.Copy(text, Prefs.History);
            Status(copied ? "Copied. Paste where you choose." : "Nothing copied. Check the text and try again.");
            return copied;
        }

        bool DiscardChanges() {
            if (!dirty || active != "Library") return true;
            if (!Ask("Discard unsaved changes?", "Your edits haven’t been saved. You can return to finish them.", "Discard")) return false;
            dirty = false;
            return true;
        }

        void ClearEditor() {
            if (body == null) return;
            RetireDraft();
            Text("Before","");Get<TextBox>("TryCommand").Clear();
            clearing = true;
            entries.ItemsSource = null; displayed.Clear();
            initialBody = ""; dirty = false;
            entries.IsEnabled = filter.IsEnabled = true;
            foreach (var box in new[] { body, name, filter }) {
                box.IsUndoEnabled = false;
                box.Clear();
                box.IsUndoEnabled = true;
            }
            clearing = false;
        }
        public void Library(Kind kind, string draft = "") {
            voice.Stop();
            if (!DiscardChanges()) return;
            page = kind;
            Switch("Library");
            ClearEditor();
            bool list = kind == Kind.Snippets || browsingClips;
            Text("LibraryTitle", browsingClips ? "Clipboard history" : kind == Kind.Draft ? "Dictation preview" :
                list ? "Snippets" : "New snippet");
            Text("LibraryHelp", browsingClips ?
                (Prefs.History ? "Only your BATTO copies from the last 15 minutes appear here. Clear them in Settings." :
                "History is off. Enable “Remember copies” in Settings to keep your next BATTO copies here.") :
                kind == Kind.Draft ? "Review or edit before copying. Nothing is entered into another app. Esc discards this draft." :
                "Enter a name and text. Save with Ctrl + S. Snippets are encrypted for this Windows account.");
            Visible("Browse", list); Visible("TextName", !browsingClips && kind != Kind.Draft);
            Visible("Store", !browsingClips && kind != Kind.Draft); Visible("Remove", kind == Kind.Snippets);
            Visible("Undo", kind == Kind.Snippets && lastName != null);
            Visible("New", kind == Kind.Snippets);
            Visible("Copy",kind!=Kind.Profile && kind!=Kind.Practice);
            Visible("InsertDraft",false);
            Visible("Before",false);
            Visible("Shorten",kind==Kind.Draft);
            Visible("DraftUndo",kind==Kind.Draft);
            Visible("TryCommand",kind==Kind.Draft || kind==Kind.Practice);
            Get<Button>("Store").Content=kind==Kind.Profile ? "Save profile" : "Save snippet";
            if(kind==Kind.Profile || kind==Kind.Practice) {
                Visible("TextName",false); Visible("Store",kind==Kind.Profile);
                Text("LibraryTitle",kind==Kind.Profile ? "Words & shortcuts" : "Practice · 1 of 4");
                Text("LibraryHelp",kind==Kind.Profile ?
                    "One rule per line. Use * for all apps or an app name like chrome. Remove a line to forget it. Save with Ctrl + S." :
                    "Say “scroll down” or type it below and press Enter. This practice page stays inside BATTO.");
                if(kind==Kind.Profile) {
                    Visible("Before",true);
                    Text("Before","chrome | word | russ | Rust\n* | site | docs | https://docs.rs/releases/search?query={q}\n* | routine | browse | scroll down then show links");
                    draft=Prefs.Profile;
                } else {
                    practiceStep=0;
                    draft=PracticeText;
                }
            }
            name.IsReadOnly = list;
            body.IsReadOnly = browsingClips || kind==Kind.Practice;
            if (list) RefreshLibrary();
            else { initialBody = draft.Length <= 4096 ? draft : ""; body.Text = initialBody; }
            Present();
            if (list) filter.Focus();
            else if(kind==Kind.Practice)Get<TextBox>("TryCommand").Focus();
            else if (kind == Kind.Draft || kind==Kind.Profile) body.Focus();
            else name.Focus();
        }

        void RefreshLibrary() {
            if (page != Kind.Snippets && !browsingClips) return;
            var items = browsingClips ? history.Read(DateTime.UtcNow) : Prefs.Snippets.Keys.ToList();
            displayed = items.Where(x => x.IndexOf(filter.Text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (!browsingClips && Prefs.Snippets[x].IndexOf(filter.Text, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            entries.ItemsSource = displayed.Select(x => x.Replace('\n', ' ').Replace('\r', ' ')).ToArray();
            if (displayed.Count > 0) entries.SelectedIndex = 0;
            else { name.Clear(); body.Clear(); }
            Status(displayed.Count == 0 ? "No entries. Try another search." : "Filter by name or text.");
        }
        void SaveText() {
            if(page==Kind.Profile) {
                if(!Personal.Valid(body.Text)){Status("Use app | word, site, scroll or routine | name | value.");return;}
                var previous=Prefs.Profile;
                Prefs.Profile=body.Text;
                if(!Prefs.Save()){Prefs.Profile=previous;Status("Couldn’t save. Your profile is unchanged.");return;}
                initialBody=body.Text;dirty=false;Status("Saved for this Windows account.");return;
            }
            if (page != Kind.Snippets && page != Kind.NewSnippet) return;
            string key = name.Text.Trim(), old;
            if (key == "" || String.IsNullOrWhiteSpace(body.Text)) { Status("Add a name and some text first."); return; }
            bool existing = Prefs.Snippets.TryGetValue(key, out old);
            if (existing && page == Kind.Snippets && old == body.Text) { Status("No changes to save."); return; }
            if (existing && page == Kind.NewSnippet) { Status("That name already exists. Choose a new name."); return; }
            if (!existing && Prefs.Snippets.Count >= 64) { Status("You can keep 64 snippets. Remove one to continue."); return; }
            Prefs.Snippets[key] = body.Text;
            if (!Prefs.Save()) {
                if (existing) Prefs.Snippets[key] = old; else Prefs.Snippets.Remove(key);
                Status(SaveError); return;
            }
            lastName = key; lastText = old;
            dirty = false;
            Library(Kind.Snippets);
            entries.SelectedIndex = displayed.IndexOf(key);
            Status("Snippet saved on this PC.");
        }
        void RemoveText() {
            string key = name.Text, old;
            if (page != Kind.Snippets || !Prefs.Snippets.TryGetValue(key, out old)) return;
            if (dirty) { Status("Save changes or go back first."); return; }
            if (!Ask("Delete this snippet?", "You can undo this change until the next save or until BATTO closes.", "Delete")) return;
            Prefs.Snippets.Remove(key);
            if (!Prefs.Save()) { Prefs.Snippets[key] = old; Status(SaveError); return; }
            lastName = key; lastText = old;
            Library(Kind.Snippets); Status("Snippet removed.");
        }
        void UndoText() {
            if (dirty) { Status("Save changes or go back first."); return; }
            if (lastName == null) return;
            string now;
            Prefs.Snippets.TryGetValue(lastName, out now);
            if (lastText == null) Prefs.Snippets.Remove(lastName);
            else Prefs.Snippets[lastName] = lastText;
            if (!Prefs.Save()) {
                if (now == null) Prefs.Snippets.Remove(lastName); else Prefs.Snippets[lastName] = now;
                Status(SaveError); return;
            }
            lastName = lastText = null;
            Library(Kind.Snippets); Status("Last change undone.");
        }
    }
}
