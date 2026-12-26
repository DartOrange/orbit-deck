using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitDeck;

internal static class IconImage
{
    const int Side=160;

    // Store only a small, transparent PNG; no source path, EXIF data or file handle.
    internal static string Import(string path)
    {
        using var source=File.OpenRead(path);
        if (source.Length>32*1024*1024) throw new InvalidDataException("Choose an image up to 32 MB.");
        var decoder=BitmapDecoder.Create(source,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        var frame=decoder is IconBitmapDecoder
            ? decoder.Frames.OrderByDescending(f=>f.PixelWidth).First()
            : decoder.Frames[0];
        int width=frame.PixelWidth, height=frame.PixelHeight;
        if (width<=0 || height<=0 || (long)width*height>64000000)
            throw new InvalidDataException("Choose an image up to 64 megapixels.");

        double scale=Side/(double)Math.Max(width,height);
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using (var dc=visual.RenderOpen())
            dc.DrawImage(frame,new Rect((Side-width*scale)/2,(Side-height*scale)/2,width*scale,height*scale));
        var bitmap=new RenderTargetBitmap(Side,Side,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output=new MemoryStream();
        encoder.Save(output);
        return Convert.ToBase64String(output.ToArray());
    }

    internal static BitmapSource Decode(string data)
    {
        if (string.IsNullOrEmpty(data) || data.Length>200000) return null;
        try
        {
            using var stream=new MemoryStream(Convert.FromBase64String(data));
            var frame=new PngBitmapDecoder(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
            if (frame.PixelWidth!=Side || frame.PixelHeight!=Side) return null;
            var picture=new WriteableBitmap(frame);
            picture.Freeze();
            return picture;
        }
        catch (Exception ex) when (ex is FormatException or IOException or NotSupportedException or
            ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // A damaged picture must not prevent the rest of the menu from loading.
            return null;
        }
    }
}
