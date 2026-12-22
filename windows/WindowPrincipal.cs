using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
namespace Batto {
    // Query only. A failed identity check is never a reason to elevate BATTO,
    // impersonate a token, open a different application, or pick a different PID.
    static class WindowPrincipal {
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetTokenInformation(IntPtr token,int field,IntPtr buffer,int length,out int needed);
        internal static bool SameStandardUser(int pid) {
            if(pid<=0)return false;
            IntPtr p=IntPtr.Zero,t=IntPtr.Zero,data=IntPtr.Zero,flags=IntPtr.Zero;
            try {
                p=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
                if(p==IntPtr.Zero || !OpenProcessToken(p,8,out t))return false; // TOKEN_QUERY
                int need;flags=Marshal.AllocHGlobal(4);
                if(!GetTokenInformation(t,20,flags,4,out need)||need!=4||Marshal.ReadInt32(flags)!=0)return false;
                GetTokenInformation(t,1,IntPtr.Zero,0,out need);
                if(need<IntPtr.Size || need>4096)return false;
                int bytes=need;data=Marshal.AllocHGlobal(bytes);
                if(!GetTokenInformation(t,1,data,bytes,out need)||need>bytes)return false;
                IntPtr sid=Marshal.ReadIntPtr(data);if(sid==IntPtr.Zero)return false;
                var actual=new SecurityIdentifier(sid);
                using(var user=WindowsIdentity.GetCurrent())return actual.Equals(user.User);
            }catch(Exception){return false;}
            finally {if(flags!=IntPtr.Zero)Marshal.FreeHGlobal(flags);if(data!=IntPtr.Zero)Marshal.FreeHGlobal(data);if(t!=IntPtr.Zero)CloseHandle(t);if(p!=IntPtr.Zero)CloseHandle(p);}
        }
    }
}
