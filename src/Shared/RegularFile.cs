using System.Runtime.InteropServices;

namespace EliteMud.IO;

internal static class RegularFile
{
    /// <summary>
    /// Why the entry isn't a file to read, told from its type without opening it (opening a named pipe waits for a
    /// writer), or null if it is a regular file. .NET doesn't give a file's type, so this calls lstat through the
    /// runtime's own native library, SystemNative_LStat in libSystem.Native, which gives the mode in the same values on
    /// every Unix (docs/architecture.md, Content folders). One whose type can't be looked at isn't taken for a file.
    /// Should a .NET drop or rename that entry point, every file is told as one that can't be looked at, rather than
    /// the game crashing or reading blind. Windows has no such files in a folder.
    /// </summary>
    internal static string? Problem(string fullPath)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        int result;
        NativeFile.Status status;
        try
        {
            result = NativeFile.LStat(fullPath, out status);
        }
        catch (Exception missing) when (missing is DllNotFoundException or EntryPointNotFoundException)
        {
            return $"can't be looked at: {missing.Message}";
        }

        return result != 0 ? $"can't be looked at: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}"
            : (status.Mode & NativeFile.TypeMask) == NativeFile.Regular ? null
            : "isn't a regular file";
    }

    private static class NativeFile
    {
        public const int TypeMask = 0xF000;
        public const int Regular = 0x8000;

        /// <summary>
        /// The start of the runtime's FileStatus: its flags, then the mode, the same since .NET Core 1; the size is
        /// room for the rest, which isn't read.
        /// </summary>
        [StructLayout(LayoutKind.Explicit, Size = 512)]
        public struct Status
        {
            [FieldOffset(4)] public int Mode;
        }

        [DllImport("libSystem.Native", EntryPoint = "SystemNative_LStat", CharSet = CharSet.Ansi, BestFitMapping = false,
            SetLastError = true)]
        public static extern int LStat(string path, out Status status);
    }
}
