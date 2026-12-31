using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace OpenDock
{
    // Resolve only the selected Recycle Bin objects. Never delete $R or $I files by path.
    static class TrashSelection
    {
        [DllImport("shell32.dll",PreserveSig=false)]
        static extern void SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)]object item,out IntPtr pidl);
        [DllImport("shell32.dll",PreserveSig=false)]
        static extern void SHCreateItemFromIDList(IntPtr pidl,ref Guid id,out IntPtr item);

        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise();void Unadvise();void SetOperationFlags(uint flags);
            void SetProgressMessage();void SetProgressDialog();void SetProperties();void SetOwnerWindow();
            void ApplyPropertiesToItem();void ApplyPropertiesToItems();void RenameItem();void RenameItems();
            void MoveItem();void MoveItems();void CopyItem();void CopyItems();
            void DeleteItem(IntPtr item,IntPtr progress);
            void DeleteItems();void NewItem();void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }

        internal static void Delete(HashSet<string> paths)
        {
            if(paths==null || paths.Count==0)return;
            var pending=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
            var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            try {
                op.SetOperationFlags(0x2414); // silent, already confirmed, no related files
                var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach(dynamic entry in shell.NameSpace(10).Items()){
                    if(!pending.Remove((string)entry.Path))continue;
                    IntPtr pidl=IntPtr.Zero,item=IntPtr.Zero;
                    try{
                        SHGetIDListFromObject((object)entry,out pidl);
                        SHCreateItemFromIDList(pidl,ref iid,out item);
                        op.DeleteItem(item,IntPtr.Zero);
                    }finally{
                        if(item!=IntPtr.Zero)Marshal.Release(item);
                        Marshal.FreeCoTaskMem(pidl);
                    }
                }
                if(pending.Count!=0)throw new InvalidOperationException("Trash selection changed");
                op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                if(aborted)throw new InvalidOperationException("Trash operation cancelled");
            }finally{Marshal.ReleaseComObject(op);}
        }
    }
}
