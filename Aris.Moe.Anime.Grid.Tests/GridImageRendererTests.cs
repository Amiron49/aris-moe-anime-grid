using Aris.Moe.Anime.Grid.Rendering;
using SkiaSharp;

namespace Aris.Moe.Anime.Grid.Tests;

public class GridImageRendererTests
{
    private sealed class OneCover : ICoverSource
    {
        public Task<byte[]?> Get(string url, CancellationToken ct)
        {
            if (!url.Contains("good"))
                return Task.FromResult<byte[]?>(url.Contains("broken") ? [1, 2, 3] : null);

            using var bitmap = new SKBitmap(200, 300);
            using (var canvas = new SKCanvas(bitmap))
                canvas.Clear(new SKColor(0x10, 0x20, 0xC0));
            using var image = SKImage.FromBitmap(bitmap);
            return Task.FromResult<byte[]?>(image.Encode(SKEncodedImageFormat.Png, 100).ToArray());
        }
    }

    private static GridImage Grid(int size, Func<int, GridImageCell> cell) => new(
        "Anime Grid 2026-12-08",
        Enumerable.Range(0, size).Select(i => $"Column restriction number {i}").ToArray(),
        Enumerable.Range(0, size).Select(i => $"Row {i}").ToArray(),
        Enumerable.Range(0, size * size).Select(cell).ToArray(),
        "Score 412 · 2 mistakes · 11 guesses · anime-grid.aris.moe");

    private static async Task<SKBitmap> Render(GridImage grid)
    {
        var png = await new SkiaGridImageRenderer(new OneCover()).RenderPng(grid, CancellationToken.None);
        return SKBitmap.Decode(png);
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Renders_AtTheExpectedSize(int size)
    {
        var grid = Grid(size, i => new GridImageCell($"Anime {i}", null, 50, GridImageTier.Common));
        using var bitmap = await Render(grid);
        var (width, height) = SkiaGridImageRenderer.SizeOf(grid);

        await Assert.That(bitmap.Width).IsEqualTo(width);
        await Assert.That(bitmap.Height).IsEqualTo(height);
        await Assert.That(width).IsGreaterThan(900);
    }

    [Test]
    public async Task DrawsCovers_TierPills_AndEmptyCells()
    {
        var grid = Grid(3, i => i switch
        {
            0 => new GridImageCell("Frieren", "https://covers/good.jpg", 92, GridImageTier.VeryRare),
            1 => new GridImageCell("Broken cover", "https://covers/broken.jpg", 10, GridImageTier.Common),
            2 => new GridImageCell("葬送のフリーレン", "https://covers/missing.jpg", 40, GridImageTier.Uncommon),
            _ => new GridImageCell(null, null, null, null)
        });
        using var bitmap = await Render(grid);
        var (width, height) = SkiaGridImageRenderer.SizeOf(grid);

        // Cell 0: the cover's blue fills the cell's middle.
        var cellLeft = width - 3 * SkiaGridImageRenderer.CellSize - 32;
        var gridTop = height - 3 * SkiaGridImageRenderer.CellSize - 32 - 70;
        var cover = bitmap.GetPixel(cellLeft + 60, gridTop + 120);
        await Assert.That(cover.Blue).IsGreaterThan((byte)150);
        await Assert.That(cover.Red).IsLessThan((byte)60);

        // The very rare pill in its top right corner has the tier colour.
        var pill = bitmap.GetPixel(cellLeft + SkiaGridImageRenderer.CellSize - 14, gridTop + 26);
        await Assert.That(pill).IsEqualTo(SkiaGridImageRenderer.TierColor(GridImageTier.VeryRare));

        // An empty cell (index 4, the middle) is grey.
        var empty = bitmap.GetPixel(cellLeft + SkiaGridImageRenderer.CellSize + 40, gridTop + SkiaGridImageRenderer.CellSize + 40);
        await Assert.That(empty).IsEqualTo(new SKColor(0xEE, 0xEE, 0xEE));
    }

    [Test]
    public async Task JapaneseText_GetsAFontThatHasTheCharacters()
    {
        using var typeface = SKTypeface.Default;
        using var font = SkiaGridImageRenderer.FontFor("葬送のフリーレン", typeface, 22);
        await Assert.That(font.ContainsGlyphs("葬送のフリーレン")).IsTrue();
    }

    [Test]
    public async Task Wrap_BreaksLongTitles_AndEndsWithAnEllipsis()
    {
        using var font = new SKFont(SKTypeface.Default, 22);
        var lines = SkiaGridImageRenderer.Wrap(
            "Sono Bisque Doll wa Koi wo Suru: The Very Long Subtitle Of A Second Season", font, 200, 2);

        await Assert.That(lines.Count).IsEqualTo(2);
        await Assert.That(lines[1]).EndsWith("…");
        foreach (var line in lines)
            await Assert.That(font.MeasureText(line)).IsLessThanOrEqualTo(200);

        var japanese = SkiaGridImageRenderer.Wrap("葬送のフリーレン葬送のフリーレン葬送のフリーレン", font, 120, 5);
        await Assert.That(japanese.Count).IsGreaterThan(1);
    }
}
