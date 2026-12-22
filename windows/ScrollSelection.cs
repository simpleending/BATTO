using System;
using System.Collections.Generic;
using NativeUI;

namespace Batto {
    internal static class ScrollChoice {
        // Negative values mean abstain, not "pick the first one".
        internal static int Select(int focus,int root,int[] eligible,bool inside,bool focusBlocked) {
            if(!inside || focusBlocked || eligible==null || eligible.Length>32)return -1;
            if(focus>=0 && Array.IndexOf(eligible,focus)>=0)return focus;
            if(root>=0 && Array.IndexOf(eligible,root)>=0)return root;
            return eligible.Length==1 ? eligible[0] : -1;
        }
    }
    sealed partial class Page {
        static bool Vertical(IUIAutomationElement node,int direction,out bool movable) {
            movable=false;
            if(node==null || node.CurrentIsOffscreen!=0 || node.CurrentIsPassword!=0 || node.CurrentIsEnabled==0)return false;
            try{
                var p=node.GetCurrentPattern(10004) as IUIAutomationScrollPattern;
                if(p==null||p.CurrentVerticallyScrollable==0)return false;
                double pos=p.CurrentVerticalScrollPercent;
                movable=pos>=0 && pos<=100 && (direction<0?pos>0:pos<100);
                return true;
            }catch(System.Runtime.InteropServices.COMException){return false;}
        }
        static bool WithinDocument(IUIAutomationElement n,IUIAutomationElement root) {
            for(int i=0;i<48&&n!=null;i++) {
                if(Client.CompareElements(n,root)!=0)return true;
                if(n.CurrentControlType==DocumentType||n.CurrentIsPassword!=0)return false;
                n=Client.RawViewWalker.GetParentElement(n);
            }return false;
        }
        internal static IUIAutomationElement ActiveScrollPane(IUIAutomationElement root,int direction) {
            return ActiveScrollPane(root,direction,Client.GetFocusedElement());
        }
        // The explicit focus overload lets private WPF fixtures exercise their
        // own synthetic pane without ever asking for the user's focused element.
        internal static IUIAutomationElement ActiveScrollPane(IUIAutomationElement root,int direction,IUIAutomationElement focus) {
            if(root==null || (direction!=-1&&direction!=1))return null;
            if(focus==null||!WithinDocument(focus,root))return null;
            var ordered=new List<IUIAutomationElement>();var n=focus;
            for(int i=0;i<48&&n!=null;i++){
                if(n.CurrentIsPassword!=0 || n.CurrentControlType==EditType)return null;
                ordered.Add(n);if(Client.CompareElements(n,root)!=0)break;
                n=Client.RawViewWalker.GetParentElement(n);
            }
            if(ordered.Count==0||Client.CompareElements(ordered[ordered.Count-1],root)==0)return null;
            bool can;
            foreach(var node in ordered)if(Vertical(node,direction,out can))return can?node:null;
            // Without a focused scrollable ancestor, only a single visible pane on
            // this exact document is unambiguous. An embedded document is not this one.
            var hits=root.FindAll(Descendants,queries.Value.Scrollable);
            if(hits.Length>32)return null;
            var rows=new List<IUIAutomationElement>();var indices=new List<int>();int total=0;
            for(int i=0;i<hits.Length;i++){
                var node=hits.GetElement(i);if(!WithinDocument(node,root)||!Vertical(node,direction,out can))continue;
                total++;
                if(can){indices.Add(rows.Count);rows.Add(node);}
            }
            // Do not silently pick the other pane when the intended one is at its edge.
            if(total!=1)return null;
            int selected=ScrollChoice.Select(-1,-1,indices.ToArray(),true,false);
            return selected<0?null:rows[selected];
        }
    }
}
