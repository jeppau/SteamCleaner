using System;
using System.IO;
using System.Runtime.InteropServices;
using SteamCleaner.Core.Cleanup;

namespace SteamCleaner.Detector
{
    internal sealed class WindowsRecycleBin : IRecycleBin
    {
        private const uint Delete = 3;
        private const ushort Silent = 0x0004;
        private const ushort NoConfirmation = 0x0010;
        private const ushort AllowUndo = 0x0040;
        private const ushort WarnIfPermanent = 0x4000;

        private readonly IntPtr owner;

        public WindowsRecycleBin(IntPtr owner)
        {
            this.owner = owner;
        }

        public void Recycle(string path)
        {
            // Without a full path Windows ignores AllowUndo and deletes for good.
            if (!Path.IsPathRooted(path)) throw new IOException("caminho incompleto");
            var operation = new FileOperation
            {
                Owner = owner,
                Function = Delete,
                From = path + "\0", // The marshaller adds the second terminator the shell requires.
                Flags = AllowUndo | NoConfirmation | Silent | WarnIfPermanent
            };
            var error = SHFileOperation(ref operation);
            if (operation.Aborted) throw new IOException("cancelado");
            if (error != 0) throw new IOException("erro 0x" + error.ToString("X") + " do Windows");
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation(ref FileOperation operation);

        /// <summary>SHFILEOPSTRUCTW as 64-bit Windows lays it out.</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct FileOperation
        {
            public IntPtr Owner;
            public uint Function;
            [MarshalAs(UnmanagedType.LPWStr)] public string From;
            [MarshalAs(UnmanagedType.LPWStr)] public string To;
            public ushort Flags;
            [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
            public IntPtr NameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string ProgressTitle;
        }
    }
}
