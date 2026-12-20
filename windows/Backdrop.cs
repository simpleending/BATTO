using System;
using System.Windows;
using Microsoft.Win32;

namespace Batto {
    // Keep these windows layered. A whole-window DWM backdrop can show through
    // the transparent corners even with a rounded Win32 region.
    static class Backdrop {
        internal static bool Effects {
            get {
                if (SystemParameters.HighContrast) return false;
                try {
                    return (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1)!=0;
                } catch (Exception) { return false; }
            }
        }
    }
}
