using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Shoebox.Core.Scanning;

namespace Shoebox.App.Thumbnails;

public static class ShellThumbnail
{
    private const int SiigbfThumbnailOnly = 0x8;

    private static readonly StaWorker Worker = new("Shoebox thumbnails");

    public static Task<BitmapSource?> GetAsync(string path, int size) => Worker.Run(() => Load(path, size));

    private static BitmapSource? Load(string path, int size)
    {
        IntPtr bitmap = IntPtr.Zero;
        IShellItemImageFactory? factory = null;
        try
        {
            // A file that went back to the cloud since the scan would be downloaded by the shell.
            if (SourceScanner.IsPlaceholder(File.GetAttributes(path)))
                return null;

            factory = (IShellItemImageFactory)SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID);
            if (factory.GetImage(new NativeSize(size, size), SiigbfThumbnailOnly, out bitmap) != 0)
                return null;

            var source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (factory is not null) Marshal.ReleaseComObject(factory);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    [return: MarshalAs(UnmanagedType.Interface)]
    private static extern object SHCreateItemFromParsingName(
        string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid riid);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeSize(int Width, int Height);

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }
}
