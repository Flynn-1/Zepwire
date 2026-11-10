using Zepwire.Desktop.Shared.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using Zepwire.Shared.Primitives;
using SkiaSharp;

namespace Zepwire.Desktop.Shared.Services;

public interface IImageHelper
{
    SKBitmap CropBitmap(SKBitmap bitmap, SKRect cropArea);
    byte[] EncodeBitmap(SKBitmap bitmap, SKEncodedImageFormat format, int quality);
    SKRect GetDiffArea(SKBitmap currentFrame, SKBitmap? previousFrame, bool forceFullscreen = false);
    Result<SKBitmap> GetImageDiff(SKBitmap currentFrame, SKBitmap? previousFrame, bool forceFullscreen = false);
}

public class ImageHelper : IImageHelper
{
    private static readonly RecyclableMemoryStreamManager _recycleManager = new();
    private readonly ILogger<ImageHelper> _logger;

    public ImageHelper(ILogger<ImageHelper> logger)
    {
        _logger = logger;
    }

    public byte[] EncodeBitmap(SKBitmap bitmap, SKEncodedImageFormat format, int quality)
    {
        using var ms = _recycleManager.GetStream();
        bitmap.Encode(ms, format, quality);
        return ms.ToArray();
    }

    public SKBitmap CropBitmap(SKBitmap bitmap, SKRect cropArea)
    {
        var cropped = new SKBitmap((int)cropArea.Width, (int)cropArea.Height);
        using var canvas = new SKCanvas(cropped);
        canvas.DrawBitmap(
            bitmap,
            cropArea,
            new SKRect(0, 0, cropArea.Width, cropArea.Height));
        return cropped;
    }

    public Result<SKBitmap> GetImageDiff(SKBitmap currentFrame, SKBitmap? previousFrame, bool forceFullscreen = false)
    {
        try
        {
            if (currentFrame is null)
            {
                return Result.Fail<SKBitmap>("Current frame cannot be null.");
            }

            if (previousFrame is null || forceFullscreen)
            {
                return Result.Ok(currentFrame.Copy());
            }


            if (currentFrame.Height != previousFrame.Height ||
                currentFrame.Width != previousFrame.Width ||
                currentFrame.BytesPerPixel != previousFrame.BytesPerPixel)
            {
                return Result.Fail<SKBitmap>("Frames are not of equal size.");
            }

            var width = currentFrame.Width;
            var height = currentFrame.Height;
            var anyChanges = false;
            var diffFrame = new SKBitmap(width, height);

            var bytesPerPixel = currentFrame.BytesPerPixel;
            var totalSize = currentFrame.ByteCount;

            unsafe
            {
                byte* scan1 = (byte*)currentFrame.GetPixels().ToPointer();
                byte* scan2 = (byte*)previousFrame.GetPixels().ToPointer();
                byte* scan3 = (byte*)diffFrame.GetPixels().ToPointer();
                int rowBytes1 = currentFrame.RowBytes;
                int rowBytes2 = previousFrame.RowBytes;
                int rowBytes3 = diffFrame.RowBytes;

                if (bytesPerPixel == 4)
                {
                    for (var row = 0; row < height; row++)
                    {
                        uint* p1 = (uint*)(scan1 + row * rowBytes1);
                        uint* p2 = (uint*)(scan2 + row * rowBytes2);
                        uint* p3 = (uint*)(scan3 + row * rowBytes3);

                        for (var column = 0; column < width; column++)
                        {
                            if (p1[column] != p2[column])
                            {
                                anyChanges = true;
                                p3[column] = p2[column];
                            }
                        }
                    }
                }
                else
                {
                    for (var row = 0; row < height; row++)
                    {
                        byte* data1 = scan1 + row * rowBytes1;
                        byte* data2 = scan2 + row * rowBytes2;
                        byte* data3 = scan3 + row * rowBytes3;

                        for (var column = 0; column < width; column++)
                        {
                            var offset = column * bytesPerPixel;
                            if (data1[offset] != data2[offset] ||
                                data1[offset + 1] != data2[offset + 1] ||
                                data1[offset + 2] != data2[offset + 2])
                            {
                                anyChanges = true;
                                data3[offset] = data2[offset];
                                data3[offset + 1] = data2[offset + 1];
                                data3[offset + 2] = data2[offset + 2];
                            }
                        }
                    }
                }
            }

            if (anyChanges)
            {
                return Result.Ok(diffFrame);
            }

            diffFrame.Dispose();
            return Result.Fail<SKBitmap>("No difference found.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting image diff.");
            return Result.Fail<SKBitmap>(ex);
        }
    }
    public SKRect GetDiffArea(SKBitmap currentFrame, SKBitmap? previousFrame, bool forceFullscreen = false)
    {
        try
        {
            if (currentFrame is null)
            {
                return SKRect.Empty;
            }

            if (previousFrame is null || forceFullscreen)
            {
                return currentFrame.ToRectangle();
            }


            if (currentFrame.Height != previousFrame.Height ||
                currentFrame.Width != previousFrame.Width ||
                currentFrame.BytesPerPixel != previousFrame.BytesPerPixel)
            {
                return SKRect.Empty;
            }

            var width = currentFrame.Width;
            var height = currentFrame.Height;
            int left = int.MaxValue;
            int top = int.MaxValue;
            int right = int.MinValue;
            int bottom = int.MinValue;

            var bytesPerPixel = currentFrame.BytesPerPixel;
            var totalSize = currentFrame.ByteCount;

            unsafe
            {
                byte* scan1 = (byte*)currentFrame.GetPixels().ToPointer();
                byte* scan2 = (byte*)previousFrame.GetPixels().ToPointer();
                int rowBytes1 = currentFrame.RowBytes;
                int rowBytes2 = previousFrame.RowBytes;

                if (bytesPerPixel == 4)
                {
                    int ulongCount = width / 2;
                    bool hasOdd = (width & 1) != 0;

                    for (var row = 0; row < height; row++)
                    {
                        uint* p1 = (uint*)(scan1 + row * rowBytes1);
                        uint* p2 = (uint*)(scan2 + row * rowBytes2);
                        ulong* ul1 = (ulong*)p1;
                        ulong* ul2 = (ulong*)p2;

                        for (var i = 0; i < ulongCount; i++)
                        {
                            if (ul1[i] != ul2[i])
                            {
                                int c1 = i * 2;
                                int c2 = c1 + 1;
                                if (row < top) top = row;
                                if (row > bottom) bottom = row;
                                if (c1 < left) left = c1;
                                if (c2 > right) right = c2;
                            }
                        }

                        if (hasOdd)
                        {
                            int lastCol = width - 1;
                            if (p1[lastCol] != p2[lastCol])
                            {
                                if (row < top) top = row;
                                if (row > bottom) bottom = row;
                                if (lastCol < left) left = lastCol;
                                if (lastCol > right) right = lastCol;
                            }
                        }
                    }
                }
                else
                {
                    for (var row = 0; row < height; row++)
                    {
                        byte* r1 = scan1 + row * rowBytes1;
                        byte* r2 = scan2 + row * rowBytes2;
                        for (var column = 0; column < width; column++)
                        {
                            var offset = column * bytesPerPixel;
                            if (r1[offset] != r2[offset] ||
                                r1[offset + 1] != r2[offset + 1] ||
                                r1[offset + 2] != r2[offset + 2])
                            {
                                if (row < top) top = row;
                                if (row > bottom) bottom = row;
                                if (column < left) left = column;
                                if (column > right) right = column;
                            }
                        }
                    }
                }

                // Check for valid bounding box.
                if (left <= right && top <= bottom)
                {
                    left = Math.Max(left - 2, 0);
                    top = Math.Max(top - 2, 0);
                    right = Math.Min(right + 2, width);
                    bottom = Math.Min(bottom + 2, height);
                    return new SKRect(left, top, right, bottom);
                }

                return SKRect.Empty;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting area diff.");
            return SKRect.Empty;
        }
    }
}
