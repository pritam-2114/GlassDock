using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using System.Windows.Automation;
using System.Threading.Tasks;

namespace OpenDock
{
    class TrayApp
    {
        public string Name, Exe, Aumid, Target;   // Target: the app's Start-menu entry, when there is one
        public uint Pid;
        public ImageSource Icon;
        public Action TrayInvoke, TrayMenu, TrayMiddle;
        public Action<int,TrayPopup> DispatchTray;
        public string TrayKey;
        public System.Windows.Rect TrayBounds=System.Windows.Rect.Empty;
        public string Detail;
        public bool FromTray, BackgroundOnly;

        // Bring up the app's window; single-instance tray apps (Discord, Steam, Spotify...) show themselves when relaunched.
        public void Open()
        {
            if (TrayInvoke != null) { TrayInvoke(); return; }
            if (Launcher.IsTaskManager(Exe)) { Launcher.TaskManager(); return; }
            var w = App.Wins.FirstOrDefault(x => string.Equals(x.Exe, Exe, StringComparison.OrdinalIgnoreCase));
            if (w != null) { Native.Activate(w.Hwnd); return; }
            var hidden = HiddenMainWindow();
            if (hidden != IntPtr.Zero)
            {
                Native.ShowWindow(hidden, Native.SW_SHOW);   // async; activate once the app has shown it
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                t.Tick += delegate { t.Stop(); Native.Activate(hidden); App.QueueRefresh(); };
                t.Start();
            }
            else if (Target != null || !Tray.IsHost(Exe)) Launcher.Open(Target ?? Exe);
        }

        // "Minimize to tray" usually just hides the app's main window. Find it: titled, has a caption or frame,
        // not a tool window, reasonably large -- the biggest such hidden window the process owns.
        internal IntPtr HiddenMainWindow()
        {
            IntPtr best = IntPtr.Zero; long bestArea = 0;
            Native.EnumWindows((h, l) =>
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid != Pid || Native.IsWindowVisible(h) || Native.GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero || Native.GetWindowTextLength(h) == 0) return true;
                int style = Native.GetWindowLong(h, Native.GWL_STYLE), ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                if ((style & 0x00C00000) == 0 && (style & 0x00040000) == 0) return true;   // WS_CAPTION / WS_THICKFRAME
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                Native.RECT r; Native.GetWindowRect(h, out r);
                long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (r.Right - r.Left >= 300 && r.Bottom - r.Top >= 200 && area > bestArea) { best = h; bestArea = area; }
                return true;
            }, IntPtr.Zero);
            return best;
        }


        // Politely: ask every window the app owns (including its hidden tray window) to close.
        public void Quit()
        {
            Native.EnumWindows((h, l) =>
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == Pid) Native.PostMessage(h, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        // An app's own exe: every copy of it (Discord, Steam... run several processes, all theirs). A shared host
        // (scripts in python / node / java, rundll32 helpers): only this one process and what it started -- other
        // programs running in the same host would lose their unsaved work too.
        public void Kill()
        {
            if (Tray.IsHost(Exe))
            {
                if (Pid == 0 || !string.Equals(Native.ProcessPath(Pid), Exe, StringComparison.OrdinalIgnoreCase)) return;   // gone, or the id was reused
                try
                {
                    var p = Process.Start(new ProcessStartInfo("taskkill.exe", "/PID " + Pid + " /T /F") { CreateNoWindow = true, UseShellExecute = false });
                    if (p != null) p.WaitForExit(5000);
                }
                catch (Exception ex) { App.Log(ex); }
                return;
            }
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try { if (string.Equals(Native.ProcessPath((uint)p.Id), Exe, StringComparison.OrdinalIgnoreCase)) p.Kill(); } catch { }
                }
        }
    }

    // Windows records every app that puts an icon in the notification area (exe path + a snapshot of the icon)
    // under HKCU\Control Panel\NotifyIconSettings. The ones whose process is alive are the background apps.
    static class Tray
    {
        // The borderless phone mirror hides every form when minimized to tray.
        // Its single-instance event is available even if Explorer lost the icon.
        internal static readonly string PhoneExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\iPhoneControl\app\IPhoneConnect.exe");
        internal static bool PhoneRunning()
        {
            EventWaitHandle signal;
            try {
                if (!EventWaitHandle.TryOpenExisting("iPhoneConnect.Show",out signal)) return false;
                signal.Dispose(); return true;
            } catch (UnauthorizedAccessException) { return false; }
        }
        internal static void ShowPhone()
        {
            EventWaitHandle signal;
            try {
                if (EventWaitHandle.TryOpenExisting("iPhoneConnect.Show",out signal))
                {
                    using(signal) { signal.Set(); }
                    return;
                }
            } catch (UnauthorizedAccessException) {}
            if (File.Exists(PhoneExe)) Launcher.Open(PhoneExe);
        }
        internal static bool IsPhone(TrayApp a)
        {
            var name=(a.Name??"").Trim();
            return string.Equals(a.Exe,PhoneExe,StringComparison.OrdinalIgnoreCase)
                || name.Equals("iPhone Connect",StringComparison.OrdinalIgnoreCase)
                || name.Equals("IPhoneConnect",StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("iPhone Connect ",StringComparison.OrdinalIgnoreCase);
        }
        internal static void AddPhone(List<TrayApp> list,bool running)
        {
            if(!running) return;
            var native=list.FirstOrDefault(a=>IsPhone(a) && a.TrayMenu!=null);
            list.RemoveAll(IsPhone);
            list.Insert(0,new TrayApp {Name="iPhone Connect",Exe=PhoneExe,BackgroundOnly=true,TrayInvoke=ShowPhone,
                TrayKey=native==null?null:native.TrayKey,
                DispatchTray=native==null?null:native.DispatchTray,
                TrayBounds=native==null?System.Windows.Rect.Empty:native.TrayBounds,
                TrayMenu=native==null?null:native.TrayMenu});
        }
        // On Windows 10 the notification icons are toolbar buttons, including
        // those in the overflow panel. Resolve only the notification toolbars.
        internal static bool MemoryTip(string title)
        {
            return title!=null && title.StartsWith("Physical memory:",StringComparison.OrdinalIgnoreCase)
                && title.TrimEnd().EndsWith("%");
        }

        static string Caption(AutomationElement el)
        {
            return (el.Current.Name??"").Trim().Split('\n','\r')[0].Trim();
        }

        // Explorer's overflow strip is hidden. Its buttons still have real client
        // coordinates. Look up the SAME button again at click time since the
        // order and the percentage can change while our menu is open.
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ScreenToClient(IntPtr window, ref Native.POINT pt);
        // Until Explorer first shows overflow its client rectangle can cover
        // only one row. A fresh UIA button is valid even below that row.
        // These coordinates go only to that toolbar, never to the desktop.
        internal static bool ValidTrayPoint(int x,int y)
        {
            return x>=0 && y>=0 && x<=short.MaxValue && y<=short.MaxValue;
        }
        static bool SendTrayClick(IntPtr toolbar,string id,string title,int key,TrayPopup popup)
        {
            if(!Native.IsWindow(toolbar) || Native.ClassName(toolbar)!="ToolbarWindow32") return false;
            var root=AutomationElement.FromHandle(toolbar);
            foreach(AutomationElement b in root.FindAll(TreeScope.Children,Condition.TrueCondition))
            {
                var info=b.Current;
                if(!info.IsEnabled || info.AutomationId!=id) continue;
                string fresh=Caption(b);
                if(title!=fresh && !(MemoryTip(title)&&MemoryTip(fresh)) &&
                    !(id.Length>0 && title.Contains(":") && fresh.StartsWith(title.Split(':')[0]+":",StringComparison.Ordinal))) continue;
                var box=info.BoundingRectangle;
                if(box.IsEmpty || box.Width<2 || box.Height<2) return false;
                var p=new Native.POINT { X=(int)(box.X+box.Width/2),Y=(int)(box.Y+box.Height/2) };
                if(!ScreenToClient(toolbar,ref p) || !ValidTrayPoint(p.X,p.Y)) return false;
                var point=(IntPtr)((p.Y<<16)|p.X);
                uint down=key==2 ? 0x204u : key==16 ? 0x207u : 0x201u;
                // The toolbar must see a hover first. It can run a nested
                // message loop on button down, so always queue the release.
                IntPtr result;
                if(Native.SendMessageTimeout(toolbar,0x200,IntPtr.Zero,point,2,300,out result)==IntPtr.Zero) return false;
                if(popup!=null && !popup.Prepare(box)) return true; // superseded while Explorer was resolving the icon
                Func<bool> click=()=>{
                    Native.PostMessage(toolbar,0x200,IntPtr.Zero,point);
                    if(!Native.PostMessage(toolbar,down,(IntPtr)key,point)) return false;
                    Thread.Sleep(32); // worker thread
                    Native.PostMessage(toolbar,0x200,(IntPtr)key,point);
                    return Native.PostMessage(toolbar,down+1,IntPtr.Zero,point);
                };
                return popup==null ? click() : popup.Deliver(click);
            }
            return false;
        }

        static async void ClickButton(IntPtr bar,string id,string title,int key,TrayPopup popup=null)
        {
            try { if(await Task.Run(()=>SendTrayClick(bar,id,title,key,popup))) return; }
            catch(ElementNotAvailableException) {} catch(Exception ex) { App.Log(ex); }
            Sheet.Tell(null,"Tray icon unavailable","The Windows tray changed. Reopen Background Apps and try again.");
        }

        internal static List<TrayApp> ToolbarButtons()
        {
            var result = new List<TrayApp>();
            var shell=Native.FindWindow("Shell_TrayWnd",null);
            var tray = shell==IntPtr.Zero?IntPtr.Zero:Native.FindWindowEx(shell,IntPtr.Zero,"TrayNotifyWnd",null);
            var pager = tray==IntPtr.Zero ? IntPtr.Zero : Native.FindWindowEx(tray,IntPtr.Zero,"SysPager",null);
            foreach (var parent in new[] {pager,Native.FindWindow("NotifyIconOverflowWindow",null)})
            {
                if(parent==IntPtr.Zero) continue;
                var toolbar=Native.FindWindowEx(parent,IntPtr.Zero,"ToolbarWindow32",null);
                if(toolbar==IntPtr.Zero) continue;
                try {
                    var root=AutomationElement.FromHandle(toolbar);
                    foreach(AutomationElement button in root.FindAll(TreeScope.Children,Condition.TrueCondition))
                    {
                        try {
                            string name=Caption(button),id=button.Current.AutomationId;
                            if (name.Length==0 || !button.Current.IsEnabled) continue;
                            result.Add(new TrayApp { Name=name, FromTray=true, TrayBounds=button.Current.BoundingRectangle,
                                TrayKey=toolbar.ToString()+"/"+id,
                                DispatchTray=(key,popup)=>ClickButton(toolbar,id,name,key,popup),
                                TrayInvoke=()=>ClickButton(toolbar,id,name,1),
                                TrayMenu=()=>ClickButton(toolbar,id,name,2),
                                TrayMiddle=()=>ClickButton(toolbar,id,name,16) });
                        } catch(ElementNotAvailableException) {}
                    }
                } catch (ElementNotAvailableException) {} catch (Exception e) { App.Log(e); }
            }
            return result;
        }

        internal static void MergeTray(List<TrayApp> list,TrayApp app)
        {
            bool mem=String.Equals(Path.GetFileName(app.Exe),"memreduct.exe",StringComparison.OrdinalIgnoreCase);
            var tray=list.FirstOrDefault(a=>a.TrayInvoke!=null && (mem ? MemoryTip(a.Name) :
                string.Equals(a.Name,app.Name,StringComparison.OrdinalIgnoreCase)));
            if(tray==null) { list.Add(app);return; }
            if(mem)
            {
                tray.Detail=tray.Name.Substring(tray.Name.IndexOf(':')+1).Trim();
                tray.Name="Mem Reduct";
            }
            tray.Exe=app.Exe; tray.Pid=app.Pid; tray.Icon=app.Icon;
        }

        // Scan only when the user opens the menu. Keep discovery off the UI thread.
        public static List<TrayApp> Discover()
        {
            var list = new List<TrayApp>();
            try { list=ToolbarButtons(); } catch(Exception e) {App.Log(e);}
            var trayApps=new List<TrayApp>();
            try { trayApps=Running(); } catch(Exception e) {App.Log(e);}
            foreach(var app in trayApps) app.FromTray=true;
            foreach(var app in trayApps) MergeTray(list,app);
            var seen = new HashSet<string>(trayApps.Select(a=>a.Exe),StringComparer.OrdinalIgnoreCase);
            uint me=(uint)Process.GetCurrentProcess().Id;
            int session=Process.GetCurrentProcess().SessionId;
            var occupied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hidden=new HashSet<uint>();
            Native.EnumWindows((h,l)=>{
                uint pid; Native.GetWindowThreadProcessId(h,out pid);
                if (pid==me || Native.GetWindowTextLength(h)==0 || Native.GetWindow(h,4)!=IntPtr.Zero) return true;
                if (Native.IsWindowVisible(h) && (Native.GetWindowLong(h,Native.GWL_EXSTYLE)&Native.WS_EX_TOOLWINDOW)==0)
                    occupied.Add(Native.ProcessPath(pid));
                else hidden.Add(pid);
                return true;
            },IntPtr.Zero);
            foreach (var p in Process.GetProcesses()) using(p)
            {
                try {
                    uint pid=(uint)p.Id;
                    if(pid==me || p.SessionId!=session) continue;
                    string exe=Native.ProcessPath(pid);
                    if(string.IsNullOrEmpty(exe) || seen.Contains(exe) ||
                       exe.StartsWith(windir,StringComparison.OrdinalIgnoreCase) || IsHost(exe)) continue;
                    if(String.Equals(Path.GetFileName(exe),"memreduct.exe",StringComparison.OrdinalIgnoreCase))
                    {
                        seen.Add(exe);
                        MergeTray(list,new TrayApp {Name="Mem Reduct",Exe=exe,Pid=pid,BackgroundOnly=true});
                        continue;
                    }
                    if(occupied.Contains(exe))
                    {
                        var named=list.FirstOrDefault(a=>a.Exe==null && String.Equals(a.Name,Path.GetFileNameWithoutExtension(exe),StringComparison.OrdinalIgnoreCase));
                        if(named!=null) named.Exe=exe;
                        continue;
                    }
                    var entry=Apps.ByExe(exe);
                    var app=new TrayApp {Pid=pid,Exe=exe,BackgroundOnly=true};
                    bool hasWindow=hidden.Contains(pid) && app.HiddenMainWindow()!=IntPtr.Zero;
                    if(!hasWindow && entry==null) continue;
                    app.Target=entry==null ? null : entry.Target;
                    app.Name=entry==null ? Apps.FriendlyName(exe) : entry.Name;
                    if (String.IsNullOrWhiteSpace(app.Name)) continue;
                    seen.Add(exe);
                    MergeTray(list,app);
                } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {}
            }
            list=list.OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            AddPhone(list,PhoneRunning());
            return list;
        }

        public static List<TrayApp> Running()
        {
            var icons = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var tips = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                if (root != null)
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name))
                        {
                            var path = k == null ? null : k.GetValue("ExecutablePath") as string;
                            if (string.IsNullOrEmpty(path)) continue;
                            path = Apps.ExpandKnownFolder(path) ?? path;
                            if (!icons.ContainsKey(path)) icons[path] = k.GetValue("IconSnapshot") as byte[];
                            var tip = k.GetValue("InitialTooltip") as string;
                            if (!string.IsNullOrWhiteSpace(tip) && !tips.ContainsKey(path)) tips[path] = tip.Trim();
                        }

            var list = new List<TrayApp>();
            if(icons.Count==0) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint me = (uint)Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    uint pid = (uint)p.Id;
                    if (pid == me) continue;
                    string exe = Native.ProcessPath(pid);
                    if (exe == null || !icons.ContainsKey(exe) || !seen.Add(exe) || exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    string aumid = Native.ProcessAumid(pid);
                    var entry = (aumid != null ? Apps.ById(aumid) : null) ?? EntryFor(exe);
                    list.Add(new TrayApp { Exe = exe, Pid = pid, Aumid = aumid, Name = NameFor(exe, entry, tips), Icon = Png(icons[exe]),
                        Target = entry != null ? entry.Target : aumid != null ? "app:" + aumid : null });
                }
            return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static readonly string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar;

        // Tray processes are often an app's inner engine (SignalRGB runs app-2.5.74\Signal-x64\SignalRgb.exe while its
        // Start-menu entry is SignalRgbLauncher.exe one folder up). Use the Start entry whose folder contains the process.
        static AppEntry EntryFor(string exe)
        {
            AppEntry best = null; int bestLen = 0;
            foreach (var a in Apps.All)
            {
                if (a.Exe == null) continue;
                string dir = Path.GetDirectoryName(a.Exe) + Path.DirectorySeparatorChar;
                if (dir.StartsWith(windir, StringComparison.OrdinalIgnoreCase) || !exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase) || dir.Length <= bestLen) continue;
                best = a; bestLen = dir.Length;
            }
            return best;
        }

        static readonly string[] hosts = { "python.exe", "pythonw.exe", "javaw.exe", "java.exe", "node.exe", "electron.exe", "rundll32.exe" };
        public static bool IsHost(string exe) { return exe != null && hosts.Contains(Path.GetFileName(exe).ToLowerInvariant()); }

        static string NameFor(string exe, AppEntry entry, Dictionary<string, string> tips)
        {
            if (entry != null) return entry.Name;
            string tip;
            // scripts running inside a generic host are better known by their tray tooltip ("OpenClicky", not "Python 3.10")
            if (hosts.Contains(Path.GetFileName(exe).ToLowerInvariant()) && tips.TryGetValue(exe, out tip)) return tip;
            string name = Apps.FriendlyName(exe);
            return name.EndsWith(" notification icon", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 18) : name;
        }

        static ImageSource Png(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = new MemoryStream(data);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }
    }
}
