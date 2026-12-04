using System.IO;
using System.Text;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace InterviewOverlay.Pipeline;

public class OcrProcessor
{
    private readonly OcrEngine _engine;

    public OcrProcessor()
    {
        _engine = OcrEngine.TryCreateFromUserProfileLanguages()
               ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"))!;
    }

    public async Task<string> ExtractTextAsync(System.Drawing.Bitmap bitmap)
    {
        var softwareBitmap = await ConvertToSoftwareBitmapAsync(bitmap);
        var result = await _engine.RecognizeAsync(softwareBitmap);

        var sb = new StringBuilder();
        foreach (var line in result.Lines)
        {
            sb.AppendLine(line.Text);
        }

        return sb.ToString().Trim();
    }

    private async Task<SoftwareBitmap> ConvertToSoftwareBitmapAsync(System.Drawing.Bitmap bitmap)
    {
        using var ms = new MemoryStream();
        bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Seek(0, SeekOrigin.Begin);

        var decoder = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
        return await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);
    }
}
