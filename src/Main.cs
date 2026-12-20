using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Globalization;

class PadShot : Form {
    const string Title="鲲鹏截图助手";
    static string Settings=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PadShot.ini");
    static readonly Color ink=Color.FromArgb(19,40,65), teal=Color.FromArgb(0,111,108), muted=Color.FromArgb(75,94,116);
    readonly object sync=new object();
    readonly Stopwatch clock=Stopwatch.StartNew();
    NotifyIcon tray;
    Icon art;
    Label devices,info,tip,binding;
    ComboBox mode;
    Button learn,pause;
    System.Windows.Forms.Timer refresh;
    Trigger rule;
    bool recording,paused,loaded,quitting;
    uint raw,virt,first,down;
    int repeats;
    long until,next,deadline;
    string rawState="连接中",virtualState="连接中",message="等待试按";
    uint custom;
    bool customDS;
    int selected;
    bool testMode;
    static EventWaitHandle wake;
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static Icon Camera(){
        using(var b=new Bitmap(32,32))using(var g=Graphics.FromImage(b)){
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using(var br=new SolidBrush(teal))g.FillEllipse(br,0,0,32,32);
            g.FillRectangle(Brushes.White,5,10,22,15);g.FillRectangle(Brushes.White,11,7,10,5);
            using(var br=new SolidBrush(teal))g.FillEllipse(br,10,11,12,12);
            g.FillEllipse(Brushes.White,13,14,6,6);
            var h=b.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
        }
    }
    Label TextAt(string s,int x,int y,int w,int h,float size,Color c,bool bold=false){
        var l=new Label{Text=s,Location=new Point(x,y),Size=new Size(w,h),Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft};
        Controls.Add(l);return l;
    }
    Button Btn(string text,int x,int y,int w,bool main,Action action){
        var b=new Button{Text=text,Location=new Point(x,y),Size=new Size(w,37),BackColor=main?teal:Color.FromArgb(229,238,243),ForeColor=main?Color.White:ink,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>action(); Controls.Add(b);return b;
    }
    void LoadConfig(){
        try{
            var v=File.ReadAllLines(Settings);
            int v0=int.Parse(v[0]);uint m=uint.Parse(v[2]);
            if(v0<0||v0>4)return;
            if(m!=0&&(m&(m-1))==0){custom=m;customDS=v[1]=="DS";}
            selected=(v0>=3&&custom==0)?0:v0;
        }catch{}
    }
    void SaveConfig(){
        try{File.WriteAllLines(Settings,new[]{selected.ToString(),customDS?"DS":"KP",custom.ToString()});}
        catch{message="设置仅本次生效 · 请把程序放在可写目录";}
    }
    string CustomName(){return (customDS?"虚拟手柄":"鲲鹏原始键")+"  0x"+custom.ToString("X");}
    void ApplyRule(){
        if(selected==0)rule=new Trigger(true,Trigger.Sticks,180);
        else if(selected==1)rule=new Trigger(true,Trigger.SelectStart,100);
        else if(selected==2)rule=new Trigger(true,Trigger.Touch,600);
        else rule=new Trigger(customDS,custom,0);
        recording=false;
        next=clock.ElapsedMilliseconds+400;
    }
    void Select(int value){
        if(!loaded)return;
        lock(sync){
            if(value>=3 && (custom==0 || customDS!=(value==4))){
                selected=value;recording=false;rule=null;message="请点击“录入按键”，再单独按两次目标键";return;
            }
            selected=value;ApplyRule();message="已选好 · 可在这个窗口试按";SaveConfig();
        }
    }
    void Record(){
        lock(sync){
            if(recording){recording=false;message="已取消录入";return;}
            if(selected<3)mode.SelectedIndex=3;
            down=first=0;repeats=0;recording=true;until=clock.ElapsedMilliseconds+450;deadline=until+15000;
            message="松开所有按键，再按目标键两次，每次按住约半秒后松开";
        }
    }
    void Watch(bool ds,uint v,long now){
        if(now<until||ds!=(selected==4))return;
        if(v!=0){
            if((v&(v-1))!=0){down=0;message="一次只按一个键";until=now+400;return;}
            if(down==0)down=v;
            return;
        }
        if(down==0)return;
        if(down!=first){first=down;repeats=0;}
        down=0;until=now+160;
        if(++repeats<2){message="已识别一次 · 请再按一下同一个键并松开";return;}
        custom=first;customDS=ds;ApplyRule();message="录入成功 · 在此试按，确认其他键不会误触";SaveConfig();
    }
    void Status(bool ds,string s){
        lock(sync){
            s=s.StartsWith("已连接")?"已连接":s;
            if(ds){virtualState=s;virt=0;}else{rawState=s;raw=0;}
            if(rule!=null&&rule.ds==ds)rule.Reset();
        }
    }
    void Input(bool ds,byte[] b){
        uint v;if(!Trigger.Decode(ds,b,out v))return;
        lock(sync){
            long now=clock.ElapsedMilliseconds;
            if(ds)virt=v;else raw=v;
            if(recording){Watch(ds,v,now);return;}
            if(paused||rule==null||rule.ds!=ds||!rule.Step(v,now)||now<next)return;
            next=now+650;
            var at=GetForegroundWindow();
            if(at==IntPtr.Zero)return;
            try{BeginInvoke((Action)delegate{
                lock(sync){
                    if(paused||recording||clock.ElapsedMilliseconds-now>300)return;
                    string s=(Visible&&at==Handle)?"试按成功 · 未发出按键":testMode?"测试模式":Gate.Fire(at);
                    message=DateTime.Now.ToString("HH:mm:ss")+"  "+s;
                }
            });}catch(InvalidOperationException){}
        }
    }
    void UpdateStatus(){
        if(!testMode&&wake!=null&&wake.WaitOne(0)) Open();
        lock(sync){
            if(recording&&(clock.ElapsedMilliseconds>deadline||!Visible||GetForegroundWindow()!=Handle)){
                recording=false;message="录入未完成 · 可重试或选择双摇杆组合";
            }
            devices.Text="DualSense  "+virtualState+"      鲲鹏 70  "+rawState;
            learn.Text=recording?"取消录入":"录入按键";
            mode.Enabled=!recording;
            pause.Text=paused?"继续运行":"暂停";
            binding.Text=selected<3?new[]{"L3 + R3 按住约 0.2 秒 · 原游戏动作也会响应","Back + Start 同按约 0.1 秒 · 原游戏动作也会响应","Back 长按约 0.6 秒 · 需工坊将它映射为触摸板按下"}[selected]:
                rule==null?"尚未绑定，请单独按原来的截图背键。":"当前绑定  "+CustomName()+"    ·    轻按一次截一张";
            info.Text=message;
            tip.Text="实时试按    鲲鹏  "+raw.ToString("X8")+"      DualSense  "+virt.ToString("X6");
            string hint=Title+" · "+(paused?"已暂停":recording?"录入中":rule==null?"等待录入":selected<3?mode.Items[selected].ToString():"自定义键");
            if(tray.Text!=hint)tray.Text=hint;
        }
    }
    void Toggle(){lock(sync){paused=!paused;recording=false;if(rule!=null)rule.Reset();message=paused?"已暂停，暂不截图":"已恢复";}UpdateStatus();}
    void Open(){Show();WindowState=FormWindowState.Normal;Activate();}
    void MinimizeTray(){lock(sync){if(rule==null){mode.SelectedIndex=0;}recording=false;}Hide();}
    void Quit(){quitting=true;tray.Visible=false;Close();Application.ExitThread();}
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(!quitting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;MinimizeTray();}
        base.OnFormClosing(e);
    }
    public PadShot(bool test){
        testMode=test;LoadConfig();ApplyRule();
        Text=Title;StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.None;BackColor=Color.White;Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
        ClientSize=new Size(550,445);Icon=art=Camera();
        TextAt("手柄截图",25,15,215,42,24,ink,true);
        TextAt("STEAM   /   Delete",372,17,165,40,15,teal,true);
        devices=TextAt("",26,59,505,26,14,teal);
        TextAt("截图方式",26,97,250,26,15,ink,true);
        mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(27,132),Size=new Size(365,33),Font=new Font("Microsoft YaHei UI",16,GraphicsUnit.Pixel)};
        mode.Items.AddRange(new object[]{"双摇杆同时按下  ·  L3 + R3  约 0.2 秒","Back + Start  ·  同时按下约 0.1 秒","长按 Back  ·  触摸板按下约 0.6 秒","录入背键  ·  鲲鹏 70 原始按键","录入单键  ·  虚拟 DualSense"});
        Controls.Add(mode);mode.SelectedIndex=selected;mode.SelectedIndexChanged+=(s,e)=>Select(mode.SelectedIndex);
        learn=Btn("录入按键",404,127,119,false,Record);
        binding=TextAt("",26,171,500,26,14,muted);
        info=TextAt("",26,209,498,42,15,teal,true);
        tip=TextAt("",26,254,500,25,14,muted);
        TextAt("仅在 Steam 当前游戏前台发送 Delete。此窗口内可安全试按。\n录入时只按目标键两次，每次按住半秒再松开。若背键无信号，\n请改用双摇杆。关闭窗口会收至托盘，双击相机图标可恢复。",26,290,505,77,14,ink);
        Btn("收至托盘",26,384,166,true,MinimizeTray);
        pause=Btn("暂停",206,384,100,false,Toggle);Btn("退出助手",395,384,128,false,Quit);
        var menu=new ContextMenuStrip();
        menu.Items.Add("打开截图助手",null,(s,e)=>Open());
        menu.Items.Add("暂停 / 继续",null,(s,e)=>Toggle());menu.Items.Add("退出",null,(s,e)=>Quit());
        tray=new NotifyIcon{Icon=art,Text=Title,ContextMenuStrip=menu,Visible=!test};
        tray.DoubleClick+=(s,e)=>Open();
        var handle=Handle;var mh=mode.Handle;mode.SelectedIndex=selected;
        loaded=true;UpdateStatus();
        refresh=new System.Windows.Forms.Timer{Interval=110};refresh.Tick+=(s,e)=>UpdateStatus();refresh.Start();
        if(!test){
            Pad.Listen(true,s=>Status(true,s),b=>Input(true,b));
            Pad.Listen(false,s=>Status(false,s),b=>Input(false,b));
        }
    }
    protected override void Dispose(bool disposing){
        if(disposing){if(refresh!=null)refresh.Dispose();if(tray!=null)tray.Dispose();if(art!=null)art.Dispose();}
        base.Dispose(disposing);
    }
#if DIAG
    public void Preview(string path){
        foreach(Control child in Controls){var h=child.Handle;}
        using(var image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(path,System.Drawing.Imaging.ImageFormat.Png);}
    }
    public void Verify(){
        if(!testMode)return;
        if(mode.SelectedIndex!=0||rule.mask!=Trigger.Sticks)throw new Exception("default");
        mode.SelectedIndex=3;Record();
        var b=new byte[64];b[0]=2;b[1]=0x25;
        for(int i=0;i<2;i++){
            until=0;b[10]=8;Input(false,b);Input(false,b);b[10]=0;Input(false,b);
            if(i==0&&!recording)throw new Exception("early");
        }
        if(recording||custom!=0x80000||rule==null||rule.ds)throw new Exception("raw");
        mode.SelectedIndex=4;Record();
        b=new byte[64];b[0]=1;
        for(int i=0;i<2;i++){
            until=0;b[8]=0x18;Input(true,b);b[8]=8;Input(true,b);
        }
        if(recording||custom!=0x10||!rule.ds)throw new Exception("DS");
        Toggle();if(!paused)throw new Exception("pause");Toggle();
        selected=0;custom=0;LoadConfig();if(selected!=4||custom!=0x10)throw new Exception("restore");
        MinimizeTray();if(Visible)throw new Exception("tray");
        File.WriteAllText(@"work\verified.txt","OK");
    }
#endif
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
#if DIAG
        if(args.Length==1&&args[0]=="--preview"){Settings=@"work\preview-"+Guid.NewGuid().ToString()+".ini";using(var f=new PadShot(true)){f.Preview(@"work\preview.png");f.Verify();}return;}
#endif
        bool owner;
        using(wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KunpengPadShot_Show_01"))
        using(var mutex=new Mutex(true,@"Local\KunpengPadShot_5174_01",out owner)){
            if(!owner){if(args.Length==0)wake.Set();return;}
            using(var win=new PadShot(false)){
                if(args.Length==0||args[0]!="--tray")win.Show();
                Application.Run();
            }
        }
    }
}
