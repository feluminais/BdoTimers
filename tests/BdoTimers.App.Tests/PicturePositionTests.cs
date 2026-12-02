using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BdoTimers.App.Art;
using BdoTimers.App.Controls;
using BdoTimers.Core.Model;

namespace BdoTimers.App.Tests;

public class PicturePositionTests
{
    static readonly Color Red = Color.FromRgb(255, 0, 0);
    static readonly Color Blue = Color.FromRgb(0, 0, 255);

    [Theory]
    [InlineData(PictureAlignment.Top, 255, 0)]
    [InlineData(PictureAlignment.Bottom, 0, 255)]
    public void A_tall_picture_in_a_wide_box_keeps_the_chosen_end(PictureAlignment alignment, int red, int blue) => WpfTest.Run(() =>
    {
        var pixel = Render(Split(10, 40, vertical: true), 40, 10, alignment);
        Assert.Equal((red, blue), ((pixel >> 16) & 0xFF, pixel & 0xFF));
    });

    [Theory]
    [InlineData(PictureAlignment.Left, 255, 0)]
    [InlineData(PictureAlignment.Right, 0, 255)]
    public void A_wide_picture_in_a_tall_box_keeps_the_chosen_side(PictureAlignment alignment, int red, int blue) => WpfTest.Run(() =>
    {
        var pixel = Render(Split(40, 10, vertical: false), 10, 40, alignment);
        Assert.Equal((red, blue), ((pixel >> 16) & 0xFF, pixel & 0xFF));
    });

    /// <summary>A picture red in its first half and blue in its second, split top/bottom or left/right.</summary>
    static BitmapSource Split(int width, int height, bool vertical)
    {
        var pixels = new int[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var first = vertical ? y < height / 2 : x < width / 2;
                var c = first ? Red : Blue;
                pixels[y * width + x] = unchecked((int)0xFF000000) | (c.R << 16) | (c.G << 8) | c.B;
            }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The colour at the middle of a box showing the picture with <paramref name="alignment"/>.</summary>
    static int Render(BitmapSource source, int width, int height, PictureAlignment alignment)
    {
        var image = new FocusImage { Picture = new ArtPicture(source, alignment: ArtLibrary.Anchor(alignment)) };
        image.Measure(new Size(width, height));
        image.Arrange(new Rect(0, 0, width, height));
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(image);
        var pixels = new int[width * height];
        target.CopyPixels(pixels, width * 4, 0);
        return pixels[height / 2 * width + width / 2];
    }
}
