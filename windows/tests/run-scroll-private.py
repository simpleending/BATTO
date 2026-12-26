"""Opt-in private desktop witness. It never switches to that desktop."""
import ctypes as c,ctypes.wintypes as t,sys,subprocess,uuid,msvcrt,os
from pathlib import Path
k=c.WinDLL('kernel32',use_last_error=True);u=c.WinDLL('user32',use_last_error=True)
class SI(c.Structure):
 _fields_=[('cb',t.DWORD),('lpReserved',t.LPWSTR),('lpDesktop',t.LPWSTR),('lpTitle',t.LPWSTR)]+[(x,t.DWORD) for x in ('dwX','dwY','dwXSize','dwYSize','dwXCountChars','dwYCountChars','dwFillAttribute','dwFlags')]+[('wShowWindow',t.WORD),('cbReserved2',t.WORD),('lpReserved2',c.c_void_p),('hStdInput',t.HANDLE),('hStdOutput',t.HANDLE),('hStdError',t.HANDLE)]
class PI(c.Structure):_fields_=[('hProcess',t.HANDLE),('hThread',t.HANDLE),('pid',t.DWORD),('tid',t.DWORD)]
u.CreateDesktopW.argtypes=[t.LPCWSTR,t.LPCWSTR,c.c_void_p,t.DWORD,t.DWORD,c.c_void_p];u.CreateDesktopW.restype=t.HANDLE;u.CloseDesktop.argtypes=[t.HANDLE];k.CloseHandle.argtypes=[t.HANDLE]
k.CreateProcessW.argtypes=[t.LPCWSTR,t.LPWSTR,c.c_void_p,c.c_void_p,t.BOOL,t.DWORD,c.c_void_p,t.LPCWSTR,c.POINTER(SI),c.POINTER(PI)];k.GetExitCodeProcess.argtypes=[t.HANDLE,c.POINTER(t.DWORD)];k.WaitForSingleObject.argtypes=[t.HANDLE,t.DWORD]
# Distinct explicit test executable in the normal Windows verification folder.
if len(sys.argv)!=2:raise ValueError('Pass the built Batto.ScrollScope.exe')
exe=Path(sys.argv[1]).resolve(strict=True)
if exe.name!='Batto.ScrollScope.exe' or exe.parent.name!='windows-verification' or not exe.is_file():raise ValueError('fixed synthetic fixture only')
root=exe.parent
name='BATTO-Scroll-Scope-Fixture-'+uuid.uuid4().hex;desk=u.CreateDesktopW(name,None,None,0,0xc7,None)
if not desk:raise c.WinError(c.get_last_error())
logpath=root/(name+'.log')
try:
 with logpath.open('xb') as log,open(os.devnull,'rb') as null:
  oh=msvcrt.get_osfhandle(log.fileno()); ih=msvcrt.get_osfhandle(null.fileno())
  os.set_handle_inheritable(oh,True);os.set_handle_inheritable(ih,True)
  si=SI();si.cb=c.sizeof(SI);si.lpDesktop=name;si.dwFlags=0x101;si.wShowWindow=0;si.hStdOutput=si.hStdError=oh;si.hStdInput=ih;pi=PI();cmd=c.create_unicode_buffer(subprocess.list2cmdline([str(exe)]))
  if not k.CreateProcessW(str(exe),cmd,None,None,True,0x08000000,None,str(root),c.byref(si),c.byref(pi)):raise c.WinError(c.get_last_error())
  k.CloseHandle(pi.hThread)
  try:
   # The aggregate watchdog includes setup and all native assertions,
   # including the nested group round trip. Each BATTO operation still
   # enforces its own independent proof deadline.
   if k.WaitForSingleObject(pi.hProcess,60000)!=0:
    # Only terminate the just-created fictional fixture, never a real app.
    k.TerminateProcess.argtypes=[t.HANDLE,t.UINT]
    k.TerminateProcess(pi.hProcess,1);k.WaitForSingleObject(pi.hProcess,3000)
    raise TimeoutError('private fixture exceeded 60-second budget')
   status=t.DWORD();k.GetExitCodeProcess(pi.hProcess,c.byref(status))
  finally:k.CloseHandle(pi.hProcess)
finally:u.CloseDesktop(desk)
if logpath.exists():print(logpath.read_text(encoding='utf-8',errors='replace'),end='')
print('isolated fixture exit',status.value,flush=True);sys.exit(status.value)
