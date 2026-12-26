namespace Batto {
    internal static class RecognitionBudget {
        internal const int Fast=8500,Basic=26000,Cold=30000;
        // UI watchdog includes verification & dispatch scheduling. Does not extend
        // target binding, foreground ownership, opt-in or any discrete action guard.
        internal static bool MayDeliver(bool sameTurn,bool validTarget,bool bound,bool cancelled,long elapsed,int budget) {
            return sameTurn && validTarget && bound && !cancelled && Within(elapsed,budget);
        }
        internal static bool Within(long elapsed,int budget) {return elapsed>=0 && elapsed<=budget;}
        internal static int Command(bool warm,bool accelerated) {return (warm?0:Cold)+(accelerated?Fast:Basic)+4000;}
    }
}
