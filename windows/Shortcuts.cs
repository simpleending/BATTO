using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace Batto {
    // Values mirror RegisterHotKey. Each binding has at most one modifier.
    struct BindingKey {
        internal readonly int Code, Mod;
        internal int Id { get { return 1024 + Mod * 256 + Code; } }
        internal BindingKey(int code, int mod = 0) { Code = code; Mod = mod; }
        internal bool Valid {
            get {
                if (Mod != 0 && Mod != 1 && Mod != 2 && Mod != 4) return false;
                if (Code == 0x7b || Code == 27 || Code == 0 || Code == 0x2c) return false;
                if (Mod == 1 && (Code == 9 || Code == 0x73 || Code == 'Y' || Code == 32)) return false;
                if (Mod == 2 && (Code == 0xbc || Code == 'K' || Code == 'S' || Code == 9)) return false;
                return Code == 8 || Code == 9 || Code == 13 || Code == 19 || Code == 20 ||
                    (Code >= 32 && Code <= 40) || Code == 45 || Code == 46 ||
                    (Code >= 48 && Code <= 57) || (Code >= 65 && Code <= 90) ||
                    (Code >= 96 && Code <= 135) || Code == 144 || Code == 145 ||
                    (Code >= 0xba && Code <= 0xc0) || (Code >= 0xdb && Code <= 0xdf) || Code == 0xe2;
            }
        }
        internal bool Held(Func<int,bool> down) {
            return down(Code) && (Mod == 0 || down(Mod == 1 ? 18 : Mod == 2 ? 17 : 16));
        }
        public override string ToString() {
            string name;
            switch (Code) {
                case 8: name = "Backspace"; break;
                case 13: name = "Enter"; break;
                case 20: name = "Caps Lock"; break;
                case 33: name = "PgUp"; break;
                case 34: name = "PgDn"; break;
                case 0xba: name = ";"; break;
                case 0xbb: name = "="; break;
                case 0xbc: name = ","; break;
                case 0xbd: name = "−"; break;
                case 0xbe: name = "."; break;
                case 0xbf: name = "/"; break;
                case 0xc0: name = "`"; break;
                case 0xdb: name = "["; break;
                case 0xdc: name = "\\"; break;
                case 0xdd: name = "]"; break;
                case 0xde: name = "'"; break;
                default: name = Code >= 48 && Code <= 57 ? ((char)Code).ToString() : KeyInterop.KeyFromVirtualKey(Code).ToString(); break;
            }
            return (Mod == 1 ? "Alt + " : Mod == 2 ? "Ctrl + " : Mod == 4 ? "Shift + " : "") + name;
        }
    }

    sealed class Shortcuts {
        internal static readonly string[] Names = { "", "Open launcher", "Push to talk", "Dictate a draft",
            "Focus composer", "Focus search", "Scroll up", "Scroll down", "Toggle listening" };
        internal static readonly int[] Order = { 1, 2, 8, 3, 4, 5, 6, 7 };
        readonly BindingKey[] keys = { new BindingKey(), new BindingKey(32,2), new BindingKey('B',1),
            new BindingKey('N',1), new BindingKey('J',1), new BindingKey('K',1),
            new BindingKey(33,1), new BindingKey(34,1), new BindingKey('L',1) };
        internal BindingKey this[int id] { get { return keys[id]; } }
        internal Shortcuts Copy() {
            var copy = new Shortcuts();
            keys.CopyTo(copy.keys,0);
            return copy;
        }
        internal bool Set(int id, BindingKey key, out string error) {
            if (!key.Valid) { error = "Use one key or Ctrl, Alt or Shift plus a key. Avoid reserved keys."; return false; }
            int other = Order.FirstOrDefault(i => i != id && keys[i].Id == key.Id);
            if (other != 0) { error = key + " is assigned to " + Names[other] + "."; return false; }
            keys[id] = key;
            error = "";
            return true;
        }
        internal bool Custom {
            get { var original = new Shortcuts(); return Order.Any(i => keys[i].Id != original[i].Id); }
        }
        internal void Write(BinaryWriter writer) {
            foreach (var i in Order) { writer.Write((byte)keys[i].Code); writer.Write((byte)keys[i].Mod); }
        }
        internal static Shortcuts Read(BinaryReader reader) {
            var result = new Shortcuts();
            var seen = new HashSet<int>();
            foreach (var i in Order) {
                var key = new BindingKey(reader.ReadByte(),reader.ReadByte());
                if (!key.Valid || !seen.Add(key.Id)) throw new InvalidDataException();
                result.keys[i] = key;
            }
            return result;
        }
    }

    // Reserve new chords before saving. On conflict or persistence failure, release
    // only the new reservations. Windows messages must match the registered chord.
    sealed class KeyRegistry {
        readonly Func<BindingKey,bool> register;
        readonly Action<int> release;
        readonly Dictionary<int,int> active = new Dictionary<int,int>();
        internal KeyRegistry(Func<BindingKey,bool> add, Action<int> remove) { register = add; release = remove; }

        internal int Resolve(int id, long payload) {
            var key = new BindingKey((int)(payload >> 16) & 65535, (int)payload & 0xbfff);
            int action;
            return key.Valid && id == key.Id && active.TryGetValue(id,out action) ? action : 0;
        }
        internal bool Has(int action) { return active.ContainsValue(action); }
        internal void Close() { foreach (int id in active.Keys) release(id); active.Clear(); }
        internal bool Apply(Preferences prefs, bool save, out string error) {
            error = "";
            var desired = new Dictionary<int,int>();
            var added = new List<int>();
            foreach (int action in Shortcuts.Order) {
                if ((action == 2 || action == 3 || action == 8) && !prefs.Voice) continue;
                if (action == 8 && prefs.Mode == ListenMode.Hold) continue;
                var key = prefs.Keys[action];
                if (!active.ContainsKey(key.Id)) {
                    if (!register(key)) {
                        if (!save) continue;
                        error = key + " is unavailable. Choose another key for " + Shortcuts.Names[action] + ".";
                        foreach (int id in added) release(id);
                        return false;
                    }
                    added.Add(key.Id);
                }
                desired.Add(key.Id,action);
            }
            if (save && !prefs.Save()) {
                foreach (int id in added) release(id);
                error = "Couldn’t save. Your previous settings are intact.";
                return false;
            }
            foreach (int id in active.Keys) if (!desired.ContainsKey(id)) release(id);
            active.Clear();
            foreach (var pair in desired) active.Add(pair.Key,pair.Value);
            return true;
        }
    }
}
