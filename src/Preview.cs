using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenDock
{
    // Live window previews above a dock icon, like hovering a taskbar button: one card per window with a live
    // DWM thumbnail; click to switch to it, × to close it.
    class PreviewWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        struct THUMB_PROPS { public int dwFlags; public Native.RECT rcDestination, rcSource; public byte opacity; public bool fVisible, fSourceClientAreaOnly; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out Native.SIZE size);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref THUMB_PROPS p);

        internal sealed class LiveThumbnail : IDisposable
        {
            readonly IntPtr source;
            IntPtr handle;
            internal LiveThumbnail(IntPtr window) { source=window; }
            internal void Attach(IntPtr host)
            {
                if(DwmRegisterThumbnail(host,source,out handle)!=0)handle=IntPtr.Zero;
            }
            internal bool Draw(Rect r, double opacity)
            {
                if(handle==IntPtr.Zero)return false;
                double d=App.Dpi;
                var p=new THUMB_PROPS {
                    dwFlags=0x1|0x4|0x8, fVisible=true, opacity=(byte)(255*opacity),
                    rcDestination=new Native.RECT { Left=(int)(r.Left*d), Top=(int)(r.Top*d),
                        Right=(int)(r.Right*d), Bottom=(int)(r.Bottom*d) }
                };
                return DwmUpdateThumbnailProperties(handle,ref p)==0;
            }
            public void Dispose()
            {
                if(handle!=IntPtr.Zero)DwmUnregisterThumbnail(handle);
                handle=IntPtr.Zero;
            }
        }

        double CardW = 268, ThumbH = 138;
        readonly Border surface = new Border { Padding = new Thickness(3), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1) };
        int page, capacity;
        List<IntPtr> windows;
        readonly Dictionary<IntPtr,bool> minimized = new Dictionary<IntPtr,bool>();
        readonly Dictionary<IntPtr,double> aspects = new Dictionary<IntPtr,double>();
        ImageSource appIcon;
        public DockItem Item;
        public Func<DockItem, bool> StillHovered = it => false;
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
        readonly List<IntPtr> thumbs = new List<IntPtr>();
        readonly DispatcherTimer hideSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        IntPtr hwnd;
        Point anchor;
        int position;
        Rect area;

        public PreviewWindow()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            ShowActivated = false; SizeToContent = SizeToContent.WidthAndHeight; FontFamily = Theme.Font;
            // Keep an opaque DWM surface for the live window thumbnails on Windows 10.
            surface.Child = row;
            Content = surface; GlassRim.Panel(surface);
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SizeChanged += delegate { RoundPanel(); };
            MouseWheel += (s,e) => {
                if (windows == null || windows.Count <= capacity) return;
                StepPage(e.Delta<0 ? 1 : -1); e.Handled = true;
            };
            SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(this).Handle;
                Native.MakeToolWindow(hwnd, true);
                int round = 2; Native.DwmSetWindowAttribute(hwnd, 33, ref round, 4);       // Windows 11 rounded corners + shadow
                int dark = Theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
            };
            hideSoon.Tick += delegate { hideSoon.Stop(); if (!IsMouseOver && !StillHovered(Item)) Close2(); };
            MouseLeave += delegate { hideSoon.Stop(); hideSoon.Start(); };
            MouseEnter += delegate { hideSoon.Stop(); };
            Closed+=delegate { hideSoon.Stop(); Unregister(); };
        }

        internal void StepPage(int direction)
        {
            if(windows==null || windows.Count<=capacity) return;
            int pages=(windows.Count+capacity-1)/capacity;
            page=(page+direction+pages)%pages;
            Populate();
        }

        void RoundPanel()
        {
            if (hwnd == IntPtr.Zero || ActualWidth < 1 || ActualHeight < 1) return;
            double d = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int diameter = (int)Math.Round(36*d);
            var region = Native.CreateRoundRectRgn(0,0,(int)Math.Round(ActualWidth*d)+1,(int)Math.Round(ActualHeight*d)+1,diameter,diameter);
            if (region != IntPtr.Zero && Native.SetWindowRgn(hwnd,region,true)==0) Native.DeleteObject(region);
        }

        public bool MouseInside
        {
            get
            {
                if (!IsVisible) return false;
                Native.POINT p; Native.GetCursorPos(out p);
                double x = p.X / App.Dpi, y = p.Y / App.Dpi;
                return x >= Left && x <= Left + ActualWidth && y >= Top && y <= Top + ActualHeight;
            }
        }

        static double Aspect(IntPtr h)
        {
            Native.RECT r;
            if(Native.IsIconic(h) || !Native.GetWindowRect(h,out r) || r.Bottom<=r.Top) return 0;
            return Math.Round((double)(r.Right-r.Left)/(r.Bottom-r.Top),3);
        }

        // anchor: screen point (DIP) at the top centre of the dock icon
        public void ShowFor(DockItem item, List<IntPtr> windows, ImageSource icon, Point anchor, int position, Rect area,int preferredPage=0)
        {
            if(windows==null || windows.Count==0) { Close2(); return; }
            hideSoon.Stop();
            Item = item;
            this.anchor=anchor; this.position=position; this.area=area;
            this.windows=windows.ToList(); appIcon=icon; page=0;
            Background=Theme.B(Theme.Dark ? "#1B1F29" : "#ECF0F8");
            surface.Background=new LinearGradientBrush(
                ((SolidColorBrush)Theme.B(Theme.Dark?"#353C4D":"#FFFFFF")).Color,
                ((SolidColorBrush)Background).Color,90);
            surface.BorderBrush=Theme.B(Theme.Dark ? "#626978" : "#B9C3D6");
            CardW=Math.Min(288,Math.Max(206,Math.Floor((area.Width-24)/Math.Min(5,windows.Count))));
            ThumbH=Math.Round((CardW-24)*0.5625);
            // Fit single previews to their source instead of adding wide black rails.
            double aspect=windows.Count==1?Aspect(windows[0]):0;
            if(aspect>0)
                CardW=Math.Min(CardW,Math.Max(192,Math.Round(ThumbH*aspect)+24));
            capacity=Math.Max(1,position==0?(int)((area.Width-24)/CardW):(int)((area.Height-24)/(ThumbH+60)));
            page=Math.Max(0,Math.Min(preferredPage,(windows.Count-1)/capacity));
            row.Orientation = position == 0 ? Orientation.Horizontal : Orientation.Vertical;
            Populate();
        }

        // Keep live cards in sync with windows that close, minimize or change
        // titles. Focus changes alone must not reorder the buttons under the pointer.
        internal void SyncWindows(List<IntPtr> current)
        {
            if(!IsVisible || Item==null || windows==null) return;
            if(current==null || current.Count==0) { Close2(); return; }
            if(current.Count!=windows.Count || !new HashSet<IntPtr>(windows).SetEquals(current))
            {
                var ordered = windows.Where(current.Contains).Concat(current.Where(w=>!windows.Contains(w))).ToList();
                ShowFor(Item,ordered,appIcon,anchor,position,area,page);
                return;
            }
            bool refit=false;
            foreach(Border card in row.Children)
            {
                var h=(IntPtr)card.Tag;
                if(card.IsMouseCaptureWithin)continue;
                bool wasMinimized;
                if(minimized.TryGetValue(h,out wasMinimized) && wasMinimized!=Native.IsIconic(h))
                { ShowFor(Item,windows,appIcon,anchor,position,area,page); return; }
                double aspect=Aspect(h);
                if(aspects[h]!=aspect){
                    if(windows.Count==1){ShowFor(Item,windows,appIcon,anchor,position,area,page);return;}
                    aspects[h]=aspect;
                    refit=true;
                }
                var body=(StackPanel)card.Child;
                var heading=(DockPanel)body.Children[0];
                var title=(TextBlock)heading.Children[heading.Children.Count-1];
                string latest=Native.WindowText(h);
                if(latest!=title.Text) {
                    title.Text=latest; title.ToolTip=latest;
                    System.Windows.Automation.AutomationProperties.SetName(heading.Children[1],"Close "+latest);
                }
            }
            if(refit)Reflow();
        }

        void Populate()
        {
            Unregister();
            minimized.Clear();
            aspects.Clear();
            row.Children.Clear();
            foreach(var w in windows.Skip(page*capacity).Take(capacity)) row.Children.Add(Card(w,appIcon));
            if (!IsVisible)
            {
                surface.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                var start=DisplayLayout.Beside(anchor,surface.DesiredSize,position,area);
                Left=start.X; Top=start.Y; Show();
            }
            UpdateLayout();
            var at = DisplayLayout.Beside(anchor, new Size(ActualWidth, ActualHeight), position, area);
            Left = at.X; Top = at.Y;
            UpdateLayout();
            RoundPanel();
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            foreach (Border card in row.Children) Attach(card);
        }

        FrameworkElement Card(IntPtr w, ImageSource icon)
        {
            string caption=Native.WindowText(w);
            minimized[w]=Native.IsIconic(w);
            aspects[w]=Aspect(w);
            uint pid;
            Native.GetWindowThreadProcessId(w,out pid);
            Func<bool> same=()=>{uint now;return Native.GetWindowThreadProcessId(w,out now)!=0 && now==pid;};
            var title=new TextBlock {Text=caption,FontSize=13,FontWeight=FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(7,0,5,0),Foreground=Theme.B(Theme.Dark?"#F7F9FF":"#172031")};
            title.ToolTip=caption;
            var glyph=new Border {Width=16,Height=16,CornerRadius=new CornerRadius(8),
                Background=Theme.B("#FF625B"),Child=new TextBlock {Text="×",FontFamily=new FontFamily("Segoe UI"),
                FontWeight=FontWeights.Bold,FontSize=14,Foreground=Theme.B("#621A18"),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,-2,0,0)}};
            var template=new FrameworkElementFactory(typeof(ContentPresenter));
            template.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            template.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            var hit=new FrameworkElementFactory(typeof(Border));
            hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            hit.AppendChild(template);
            var close=new Button {Content=glyph,Width=26,Height=26,Cursor=Cursors.Hand,Focusable=false,
                Template=new ControlTemplate(typeof(Button)){VisualTree=hit},ToolTip="Close window"};
            System.Windows.Automation.AutomationProperties.SetName(close,"Close "+caption);
            DockPanel.SetDock(close,Dock.Right);
            var head=new DockPanel {Height=26,Margin=new Thickness(2,0,0,6)};
            head.Children.Add(new Image {Source=icon,Width=20,Height=20});
            head.Children.Add(close);
            if(windows.Count>capacity){
                var counter=new TextBlock {Text=(page+1)+" / "+((windows.Count+capacity-1)/capacity),
                    FontSize=11,Foreground=title.Foreground,Opacity=0.75,VerticalAlignment=VerticalAlignment.Center,ToolTip="Scroll for more windows"};
                DockPanel.SetDock(counter,Dock.Right);head.Children.Add(counter);
            }
            head.Children.Add(title);
            var host=new Grid {Width=CardW-24,Height=ThumbH,Tag=w};
            host.Children.Add(new Border {CornerRadius=new CornerRadius(10),Background=Theme.B(Theme.Dark?"#202633":"#DCE4F1")});
            var fallback=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            fallback.Children.Add(new Image {Source=icon,Width=52,Height=52});
            fallback.Children.Add(new TextBlock {Text=minimized[w]?"Minimized":"Open window",FontSize=12,
                Foreground=title.Foreground,Opacity=0.8,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,0)});
            host.Children.Add(fallback);
            var body=new StackPanel();
            body.Children.Add(head);body.Children.Add(host);
            var card=new Border {Width=CardW-4,Margin=new Thickness(2),Padding=new Thickness(9,4,9,9),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(13),Background=Brushes.Transparent,
                Child=body,Tag=w,Cursor=Cursors.Hand};
            card.MouseEnter+=delegate{card.Background=Theme.B(Theme.Dark?"#414D63":"#DEEBFF");card.BorderBrush=Theme.B("#78ACFC");};
            card.MouseLeave+=delegate{card.Background=Brushes.Transparent;card.BorderBrush=null;};
            close.MouseEnter+=delegate{glyph.Background=Theme.B("#FF8982");if(same())AppEffects.Anticipate(w);};
            close.MouseLeave+=delegate{glyph.Background=Theme.B("#FF625B");};
            card.MouseLeftButtonUp+=delegate{if(!close.IsMouseOver){Close2();if(same()){if(Native.IsIconic(w))AppEffects.Restore(w);else Native.Activate(w);}}};
            close.Click+=(s,e)=>{
                e.Handled=true;
                Close2();
                if(same() && !Native.RequestClose(w)) Native.Activate(w);
                App.QueueRefresh();
            };
            return card;
        }
        void Reflow()
        {
            if(!IsVisible||Item==null) return;
            Unregister(); UpdateLayout();
            var at=DisplayLayout.Beside(anchor,new Size(ActualWidth,ActualHeight),position,area); Left=at.X; Top=at.Y;
            foreach(Border card in row.Children) Attach(card);
        }

        // Places the live thumbnail of the card's window into its picture area, keeping the aspect ratio.
        void Attach(Border card)
        {
            if(Item==null||!IsVisible) return;
            var w = (IntPtr)card.Tag;
            var host = (Grid)((StackPanel)card.Child).Children[1];
            // Our live-glass windows are excluded from desktop capture; use their dedicated icon instead of a blank thumbnail.
            if (card.Visibility != Visibility.Visible || Native.IsIconic(w) || Item.Kind == "internal" || Item.Kind == "shelf") return;
            IntPtr thumb;
            if (DwmRegisterThumbnail(hwnd, w, out thumb) != 0) return;
            thumbs.Add(thumb);
            Native.SIZE src;
            if (DwmQueryThumbnailSourceSize(thumb, out src)!=0 || src.cx<=0 || src.cy<=0) return;
            var origin = host.TransformToAncestor(this).Transform(new Point(0, 0));
            double d = App.Dpi, bw = host.Width * d, bh = host.Height * d;
            double s = src.cx > 0 && src.cy > 0 ? Math.Min(bw / src.cx, bh / src.cy) : 1;
            double tw = src.cx * s, th = src.cy * s, x = origin.X * d + (bw - tw) / 2, y = origin.Y * d + (bh - th) / 2;
            var p = new THUMB_PROPS
            {
                dwFlags = 0x1 | 0x4 | 0x8,   // destination, opacity, visible
                rcDestination = new Native.RECT { Left = (int)x, Top = (int)y, Right = (int)(x + tw), Bottom = (int)(y + th) },
                opacity = 255, fVisible = true
            };
            if (DwmUpdateThumbnailProperties(thumb, ref p)==0) host.Children[1].Visibility=Visibility.Hidden;
        }

        void Unregister()
        {
            foreach (var t in thumbs) DwmUnregisterThumbnail(t);
            thumbs.Clear();
        }

        public void MaybeHide() { if (!hideSoon.IsEnabled) hideSoon.Start(); }

        public void Close2()
        {
            hideSoon.Stop();
            Unregister();
            Item = null;
            windows=null; appIcon=null; minimized.Clear(); aspects.Clear(); row.Children.Clear();
            Hide();
            hideSoon.Stop(); // hiding a hovered card can itself raise MouseLeave
        }
    }
}
