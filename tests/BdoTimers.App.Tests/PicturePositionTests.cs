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

    [Theory]
    [InlineData(0.1, 255, 0)]
    [InlineData(0.9, 0, 255)]
    public void A_chosen_point_keeps_its_part_of_a_tall_picture_in_view(double y, int red, int blue) => WpfTest.Run(() =>
    {
        var picture = new ArtPicture(Split(10, 40, vertical: true), new Point(0.5, y), mayZoom: false);
        var pixel = Render(picture, 40, 10);
        Assert.Equal((red, blue), ((pixel >> 16) & 0xFF, pixel & 0xFF));
    });

    [Theory]
    [InlineData(true, 255, 0)]
    [InlineData(false, 0, 255)]
    public void Only_a_picture_that_may_zoom_is_enlarged_to_frame_its_point(bool mayZoom, int red, int blue) => WpfTest.Run(() =>
    {
        // A point near the left edge: zooming in to frame it pushes the blue right half out of the box.
        var picture = new ArtPicture(Split(40, 10, vertical: false), new Point(0.05, 0.5), mayZoom: mayZoom);
        var pixel = Pixels(Arranged(picture, 40, 10), 40, 10)[5 * 40 + 38];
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
    static int Render(BitmapSource source, int width, int height, PictureAlignment alignment) =>
        Render(new ArtPicture(source, alignment: ArtLibrary.Anchor(alignment)), width, height);

    static int Render(ArtPicture picture, int width, int height) =>
        Pixels(Arranged(picture, width, height), width, height)[height / 2 * width + width / 2];

    static FocusImage Arranged(ArtPicture picture, int width, int height)
    {
        var image = new FocusImage { Picture = picture };
        image.Measure(new Size(width, height));
        image.Arrange(new Rect(0, 0, width, height));
        return image;
    }

    static int[] Pixels(FocusImage image, int width, int height)
    {
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(image);
        var pixels = new int[width * height];
        target.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }
}
