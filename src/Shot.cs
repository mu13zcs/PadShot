using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Diagnostics;

public static class Gate {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder text,ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint n,INPUT[] p,int size);
    // This executable is built for x64.
    [StructLayout(LayoutKind.Explicit,Size=40)] struct INPUT {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort vk;
        [FieldOffset(10)] public ushort scan;
        [FieldOffset(12)] public uint flags;
    }
    public static string RunningDir(){
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")){
            if(key==null)return null;
            uint id; if(!uint.TryParse(Convert.ToString(key.GetValue("RunningAppID")),out id)||id==0)return null;
            string root=Convert.ToString(key.GetValue("SteamPath"));
            var libraries=new List<string>{root};
            string file=Path.Combine(root,@"steamapps\libraryfolders.vdf");
            if(File.Exists(file))foreach(Match m in Regex.Matches(File.ReadAllText(file),@"""path""\s+""([^""]+)"""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            foreach(string lib in libraries){
                string folder=Path.Combine(lib,"steamapps");
                string manifest=Path.Combine(folder,"appmanifest_"+id+".acf");
                if(!File.Exists(manifest)) continue;
                var name=Regex.Match(File.ReadAllText(manifest),@"""installdir""\s+""([^""]+)""").Groups[1].Value;
                if(name.Length==0||name.Contains("..")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;
                return Path.GetFullPath(Path.Combine(folder,"common",name));
            }
            return null;
        }
    }
    public static bool MatchGame(string dir,string exe){
        return !String.IsNullOrEmpty(dir)&&!String.IsNullOrEmpty(exe)&&exe.StartsWith(dir+@"\",StringComparison.OrdinalIgnoreCase)&&exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
    }
    public static IntPtr Target(){
        try{
            var window=GetForegroundWindow();int id;
            if(window==IntPtr.Zero||GetWindowThreadProcessId(window,out id)==0)return IntPtr.Zero;
            var handle=OpenProcess(0x1000,false,id);
            if(handle==IntPtr.Zero)return IntPtr.Zero;
            var path=new StringBuilder(2048);int len=path.Capacity;
            try {if(!QueryFullProcessImageName(handle,0,path,ref len))return IntPtr.Zero;}
            finally {CloseHandle(handle);}
            return MatchGame(RunningDir(),path.ToString())&&GetForegroundWindow()==window?window:IntPtr.Zero;
        }catch{return IntPtr.Zero;}
    }
    static bool Key(bool release){
        INPUT k=new INPUT{type=1,vk=0x2e,scan=0x53,flags=release?3u:1u};
        return SendInput(1,new INPUT[]{k},40)==1;
    }
    public static string Fire(IntPtr window) {
        if(window==IntPtr.Zero||Target()!=window)return "已拦截 · 前台不是当前 Steam 游戏";
        foreach(int k in new int[]{16,17,18,91,92,46})if(GetAsyncKeyState(k)<0)return "已跳过 · 有修饰键或 Delete 正在按下";
        if(GetForegroundWindow()!=window)return "已跳过 · 窗口切换";
        if(!Key(false))return "发送失败 · 请检查游戏权限";
        bool up;
        try { Thread.Sleep(68); } finally {up=Key(true)||Key(true);}
        return up?"已发送 Delete · 请查看 Steam 截图提示":"请按一下键盘 Delete 复位";
    }
}
public class Trigger {
    public const uint Sticks=0xC000,SelectStart=0x3000,Touch=0x20000;
    public static bool Decode(bool ds,byte[] b,out uint state){
        state=0;
        if(ds){
            if(b.Length<11||b[0]!=1)return false;
            state=(uint)((b[8]&240)|(b[9]<<8)|((b[10]&7)<<16));
            int d=b[8]&15;
            if(d<8)state|=(uint)new int[]{1,3,2,6,4,12,8,9}[d];
        }else{
            if(b.Length<24||b[0]!=2||b[1]!=0x25)return false;
            state=BitConverter.ToUInt32(b,8);
        }
        return true;
    }
    public bool ds;public uint mask;public int hold;
    long start=-1;bool armed;
    public Trigger(bool source,uint bits,int delay){ds=source;mask=bits;hold=delay;}
    public void Reset(){start=-1;armed=false;}
    public bool Step(uint state,long ms){
        if((state&mask)==0){armed=true;start=-1;return false;}
        if(!armed||(state&mask)!=mask){start=-1;return false;}
        if(start<0)start=ms;
        if(ms-start<hold)return false;
        armed=false;return true;
    }
}
