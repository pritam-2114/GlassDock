using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenDock
{
    // A real topmost tool window has no menu capture to lose when Explorer
    // or the selected app takes focus to display its own tray menu.
    sealed class BackgroundAppsWindow : Window
    {
        readonly FrameworkElement toggle;
        readonly Border surface;
        internal readonly ScrollViewer Scroll;
        internal readonly StackPanel Rows=new StackPanel();
        readonly DispatcherTimer stats=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromSeconds(1)};
        TextBlock memory;
        bool closed;
        TrayPopup popup;
        void InvokeTray(Button row,TrayApp app,int key,Action fallback)
        {
            if(closed) return;
            if(popup!=null) popup.Finish();
            popup=new TrayPopup(surface,row,app,key);
            if(app.DispatchTray!=null) app.DispatchTray(key,popup);
            else if(popup.Prepare(app.TrayBounds)) fallback();
        }
        internal BackgroundAppsWindow(FrameworkElement toggle)
        {
            this.toggle=toggle;
            Title="GlassDock Background Apps";
            WindowStyle=WindowStyle.None; AllowsTransparency=true; Background=Brushes.Transparent;
            ResizeMode=ResizeMode.NoResize; Topmost=true; ShowInTaskbar=false; ShowActivated=false;
            Width=340; SizeToContent=SizeToContent.Height; UseLayoutRounding=true;
            FontFamily=Theme.Font; FontSize=13;
            Scroll=new ScrollViewer { Content=Rows, Focusable=false, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
            surface=new Border { Child=Scroll, Margin=new Thickness(12,6,12,18), Padding=new Thickness(5),
                BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(11) };
            surface.SetResourceReference(BackgroundProperty,"MenuBg");
            surface.SetResourceReference(Border.BorderBrushProperty,"MenuBorder");
            surface.SetResourceReference(EffectProperty,"MenuShadow");
            Content=surface; GlassRim.Panel(surface);
            SourceInitialized+=delegate {Native.MakeToolWindow(new WindowInteropHelper(this).Handle,true);};
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape) {e.Handled=true;Close();}};
            stats.Tick+=delegate {if(memory!=null) memory.Text=Sys.PhysicalMemoryPercent()??memory.Text;};
            Closed+=delegate {
                closed=true; stats.Stop(); memory=null;
                if(popup!=null) popup.Finish();
            };
        }

        internal void OpenAt(Point anchor,Rect area)
        {
            Width=Math.Min(Width,area.Width);
            Left=Math.Max(area.Left,Math.Min(area.Right-Width,anchor.X-Width/2));
            Top=Math.Max(area.Top,anchor.Y-2);
            MaxHeight=Math.Max(100,area.Bottom-Top);
            Show();
            Outside.Watch(this,()=>{if(!closed)Close();});
        }

        static bool Over(FrameworkElement element,Native.POINT p,IntPtr under)
        {
            if(element==null || !element.IsVisible) return false;
            var host=PresentationSource.FromVisual(element) as HwndSource;
            return host!=null && host.Handle==under && new Rect(element.RenderSize).Contains(
                element.PointFromScreen(new Point(p.X,p.Y)));
        }

        internal bool ContainsPress(IntPtr under,Native.POINT p)
        {
            if(Over(surface,p,under) || Over(toggle,p,under)) return true;
            // A Win32 menu or WinForms drop-down is a separate top-level HWND.
            return IsNativeMenu(under);
        }

        internal static bool IsNativeMenu(IntPtr h)
        {
            string cls=Native.ClassName(h);
            if(cls=="#32768") return true;
            // WinForms ContextMenuStrip uses a topmost popup with
            // CS_SAVEBITS (0x800), not necessarily WS_EX_TOOLWINDOW.
            if(!cls.StartsWith("WindowsForms10.Window.",StringComparison.Ordinal)) return false;
            int classStyle;
            return int.TryParse(cls.Split('.')[2],System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture,out classStyle) &&
                (classStyle&0x800)!=0 && (Native.GetWindowLong(h,Native.GWL_EXSTYLE)&8)!=0 &&
                (Native.GetWindowLong(h,Native.GWL_STYLE)&unchecked((int)0x80000000))!=0;
        }

        static Border Rule()
        {
            var line=new Border {Height=1,Margin=new Thickness(8,5,8,5)};
            line.SetResourceReference(BackgroundProperty,"MenuSep");
            return line;
        }

        static TextBlock Caption(string value)
        {
            var text=new TextBlock {Text=value,Margin=new Thickness(9,4,5,4),FontSize=12,FontWeight=FontWeights.SemiBold};
            text.SetResourceReference(TextBlock.ForegroundProperty,"MenuFgDim");
            return text;
        }

        Button Row(string name,string detail,Action action,bool command,TrayApp app)
        {
            var button=new Button { Style=(Style)Application.Current.Resources["TrayRow"] };
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            var body=new DockPanel();
            var icon=new ContentControl {Width=16,Height=16,Margin=new Thickness(0,0,9,0),IsHitTestVisible=false};
            if(app!=null)
            {
                string glyph=name=="Network"?"\uE701": name.StartsWith("Bluetooth")?"\uE702":
                    name.StartsWith("Speakers") || name=="Dell Audio"?"\uE767":
                    name.StartsWith("Safely Remove")?"\uE88E":"\uECAA";
                icon.Content=new TextBlock {FontFamily=Theme.Glyphs,FontSize=14,Text=glyph};
                Action<ImageSource> apply=img=>{if(!closed && img!=null)icon.Content=new Image{Source=img,Width=16,Height=16};};
                if(app.Icon!=null) apply(app.Icon);
                else if(app.Exe!=null) Icons.Get(app.Exe,false,apply,32);
            }
            DockPanel.SetDock(icon,Dock.Left);body.Children.Add(icon);
            if(!string.IsNullOrEmpty(detail))
            {
                var hint=new TextBlock {Text=detail,Margin=new Thickness(10,0,1,0),Opacity=0.78,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
                DockPanel.SetDock(hint,Dock.Right);body.Children.Add(hint);
                if(app!=null && name=="Mem Reduct")
                {
                    memory=hint; hint.Text=Sys.PhysicalMemoryPercent()??detail; stats.Start();
                }
            }
            body.Children.Add(new TextBlock { Text=name, TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center });
            button.Content=body;
            button.Click+=delegate {
                if(command) Close();
                else if(app!=null && app.FromTray && app.TrayInvoke!=null)
                { InvokeTray(button,app,1,action); return; }
                action();
            };
            return button;
        }

        internal Button AppRow(TrayApp app)
        {
            var button=Row(app.Name,app.Detail,app.Open,false,app);
            if(app.TrayMenu!=null)
            {
                button.ToolTip=app.Name+"\nRight-click for the Windows tray menu";
                Action<Action> invoke=action=>InvokeTray(button,app,action==app.TrayMenu?2:16,action);
                button.PreviewMouseUp+=(s,e)=>{
                    var action=e.ChangedButton==MouseButton.Right?app.TrayMenu:
                        e.ChangedButton==MouseButton.Middle?app.TrayMiddle:null;
                    if(action!=null) {e.Handled=true;Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>invoke(action)));}
                };
                button.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Apps || (e.Key==Key.F10 && Keyboard.Modifiers==ModifierKeys.Shift))
                    {e.Handled=true;invoke(app.TrayMenu);}
                };
            }
            else if(!app.BackgroundOnly && app.TrayInvoke==null)
            {
                var menu=new ContextMenu {PlacementTarget=button,
                    Placement=System.Windows.Controls.Primitives.PlacementMode.Custom};
                menu.CustomPopupPlacementCallback=(size,target,offset)=>{
                    var origin=button.TranslatePoint(new Point(),surface);
                    var axis=System.Windows.Controls.Primitives.PopupPrimaryAxis.Vertical;
                    var left=new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(7-origin.X-size.Width,-11),axis);
                    var right=new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(surface.ActualWidth-origin.X-7,-11),axis);
                    var work=DisplayLayout.WorkArea;
                    return Left+Width/2>work.X+work.Width/2 ? new[]{left,right} : new[]{right,left};
                };
                Action<string,Action> add=(label,action)=>{
                    var item=new MenuItem{Header=label};item.Click+=delegate { action(); };menu.Items.Add(item);
                };
                add("Open",app.Open);
                if(app.Exe!=null && app.Exe.IndexOf(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)<0)
                    add("Show in Finder",()=>App.ShowInFinder(app.Exe));
                menu.Items.Add(new Separator());
                add("Close",app.Quit);
                add("Force Close…",()=>{
                    if(Sheet.Confirm(null,"Force close "+app.Name+"?","Unsaved work in it will be lost.","Force Close"))app.Kill();
                });
                button.ContextMenu=menu;
            }
            return button;
        }

        internal async void LoadApps()
        {
            Rows.Children.Add(Row("Task Manager","Ctrl+Shift+Esc",Launcher.TaskManager,true,null));
            Rows.Children.Add(Row("Startup apps",null,()=>Launcher.Shell("ms-settings:startupapps"),true,null));
            Rows.Children.Add(Rule());
            Rows.Children.Add(Caption("Background apps"));
            var immediate=new List<TrayApp>();
            Tray.AddPhone(immediate,Tray.PhoneRunning());
            Button phone=immediate.Count==0?null:AppRow(immediate[0]);
            if(phone!=null) Rows.Children.Add(phone);
            var pending=Caption("Looking for background apps…");
            Rows.Children.Add(pending);
            // Keep destructive/session commands out of the way until the list settles.
            List<TrayApp> apps;
            try {apps=await Task.Run(()=>Tray.Discover());}
            catch(Exception ex) {App.Log(ex);pending.Text="Open Task Manager for all processes";return;}
            if(closed) return;
            Rows.Children.Remove(pending);
            if(phone!=null) Rows.Children.Remove(phone);
            if(apps.Count==0) Rows.Children.Add(Caption("Open Task Manager for all processes"));
            foreach(var a in apps) Rows.Children.Add(AppRow(a));
            Rows.Children.Add(Rule());
            Rows.Children.Add(Row("Return to Windows","Ctrl+Alt+F12",App.Quit,true,null));
        }
    }
}
