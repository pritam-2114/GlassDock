using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace OpenDock
{
    // Explorer receives the real click at its hidden toolbar. Follow only the
    // first menu produced by that click, never its child menus or app windows.
    sealed class TrayPopup
    {
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Input);
        readonly Native.WinEventProc shown;
        readonly HashSet<IntPtr> existing=new HashSet<IntPtr>();
        IntPtr showHook,menuHook,menu;
        uint pid,thread;
        readonly FrameworkElement surface;
        readonly Button button;
        readonly TrayApp app;
        readonly int key;
        Rect panel,row,work,source;
        long start,attached;
        int scans,attempts;
        bool finishing;
        static TrayPopup pending;
        double gap;
        static readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        static long Now {get {return clock.ElapsedMilliseconds;}}

        internal TrayPopup(FrameworkElement surface,Button row,TrayApp app,int key)
        {
            this.surface=surface;button=row;this.app=app;this.key=key;
            shown=OnShow;
            timer.Tick+=delegate { Check(); };
        }

        internal static Point Position(Rect panel,Rect row,Size size,Rect work,double gap)
        {
            double left=panel.Left-work.Left, right=work.Right-panel.Right;
            bool useLeft=left>right || (left==right && left>=size.Width+gap);
            var p=new Point(useLeft ? panel.Left-gap-size.Width : panel.Right+gap,row.Top);
            return DisplayLayout.Clamp(p,size,work);
        }

        static Rect Bounds(FrameworkElement element)
        {
            return new Rect(element.PointToScreen(new Point(0,0)),
                element.PointToScreen(new Point(element.ActualWidth,element.ActualHeight)));
        }

        // Elevated programs may choose their own position and refuse later
        // moves. Learn each icon's size in memory, never its menu contents.
        static readonly Dictionary<string,Size> sizes=new Dictionary<string,Size>();
        string SizeKey {get {return app.Exe??app.TrayKey;}}
        Point? origin;
        volatile bool complete;
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        internal bool Deliver(Func<bool> click)
        {
            if(complete) return true;
            if(!origin.HasValue) return click();
            Native.POINT before;
            int x=(int)Math.Round(origin.Value.X),y=(int)Math.Round(origin.Value.Y);
            if(GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0 || !Native.GetCursorPos(out before) ||
                !row.Contains(before.X,before.Y) || !SetCursorPos(x,y)) return click();
            try {
                bool ok=click();
                long until=Now+100;
                while(ok && !complete && Now<until) System.Threading.Thread.Sleep(3);
                return ok;
            } finally {
                Native.POINT p;
                if(Native.GetCursorPos(out p) && p.X==x && p.Y==y) SetCursorPos(before.X,before.Y);
            }
        }

        internal bool Prepare(Rect icon)
        {
            var ui=button.Dispatcher;
            if(ui.HasShutdownStarted || complete) return false;
            if(!ui.CheckAccess()) return ui.Invoke(new Func<bool>(()=>Prepare(icon)));
            if(finishing || complete || !button.IsLoaded || !surface.IsLoaded) return false;
            if(pending!=null && pending!=this) pending.Stop(false);
            panel=Bounds(surface);row=Bounds(button);source=icon;
            double scale=panel.Width/surface.ActualWidth;
            gap=Math.Max(2,Math.Round(5*scale));
            work=Box(DisplayLayout.Selected.Work);
            if(work.Width>gap*2 && work.Height>gap*2) work.Inflate(-gap,-gap);
            if(key==2 && SizeKey!=null)
            {
                Size size;
                bool known=sizes.TryGetValue(SizeKey,out size);
                if(known || (app.Pid!=0 && Native.Elevated(app.Pid)))
                {
                    if(!known) size=new Size(187*scale,239*scale);
                    origin=Position(panel,row,size,work,gap);
                }
            }
            existing.Clear();
            Native.EnumWindows((h,l)=>{
                if(Native.IsWindowVisible(h) && BackgroundAppsWindow.IsNativeMenu(h)) existing.Add(h);
                return true;
            },IntPtr.Zero);
            pending=this;finishing=false;
            start=Now;
            // Out-of-context notifications run on this dispatcher. No hooks
            // remain installed when a menu is found or the request expires.
            menuHook=Native.SetWinEventHook(6,6,IntPtr.Zero,shown,0,0,0);
            showHook=Native.SetWinEventHook(0x8002,0x8002,IntPtr.Zero,shown,0,0,0);
            timer.Interval=TimeSpan.FromMilliseconds(35);
            timer.Start();
            return true;
        }

        void Unhook()
        {
            if(showHook!=IntPtr.Zero) Native.UnhookWinEvent(showHook);
            if(menuHook!=IntPtr.Zero) Native.UnhookWinEvent(menuHook);
            showHook=menuHook=IntPtr.Zero;
        }

        void OnShow(IntPtr hook,uint ev,IntPtr h,int obj,int child,uint tid,uint time)
        {
            if(complete || menu!=IntPtr.Zero || h==IntPtr.Zero || (obj!=0 && ev!=6) ||
               (hook!=showHook && hook!=menuHook)) return;
            try { Consider(h); } catch(Exception e) {Stop(false);App.Log(e);}
        }

        static Rect Box(Native.RECT r)
        {
            return new Rect(r.Left,r.Top,Math.Max(0,r.Right-r.Left),Math.Max(0,r.Bottom-r.Top));
        }

        void Consider(IntPtr h)
        {
            if(existing.Contains(h) || !Native.IsWindowVisible(h) ||
               !BackgroundAppsWindow.IsNativeMenu(h)) return;
            Native.RECT bounds;
            if(!Native.GetWindowRect(h,out bounds)) return;
            Rect box=Box(bounds);
            if(box.Width<10 || box.Height<10) return;
            uint owner;
            var tid=Native.GetWindowThreadProcessId(h,out owner);
            if(tid==0 || owner==0) return;
            if(origin.HasValue && app.Pid!=0 && app.Pid!=owner) return;
            var nearby=box; nearby.Inflate(24*gap,24*gap);
            if(!nearby.IntersectsWith(row) && (source.IsEmpty || !nearby.IntersectsWith(source)) &&
               owner!=app.Pid && (app.Exe==null || !String.Equals(app.Exe,Native.ProcessPath(owner),StringComparison.OrdinalIgnoreCase))) return;
            complete=true;
            if(origin.HasValue && SizeKey!=null) sizes[SizeKey]=box.Size;
            menu=h; pid=owner; thread=tid; attached=Now;
            if(finishing) {Stop(true);return;}
            button.Tag="TrayMenuOpen";
            Unhook();
            Move(box);
        }

        void Move(Rect box)
        {
            Point p=Position(panel,row,box.Size,work,gap);
            if(Math.Abs(box.X-p.X)<1 && Math.Abs(box.Y-p.Y)<1) return;
            if(attempts++>=4) return;
            const uint noZOrder=4, asyncPosition=0x4000;
            if(!Native.SetWindowPos(menu,IntPtr.Zero,(int)Math.Round(p.X),(int)Math.Round(p.Y),0,0,
                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | noZOrder | asyncPosition))
            {
                attempts=4;
                if(key==2 && SizeKey!=null && Native.Elevated(pid)) sizes[SizeKey]=box.Size;
            }
        }

        bool Matches()
        {
            uint current;
            return menu!=IntPtr.Zero && Native.IsWindowVisible(menu) &&
                Native.GetWindowThreadProcessId(menu,out current)==thread && current==pid &&
                BackgroundAppsWindow.IsNativeMenu(menu);
        }

        void Check()
        {
            if(pending!=this) return;
            if(menu==IntPtr.Zero)
            {
                if(Now-start>(finishing?260:1250)) {Stop(false);return;}
                // Short fallback for tray hosts which do not emit a show event.
                scans++;
                if(scans<=4 || scans%4==0)
                    Native.EnumWindows((h,l)=>{Consider(h);return menu==IntPtr.Zero;},IntPtr.Zero);
                return;
            }
            if(!Matches()) { Stop(false); return; }
            if(Now-attached<450)
            {
                Native.RECT bounds;
                if(Native.GetWindowRect(menu,out bounds)) Move(Box(bounds));
            }
            else if(timer.Interval.TotalMilliseconds<120) timer.Interval=TimeSpan.FromMilliseconds(120);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct GuiThreadInfo
        {
            public int size; public uint flags;
            public IntPtr active,focus,capture,menuOwner,move,caret;
            public Native.RECT caretRect;
        }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid,ref GuiThreadInfo info);

        void CancelClassic()
        {
            var info=new GuiThreadInfo {size=Marshal.SizeOf(typeof(GuiThreadInfo))};
            uint owner;
            if(GetGUIThreadInfo(thread,ref info) && info.menuOwner!=IntPtr.Zero &&
               Native.GetWindowThreadProcessId(info.menuOwner,out owner)==thread && owner==pid)
                Native.PostMessage(info.menuOwner,0x1f /* WM_CANCELMODE */,IntPtr.Zero,IntPtr.Zero);
        }

        internal void Finish()
        {
            // The click may already be queued on Explorer's thread. Dismiss
            // only the corresponding late popup during a short grace period.
            if(pending==this && menu==IntPtr.Zero && Now-start<260)
            { finishing=true;return; }
            Stop(true);
        }

        void Stop(bool dismiss)
        {
            if(pending==this) pending=null;
            complete=true;
            timer.Stop(); Unhook();
            if(dismiss && Matches())
            {
                if(Native.ClassName(menu)=="#32768")
                    CancelClassic();
                else Native.PostMessage(menu,0x100 /* WM_KEYDOWN */,(IntPtr)27,(IntPtr)1);
            }
            button.ClearValue(FrameworkElement.TagProperty);
            menu=IntPtr.Zero; existing.Clear();
        }
    }
}
