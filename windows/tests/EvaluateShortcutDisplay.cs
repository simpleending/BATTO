using Batto;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

internal static partial class FunctionEvaluations {
    // Enumerate all permitted key/modifier combinations. Do not register a
    // shortcut, sample keyboard state or ask what keyboard the user owns.
    static void ShortcutDisplay() {
        var modifier=new Dictionary<int,string>{{0,""},{1,"Alt + "},{2,"Ctrl + "},{4,"Shift + "}};
        var special=new Dictionary<int,string>{{8,"Backspace"},{9,"Tab"},{13,"Enter"},{19,"Pause"},{20,"Caps Lock"},
            {32,"Space"},{33,"PgUp"},{34,"PgDn"},{35,"End"},{36,"Home"},{37,"Left"},{38,"Up"},{39,"Right"},
            {40,"Down"},{45,"Insert"},{46,"Delete"},{144,"NumLock"},{145,"Scroll"}};
        // The shipped key label uses a mathematical minus sign for VK_OEM_MINUS.
        foreach(var pair in new[]{new{start=186,text=";=,\u2212./\u0060"},new{start=219,text="[\\]'"}})
            for(int k=0;k<pair.text.Length;k++)special.Add(pair.start+k,pair.text[k].ToString());
        string[] pad={"Multiply","Add","Separator","Subtract","Decimal","Divide"};
        for(int k=0;k<pad.Length;k++)special[106+k]=pad[k];
        for(int k=0;k<10;k++) {special[48+k]=k.ToString();special[96+k]="NumPad"+k;}
        for(int k=0;k<26;k++)special[65+k]=((char)('A'+k)).ToString();
        for(int k=0;k<24;k++)if(k!=11)special[112+k]="F"+(k+1);
        foreach(var mod in modifier)
        foreach(int code in Enumerable.Range(0,256)) {
            var key=new BindingKey(code,mod.Key);
            if(!key.Valid)continue;
            Check("BindingKey.ToString",Key(code,mod.Key),true,()=>{
                string label=key.ToString();
                // Windows provides aliases for the OEM backslash key on different
                // framework versions. Both aliases must refer to that key.
                string[] choices=code==223?new[]{"Oem8"}:
                    code==226?new[]{"Oem102","OemBackslash"}:new[]{special[code]};
                return choices.Any(name=>label==mod.Value+name);
            });
        }
    }

    // The nine visible cells must partition the same rectangle even for
    // non-divisible sizes and screens above or left of the primary display.
    static void GridExtent() {
        var cell=BindDecision<Func<Rectangle,int,Rectangle>>(typeof(Voice),"Cell");
        foreach(var origin in new[]{new Point(0,0),new Point(-1920,0),new Point(-127,-1080),new Point(45,71)})
        foreach(int width in new[]{3,4,5,117,320,689,1280,1920,3841})
        foreach(int height in new[]{3,4,5,171,720,901,1080,2161}) {
            var area=new Rectangle(origin,new Size(width,height));
            var observed=new List<Rectangle>();
            for(int n=1;n<=9;n++) {
                Check("Voice.Cell",Key(origin.X,origin.Y,width,height,n),true,()=>{
                    var part=cell(area,n);
                    var indices=new[]{0,0,0,1,1,1,2,2,2};
                    int row=indices[n-1],col=(n-1)%3;
                    bool valid=part.Width>0 && part.Height>0 && area.Contains(part) &&
                        !observed.Any(prior=>part.IntersectsWith(prior)) &&
                        Math.Abs(part.Width-width/3.0)<1 && Math.Abs(part.Height-height/3.0)<1 &&
                        (row==0?part.Top==area.Top:part.Top==observed[n-4].Bottom) &&
                        (col==0?part.Left==area.Left:part.Left==observed[n-2].Right) &&
                        (col<2 || part.Right==area.Right) && (row<2 || part.Bottom==area.Bottom);
                    observed.Add(part);
                    return valid && (n!=9 || observed.Sum(p=>p.Width*p.Height)==width*height);
                });
            }
        }
    }
}
