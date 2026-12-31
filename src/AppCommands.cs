using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace OpenDock
{
    partial class MenuBarWindow
    {
        static bool AppWindow(IntPtr h)
        {
            if(h==IntPtr.Zero || !Native.IsWindow(h))return false;
            string cls=Native.ClassName(h);
            if(cls=="Progman" || cls=="WorkerW" || cls.StartsWith("Shell_"))return false;
            var source=HwndSource.FromHwnd(h);
            return source==null || source.RootVisual is MacWindow;
        }

        void BuildWindowCommands(MenuItem window,IntPtr target)
        {
            if(!AppWindow(target)){
                window.Items.Add(Cmd("Mission Control","Ctrl+Alt+↑",()=>MissionControl.Toggle(IntPtr.Zero)));
                return;
            }
            uint pid=OwnerPid(target);
            Action<Action> run=action=>{if(OwnerPid(target)==pid)action();};
            window.Items.Add(Cmd("Minimize", null, () => run(()=>Native.ShowWindow(target,Native.SW_MINIMIZE))));
            window.Items.Add(Cmd(Native.IsZoomed(target)?"Restore":"Maximize", null, () => run(()=>Native.ShowWindow(target,Native.IsZoomed(target)?Native.SW_RESTORE:Native.SW_MAXIMIZE))));
            window.Items.Add(Cmd("Fill", "Ctrl+Alt+Enter", () => run(()=>Tiling.Move(target, Tiling.Spot.Fill))));
            window.Items.Add(Cmd("Center", null, () => run(()=>Tiling.Move(target, Tiling.Spot.Center))));
            // macOS 15's Move & Resize: halves, quarters, and arranging the two front windows together.
            var tile = new MenuItem { Header = "Move & Resize" };
            foreach (var spot in Tiling.MoveSpots)
            {
                var s = spot;
                if (s == Tiling.Spot.TopLeft) tile.Items.Add(new Separator());
                tile.Items.Add(Cmd(Tiling.Name(s), s == Tiling.Spot.Left ? "Ctrl+Alt+←" : s == Tiling.Spot.Right ? "Ctrl+Alt+→" : null, () => run(()=>Tiling.Move(target, s))));
            }
            tile.Items.Add(new Separator());
            tile.Items.Add(Cmd("Left & Right", null, () => Tiling.Arrange(Tiling.Spot.Left, Tiling.Spot.Right)));
            tile.Items.Add(Cmd("Right & Left", null, () => Tiling.Arrange(Tiling.Spot.Right, Tiling.Spot.Left)));
            tile.Items.Add(Cmd("Top & Bottom", null, () => Tiling.Arrange(Tiling.Spot.Top, Tiling.Spot.Bottom)));
            tile.Items.Add(Cmd("Quarters", null, Tiling.Quarters));
            tile.Items.Add(Cmd("Recent Windows", "Ctrl+Alt+R", RecentArrange.Arrange));
            tile.Items.Add(new Separator());
            tile.Items.Add(Cmd("Return to Previous Size", "Ctrl+Alt+Backspace", () => run(()=>Tiling.Move(target, Tiling.Spot.Restore))));
            window.Items.Add(tile);
            window.Items.Add(new Separator());
            window.Items.Add(Cmd("Mission Control", "Ctrl+Alt+↑", () => MissionControl.Toggle(IntPtr.Zero)));
            window.Items.Add(Cmd("Show All Windows", "Ctrl+Alt+↓", () => MissionControl.Toggle(target)));
            window.Items.Add(Cmd("Close Window", "Alt+F4", () => run(()=>Native.RequestClose(target))));

        }

        void BindCommands(MenuItem menuItem,string heading)
        {
            menuItem.Items.Add(new MenuItem());
            menuItem.SubmenuOpened+=(sender,e)=>{
                if(e.OriginalSource!=menuItem)return;
                menuItem.Items.Clear();
                BuildCommands(menuItem,heading,TargetHandle());
            };
        }

        // Classic programs expose their actual menu labels, command IDs and enabled states.
        [DllImport("user32.dll")] static extern IntPtr GetMenu(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr menu,int index);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll")] static extern uint GetMenuItemID(IntPtr menu,int index);
        [DllImport("user32.dll")] static extern uint GetMenuState(IntPtr menu,uint index,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetMenuString(IntPtr menu,uint index,StringBuilder text,int size,uint flags);
        static string LabelAt(IntPtr m,int i)
        {
            var text=new StringBuilder(256);
            GetMenuString(m,(uint)i,text,text.Capacity,0x400);
            return text.ToString().Replace("&&","\u0001").Replace("&","").Replace("\u0001","&").Trim();
        }
        static void ImportMenu(MenuItem parent,IntPtr h,uint pid,IntPtr root,IntPtr m,int depth)
        {
            if(m==IntPtr.Zero || depth>3)return;
            int count=Math.Min(80,GetMenuItemCount(m));
            bool gap=false;
            for(int i=0;i<count;i++){
                uint state=GetMenuState(m,(uint)i,0x400);
                if((state&0x800)!=0){gap=true;continue;}
                string[] parts=LabelAt(m,i).Split('\t');
                if(parts[0].Length==0)continue;
                int index=i;
                uint id=GetMenuItemID(m,index);
                IntPtr sub=GetSubMenu(m,index);
                if(sub==IntPtr.Zero && (id==0 || id>65535))continue;
                var entry=Cmd(parts[0].Replace("_","__"),parts.Length>1?parts[1]:null,()=>{
                    if(sub!=IntPtr.Zero || OwnerPid(h)!=pid || GetMenu(h)!=root ||
                       GetMenuItemID(m,index)!=id || (GetMenuState(m,(uint)index,0x400)&3)!=0)return;
                    Native.Activate(h);
                    if(!Native.PostMessage(h,0x111,(IntPtr)id,IntPtr.Zero))
                        Sheet.Tell(null,"Command unavailable","Windows blocked this command. Use the app’s own menu.");
                },(state&3)==0);
                entry.IsChecked=(state&8)!=0;
                if(sub!=IntPtr.Zero){
                    ImportMenu(entry,h,pid,root,sub,depth+1);
                    if(entry.Items.Count==0)continue;
                }
                if(gap && parent.Items.Count>0)parent.Items.Add(new Separator());
                gap=false;
                parent.Items.Add(entry);
            }
        }

        internal void BuildCommands(MenuItem list,string heading,IntPtr h)
        {
            bool valid=AppWindow(h);
            uint pid=OwnerPid(h);
            string exe=valid?Windows.ExeOf(h):null;
            string app=(Path.GetFileNameWithoutExtension(exe)??"").ToLowerInvariant();
            IntPtr root=valid?GetMenu(h):IntPtr.Zero;
            for(int i=0;i<Math.Min(32,GetMenuItemCount(root));i++){
                if(!string.Equals(LabelAt(root,i),heading,StringComparison.OrdinalIgnoreCase))continue;
                ImportMenu(list,h,pid,root,GetSubMenu(root,i),0);
                break;
            }
            bool native=list.Items.Count>0;
            bool browser=app=="chrome" || app=="msedge" || app=="firefox" || app=="brave";
            bool editor=app=="notepad" || app=="code" || app=="notepad++" || app=="winword" || app=="excel" || app=="powerpnt";
            bool folder=app=="explorer" || current=="Finder";
            bool task=app=="taskmgr" || Native.ClassName(h)=="TaskManagerWindow";
            Action<string,string,byte[]> key=(label,gesture,keys)=>list.Items.Add(Cmd(label,gesture,()=>{
                if(pid!=0 && OwnerPid(h)==pid)SendTo(h,keys);
            }));
            Action<string,char> ctrl=(label,c)=>key(label,"Ctrl+"+c,new byte[]{17,(byte)c});
            Action gap=()=>{if(list.Items.Count>0)list.Items.Add(new Separator());};
            if(heading=="File"){
                if(!native && valid){
                    if(browser || editor || folder)ctrl(browser || folder?"New Window":"New",'N');
                    if(browser)ctrl("New Tab",'T');
                    if(browser || editor){
                        ctrl("Open…",'O');ctrl(browser?"Save Page As…":"Save",'S');
                        if(editor)key("Save As…","Ctrl+Shift+S",new byte[]{17,16,83});
                        ctrl("Print…",'P');
                    }
                    if(browser)ctrl("Close Tab",'W');
                    if(app=="spotify")ctrl("New Playlist",'N');
                }
                if(!valid || File.Exists(exe)){
                    gap();
                    list.Items.Add(Cmd(valid?"Show App in Finder":"Open Home Folder",null,
                        ()=>App.ShowInFinder(valid?exe:Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))));
                }
                if(!native && valid)list.Items.Add(Cmd("Close Window","Alt+F4",()=>{if(OwnerPid(h)==pid)Native.RequestClose(h);}));
            }else if(heading=="Edit"){
                if(!native && valid && !task){
                    ctrl("Undo",'Z');
                    if(app=="code" || browser)key("Redo","Ctrl+Shift+Z",new byte[]{17,16,90});
                    else ctrl("Redo",'Y');
                    gap();ctrl("Cut",'X');ctrl("Copy",'C');ctrl("Paste",'V');ctrl("Select All",'A');
                    if(browser || editor || folder || app=="spotify")ctrl("Find…",'F');
                }
                gap();
                key("Clipboard History","Win+V",new byte[]{91,86});
                key("Emoji & Symbols","Win+.",new byte[]{91,190});
            }else if(heading=="View"){
                if(!native && valid){
                    if(browser || app=="code" || app=="spotify" || app=="notepad" || app=="codex"){
                        key("Zoom In","Ctrl++",new byte[]{17,187});
                        key("Zoom Out","Ctrl+−",new byte[]{17,189});ctrl("Actual Size",'0');
                    }
                    if(browser || app=="code" || app=="explorer")key("Full Screen","F11",new byte[]{122});
                    if(browser || app=="explorer" || task)key("Refresh","F5",new byte[]{116});
                }
                gap();
                if(valid)list.Items.Add(Cmd("Show App Windows",null,()=>{if(OwnerPid(h)==pid)MissionControl.Toggle(h);}));
                list.Items.Add(Cmd("Mission Control","Ctrl+Alt+↑",()=>MissionControl.Toggle(IntPtr.Zero)));
            }else if(heading=="Help"){
                if(!native && valid && (browser || editor || app=="explorer"))key("App Help","F1",new byte[]{112});
                if(!native && app=="spotify")list.Items.Add(Cmd("Spotify Support",null,()=>Launcher.Open("https://support.spotify.com/")));
                gap();
                list.Items.Add(searchItem);
                list.Items.Add(Cmd("GlassDock Shortcuts",null,()=>Sheet.Tell(null,"GlassDock Shortcuts",
                    "Search   Alt+Space\nMission Control   Ctrl+Alt+↑\nApp windows   Ctrl+Alt+↓\nTile left or right   Ctrl+Alt+← / →\nReturn to Windows   Ctrl+Alt+F12")));
            }
        }
    }
}
