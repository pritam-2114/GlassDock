using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Reflection;
using System.Runtime.InteropServices;
namespace OpenDock {
class Probe {
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr a,IntPtr b);
 static void Pump(int ms){
 var f=new System.Windows.Threading.DispatcherFrame();var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
 t.Tick+=delegate{t.Stop();f.Continue=false;};t.Start();System.Windows.Threading.Dispatcher.PushFrame(f);
 }
 [STAThread] static int Main(string[] args){
 try{
 Settings.StorageDirectory=Workspace.StorageDirectory=Path.Combine(Environment.CurrentDirectory,"bin","FinderTestSettings"); Directory.CreateDirectory(Settings.DataDir);var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());Theme.Init(app);
 Settings.OpenAnimation=false;Settings.MacTop=false;Settings.LiveGlass=true;Settings.ShowInCaptures=true;
 Glass.Lift(true);
 Glass.Init();Settings.OpenAnimation=Settings.CloseAnimation=Settings.MinimizeAnimation=Settings.AppGenie=true;
 if(args.Length!=0){
 var other=new Window{Title="GlassDock animation test",Width=400,Height=250,Left=312,Top=155,Background=System.Windows.Media.Brushes.SlateBlue};
 other.Content=new TextBlock{Text="Window animation test",Margin=new Thickness(22),Foreground=System.Windows.Media.Brushes.White};
 other.Closed+=delegate{app.Shutdown();};
 var limit=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(40)};
 limit.Tick+=delegate{limit.Stop();other.Close();};limit.Start();app.Run(other);return 0;
 }
 int errors=0;
 Action<bool,string> check=(ok,name)=>{Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)errors++;};
 WindowFx.Warm();Pump(400);check(!WindowFx.Busy,"warm overlay released");
 Func<MacWindow> create=()=>new MacWindow{Width=475,Height=290,Left=320,Top=208,Title="GlassDock transition test",ShowInTaskbar=false};
 for(int i=0;i<3;i++){
 var w=create();w.Show();Pump(85);
 check(WindowFx.Busy,"open "+i);
 if(i==0){Pump(370);check(!WindowFx.Busy && !Native.IsCloaked(new WindowInteropHelper(w).Handle),"open revealed");}
 w.Close();check(WindowFx.Busy,"close "+i);
 Pump(i==2?410:60);
 }
 check(!WindowFx.Busy,"rapid transitions finished");
 var mac=create();mac.Show();Pump(480);
 var own=new WindowInteropHelper(mac).Handle;
 mac.AnimatedMinimize();Pump(150);check(WindowFx.Reverse(own),"reverse internal window");
 Pump(550);check(mac.WindowState!=WindowState.Minimized && !Native.IsCloaked(own) && !WindowFx.Busy,"reversed internal window visible");
 mac.AnimatedMinimize();Pump(600);check(mac.WindowState==WindowState.Minimized&&!WindowFx.Busy,"internal window minimized");
 Native.Activate(own);Pump(140);check(WindowFx.Busy,"internal restore in progress");Pump(560);
 check(mac.WindowState!=WindowState.Minimized&&!Native.IsCloaked(own)&&!WindowFx.Busy,"internal restored");mac.Close();Pump(300);
 var folder=System.IO.Directory.CreateDirectory(Path.Combine(Settings.DataDir,"Focus probe")).FullName;
 var finder=new FinderWindow(folder);finder.Present();Pump(220);
 var fh=new WindowInteropHelper(finder).Handle;
 check(!Native.IsCloaked(fh) && FinderWindow.Reveal(folder+"\\") && App.Finders.Count==1,"Finder opens live and reuses the folder");
 finder.WindowState=WindowState.Minimized;Pump(140);
 check(FinderWindow.Reveal(folder),"minimized folder was found");Pump(650);
 check(!Native.IsIconic(fh) && !Native.IsCloaked(fh) && !WindowFx.Busy,"Finder restored");
 finder.AnimatedMinimize();Pump(110);
 check(FinderWindow.Reveal(folder),"folder request interrupts minimize");Pump(100);
 check(!Native.IsIconic(fh) && !Native.IsCloaked(fh) && !WindowFx.Busy,"folder request wins over pending minimize");
 finder.Close();Pump(350);
 var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName,"child"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden});
 IntPtr h=IntPtr.Zero;
 for(int n=0;n<40;n++){Pump(75);proc.Refresh();h=proc.MainWindowHandle;if(h!=IntPtr.Zero)break;}
 if(h!=IntPtr.Zero){
 App.Wins.Add(new WinInfo{Hwnd=h,Pid=(uint)proc.Id});
 // Login-sensitive apps animate only on deliberate dock actions.
 App.Wins[0].Exe=@"C:\Apps\ChatGPT.exe";
 Sys.SetLoad(92,88,600);
 AppEffects.Minimize(h);Pump(95);check(WindowFx.Busy,"dock effect under load for a login-sensitive app");Pump(560);
 AppEffects.Restore(h);Pump(95);check(WindowFx.Busy,"restore under load");Pump(700);
 check(!Native.IsIconic(h)&&!WindowFx.Busy,"live restore completed");
 for(int i=0;i<3;i++)Sys.SetLoad(20,45,4096);
 App.Wins[0].Exe=null;
 // Use the real capture and transitions exclusively with this test window.
 Pump(300);var capture=typeof(AppEffects).GetMethod("Capture",BindingFlags.NonPublic|BindingFlags.Static);
 capture.Invoke(null,new object[]{h,true});Pump(450);
 var cache=(IDictionary)typeof(AppEffects).GetField("shots",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
 check(cache.Contains(h),"external thumbnail captured");
 AppEffects.Minimize(h);Pump(130);check(WindowFx.Busy,"external minimize began");Pump(640);
 check(Native.IsIconic(h)&&!WindowFx.Busy,"external minimized");
 var gone=typeof(AppEffects).GetMethod("OnGone",BindingFlags.NonPublic|BindingFlags.Static);
 gone.Invoke(null,new object[]{h});check(cache.Contains(h),"hide retains minimized snapshot");
 AppEffects.Restore(h);check(WindowFx.Busy,"restore animation began");Pump(920);check(!Native.IsIconic(h)&&!WindowFx.Busy,"external restored");
 var item=new DockItem();item.Wins.Add(App.Wins[0]);
 var focus=typeof(DockWindow).GetMethod("FocusApp",BindingFlags.NonPublic|BindingFlags.Static);
 Action toggle=()=>focus.Invoke(null,new object[]{item});
 // A click on an inactive application brings it forward. Establish which
 // window owns focus before testing a click intended to minimize it.
 Action startMinimize=()=>{
    if(Native.GetForegroundWindow()!=h){Native.SetForegroundWindow(h);Pump(100);}
    check(Native.GetForegroundWindow()==h,"test window in front before minimize");
    toggle();
 };
 Native.Activate(h);Pump(115);
 capture.Invoke(null,new object[]{h,true});Pump(210);
 toggle();Pump(120);toggle();Pump(480);
 check(!WindowFx.Busy&&!Native.IsIconic(h),"cached dock reverse");
 cache.Clear();Native.Activate(h);Pump(130);
 var host=new Window{Top=-3000,Left=-5000,ShowInTaskbar=false,ShowActivated=false,Height=360,Width=390};
 host.Show();
 using(var live=new PreviewWindow.LiveThumbnail(h)){
   live.Attach(new WindowInteropHelper(host).Handle);
   check(live.Draw(new Rect(12,15,300,210),1),"Windows accepted live thumbnail from test app");
 }
 host.Close();
 for(int cycle=0;cycle<3;cycle++){
    startMinimize();check(WindowFx.Busy,"uncached dock minimize "+cycle);Pump(530);
    check(Native.IsIconic(h)&&!WindowFx.Busy,"minimized "+cycle);
    if(cycle==0){
     var test=new Window{Top=-3000,Left=-5000,ShowActivated=false,ShowInTaskbar=false,Height=360,Width=390};
     test.Show();using(var live=new PreviewWindow.LiveThumbnail(h)){
        live.Attach(new WindowInteropHelper(test).Handle);
        check(live.Draw(new Rect(12,15,300,210),1),"Windows accepted minimized thumbnail");
     }test.Close();
    }
    toggle();check(WindowFx.Busy,"uncached dock restore "+cycle);Pump(560);
    check(!Native.IsIconic(h)&&!WindowFx.Busy,"restored "+cycle);
 }
 startMinimize();Pump(145);toggle();Pump(500);
 check(!WindowFx.Busy&&!Native.IsIconic(h),"second click reverses minimize");
 startMinimize();Pump(520);toggle();Pump(120);toggle();Pump(530);
 check(!WindowFx.Busy&&Native.IsIconic(h),"second click reverses restore");
 toggle();Pump(540);check(!Native.IsIconic(h)&&!WindowFx.Busy,"normal click works after reversals");
 typeof(AppEffects).GetField("hover",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,new System.Windows.Threading.DispatcherTimer());
 capture.Invoke(null,new object[]{h,true});Pump(320);
 uint owner;Native.GetWindowThreadProcessId(h,out owner);
 if(owner==proc.Id)Native.RequestClose(h);
 Pump(130);gone.Invoke(null,new object[]{h});check(WindowFx.Busy,"requested external close animates away from top corner");Pump(380);
 check(!WindowFx.Busy,"overlay released");
 }else check(false,"test child unavailable");
 app.Shutdown();return errors;
 }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}}
