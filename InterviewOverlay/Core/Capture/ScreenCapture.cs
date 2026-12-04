using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;
using MapFlags = SharpDX.Direct3D11.MapFlags;
using Resource = SharpDX.DXGI.Resource;
using ResultCode = SharpDX.DXGI.ResultCode;

namespace InterviewOverlay.Capture;

public class DxgiScreenCapture : IDisposable
{
    private Device? _device;
    private OutputDuplication? _duplication;
    private Texture2D? _stagingTexture;

    public void Initialize()
    {
        _device = new Device(SharpDX.Direct3D.DriverType.Hardware);

        using var dxgiDevice = _device.QueryInterface<SharpDX.DXGI.Device>();
        using var adapter = dxgiDevice.Adapter;
        using var output = adapter.GetOutput(0);
        using var output1 = output.QueryInterface<Output1>();

        _duplication = output1.DuplicateOutput(_device);

        var desc = new Texture2DDescription
        {
            Width = output.Description.DesktopBounds.Right,
            Height = output.Description.DesktopBounds.Bottom,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            CpuAccessFlags = CpuAccessFlags.Read,
            BindFlags = BindFlags.None
        };
        _stagingTexture = new Texture2D(_device, desc);
    }

    public System.Drawing.Bitmap? CaptureFrame()
    {
        if (_device is null || _duplication is null || _stagingTexture is null)
            return null;

        try
        {
            _duplication.TryAcquireNextFrame(100,
                out OutputDuplicateFrameInformation frameInfo,
                out Resource screenResource);

            using var screenTexture = screenResource.QueryInterface<Texture2D>();

            _device.ImmediateContext.CopyResource(screenTexture, _stagingTexture);
            screenResource.Dispose();
            _duplication.ReleaseFrame();

            var mapSource = _device.ImmediateContext.MapSubresource(
                _stagingTexture, 0, MapMode.Read, MapFlags.None);

            var bitmap = new System.Drawing.Bitmap(
                _stagingTexture.Description.Width,
                _stagingTexture.Description.Height,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);

            var boundsRect = new System.Drawing.Rectangle(
                0, 0, bitmap.Width, bitmap.Height);

            var bitmapData = bitmap.LockBits(
                boundsRect,
                System.Drawing.Imaging.ImageLockMode.WriteOnly,
                bitmap.PixelFormat);

            for (int y = 0; y < bitmap.Height; y++)
            {
                Utilities.CopyMemory(
                    bitmapData.Scan0 + y * bitmapData.Stride,
                    mapSource.DataPointer + y * mapSource.RowPitch,
                    bitmap.Width * 4);
            }

            bitmap.UnlockBits(bitmapData);
            _device.ImmediateContext.UnmapSubresource(_stagingTexture, 0);

            return bitmap;
        }
        catch (SharpDXException ex) when (ex.ResultCode == ResultCode.WaitTimeout)
        {
            return null;
        }
    }

    /// <summary>
    /// Computes a fast perceptual hash of a bitmap by sampling pixels on a grid.
    /// Two frames with a hash difference below threshold are considered "same screen".
    /// </summary>
    public static long ComputeFrameHash(System.Drawing.Bitmap bitmap)
    {
        long hash = 0;
        int stepX = Math.Max(1, bitmap.Width / 16);
        int stepY = Math.Max(1, bitmap.Height / 16);

        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                var pixel = bitmap.GetPixel(x, y);
                // Reduce to 4-bit grayscale per sample
                int gray = (pixel.R + pixel.G + pixel.B) / 3;
                hash = hash * 31 + (gray >> 4);
            }
        }
        return hash;
    }

    /// <summary>
    /// Compares two frame hashes. Returns true if they are different enough
    /// to be considered a meaningful screen change (tab switch, scroll, etc.)
    /// </summary>
    public static bool FramesAreDifferent(long hash1, long hash2)
    {
        return hash1 != hash2;
    }

    public void Dispose()
    {
        _duplication?.Dispose();
        _stagingTexture?.Dispose();
        _device?.Dispose();
    }
}
