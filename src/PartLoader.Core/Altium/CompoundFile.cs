using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace PartLoader.Core.Altium;

/// <summary>A folder inside a compound file. Names ignore case, as in Windows.</summary>
public sealed class CompoundStorage
{
    public SortedDictionary<string, byte[]> Streams { get; } = new(StringComparer.OrdinalIgnoreCase);
    public SortedDictionary<string, CompoundStorage> Storages { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The storage with this name, created when missing.</summary>
    public CompoundStorage Folder(string name) => Storages.TryGetValue(name, out var s) ? s : Storages[name] = new();
}

/// <summary>
/// Reads and writes OLE compound files, the container of .SchLib, .PcbLib and .IntLib.
/// Files are small enough to be held in memory as a tree; Windows does the actual work.
/// </summary>
public static class CompoundFile
{
    const uint ReadWrite = 2, Exclusive = 0x10, Create = 0x1000;
    const int StorageType = 1;

    public static CompoundStorage Read(byte[] file)
    {
        ILockBytes? memory = null; IStorage? root = null;
        try
        {
            Check(CreateILockBytesOnHGlobal(IntPtr.Zero, true, out memory));
            memory.WriteAt(0, file, file.Length, out _);
            if (StgOpenStorageOnILockBytes(memory, null, ReadWrite | Exclusive, IntPtr.Zero, 0, out root) != 0)
                throw new PartException(T("The file is not an Altium library, or it is damaged.", "File không phải là thư viện Altium hoặc đã bị hỏng."));
            return ReadStorage(root);
        }
        finally { Release(root); Release(memory); }
    }

    public static byte[] Write(CompoundStorage tree)
    {
        ILockBytes? memory = null; IStorage? root = null;
        try
        {
            Check(CreateILockBytesOnHGlobal(IntPtr.Zero, true, out memory));
            Check(StgCreateDocfileOnILockBytes(memory, Create | ReadWrite | Exclusive, 0, out root));
            WriteStorage(root, tree);
            root.Commit(0);
            Release(root); root = null;
            memory.Flush();
            memory.Stat(out var info, 1);
            var file = new byte[info.cbSize];
            memory.ReadAt(0, file, file.Length, out _);
            return file;
        }
        finally { Release(root); Release(memory); }
    }

    static CompoundStorage ReadStorage(IStorage storage)
    {
        var tree = new CompoundStorage();
        storage.EnumElements(0, IntPtr.Zero, 0, out var items);
        try
        {
            var item = new System.Runtime.InteropServices.ComTypes.STATSTG[1];
            while (items.Next(1, item, out var got) == 0 && got == 1)
            {
                var name = item[0].pwcsName;
                if (item[0].type == StorageType)
                {
                    storage.OpenStorage(name, null, ReadWrite | Exclusive, IntPtr.Zero, 0, out var child);
                    try { tree.Storages[name] = ReadStorage(child); } finally { Release(child); }
                }
                else
                {
                    storage.OpenStream(name, IntPtr.Zero, ReadWrite | Exclusive, 0, out var stream);
                    try
                    {
                        var data = new byte[item[0].cbSize];
                        stream.Read(data, data.Length, IntPtr.Zero);
                        tree.Streams[name] = data;
                    }
                    finally { Release(stream); }
                }
            }
        }
        finally { Release(items); }
        return tree;
    }

    static void WriteStorage(IStorage storage, CompoundStorage tree)
    {
        foreach (var s in tree.Streams)
        {
            storage.CreateStream(s.Key, Create | ReadWrite | Exclusive, 0, 0, out var stream);
            try { stream.Write(s.Value, s.Value.Length, IntPtr.Zero); } finally { Release(stream); }
        }
        foreach (var s in tree.Storages)
        {
            storage.CreateStorage(s.Key, Create | ReadWrite | Exclusive, 0, 0, out var child);
            try { WriteStorage(child, s.Value); } finally { Release(child); }
        }
    }

    static void Check(int result) { if (result != 0) Marshal.ThrowExceptionForHR(result); }
    static void Release(object? com) { if (com != null) Marshal.FinalReleaseComObject(com); }

    [DllImport("ole32.dll")]
    static extern int CreateILockBytesOnHGlobal(IntPtr global, bool deleteOnRelease, out ILockBytes bytes);
    [DllImport("ole32.dll")]
    static extern int StgCreateDocfileOnILockBytes(ILockBytes bytes, uint mode, uint reserved, out IStorage storage);
    [DllImport("ole32.dll")]
    static extern int StgOpenStorageOnILockBytes(ILockBytes bytes, IStorage? priority, uint mode, IntPtr exclude, uint reserved, out IStorage storage);

    [ComImport, Guid("0000000a-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ILockBytes
    {
        void ReadAt(long offset, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] data, int count, out int done);
        void WriteAt(long offset, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] data, int count, out int done);
        void Flush();
        void SetSize(long size);
        void LockRegion(long offset, long count, int type);
        void UnlockRegion(long offset, long count, int type);
        void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG info, int flags);
    }

    [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStorage
    {
        void CreateStream([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint r1, uint r2, out IStream stream);
        void OpenStream([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr r1, uint mode, uint r2, out IStream stream);
        void CreateStorage([MarshalAs(UnmanagedType.LPWStr)] string name, uint mode, uint r1, uint r2, out IStorage storage);
        void OpenStorage([MarshalAs(UnmanagedType.LPWStr)] string name, IStorage? priority, uint mode, IntPtr exclude, uint r, out IStorage storage);
        void CopyTo(uint count, IntPtr ids, IntPtr exclude, IStorage target);
        void MoveElementTo([MarshalAs(UnmanagedType.LPWStr)] string name, IStorage target, [MarshalAs(UnmanagedType.LPWStr)] string newName, uint flags);
        void Commit(uint flags);
        void Revert();
        void EnumElements(uint r1, IntPtr r2, uint r3, out IEnumSTATSTG items);
    }

    [ComImport, Guid("0000000d-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumSTATSTG
    {
        [PreserveSig]
        int Next(uint count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] System.Runtime.InteropServices.ComTypes.STATSTG[] items, out uint got);
    }
}
