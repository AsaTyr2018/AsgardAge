"""Per-user Windows Credential Manager storage for the Asgard MCP bearer token."""
import ctypes
from ctypes import wintypes

TARGET='Asgard10-MCP'
class Credential(ctypes.Structure):
 _fields_=[('Flags',wintypes.DWORD),('Type',wintypes.DWORD),('TargetName',wintypes.LPWSTR),('Comment',wintypes.LPWSTR),('LastWritten',wintypes.FILETIME),('CredentialBlobSize',wintypes.DWORD),('CredentialBlob',ctypes.POINTER(ctypes.c_ubyte)),('Persist',wintypes.DWORD),('AttributeCount',wintypes.DWORD),('Attributes',ctypes.c_void_p),('TargetAlias',wintypes.LPWSTR),('UserName',wintypes.LPWSTR)]

api=ctypes.WinDLL('Advapi32.dll',use_last_error=True)
api.CredReadW.argtypes=[wintypes.LPCWSTR,wintypes.DWORD,wintypes.DWORD,ctypes.POINTER(ctypes.POINTER(Credential))]
api.CredReadW.restype=wintypes.BOOL
api.CredWriteW.argtypes=[ctypes.POINTER(Credential),wintypes.DWORD];api.CredWriteW.restype=wintypes.BOOL
api.CredFree.argtypes=[ctypes.c_void_p]

def read_token():
 ptr=ctypes.POINTER(Credential)()
 if not api.CredReadW(TARGET,1,0,ctypes.byref(ptr)):
  error=ctypes.get_last_error()
  if error==1168:return None
  raise ctypes.WinError(error)
 try:return ctypes.string_at(ptr.contents.CredentialBlob,ptr.contents.CredentialBlobSize).decode('utf-8')
 finally:api.CredFree(ptr)

def write_new_token(token):
 existing=read_token()
 if existing is not None:
  if existing!=token:raise RuntimeError('An Asgard MCP credential already exists and differs; refusing overwrite')
  return
 raw=token.encode('utf-8');blob=(ctypes.c_ubyte*len(raw)).from_buffer_copy(raw)
 cred=Credential();cred.Type=1;cred.TargetName=TARGET;cred.CredentialBlobSize=len(raw);cred.CredentialBlob=blob;cred.Persist=2;cred.UserName='asgard-mcp'
 if not api.CredWriteW(ctypes.byref(cred),0):raise ctypes.WinError(ctypes.get_last_error())
