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
 Settings.StorageDirectory=Workspace.StorageDirectory=Path.Combine(Environment.CurrentDirectory,"bin","HoverTestSettings"); Directory.CreateDirectory(Settings.DataDir);var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());Theme.Init(app);
 // Use a fixed layout, independent of the desktop owner's settings and pins.
 Settings.Pins.Clear();
 Settings.Pins.Add("Probe|"+System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
 Settings.Pins.Add("System|"+Path.Combine(Environment.SystemDirectory,"notepad.exe"));
 Icons.Start();Settings.AutoHide=true;Settings.KeepOnDesktop=false;Settings.LiveGlass=true;Settings.ShowInCaptures=true;Settings.Magnify=true;
 Settings.MagnifySize=int.Parse(args[0]);Workspace.Data.ShowShelf=true;Glass.Lift(true);
 if(args.Length>1)Settings.DockPosition=int.Parse(args[1]);
 if(args.Length>2 && args[2]=="pressure") Sys.SetLoad(97,93,512);
 var dock=new DockWindow();dock.ShowActivated=false;dock.Show();Pump(820);
 var flags=BindingFlags.Instance|BindingFlags.NonPublic;
 var type=typeof(DockWindow);
 Func<string,object> get=name=>type.GetField(name,flags).GetValue(dock);
 var icons=(List<DockItem>)get("items");
 Action move=()=>type.GetMethod("StartLoop",flags).Invoke(dock,null);
 double slot=(double)get("slot"),h=(double)get("H");
 int errors=0;
 Action<bool,string> check=(ok,name)=>{Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)errors++;};
 Action<string> save=name=>{
 var panel=(FrameworkElement)dock.Content;
 var rtb=new System.Windows.Media.Imaging.RenderTargetBitmap((int)dock.Width,(int)dock.Height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
 rtb.Render(panel);
 var crop=Settings.DockPosition==0?new Int32Rect(Math.Max(0,(int)dock.Width/2-465),0,Math.Min(930,(int)dock.Width),(int)dock.Height):new Int32Rect(0,0,(int)dock.Width,(int)dock.Height);
 var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(rtb,crop)));
 using(var f=File.Create("bin/"+name+args[0]+"-"+Settings.DockPosition+".png"))png.Save(f);
 };
 var main=icons[2];
 // Deliberately deliver no WPF MouseEnter/MouseMove event.
 check((double)get("hide")>.98,"auto-hide reaches rest");
 dock.ProbePoint=new Point(main.X,h-10);Pump(100);
 check((double)get("hide")>.98,"motion away from the edge stays idle");
 dock.ProbePoint=new Point(main.X,h-1);Pump(135);
 check((bool)get("hovering") && (double)get("hide")<.45,"edge fallback reveals without mouse events");
 Console.WriteLine("height at 135ms="+(main.S*slot)+" hidden="+get("hide"));
 dock.ProbePoint=new Point(main.X,h-40);move();Pump(540);save("Hover");
 Console.WriteLine("size="+main.S*slot+" neighbour="+icons[1].S*slot+" icons="+icons.Count+" mouse="+get("lastHot"));
 check(get("lastHot")==main,"Shelf hit");
 var phys=type.GetMethod("ToWindow",flags);
 Func<DockItem,double,bool> hit=(item,y)=>{
 var point=(Point)phys.Invoke(dock,new object[]{new Point(item.CX,y)});
 DependencyObject over=dock.InputHitTest(point) as DependencyObject;
 while(over!=null && over!=item.Root)over=System.Windows.Media.VisualTreeHelper.GetParent(over);
 return over!=null;};
 check(hit(main,h-93),"raised artwork accepts input");
 check(hit(main,h-18),"base accepts input");
 var target=new Window{Width=200,Height=150,ShowActivated=false,ShowInTaskbar=false,Left=-4000,Top=-4000};target.Show();
 var testIcon=icons[3]; testIcon.Wins.Add(new WinInfo{Hwnd=new WindowInteropHelper(target).Handle});
 dock.ProbePoint=new Point(testIcon.X,h-32);move();Pump(240);
 var preview=(PreviewWindow)get("preview");check(!preview.IsVisible,"no premature preview");Pump(490);
 check(preview.IsVisible,"settled hover opens preview");
 dock.ProbePoint=new Point(icons[4].X,h-32);move();Pump(340);
 check(!preview.IsVisible,"preview exits");testIcon.Wins.Clear();target.Close();
 check((double)get("hide")<0.02,"revealed");
 bool sweep=true;
 foreach(var it in icons.Where(a=>!a.IsSep)){
  dock.ProbePoint=new Point(it.X,h-22);move();Pump(95);
  if(get("lastHot")!=it){Console.WriteLine("missed "+it.Name);sweep=false;}
 }
 check(sweep,"passes across all icons");Pump(400);save("Last");
 dock.ProbePoint=new Point(icons.Last().X,h-78);move();Pump(150);
 check((bool)get("hovering") && get("lastHot")==icons.Last(),"upper enlarged icon stays active");
 dock.ProbePoint=new Point(icons.Last().X,-30);move();Pump(760);
 check(!(bool)get("hovering") && (double)get("hide")>.98,"outside hides");
 for(int i=0;i<3;i++){
  dock.ProbePoint=new Point(main.X,h-1);Pump(145);
  check((bool)get("hovering") && (double)get("hide")<.35,"return from hidden "+i);
  dock.ProbePoint=new Point(main.X,h-34);Pump(100);
  check((bool)get("hovering"),"pointer crosses gap "+i);
  dock.ProbePoint=new Point(main.X,-30);
  // Wait for the final render tick, with a bounded deadline on busy desktops.
  for(int wait=0; wait<24 && ((double)get("hide")<=.98 || (bool)get("looping")); wait++) Pump(50);
  check((double)get("hide")>.98 && !(bool)get("looping"),"no idle rendering "+i);
 }
 dock.Close();app.Shutdown();return errors;
 }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}}
