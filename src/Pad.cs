using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using Microsoft.Win32.SafeHandles;
using System.IO;

public static class Pad {
    [StructLayout(LayoutKind.Sequential)] struct Entry {public IntPtr h; public uint type;}
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] Entry[] list,ref uint count,uint size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, StringBuilder data, ref uint size);
    [DllImport("kernel32.dll", SetLastError=true,CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sec,uint mode,uint attr,IntPtr template);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out IntPtr data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,[Out] ushort[] caps);
    public static IEnumerable<string> Paths(bool ds) {
        uint n=0, sz=(uint)Marshal.SizeOf(typeof(Entry));
        GetRawInputDeviceList(null,ref n,sz);
        var l=new Entry[n]; if(GetRawInputDeviceList(l,ref n,sz)==uint.MaxValue) yield break;
        foreach(var i in l) {
            if(i.type!=2) continue;
            uint len=1024; var b=new StringBuilder(1024);
            if(GetRawInputDeviceInfo(i.h,0x20000007,b,ref len)==uint.MaxValue) continue;
            string p=b.ToString().ToUpperInvariant();
            if(p.Contains(ds?@"HID#VID_054C&PID_0CE6":@"HID#VID_20BC&PID_5174&MI_01&COL01")) yield return b.ToString();
        }
    }
    public static void OpenPad(bool ds,Action<string> status,Action<byte[]> report) {
        foreach(var path in Paths(ds)) {
            using(var h=CreateFile(path,0x80000000,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                if(h.IsInvalid){status("无法读取 "+Marshal.GetLastWin32Error());continue;}
                IntPtr data; if(!HidD_GetPreparsedData(h,out data))continue;
                var caps=new ushort[40]; int ret=HidP_GetCaps(data,caps);HidD_FreePreparsedData(data);
                if(ret<0||caps[2]<2||caps[2]>1024) continue;
                status("已连接 "+caps[1].ToString("X4")+":"+caps[0].ToString("X4")+" / "+caps[2]);
                using(var f=new FileStream(h,FileAccess.Read,caps[2],false)) {
                    var buf=new byte[caps[2]];
                    while(f.Read(buf,0,buf.Length)==buf.Length) report(buf);
                }
            }
        }
    }
    public static void Listen(bool ds,Action<string> status,Action<byte[]> report) {
        new Thread(delegate(){
            for(;;) {
                try {OpenPad(ds,status,report);status("等待连接");} catch(Exception e) {status("已断开 "+e.GetType().Name);}
                Thread.Sleep(1500);
            }
        }){IsBackground=true}.Start();
    }
}
