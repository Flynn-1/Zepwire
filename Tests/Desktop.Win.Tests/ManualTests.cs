#nullable disable
using Zepwire.Desktop.Shared.Services;
using Zepwire.Desktop.Win.Services;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Bitbound.SimpleMessenger;

namespace Zepwire.Tests
{
    [TestClass]
    [Ignore("Manual test.")]
    public class ManualTests
    {
        private readonly ImageHelper _imageUtils = new(Mock.Of<ILogger<ImageHelper>>());
        private ScreenCapturerWin _capturer;

        [TestInitialize]
        public void Init()
        {
            _capturer = new ScreenCapturerWin(
                _imageUtils,
                Mock.Of<IMessenger>(),
                Mock.Of<ILogger<ScreenCapturerWin>>());
        }

        [TestMethod]
        public void CaptureAndEncodeSpeedTest()
        {
            var iterations = 30;
            var quality = 80;
            var sw = Stopwatch.StartNew();

            SKBitmap currentFrame = new();
            SKBitmap previousFrame = new();

            for (var i = 0; i < iterations; i++)
            {
                previousFrame?.Dispose();
                previousFrame = currentFrame.Copy();
                currentFrame.Dispose();

                currentFrame = _capturer.GetNextFrame().Value;
                var diffArea = _imageUtils.GetDiffArea(currentFrame, previousFrame);
                using var cropped = _imageUtils.CropBitmap(currentFrame, diffArea);
                using var skData = cropped.Encode(SKEncodedImageFormat.Webp, quality);
            }
            sw.Stop();
            Console.WriteLine($"GetNextFrame & WEBP: {GetAverage(sw, iterations)}ms per iteration");

            sw.Restart();
            for (var i = 0; i < iterations; i++)
            {
                previousFrame.Dispose();
                previousFrame = currentFrame.Copy();
                currentFrame.Dispose();

                currentFrame = _capturer.GetNextFrame().Value;
                var diffArea = _imageUtils.GetDiffArea(currentFrame, previousFrame);
                using var cropped = _imageUtils.CropBitmap(currentFrame, diffArea);
                using var skData = cropped.Encode(SKEncodedImageFormat.Jpeg, quality);
            }
            sw.Stop();
            Console.WriteLine($"GetNextFrame & JPEG: {GetAverage(sw, iterations)}ms per iteration");
        }

        [TestMethod]
        public void DiffSpeedTests()
        {
            using var bitmap1 = GetImage("Image1");
            using var bitmap2 = GetImage("Image2");
            var iterations = 60;

            var sw = Stopwatch.StartNew();
            for (var i = 0; i < iterations; i++)
            {
                _ = _imageUtils.GetDiffArea(bitmap1, bitmap2);
            }
            sw.Stop();
            Console.WriteLine($"Diff Area: {GetAverage(sw, iterations)}ms per call");

            sw.Restart();
            for (var i = 0; i < iterations; i++)
            {
                using var imageDiff = _imageUtils.GetImageDiff(bitmap1, bitmap2).Value;
            }
            sw.Stop();
            Console.WriteLine($"Image Diff: {GetAverage(sw, iterations)}ms per call");
        }

        [TestMethod]
        public void EncodeSpeedTest()
        {
            using var skBitmap = GetImage("Image1");
            var quality = 75;
            var iterations = 30;

            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Jpeg, quality);
                Console.WriteLine($"JPEG size: {skData.Size:N0}");
            }

            var sw = Stopwatch.StartNew();
            for (var i = 0; i < iterations; i++)
            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Jpeg, quality);
            }
            sw.Stop();
            Console.WriteLine($"JPEG: {GetAverage(sw, iterations)}ms per encode");

            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Png, quality);
                Console.WriteLine($"PNG size: {skData.Size:N0}");
            }
            sw.Restart();
            for (var i = 0; i < iterations; i++)
            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Png, quality);
            }
            sw.Stop();
            Console.WriteLine($"PNG: {GetAverage(sw, iterations)}ms per encode");

            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Webp, quality);
                Console.WriteLine($"WEBP size: {skData.Size:N0}");
            }
            sw.Restart();
            for (var i = 0; i < iterations; i++)
            {
                using var skData = skBitmap.Encode(SKEncodedImageFormat.Webp, quality);
            }
            sw.Stop();
            Console.WriteLine($"WEBP: {GetAverage(sw, iterations)}ms per encode");
        }

        [TestMethod]
        public void GetDiffAreaTest()
        {
            using var bitmap1 = GetImage("Image1");
            using var bitmap2 = GetImage("Image2");

            var diffArea = _imageUtils.GetDiffArea(bitmap1, bitmap2);
            using var cropped = _imageUtils.CropBitmap(bitmap2, diffArea);

            SaveFile(cropped, "Test.webp");
        }

        [TestMethod]
        public void GetImageDiffTest()
        {
            using var bitmap1 = GetImage("Image1");
            using var bitmap2 = GetImage("Image2");

            var diff = _imageUtils.GetImageDiff(bitmap1, bitmap2);

            SaveFile(diff.Value, "Test.webp");
        }

        private static double GetAverage(Stopwatch sw, int iterations)
        {
            return Math.Round(sw.Elapsed.TotalMilliseconds / iterations, 2);
        }

        private SKBitmap GetImage(string imageFileName)
        {
            using var mrs = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Zepwire.Desktop.Win.Tests.Resources.{imageFileName}.jpg");
            var resourceImage = (Bitmap)Bitmap.FromStream(mrs);

            if (resourceImage.PixelFormat != PixelFormat.Format32bppArgb)
            {
                using var clone = (Bitmap)resourceImage.Clone(new Rectangle(0, 0, resourceImage.Width, resourceImage.Height), PixelFormat.Format32bppArgb);
                return ToSKBitmap(clone);
            }
            return ToSKBitmap(resourceImage);
        }

        // SkiaSharp 3.x removed Bitmap.ToSKBitmap() (SkiaSharp.Views.Desktop.Common); copy BGRA pixels.
        private static SKBitmap ToSKBitmap(Bitmap bitmap)
        {
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                var skBitmap = new SKBitmap(info);
                var dest = skBitmap.GetPixels();
                unsafe
                {
                    var src = (byte*)data.Scan0;
                    var dst = (byte*)dest.ToPointer();
                    var rowBytes = bitmap.Width * 4;
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        System.Buffer.MemoryCopy(src + y * data.Stride, dst + y * rowBytes, rowBytes, rowBytes);
                    }
                }
                return skBitmap;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private static void SaveFile(
          SKBitmap bitmap,
          string fileName,
          SKEncodedImageFormat format = SKEncodedImageFormat.Webp,
          int quality = 80)
        {
            var savePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), fileName);
            using var fs = new FileStream(savePath, FileMode.Create);
            bitmap.Encode(fs, format, quality);
        }
    }
}
