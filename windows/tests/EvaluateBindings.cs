using Batto;
using System;
using System.IO;
using System.Linq;

// Use only in-memory shortcut maps and a simulated held-key predicate. There
// are no global registrations, keyboard events, settings files or user profiles.
internal static partial class FunctionEvaluations {
    static void KeyBindings() {
        int[] mods={0,1,2,4};
        int[] codes=Enumerable.Range('A',26).Concat(Enumerable.Range('0',10)).Concat(Enumerable.Range(112,11)).ToArray();
        int[] order={1,2,8,3,4,5,6,7};
        byte[] standard={32,2,66,1,76,1,78,1,74,1,75,1,33,1,34,1};
        Func<Shortcuts,byte[]> serialize=map=>{
            using(var bytes=new MemoryStream())
            using(var output=new BinaryWriter(bytes)){map.Write(output);output.Flush();return bytes.ToArray();}
        };
        Func<Shortcuts,byte[]> fields=map=>order.SelectMany(id=>new[]{(byte)map[id].Code,(byte)map[id].Mod}).ToArray();
        foreach(int code in codes)
        foreach(int mod in mods) {
            var binding=new BindingKey(code,mod);
            bool reserved=(mod==1 && (code=='Y' || code==115)) || (mod==2 && (code=='S' || code=='K'));
            for(int mask=0;mask<16;mask++) {
                bool active=(mask&8)!=0;
                int pressed=mask&7;
                Check("BindingKey.Held",Key(code,mod,active,pressed),active && (pressed&mod)==mod,
                    ()=>binding.Held(c=>c==code?active:c==16?(pressed&4)!=0:c==17?(pressed&2)!=0:c==18 && (pressed&1)!=0));
            }
            for(int slot=0;slot<order.Length;slot++) {
                int id=order[slot];
                bool same=standard[2*slot]==code && standard[2*slot+1]==mod;
                bool clash=mod==1 && new[]{66,76,78,74,75}.Contains(code);
                bool allowed=!reserved && (!clash || same);
                var defaults=new Shortcuts();
                var want=(byte[])standard.Clone();
                if(allowed){want[2*slot]=(byte)code;want[2*slot+1]=(byte)mod;}
                string input=Key(id,code,mod);
                Check("Shortcuts.Set",input,true,()=>{
                    string error;
                    bool result=defaults.Set(id,binding,out error);
                    return result==allowed && String.IsNullOrEmpty(error)==allowed && fields(defaults).SequenceEqual(want);
                });
                if(!allowed || same)continue;
                string sig=BitConverter.ToString(want);
                Check("Shortcuts.Copy",sig,true,()=>{
                    var copy=defaults.Copy();
                    if(Object.ReferenceEquals(defaults,copy) || !fields(copy).SequenceEqual(want))return false;
                    string error;
                    return copy.Set(id,new BindingKey(standard[2*slot],standard[2*slot+1]),out error) &&
                        fields(copy).SequenceEqual(standard) && fields(defaults).SequenceEqual(want);
                });
                Check("Shortcuts.Write",sig,sig,()=>BitConverter.ToString(serialize(defaults)));
                Check("Shortcuts.Read",sig,sig,()=>{
                    using(var inputBytes=new BinaryReader(new MemoryStream(want)))
                        return BitConverter.ToString(fields(Shortcuts.Read(inputBytes)));
                });
                var corrupt=(byte[])want.Clone();
                // Put a forbidden modifier in the changed slot. Retain the
                // original valid modifier while making the encoded modifier invalid.
                corrupt[2*slot+1]=(byte)(0x80 | mod);
                Check("Shortcuts.Read",BitConverter.ToString(corrupt),true,()=>{
                    try {using(var reader=new BinaryReader(new MemoryStream(corrupt)))Shortcuts.Read(reader);}
                    catch(InvalidDataException){return true;}
                    return false;
                });
            }
        }
        for(int i=0;i<8;i++)
        for(int j=0;j<8;j++)if(i!=j) {
            var duplicate=(byte[])standard.Clone();
            Buffer.BlockCopy(duplicate,2*i,duplicate,2*j,2);
            Check("Shortcuts.Read",BitConverter.ToString(duplicate),true,()=>{
                try {using(var reader=new BinaryReader(new MemoryStream(duplicate)))Shortcuts.Read(reader);}
                catch(InvalidDataException){return true;}
                return false;
            });
        }
    }
}
