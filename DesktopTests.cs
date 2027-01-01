using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Collections.Generic;
namespace OpenDock {
  class DesktopTests {
    static void Check(bool ok,string msg){ if(!ok)throw new Exception(msg); Console.WriteLine("PASS "+msg); }
    static void Save(FrameworkElement v,string output) {
        int w=(int)Math.Round(v.ActualWidth),h=(int)Math.Round(v.ActualHeight);
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(v); var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var fs=File.Create(output)) png.Save(fs);
    }
    static void Pump(int ms) {
        var frame=new System.Windows.Threading.DispatcherFrame();
        var timer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=delegate { timer.Stop();frame.Continue=false; };
        timer.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);
    }
    [STAThread] static int Main(){
        try {
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            Settings.MacTop=false; Settings.LiveGlass=false; Settings.Appearance=2;
            Theme.Init(app);
            Sys.SetLoad(96,50,4096);
            Check(Sys.Conserve,"heavy CPU reduces decorative work");
            Sys.SetLoad(10,40,4096); Sys.SetLoad(10,40,4096); Sys.SetLoad(74,40,4096);
            Check(Sys.Conserve,"short CPU dips cannot flicker between modes");
            for(int i=0;i<3;i++) Sys.SetLoad(10,40,4096);
            Check(!Sys.Conserve,"normal responsiveness returns after recovery");
            Sys.SetLoad(18,90,710);
            Check(Sys.Conserve,"low available RAM limits thumbnail memory");
            for(int i=0;i<3;i++) Sys.SetLoad(10,40,4096);
            Check(Windows.NativeFrame(@"C:\Apps\ChatGPT.exe") && Windows.NativeFrame(@"D:\Tools\CODEX.EXE"),"native frame across ChatGPT sign-in windows");
            Check(!Windows.NativeFrame(@"C:\Apps\OtherChatGPT.exe") && !Windows.NativeFrame((string)null),"unrelated applications retain window effects");
            Settings.TrafficLights=false;
            TrafficLights.Start();
            Check(typeof(TrafficLights).GetField("sweep", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null)==null,"disabled controls install no polling timer");
            Check(GlassRim.Smooth(120,124)==120,"small color noise does not trigger a flash");
            Check(GlassRim.Smooth(0,255)<=42 && GlassRim.Smooth(255,0)>=213,"both directions limit abrupt reflection changes");
            byte eased=0;
            for(int i=0;i<12;i++)eased=GlassRim.Smooth(eased,255);
            Check(eased>=250,"stable new colors converge without remaining dim");
            Settings.LiveGlass=true;
            Func<string,Color> paneColor=hex=>((SolidColorBrush)Glass.WallpaperPane(Theme.B(hex),new Rect(0,0,300,50))).Color;
            Check(paneColor("#07242734").A==158,"dark glass lets more background through");
            Check(paneColor("#07F6F6F6").A==194,"pale glass keeps its contrast");
            Check(paneColor("#D8242734").A==216,"stronger tint preference still takes priority");
            Settings.LiveGlass=false;
            var wifi1=new Sys.WifiState {HasAdapter=true};
            var wifi2=new Sys.WifiState {HasAdapter=true};
            Check(!WifiPanel.SameNetworks(null,wifi1),"first scan replaces network placeholder");
            Check(WifiPanel.SameNetworks(wifi1,wifi2),"unchanged empty Wi-Fi list keeps the existing layout");
            wifi1.Nets.Add(new Sys.WifiNet {Ssid="Test", Signal=80});
            wifi2.Nets.Add(new Sys.WifiNet {Ssid="Test", Signal=80});
            Check(WifiPanel.SameNetworks(wifi1,wifi2),"equivalent Wi-Fi scans reuse their rows");
            wifi2.Nets[0].Secure=true;
            Check(!WifiPanel.SameNetworks(wifi1,wifi2),"Wi-Fi security changes refresh the join action");
            var origin=new Point(20,30);
            var strip=new byte[10*32*4];
            var rows=TitleBarPicture.EdgeRows(strip,10,32);
            Check(rows!=null && rows[64]==0 && rows[67]==255,"black title bar supplies an opaque black background");
            for(int y=0;y<32;y++)for(int x=0;x<10;x++)strip[4*(y*10+x)]=(byte)(120+y);
            Check(TitleBarPicture.EdgeRows(strip,10,32)[64]==136,"title-bar gradient follows the source row");
            strip[4*(16*10+5)]=0;
            Check(TitleBarPicture.EdgeRows(strip,10,32)==null,"text and icons cannot smear across the controls");
            var buttons=new byte[140*32*4];
            for(int y=0;y<32;y++)for(int x=95;x<140;x++)buttons[4*(y*140+x)+2]=220;
            var clean=TitleBarPicture.Clean(buttons,140,32,false,false,true);
            Check(clean.Pixels[4*(16*140+139)+2]==0,"red hover highlight removed through the last covered pixel");
            var testFile=Path.Combine(Path.GetTempPath(),"GlassDock test "+Guid.NewGuid().ToString("N")+" ①.txt");
            File.WriteAllText(testFile,"GlassDock local drag test");
            try {
                var shellData=FileDrag.ShellData(testFile);
                try {
                    var native=new DataObject(shellData);
                    Check(native.GetDataPresent(DataFormats.FileDrop,false) &&
                          ((string[])native.GetData(DataFormats.FileDrop,false)).Single()==testFile,
                          "Explorer drag exposes the original Unicode path to Windows file targets");
                } finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(shellData); }
            } finally { File.Delete(testFile); }
            Check(!StackWindow.DragStarted(origin,origin),"Downloads click stays a click");
            Check(StackWindow.DragStarted(origin,new Point(20+SystemParameters.MinimumHorizontalDragDistance,30)) &&
                  StackWindow.DragStarted(origin,new Point(20,30-SystemParameters.MinimumVerticalDragDistance)),
                  "Downloads drag threshold works horizontally and vertically");
            foreach(var path in new[]{@"C:\Example\A file ①.txt",@"C:\Example\Folder with spaces"}){
                var payload=StackWindow.FilePayload(path);
                Check(payload.GetDataPresent(DataFormats.FileDrop) &&
                      ((string[])payload.GetData(DataFormats.FileDrop)).Single()==path,
                      "Downloads Windows drop payload "+Path.GetFileName(path));
            }
            var glass = new Border();
            glass.Resources["Fg"]=Brushes.White;
            Liquid.Ink(glass,1); Liquid.Ink(glass,0); Liquid.Ink(glass,1);
            Check(glass.Resources["Fg"] is SolidColorBrush,"frozen Downloads brush replacement");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            long actual=(long)shell.NameSpace(10).Items().Count;
            Check(actual==Launcher.TrashCount(),"Recycle Bin count agrees with Explorer (read-only)");
            Check(Launcher.IsTaskManager(System.IO.Path.Combine(Environment.SystemDirectory,"taskmgr.exe")),"Task Manager target");
            var testApps=new List<TrayApp> { new TrayApp{Name="iPhone Connect"},new TrayApp{Name="IPhoneConnect"},new TrayApp{Name="Another app"} };
            Tray.AddPhone(testApps,true);
            Check(testApps.Count==2 && testApps.Count(Tray.IsPhone)==1 && testApps[0].TrayInvoke!=null,"one working iPhone Connect entry across discovery paths");
            var noPhone=new List<TrayApp>();
            Tray.AddPhone(noPhone,false);
            Check(noPhone.Count==0,"no phantom phone when stopped");
            int left=0,right=0,middle=0;
            Check(Tray.ValidTrayPoint(20,60) && Tray.ValidTrayPoint(20,140),"overflow rows remain clickable below the startup toolbar height");
            var oled=ColorProfiles.Presets[2];
            byte[] sample={27,23,0,255};
            ColorProfiles.RestoreSample(sample,oled);
            var matrix=ColorProfiles.Matrix(oled);
            var targetRgb=new double[]{0,23,27};
            for(int ch=0;ch<3;ch++) {
                double rendered=255*matrix[20+ch];
                for(int k=0;k<3;k++) rendered+=sample[2-k]*matrix[5*k+ch];
                Check(Math.Abs(rendered-targetRgb[ch])<=1 && sample[3]==255,"OLED title bar matches adjacent channel "+ch);
            }
            Check(!Tray.ValidTrayPoint(-1,20) && !Tray.ValidTrayPoint(0,32768),"invalid packed toolbar coordinates rejected");
            var merged=new List<TrayApp> {new TrayApp {Name="Physical memory: 57.353%",FromTray=true,
                TrayInvoke=()=>left++,TrayMenu=()=>right++,TrayMiddle=()=>middle++}};
            Tray.MergeTray(merged,new TrayApp {Name="Mem Reduct",Exe=@"C:\Program Files\Mem Reduct\memreduct.exe"});
            Check(merged.Count==1 && merged[0].Name=="Mem Reduct" && merged[0].Detail=="57.353%","one memory row with tray percentage");
            merged[0].Open(); merged[0].TrayMenu(); merged[0].TrayMiddle();
            Check(left==1 && right==1 && middle==1,"memory row keeps all three native actions");
            merged.Add(new TrayApp{Name="iPhone Connect",TrayMenu=()=>right++});
            Tray.AddPhone(merged,true);
            Check(merged.Count==2 && Tray.IsPhone(merged[0]) && merged[0].TrayMenu!=null,"phone first with Windows right-click menu");
            Outside.Init();
            var desktop=new Rect(5,26,1356,737);
            var parent=new Rect(940,25,316,300);
            var selected=new Rect(946,119,304,27);
            Check(TrayPopup.Position(parent,selected,new Size(243,267),desktop,5)==new Point(692,119),"Bluetooth-size menu opens to the left at its selected row");
            Check(TrayPopup.Position(new Rect(14,25,316,400),selected,new Size(260,450),desktop,5)==new Point(335,119),"left-edge panel opens a tray menu on its right");
            Check(TrayPopup.Position(parent,new Rect(946,672,304,27),new Size(260,450),desktop,5)==new Point(675,313),"tall tray menu stays in work area");
            Check(TrayPopup.Position(new Rect(-350,20,316,320),new Rect(-344,97,300,27),new Size(240,300),new Rect(-1361,25,1356,737),5)==new Point(-595,97),"tray placement on negative-coordinate display");
            Check(TrayPopup.Position(parent,selected,new Size(1500,1100),desktop,5)==desktop.TopLeft,"oversize popup keeps top and left reachable");
            var toggle=new Border {Width=32,Height=22,Background=Brushes.SlateGray};
            var owner=new Window { Topmost=true, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                ShowActivated=false,ShowInTaskbar=false, Content=toggle,Width=32,Height=22,Left=40,Top=54 };
            owner.Show();
            var menu=new BackgroundAppsWindow(toggle);
            for(int i=0;i<28;i++) menu.Rows.Children.Add(menu.AppRow(new TrayApp {Name="Example app "+i, TrayInvoke=()=>left++, TrayMenu=()=>right++}));
            var area=new Rect(0,0,800,328);var at=new Point(200,90);
            menu.OpenAt(at,area);Pump(180);
            var frame=(Border)menu.Content;
            Func<Rect,bool> delayed=null;
            var idle=menu.AppRow(new TrayApp {Name="Slow tray",FromTray=true,TrayInvoke=()=>left++,DispatchTray=(key,popup)=>delayed=popup.Prepare});
            menu.Rows.Children.Add(idle);
            idle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(menu.IsVisible && menu.ActualHeight<=240 && menu.Scroll.ScrollableHeight>0,"long background list scrolls within work area");
            var center=frame.PointToScreen(new Point(frame.ActualWidth/2,frame.ActualHeight/2));
            Outside.DismissOutside(new Native.POINT {X=(int)center.X,Y=(int)center.Y});
            Check(menu.IsVisible,"press inside panel stays inside");
            for(int i=0;i<2;i++) {
                var appRow=(Button)menu.Rows.Children[i];
                var peer=new System.Windows.Automation.Peers.ButtonAutomationPeer(appRow);
                ((System.Windows.Automation.Provider.IInvokeProvider)peer).Invoke();
                for(int tick=0;tick<20 && left<i+2;tick++) Pump(25);
                Pump(60);
                Check(menu.IsVisible && left==i+2 && right==1,"app action runs once and panel remains open "+(i+1));
            }
            Outside.DismissOutside(new Native.POINT {X=1,Y=1});
            Check(delayed!=null && !delayed(new Rect(0,0,40,40)),"late tray command canceled after panel closes");
            Check(!menu.IsVisible && left==3 && right==1,"outside press closes panel without invoking any app");
            for(int repeat=0;repeat<2;repeat++) {
                menu=new BackgroundAppsWindow(toggle);
                menu.OpenAt(at,area);Pump(60);
                var dots=toggle.PointToScreen(new Point(16,11));
                Outside.DismissOutside(new Native.POINT {X=(int)dots.X,Y=(int)dots.Y});
                Check(menu.IsVisible,"toggle waits for release "+(repeat+1));
                menu.Close();
            }
            owner.Close();
            var pin1=new DockItem {Pinned=true};
            var pin2=new DockItem {Pinned=true,PWant=0};
            var sep=new DockItem {Kind="sep"};
            var pins=new List<DockItem> {pin2,pin1,sep};
            DockWindow.RestoreDrag(pins,pin2,1);
            Check(pins.SequenceEqual(new[]{pin1,pin2,sep}) && pin2.PWant==1 && pin2.Pinned,"interrupted drag restores pin order and presence");
            DockWindow.RestoreDrag(pins,pin1,12);
            Check(pins.Last()==sep && pins[1]==pin1,"canceled drag stays before separator after other apps exit");
            var panel=new StackPanel {Orientation=Orientation.Horizontal, Background=Theme.B("#252529")};
            var order=WindowLights.Order;
            Check(order.SequenceEqual(new[]{1,2,0}), "right-side order");
            foreach(var sign in new[]{false,true}) {
                var lights=new WindowLights(WindowLights.Diameter,order){Margin=new Thickness(13,9,13,9)};
                lights.Show(true,true,sign,false,0);
                panel.Children.Add(lights);
                for(int i=0;i<3;i++) Check((int)lights.Row.At(new Point(6+i*19.71,6))==order[i],"hit "+order[i]);
            }
            panel.Measure(new Size(300,40));panel.Arrange(new Rect(panel.DesiredSize));panel.UpdateLayout();
            Save(panel,"bin/controls-test.png");
            var screens=new List<Window>(); var handles=new List<IntPtr>();
            foreach(string title in new[]{"Research notes and project files","Weekly plan and meeting notes"}) {
                var win=new Window{Title=title,Background=Brushes.Gray,Width=640,Height=360,Left=-6000,Top=-6000,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None};
                screens.Add(win);win.Show();handles.Add(new WindowInteropHelper(win).Handle);
            }
            var preview=new PreviewWindow();
            var icon = new DrawingImage(new GeometryDrawing(Brushes.DodgerBlue,null,new RectangleGeometry(new Rect(0,0,24,24),6,6)));
            preview.ShowFor(new DockItem {Kind="app"},handles,icon,new Point(-4400,-4180),0,new Rect(-5000,-4800,1366,747));
            var pane=(Border)preview.Content;var row=(StackPanel)pane.Child;
            Check(row.Children.Count==2,"two window cards");
            Check(preview.ActualWidth<600 && preview.ActualHeight<230,"fits 1366x768");
            Check(row.Children.Cast<Border>().All(c=>((Grid)((StackPanel)c.Child).Children[1]).Children[1].Visibility==Visibility.Hidden),"both live DWM thumbnails attached");
            Save(preview,"bin/previews-test.png");
            preview.Close2(); Check(row.Children.Count==0,"preview cleanup");
            preview.ShowFor(new DockItem {Kind="app"},handles,icon,new Point(-4400,-4180),0,new Rect(-5000,-4800,1366,747));
            Check(row.Children.Count==2,"second hover opens cleanly");
            screens[0].Title="Edited";
            preview.SyncWindows(handles.AsEnumerable().Reverse().ToList());
            var head=(DockPanel)((StackPanel)((Border)row.Children[0]).Child).Children[0];
            Check(((TextBlock)head.Children[head.Children.Count-1]).Text=="Edited","preview stays put and title updates");
            Check(System.Windows.Automation.AutomationProperties.GetName(head.Children.OfType<Button>().Single())=="Close Edited","close label follows the window title");
            preview.SyncWindows(handles.Skip(1).ToList());
            Check(row.Children.Count==1 && (IntPtr)((Border)row.Children[0]).Tag==handles[1],"removed window disappears");
            preview.SyncWindows(new List<IntPtr>());
            Check(!preview.IsVisible && row.Children.Count==0,"last closed window dismisses preview");
            preview.Close2();
            preview.ShowFor(new DockItem {Kind="app"},handles,icon,new Point(-4400,-4180),0,new Rect(-5000,-4800,350,747));
            preview.StepPage(1);
            Check(row.Children.Count==1 && (IntPtr)((Border)row.Children[0]).Tag==handles[1],"preview page two");
            var extra=new Window{Title="Third page",Width=400,Height=300,Left=-6000,Top=-6000,ShowActivated=false,ShowInTaskbar=false};
            extra.Show();
            var third=new WindowInteropHelper(extra).Handle;
            preview.SyncWindows(handles.Concat(new[]{third}).ToList());
            Check(row.Children.Count==1 && (IntPtr)((Border)row.Children[0]).Tag==handles[1],"new window keeps current preview page");
            preview.StepPage(1);
            preview.SyncWindows(handles);
            Check(row.Children.Count==1 && (IntPtr)((Border)row.Children[0]).Tag==handles[1],"removing last page falls back to nearest page");
            preview.Close2();
            preview.ShowFor(new DockItem{Kind="app"},new List<IntPtr>{third},icon,new Point(-4400,-4180),0,new Rect(-5000,-4800,1366,747));
            double beforeResize=preview.ActualWidth;
            extra.Width=240;extra.Height=540;Pump(100);
            preview.SyncWindows(new List<IntPtr>{third});Pump(100);
            Check(preview.ActualWidth<beforeResize,"open preview refits after source resize");
            var header=(DockPanel)((StackPanel)((Border)row.Children[0]).Child).Children[0];
            var close=header.Children.OfType<Button>().Single();
            Check(close.Opacity==1 && close.ActualWidth>=26 && close.ActualHeight>=26,"close visible without hover with a full hit target");
            var buttonPeer=new System.Windows.Automation.Peers.ButtonAutomationPeer(close);
            ((System.Windows.Automation.Provider.IInvokeProvider)buttonPeer).Invoke();
            Pump(250);
            Check(!preview.IsVisible && !Native.IsWindow(third) && handles.All(Native.IsWindow),"preview closes only its own window");
            Check(!Native.RequestClose(IntPtr.Zero),"missing window is ignored");
            preview.Close();foreach(var w in screens) w.Close();
            int revealed=0;
            var shot=new RenderTargetBitmap(80,60,96,96,PixelFormats.Pbgra32);
            shot.Freeze();
            var rect=new Rect(-5000,-5000,80,60);
            WindowFx.Open(shot,rect,()=>revealed++);
            Check(WindowFx.Busy,"opening reserves the transition overlay");
            Check(WindowFx.Prepare() && revealed==1,"superseded opening reveals the window once");
            WindowFx.Close(shot,rect);
            Check(WindowFx.Prepare(),"new actions can replace a close fade");
            Pump(200);
            Check(!WindowFx.Busy && revealed==1,"cancelled fades release the overlay without late callbacks");
            app.Shutdown(); return 0;
        } catch(Exception ex){ Console.WriteLine(ex); return 1;}
    }
  }
}
