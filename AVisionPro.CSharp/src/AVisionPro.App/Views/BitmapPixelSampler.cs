using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AVisionPro.App.Views;

/// <summary>缓存位图像素缓冲，用于鼠标探测灰度值。</summary>
internal sealed class BitmapPixelSampler
{
    private readonly byte[] _buffer;
    private readonly int _width;
    private readonly int _height;
    private readonly int _rowBytes;

    private BitmapPixelSampler(byte[] buffer, int width, int height, int rowBytes)
    {
        _buffer = buffer;
        _width = width;
        _height = height;
        _rowBytes = rowBytes;
    }

    public static BitmapPixelSampler? TryCreate(Bitmap? bitmap)
    {
        if (bitmap == null)
            return null;

        try
        {
            var size = bitmap.PixelSize;
            if (size.Width <= 0 || size.Height <= 0)
                return null;

            var writeable = new WriteableBitmap(size, bitmap.Dpi, PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var framebuffer = writeable.Lock())
            {
                bitmap.CopyPixels(framebuffer, AlphaFormat.Premul);
                var width = framebuffer.Size.Width;
                var height = framebuffer.Size.Height;
                var rowBytes = framebuffer.RowBytes;
                var length = rowBytes * height;
                var buffer = new byte[length];
                Marshal.Copy(framebuffer.Address, buffer, 0, length);
                return new BitmapPixelSampler(buffer, width, height, rowBytes);
            }
        }
        catch
        {
            return null;
        }
    }

    public bool TryGetGray(int x, int y, out int gray)
    {
        gray = 0;
        if ((uint)x >= (uint)_width || (uint)y >= (uint)_height)
            return false;

        var offset = y * _rowBytes + x * 4;
        if (offset + 2 >= _buffer.Length)
            return false;

        var b = _buffer[offset];
        var g = _buffer[offset + 1];
        var r = _buffer[offset + 2];
        gray = (int)(0.299 * r + 0.587 * g + 0.114 * b + 0.5);
        return true;
    }
}
