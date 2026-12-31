using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Documents;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Reflection;
using System.Runtime.InteropServices;
namespace OpenDock {
class Probe {
 static void Pump(int ms){
 var f=new System.Windows.Threading.DispatcherFrame();var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
 t.Tick+=delegate{t.Stop();f.Continue=false;};t.Start();System.Windows.Threading.Dispatcher.PushFrame(f);
 }
 [STAThread] static int Main(string[] args){
 try{
 Settings.StorageDirectory=Workspace.StorageDirectory=Path.Combine(Environment.CurrentDirectory,"bin","FinderTestSettings"); Directory.CreateDirectory(Settings.DataDir);var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());Theme.Init(app);
 Settings.OpenAnimation=false;Settings.MacTop=false;Settings.LiveGlass=true;Settings.ShowInCaptures=true;
 Glass.Lift(true);

 Settings.DynamicIsland=true;Settings.ShowMenuBar=true;Settings.MenuBarHeight=21;
 bool media=args.Contains("--media");
 if(media){NowPlaying.Start();Pump(1100);if(!NowPlaying.Active)throw new InvalidOperationException("No media session");}
 var win=new IslandWindow();win.Place();win.Left=60;win.Top=90;win.Update();Pump(350);
 var flags=BindingFlags.Instance|BindingFlags.NonPublic;
 var shape=(System.Windows.Shapes.Rectangle)typeof(IslandWindow).GetField("shape",flags).GetValue(win);
 var rim=AdornerLayer.GetAdornerLayer(shape).GetAdorners(shape).OfType<GlassRim>().Single();
 var method=typeof(IslandWindow).GetMethod("Morph",flags);
 Action<double,double,double> morph=(w,h,r)=>method.Invoke(win,new object[]{new Size(w,h),r});
 int fails=0;
 Action<string,bool> check=(name,settled)=>{
    int w=(int)Math.Ceiling(rim.ActualWidth),h=(int)Math.Ceiling(rim.ActualHeight);
    double r=Math.Min(shape.RadiusX,Math.Min(w,h)*.5);
    var target=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
    var canvas=new DrawingVisual();
    using(var dc=canvas.RenderOpen()){
       var drawing=VisualTreeHelper.GetDrawing(rim);
       if(drawing!=null)dc.DrawDrawing(drawing);
    }
    target.Render(canvas);
    byte[] pixels=new byte[w*h*4];target.CopyPixels(pixels,w*4,0);
    int outside=0,edge=0;
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
       if(pixels[(y*w+x)*4+3]<16)continue;
       double dx=Math.Max(0,r-Math.Min(x+.5,w-x-.5));
       double dy=Math.Max(0,r-Math.Min(y+.5,h-y-.5));
       if(dx*dx+dy*dy>(r+1)*(r+1))outside++;
       edge++;
    }
    bool matched=false;
    var frame=typeof(GlassRim).GetField("frame",flags).GetValue(rim);
    if(frame!=null){
       var box=frame.GetType().GetField("Box").GetValue(frame);
       matched=(int)box.GetType().GetField("W").GetValue(box)==Math.Round(shape.ActualWidth)
            && (int)box.GetType().GetField("H").GetValue(box)==Math.Round(shape.ActualHeight);
    }
    bool ok=outside==0 && edge>0 && (!settled || matched);
    if(!ok)fails++;
    Console.WriteLine("{0} {1} {2}x{3} r={4:F1} outside={5} edge={6} match={7}",ok?"PASS":"FAIL",name,w,h,r,outside,edge,matched);
    if(args.Contains("--save")){
       var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));
       using(var f=File.Create("bin/Island-"+name+".png"))enc.Save(f);
    }
 };
 if(media){
    var expanded=typeof(IslandWindow).GetField("expanded",flags);
    var body=(Grid)typeof(IslandWindow).GetField("body",flags).GetValue(win);
    foreach(bool open in new[]{true,false,true,false}){
        expanded.SetValue(win,open);win.Update();Pump(920);
        check(open?"mediaOpen":"mediaClosed",true);
        if(shape.ActualWidth!=(open?372:96) || body.Children.Count==0 || body.Children[0].Opacity<.99)fails++;
        if(args.Contains("--save"))win.Save(open?"bin/MediaOpen.png":"bin/MediaClosed.png");
    }
    win.Close();app.Shutdown();return fails==0?0:1;
 }
 morph(96,20,10);Pump(830);check("compact",true);
 morph(372,128,32);Pump(160);check("opening",false);Pump(125);check("spring",false);
 Pump(700);check("player",true);
 morph(96,20,10);Pump(155);check("closing",false);
 morph(372,128,32);Pump(120);check("reverse",false);
 morph(280,76,30);Pump(220);check("timer",false);Pump(680);check("timerRest",true);
 morph(196,34,17);Pump(780);check("peek",true);
 morph(52,20,10);Pump(800);check("idle",true);
 win.Close();app.Shutdown();return fails==0?0:1;
 }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}
}
