using System;
using System.Runtime.InteropServices;
using System.Windows;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace OpenDock
{
    [ComVisible(true),Guid("00000121-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IStackDropSource {
        [PreserveSig] int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool escape,uint keys);
        [PreserveSig] int GiveFeedback(uint effect);
        }
    // Explorer's data object supplies CF_HDROP, Shell IDList and file metadata
    // to native, browser and WinForms drop targets in their preferred format.
    static class FileDrag
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CopyData { public IntPtr tag; public int bytes; public IntPtr data; }

        // Offer paths to the existing iPhone transfer panel. The user still
        // selects a destination and confirms the transfer there.
        internal static bool OfferToPhone(string[] files)
        {
            var h=Native.FindWindow(null,"iPhone Connect");
            uint pid;
            if(h==IntPtr.Zero || Native.GetWindowThreadProcessId(h,out pid)==0 ||
               !string.Equals(Native.ProcessPath(pid),Tray.PhoneExe,StringComparison.OrdinalIgnoreCase))return false;
            var paths=string.Join("\n",files);
            if(paths.Length>32767)return false;
            var packet=new CopyData { tag=(IntPtr)0x49434450, bytes=paths.Length*2, data=Marshal.StringToHGlobalUni(paths) };
            IntPtr ptr=Marshal.AllocHGlobal(Marshal.SizeOf(packet)), result;
            try {
                Marshal.StructureToPtr(packet,ptr,false);
                return Native.SendMessageTimeout(h,0x4A,IntPtr.Zero,ptr,2,800,out result)!=IntPtr.Zero && result!=(IntPtr)0;
            } finally { Marshal.FreeHGlobal(ptr); Marshal.FreeHGlobal(packet.data); }
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out ComData data);
        }
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem item);
        [DllImport("ole32.dll")]
        static extern int DoDragDrop(ComData data,IStackDropSource source,uint effects,out uint result);

        // Remember the actual release target. A fast release can precede OLE DragEnter.
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        public sealed class StackDrag : IStackDropSource {
            public bool OnPhone;
            public int QueryContinueDrag(bool escape,uint keys) {
                if(escape || (keys & 2)!=0) return 0x40101;
                if((keys & 1)!=0) return 0;
                Native.POINT p;
                uint pid;
                if(Native.GetCursorPos(out p) && Native.GetWindowThreadProcessId(Native.WindowFromPoint(p),out pid)!=0)
                    OnPhone=string.Equals(Native.ProcessPath(pid),Tray.PhoneExe,StringComparison.OrdinalIgnoreCase);
                return 0x40100;
            }
            public int GiveFeedback(uint effect) { return 0x40102; }
        }

        internal static ComData ShellData(string path)
        {
            Guid itemId=typeof(IShellItem).GUID, dataId=typeof(ComData).GUID;
            var handler=new Guid("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4");
            IShellItem item;
            SHCreateItemFromParsingName(path,IntPtr.Zero,ref itemId,out item);
            try {
                ComData data;
                item.BindToHandler(IntPtr.Zero,ref handler,ref dataId,out data);
                return data;
            } finally { Marshal.ReleaseComObject(item); }
        }

        internal static void Start(FrameworkElement source,string path)
        {
            const DragDropEffects allowed=DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link;
            ComData data;
            try { data=ShellData(path); }
            catch(COMException) {
                DragDrop.DoDragDrop(source,StackWindow.FilePayload(path),allowed);
                return;
            }
            try {
                uint effect;
                System.Windows.Forms.Application.OleRequired();
                var drag=new StackDrag();
                int hr=DoDragDrop(data,drag,(uint)allowed,out effect);
                Marshal.ThrowExceptionForHR(hr);
                if(hr==0x40100 && effect==0 && drag.OnPhone && !OfferToPhone(new[]{path}))
                    Sheet.Tell(null,"iPhone Connect","The transfer panel did not respond. Try opening it and dropping the file there.");
            } finally { Marshal.ReleaseComObject(data); }
        }
    }
}
