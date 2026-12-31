using System;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OpenDock
{
    partial class MenuBarWindow : Window
    {
        public AppBar Bar;
        public const int MinHeightDip = 20;
        public static double H { get { return Math.Max(MinHeightDip,Math.Min(48,Settings.MenuBarHeight)); } }
        static IntPtr commandTarget;
        readonly Menu menu = new Menu { Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Stretch };
        readonly MenuItem appMenu = new MenuItem();
        readonly TextBlock appName = new TextBlock { FontWeight = FontWeights.Bold };
        readonly TextBlock clock = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0) };
        readonly DropShadowEffect glow = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 0.6, Direction = 270, Opacity = 0.34 };
        readonly Grid battery = new Grid { Width = 27, Height = 13, VerticalAlignment = VerticalAlignment.Center };
        // macOS 27: the charge, as a number inside the battery
        readonly TextBlock batteryText = new TextBlock { FontSize = 8.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Width = 24, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, -0.5, 0, 0) };
        readonly Rectangle batteryFill = new Rectangle { RadiusX = 1.5, RadiusY = 1.5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2.2, 2.2, 0, 2.2) };
        readonly Path bolt = new Path { Data = Geometry.Parse("M7,0 L2,7 L5.5,7 L4,13 L10,5 L6.5,5 Z"), Width = 8, Height = 10, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
        readonly Grid net = new Grid { Width = 17, Height = 15, VerticalAlignment = VerticalAlignment.Center };
        int networkKind = -1;
        Border network;
        Border batteryButton, bgApps, spotlightItem, focusItem;
        readonly TextBlock focusGlyph = new TextBlock { FontFamily = Theme.Glyphs, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };

        void ShowFocus()
        {
            if (focusItem.IsLoaded) Motion.Toggle(focusItem, FocusMode.Active); else focusItem.Visibility = FocusMode.Active ? Visibility.Visible : Visibility.Collapsed;
            focusGlyph.Text = FocusMode.Glyph;
            focusItem.ToolTip = FocusMode.Name;
        }
        MenuItem searchItem;
        Brush fg;
        string current = "Finder", displayDevice;

        public MenuBarWindow()
        {
            Title = "GlassDock Menu Bar";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; ShowInTaskbar = false; Topmost = true;
            ResizeMode = ResizeMode.NoResize; ShowActivated = false; Height = H;
            Settings.Changed += OnSettings;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // invisible but clickable
            FontFamily = Theme.Font; FontSize = 13.5;

            // Vector mark follows the bar's foreground, independent of installed fonts.
            var logo = Symbol(13.5, 16,
                "M10.3,5.42 C10.06,2.84 12.59,0.24 15.22,0.05 C15.39,2.73 12.91,5.55 10.3,5.42 Z " +
                "M10.12,6.75 C8.94,6.75 7.49,5.62 5.84,5.67 C2.52,5.73 0,8.66 0,12.73 " +
                "C0,16.68 2.21,21.23 4.56,23.25 C6.51,24.92 8.02,23.01 10.21,23.01 " +
                "C12.48,23.01 13.78,24.84 15.89,23.09 C17.6,21.66 19,19.11 19.58,17.48 " +
                "C15.18,15.76 14.8,10.15 18.73,7.94 C17.63,6.41 15.93,5.57 14.11,5.53 " +
                "C12.48,5.49 10.97,6.75 10.12,6.75 Z");
            logo.Margin = new Thickness(5, 0, 2, 0);
            var logoMenu = Bar0(logo);
            System.Windows.Automation.AutomationProperties.SetName(logoMenu, "Apple menu");
            logoMenu.Items.Add(Cmd("About This PC", null, AboutWindow.ShowIt));
            logoMenu.Items.Add(new Separator());
            logoMenu.Items.Add(Cmd("System Settings…", null, () => App.OpenSettings("General")));
            logoMenu.Items.Add(Cmd("Shelf…", null, ShelfWindow.Open));
            logoMenu.Items.Add(Cmd("Desktop Scenes & Dock Studio…", null, ()=>App.OpenSettings("Workspace")));
            logoMenu.Items.Add(Cmd("App Store…", null, () => Launcher.Shell("ms-windows-store:")));
            logoMenu.Items.Add(new Separator());
            logoMenu.Items.Add(Cmd("Task Manager", "Ctrl+Shift+Esc", Launcher.TaskManager));
            logoMenu.Items.Add(new Separator());
            logoMenu.Items.Add(Cmd("Sleep", null, () => Native.SetSuspendState(false, false, false)));
            logoMenu.Items.Add(Cmd("Restart…", null, () => { if (Confirm("restart")) Process.Start("shutdown", "/r /t 0"); }));
            logoMenu.Items.Add(Cmd("Shut Down…", null, () => { if (Confirm("shut down")) Process.Start("shutdown", "/s /t 0"); }));
            logoMenu.Items.Add(new Separator());
            logoMenu.Items.Add(Cmd("Lock Screen", Settings.LockKey ? "Ctrl+Alt+Q" : null, LockScreen.Lock));
            logoMenu.Items.Add(Cmd("Log Out " + Environment.UserName + "…", null, () => { if (Confirm("log out")) Native.ExitWindowsEx(0, 0); }));
            logoMenu.Items.Add(new Separator());
            logoMenu.Items.Add(Cmd("Quit GlassDock", null, App.Quit));

            appMenu.Header = appName;
            appMenu.Style = (Style)Application.Current.Resources["BarItem"];
            appMenu.SubmenuOpened += delegate { BuildAppMenu(); };
            appMenu.Items.Add(new MenuItem()); // placeholder so the submenu can open
            menu.Items.Add(appMenu);

            foreach(string heading in new[]{"File","Edit","View"}) BindCommands(Bar0(heading),heading);
            var window=Bar0("Window");
            window.Items.Add(new MenuItem());
            window.SubmenuOpened+=(sender,e)=>{
                if(e.OriginalSource!=window)return;
                window.Items.Clear();
                BuildWindowCommands(window,TargetHandle());
            };
            searchItem=Cmd("Search","Alt+Space",App.ToggleSpotlight);
            BindCommands(Bar0("Help"),"Help");

            // status area
            bgApps = Status(Symbol(14, 3, "M0,1.5 A1.5,1.5 0 1 0 3,1.5 A1.5,1.5 0 1 0 0,1.5 Z M5.5,1.5 A1.5,1.5 0 1 0 8.5,1.5 A1.5,1.5 0 1 0 5.5,1.5 Z M11,1.5 A1.5,1.5 0 1 0 14,1.5 A1.5,1.5 0 1 0 11,1.5 Z"), ShowBackgroundApps, "Background Apps");
            right.Children.Add(bgApps);
            Border sound = null;
            sound = Status(Symbol(17, 14, "M0,5 Q0,4 1,4 H3 L7,0.8 Q8,0 8,1.3 V12.7 Q8,14 7,13.2 L3,10 H1 Q0,10 0,9 Z M10,4 Q12.9,7 10,10 L11.1,11 Q14.9,7 11.1,3 Z M12.6,1.4 Q18,7 12.6,12.6 L13.7,13.6 Q20,7 13.7,0.4 Z"), () => SoundPanel.Toggle(sound), "Sound");
            right.Children.Add(sound);
            batteryButton = Status(Battery(), () => App.OpenSettings("Battery"), "Battery");
            right.Children.Add(batteryButton);
            network = Status(net, () => WifiPanel.Toggle(network), "Wi-Fi");
            right.Children.Add(network);
            spotlightItem = Status(Symbol(14, 14, "M10.2,5.6 A4.6,4.6 0 1 1 1,5.6 A4.6,4.6 0 1 1 10.2,5.6 Z M9,9 L13,13", 1.7), App.ToggleSpotlight, "Spotlight");
            right.Children.Add(spotlightItem);
            // While a Focus is on, its symbol sits next to Control Center, as on macOS.
            focusItem = Status(focusGlyph, () => { var cm = FocusMode.Menu(); cm.PlacementTarget = focusItem; cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; cm.HorizontalOffset = -12; cm.IsOpen = true; }, "Focus");
            right.Children.Add(focusItem);
            ShowFocus();
            FocusMode.Changed += ShowFocus;
            right.Children.Add(Status(ControlCenter(), ControlCenterWindow.Toggle, "Control Center"));
            Border date = null;
            date = Status(clock, () => ClockPanel.Toggle(date), null);
            right.Children.Add(date);

            var root = new Grid { Effect = glow, UseLayoutRounding = true };
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
            root.Children.Add(menu);
            root.Children.Add(right);
            Content = root; GlassRim.Bar(root);
            ApplyDensity();

            SourceInitialized += delegate
            {
                Native.MakeToolWindow(new WindowInteropHelper(this).Handle, true);
                Bar = new AppBar(this, Native.ABE_TOP);
                Bar.Placed = rc => { var r = DisplayLayout.Dip(rc); Left = r.Left; Top = r.Top; Width = r.Width; };
                Bar.FullScreen = fs => { foreach (var dock in App.Docks) dock.OnFullScreen(fs); };
                Place();
            };
            App.ForegroundChanged += OnForeground;
            Wallpaper.Changed += Recolor;
            Recolor();
            lookSoon.Tick += delegate { lookSoon.Stop(); Look(); };
            Action lookLater = delegate { lookSoon.Stop(); lookSoon.Start(); };
            App.ScreenChanged += lookLater;
            var lookSlow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            lookSlow.Tick += delegate { Look(); };
            lookSlow.Start();
            ContentRendered += delegate
            {
                Look();
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(WifiPanel.Warm));
            };
            SetName("Finder");

            var minute = new DispatcherTimer();
            minute.Tick += delegate { Tick(); minute.Interval = TimeSpan.FromSeconds(60 - DateTime.Now.Second + 0.05); };
            minute.Interval = TimeSpan.FromMilliseconds(10);
            minute.Start();
            var slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            slow.Tick += delegate { UpdateStatus(); };
            slow.Start();
            UpdateStatus();
            ShowSpotlight();
            Closed+=delegate { CloseBackgroundMenu(); minute.Stop(); slow.Stop(); lookSlow.Stop(); lookSoon.Stop(); App.ScreenChanged-=lookLater; Settings.Changed-=OnSettings; App.ForegroundChanged-=OnForeground; Wallpaper.Changed-=Recolor; if(Bar!=null) Bar.Remove(); };
        }
        void ApplyDensity()
        {
            bool compact = H < 24;
            FontSize = compact ? 13 : 13.5;
            menu.FontFamily = Theme.Font;
            menu.FontSize = FontSize;
            Resources["BarHeaderPadding"] = new Thickness(9, compact ? 0 : 2, 9, compact ? 0 : 2);
            Resources["BarHeaderMargin"] = new Thickness(0, compact ? 1 : 3, 0, compact ? 1 : 3);
            foreach (var icon in right.Children.OfType<Border>())
                icon.Margin = new Thickness(1, compact ? 1 : 3, 1, compact ? 1 : 3);
        }
        void OnSettings() { Height=H; ApplyDensity(); Place(); Island.Place(); ShowSpotlight(); }

        void ShowSpotlight()
        {
            var v = Settings.Spotlight ? Visibility.Visible : Visibility.Collapsed;
            spotlightItem.Visibility = v; searchItem.Visibility = v;
        }

        public void Place()
        {
            if (Bar == null) return;
            var selected = DisplayLayout.Selected;
            if (displayDevice != selected.Device) { Bar.Remove(); displayDevice = selected.Device; }
            var bounds = DisplayLayout.Dip(selected.Bounds);
            Left = bounds.Left; Top = bounds.Top; Width = bounds.Width;
            if (Settings.ShowMenuBar) Bar.Reserve((int)Math.Round(H * App.Dpi)); else Bar.Remove();
        }

        public void SetShown(bool shown)
        {
            if (shown) Show(); else Hide();
            Place();
        }

        // White text over dark wallpapers, black over light ones.
        // What is really behind the bar decides, not just the wallpaper: a white window under it turns the text black.
        // (null until the screen has been looked at, and between "clearly dark" and "clearly bright": the last answer stands)
        bool? backdropLight;
        readonly DispatcherTimer lookSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        void Look()
        {
            try
            {
                if (!IsVisible || Width < 10) return;
                double d = App.Dpi;
                int x = (int)Math.Round(Left * d), y = (int)Math.Round(Top * d), w = (int)Math.Round(Width * d), h = (int)Math.Round(Height * d);
                if (w <= 0 || h <= 0) return;
                var px = Icons.CaptureScaled(x, y, w, h, Math.Max(1, w / 8), Math.Max(1, h / 4));
                if (px == null || Glass.BlackShare(px) > 0.6) return;   // a failed capture isn't a dark backdrop
                double b = Liquid.Brightness(px);
                bool? want = b > 0.62 ? true : b < 0.42 ? (bool?)false : null;
                if (want == null || want == backdropLight) return;
                backdropLight = want;
                Recolor();
            }
            catch (Exception ex) { App.Log(ex); }
        }

        void Recolor()
        {
            bool light = backdropLight ?? Wallpaper.TopIsLight;
            fg = light ? Theme.B("#E6000000") : Brushes.White;
            // A very light wash keeps the wallpaper visible without a live blur pass.
            Background = light
                ? new LinearGradientBrush(Color.FromArgb(60,255,255,255), Color.FromArgb(32,255,255,255), 90)
                : new LinearGradientBrush(Color.FromArgb(62,8,9,18), Color.FromArgb(35,8,9,18), 90);
            glow.Color = light ? Colors.White : Colors.Black;
            Foreground = fg;
            menu.Foreground = fg;
            bolt.Fill = fg;
        }

        void Tick()
        {
            var now = DateTime.Now;
            clock.Text = now.ToString("ddd MMM d") + "  " + now.ToShortTimeString();
        }

        void UpdateStatus()
        {
            Native.SYSTEM_POWER_STATUS ps;
            bool hasBattery = Native.GetSystemPowerStatus(out ps) && ps.BatteryFlag != 128 && ps.BatteryFlag != 255 && ps.BatteryLifePercent <= 100;
            batteryButton.Visibility = hasBattery ? Visibility.Visible : Visibility.Collapsed;
            if (hasBattery)
            {
                batteryFill.Width = Math.Max(1.5, 19.6 * ps.BatteryLifePercent / 100.0);
                batteryFill.Fill = ps.BatteryLifePercent <= 15 && ps.ACLineStatus != 1 ? Theme.B("#FF453A") : fg;
                bolt.Visibility = ps.ACLineStatus == 1 ? Visibility.Visible : Visibility.Collapsed;
                // the level shows as a soft fill behind the number (the number is what you read, as on macOS 27);
                // charging, the bolt takes the number's place
                batteryFill.Opacity = ps.ACLineStatus == 1 ? 0.3 : 0.38;
                batteryText.Text = ps.BatteryLifePercent.ToString();
                batteryText.Visibility = ps.ACLineStatus == 1 ? Visibility.Collapsed : Visibility.Visible;
                batteryButton.ToolTip = ps.BatteryLifePercent + "%" + (ps.ACLineStatus == 1 ? " — charging" : "");
            }
            UpdateNetwork();
        }

        bool checkingNetwork;
        async void UpdateNetwork()
        {
            if (checkingNetwork) return;
            checkingNetwork = true;
            int kind;
            try { kind = await System.Threading.Tasks.Task.Run((Func<int>)NetworkKind); }
            catch { return; }
            finally { checkingNetwork = false; }
            bool wifi = kind == 2, any = kind != 0;
            if (kind == networkKind) return;
            networkKind = kind;
            network.ToolTip = wifi ? "Wi-Fi" : any ? "Network" : "Offline";
            net.Children.Clear();
            if (wifi)
                net.Children.Add(Symbol(17, 13, "M0,3.3 Q8.5,-3.3 17,3.3 L15.2,5.3 Q8.5,0.1 1.8,5.3 Z M3.1,6.7 Q8.5,2.5 13.9,6.7 L12.1,8.7 Q8.5,6 4.9,8.7 Z M6.2,10.1 Q8.5,8.2 10.8,10.1 L8.5,12.8 Z"));
            else if (any)
                net.Children.Add(Symbol(16, 12, "M5,1 L1,6 5,11 M11,1 L15,6 11,11 M8,6 L8.1,6", 1.7));
            else
                net.Children.Add(Symbol(15, 14, "M1,3 Q7.5,-2 14,3 M3.7,6 Q7.5,3 11.3,6 M6,9 Q7.5,8 9,9 M1,0 L14,13", 1.55));
        }

        static int NetworkKind()
        {
            bool any = false;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return 2;
                any = true;
            }
            return any ? 1 : 0;
        }

        // ---------- active app ----------

        internal void OnForeground(IntPtr h)
        {
            h = Native.GetAncestor(h, 2);
            if (h == IntPtr.Zero) return;
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            string cls = Native.ClassName(h);
            if (pid == (uint)Process.GetCurrentProcess().Id)
            {
                var w = HwndSource.FromHwnd(h);
                if (w != null && w.RootVisual is DesktopWindow) { commandTarget=h; SetName("Finder"); return; }
                if (w != null && w.RootVisual is MacWindow) { commandTarget=h; SetName(w.RootVisual is FinderWindow?"Finder":((Window)w.RootVisual).Title); }
                return;
            }
            if (cls == "Progman" || cls == "WorkerW") { commandTarget=h; SetName("Finder"); return; }
            if (cls == "Shell_TrayWnd" || cls.StartsWith("Windows.UI.Core") || cls == "XamlExplorerHostIslandWindow") return;
            commandTarget=h;
            string exe = Windows.ExeOf(h);
            if (exe == null) { SetName(Native.WindowText(h)); return; }
            if (exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            {
                var a = Apps.ById(Native.WindowAumid(h) ?? "");
                SetName(a != null ? a.Name : Native.WindowText(h));
            }
            else SetName(Apps.FriendlyName(exe));
        }

        void SetName(string name)
        {
            current = string.IsNullOrWhiteSpace(name) ? "Finder" : name;
            appName.Text = current.Length > 30 ? current.Substring(0, 29) + "…" : current;
        }

        readonly System.Collections.Generic.Dictionary<IntPtr,uint> hiddenApps =
            new System.Collections.Generic.Dictionary<IntPtr,uint>();

        static uint OwnerPid(IntPtr h)
        {
            uint pid;
            return Native.GetWindowThreadProcessId(h,out pid)==0 ? 0 : pid;
        }

        void HideAppWindow(IntPtr h)
        {
            uint pid=OwnerPid(h);
            if(pid==0 || Native.IsIconic(h)) return;
            hiddenApps[h]=pid;
            Native.ShowWindow(h,Native.SW_MINIMIZE);
        }

        void BuildAppMenu()
        {
            appMenu.Items.Clear();
            var target=TargetHandle();
            string name=current, exe=TargetExe();
            string app=(System.IO.Path.GetFileNameWithoutExtension(exe)??"").ToLowerInvariant();
            uint pid=OwnerPid(target);
            bool own=pid==(uint)Process.GetCurrentProcess().Id;
            string cls=Native.ClassName(target);
            bool desktop=cls=="Progman" || cls=="WorkerW" || (own && HwndSource.FromHwnd(target)!=null && HwndSource.FromHwnd(target).RootVisual is DesktopWindow);
            bool valid=pid!=0 && !desktop && AppWindow(target);
            bool single=own || exe==null || app=="explorer" || app=="applicationframehost";
            Func<WinInfo,bool> mine=w=>w.Hwnd==target || (!single && exe!=null && string.Equals(w.Exe,exe,StringComparison.OrdinalIgnoreCase));
            var related=App.Wins.Where(mine).Select(w=>w.Hwnd).Concat(new[]{target}).Distinct()
                .ToDictionary(h=>h,h=>OwnerPid(h));
            Action<Action<IntPtr>> each=act=>{
                foreach(var pair in related)
                    if(pair.Value!=0 && OwnerPid(pair.Key)==pair.Value) act(pair.Key);
            };
            appMenu.Items.Add(Cmd("About "+name,null,()=>{
                string info=name;
                try {
                    var version=FileVersionInfo.GetVersionInfo(exe);
                    info=version.CompanyName+"\nVersion "+(version.ProductVersion??version.FileVersion??"unavailable");
                } catch { info=exe??name; }
                Sheet.Tell(null,"About "+name,info);
            }));
            appMenu.Items.Add(new Separator());
            if(own || desktop) appMenu.Items.Add(Cmd("Settings…",null,App.OpenSettings));
            else if(app=="spotify")
                appMenu.Items.Add(Cmd("Settings…","Ctrl+P",()=>{ if(OwnerPid(target)==pid) SendTo(target,new byte[]{0x11,0x50}); },valid));
            else if(app=="code" || app=="codex")
                appMenu.Items.Add(Cmd("Settings…","Ctrl+,",()=>{ if(OwnerPid(target)==pid) SendTo(target,new byte[]{0x11,0xBC}); },valid));
            else if(app=="chrome" || app=="msedge")
                appMenu.Items.Add(Cmd("Settings…",null,()=>Launcher.Open(exe,app=="chrome"?"chrome://settings/":"edge://settings/")));
            else appMenu.Items.Add(Cmd("Manage apps…",null,()=>Launcher.Open("ms-settings:appsfeatures")));
            appMenu.Items.Add(new Separator());
            appMenu.Items.Add(Cmd("Hide "+name,null,()=>each(HideAppWindow),valid));
            appMenu.Items.Add(Cmd("Hide Others",null,()=>{
                foreach(var w in App.Wins.Where(w=>!mine(w)).ToArray()) HideAppWindow(w.Hwnd);
                if(valid && OwnerPid(target)==pid) Native.Activate(target);
            },valid || desktop));
            appMenu.Items.Add(Cmd("Show All",null,()=>{
                foreach(var pair in hiddenApps.ToArray())
                    if(OwnerPid(pair.Key)==pair.Value && Native.IsIconic(pair.Key)) Native.ShowWindow(pair.Key,Native.SW_SHOWNOACTIVATE);
                hiddenApps.Clear();
            },hiddenApps.Count>0));
            appMenu.Items.Add(new Separator());
            appMenu.Items.Add(Cmd((single?"Close ":"Quit ")+name,"Alt+F4",()=>each(h=>Native.RequestClose(h)),valid));
        }
        BackgroundAppsWindow backgroundMenu;
        bool CloseBackgroundMenu()
        {
            if(backgroundMenu==null) return false;
            backgroundMenu.Close();
            return true;
        }

        internal void ShowBackgroundApps()
        {
            if(CloseBackgroundMenu() || !bgApps.IsLoaded) return;
            var panel=new BackgroundAppsWindow(bgApps);
            backgroundMenu=panel;
            panel.Closed+=delegate { if(backgroundMenu==panel) backgroundMenu=null; };
            var p=bgApps.PointToScreen(new Point(bgApps.ActualWidth/2,bgApps.ActualHeight));
            panel.OpenAt(new Point(p.X/App.Dpi,p.Y/App.Dpi),DisplayLayout.Dip(DisplayLayout.Selected.Bounds));
            panel.LoadApps();
        }

        static string TargetExe()
        {
            var h = TargetHandle();
            return h != IntPtr.Zero && Native.IsWindow(h) ? Windows.ExeOf(h) : null;
        }



        // Menu commands are delivered as the matching keyboard shortcut to the app you were using.
        static void SendTo(IntPtr h, byte[] vks)
        {
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return;
            uint pid=OwnerPid(h);
            Application.Current.Dispatcher.BeginInvoke(new Action(()=>{
                if(pid==0 || OwnerPid(h)!=pid)return;
                Native.Activate(h);
                int attempts=0;
                var t=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(35)};
                t.Tick+=delegate{
                    if(OwnerPid(h)!=pid || ++attempts>8){t.Stop();return;}
                    if(Native.GetAncestor(Native.GetForegroundWindow(),2)!=h || Native.IsIconic(h))return;
                    t.Stop();Native.SendKeys(vks);
                };
                t.Start();
            }),DispatcherPriority.Background);
        }
        internal static IntPtr TargetHandle() { return Native.IsWindow(commandTarget)?commandTarget:App.LastForeground; }

        static void Win(char key) { Native.SendKeys(0x5B, (byte)key); }

        static bool Confirm(string what)
        {
            return Sheet.Confirm(null, "Are you sure you want to " + what + " now?", "Any apps that are open will be closed.", char.ToUpper(what[0]) + what.Substring(1));
        }

        // ---------- builders ----------

        MenuItem Bar0(object header)
        {
            var mi = new MenuItem { Header = header, Style = (Style)Application.Current.Resources["BarItem"] };
            menu.Items.Add(mi);
            return mi;
        }

        static MenuItem Cmd(string text, string gesture, Action a, bool enabled = true)
        {
            var mi = new MenuItem { Header = text, InputGestureText = gesture ?? "", IsEnabled = enabled };
            mi.Click += delegate { a(); };
            return mi;
        }


        Path Symbol(double width, double height, string data, double stroke = 0)
        {
            var geometry = Geometry.Parse(data);
            geometry.Freeze();
            var icon = new Path {
                Width = width, Height = height, Data = geometry, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            };
            icon.SetBinding(stroke > 0 ? Shape.StrokeProperty : Shape.FillProperty,
                new System.Windows.Data.Binding("Foreground") { Source = this });
            return icon;
        }

        Border Status(UIElement content, Action click, string tip)
        {
            var b = new Border { Child = content, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(1, 3, 1, 3), CornerRadius = new CornerRadius(5), Background = Brushes.Transparent, ToolTip = tip };
            b.MouseEnter += delegate { b.Background = Theme.B("#26FFFFFF"); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }

        FrameworkElement Battery()
        {
            var shell = new Border { CornerRadius = new CornerRadius(3.5), BorderThickness = new Thickness(1.1), Width = 24, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.55 };
            shell.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
            var nub = new Rectangle { Width = 1.8, Height = 4.5, RadiusX = 1, RadiusY = 1, HorizontalAlignment = HorizontalAlignment.Right, Opacity = 0.55 };
            nub.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
            batteryText.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = this });
            battery.Children.Add(shell); battery.Children.Add(nub); battery.Children.Add(batteryFill); battery.Children.Add(batteryText); battery.Children.Add(bolt);
            return battery;
        }

        FrameworkElement ControlCenter()
        {
            var c = new Canvas { Width = 17, Height = 13, VerticalAlignment = VerticalAlignment.Center };
            var b = new System.Windows.Data.Binding("Foreground") { Source = this };
            Action<double, bool> pill = (y, knobLeft) =>
            {
                var p = new Border { Width = 17, Height = 6, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1.2) };
                p.SetBinding(Border.BorderBrushProperty, b);
                Canvas.SetTop(p, y); c.Children.Add(p);
                var k = new Ellipse { Width = 6, Height = 6 };
                k.SetBinding(Shape.FillProperty, b);
                Canvas.SetTop(k, y); Canvas.SetLeft(k, knobLeft ? 0 : 11); c.Children.Add(k);
            };
            pill(0, false); pill(7, true);
            return c;
        }
    }
}
