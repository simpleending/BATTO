using Batto;

internal static partial class FunctionEvaluations {
    static void ReadingLists() {
        // Chromium can expose the list item itself as a leaf. Only such
        // non-interactive rows may be used in addition to existing text.
        foreach(int role in new[]{50007,50008,50026,50004,50033,50019,50025,50014})
        foreach(int origin in new[]{-835,-5,0,107})
        foreach(int height in new[]{400,684,719})
        for(int band=-4;band<=24;band++) {
            int y=origin+height*band/20;
            int tail=y+29;
            int score=role!=50007 || tail<=origin || y>=origin+height ? 0 :
                (tail<=origin+height*.25 || y>=origin+height*.75) ? 1 : 3;
            Check("ScrollMeasurement.BodyRank",Key(role,y,tail,origin,origin+height,true),score,
                ()=>ScrollMeasurement.BodyRank(role,y,tail,origin,origin+height,true));
        }
        foreach(int role in new[]{50007,50008,50026,50020,50004,50033,50019,50025})
        foreach(int parent in new[]{50030,50026,50007,50008,50004,50019,50032,50033,50025,50014})
        foreach(bool browser in Bits)
        foreach(bool control in Bits)
        foreach(bool enabled in Bits)
        foreach(bool focusable in Bits) {
            bool pair=(role==50007 && parent==50008) ||
                (role==50008 && (parent==50026 || parent==50030));
            bool allowed=pair && browser && control && enabled && !focusable;
            Check("ScrollMeasurement.ListPath",Key(role,parent,browser,control,enabled,focusable),allowed,
                ()=>ScrollMeasurement.ListPath(role,parent,browser,control,enabled,focusable));
        }
    }
}
