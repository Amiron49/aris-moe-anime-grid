using SkiaSharp;

namespace Aris.Moe.Anime.Grid.Rendering;

/// <summary>
/// Draws a grid as a PNG: column labels on top, row labels on the left, one cover with title and score per cell.
/// Plain black and white like the site, with the score pill coloured by rarity tier. Text in scripts the main font
/// lacks (Japanese titles) falls back to a system font that has the characters.
/// </summary>
public class SkiaGridImageRenderer(ICoverSource covers) : IGridImageRenderer
{
    public const int CellSize = 280;
    private const int Margin = 32;
    private const int LabelWidth = 230;
    private const int HeaderHeight = 120;
    private const int HeadingHeight = 70;
    private const int FooterHeight = 70;
    private const int TitleArea = 70;

    private static readonly SKColor Black = SKColors.Black;
    private static readonly SKColor White = SKColors.White;
    private static readonly SKColor EmptyGrey = new(0xEE, 0xEE, 0xEE);
    private static readonly SKColor MutedGrey = new(0x66, 0x66, 0x66);

    public static SKColor TierColor(GridImageTier tier) => tier switch
    {
        GridImageTier.Common => new SKColor(0x2E, 0x9E, 0x44),
        GridImageTier.Uncommon => new SKColor(0xD9, 0xA4, 0x00),
        GridImageTier.Rare => new SKColor(0xD0, 0x30, 0x30),
        _ => new SKColor(0x3A, 0x6F, 0xF0)
    };

    public static (int Width, int Height) SizeOf(GridImage grid) =>
        (Margin * 2 + LabelWidth + grid.Columns.Length * CellSize,
            Margin * 2 + HeadingHeight + HeaderHeight + grid.Rows.Length * CellSize + FooterHeight);

    public async Task<byte[]> RenderPng(GridImage grid, CancellationToken ct)
    {
        // Load covers first (in parallel); drawing itself is synchronous.
        var coverBytes = await Task.WhenAll(grid.Cells.Select(c =>
            c.Title != null && !string.IsNullOrEmpty(c.CoverUrl) ? covers.Get(c.CoverUrl, ct) : Task.FromResult<byte[]?>(null)));

        var (width, height) = SizeOf(grid);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(White);

        using var regular = SKTypeface.FromFamilyName(null, SKFontStyle.Normal) ?? SKTypeface.Default;
        using var bold = SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? regular;
        using var fill = new SKPaint { IsAntialias = true, Color = Black, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Color = Black, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };

        var gridLeft = Margin + LabelWidth;
        var gridTop = Margin + HeadingHeight + HeaderHeight;

        // Heading
        DrawText(canvas, grid.Heading, Margin, Margin + 44, bold, 40, fill);

        // Column labels
        for (var c = 0; c < grid.Columns.Length; c++)
        {
            var box = SKRect.Create(gridLeft + c * CellSize, Margin + HeadingHeight, CellSize, HeaderHeight);
            DrawWrapped(canvas, grid.Columns[c], box, bold, 26, fill, maxLines: 3, center: true, bottomAlign: true);
        }

        // Row labels
        for (var r = 0; r < grid.Rows.Length; r++)
        {
            var box = SKRect.Create(Margin, gridTop + r * CellSize, LabelWidth - 16, CellSize);
            DrawWrapped(canvas, grid.Rows[r], box, bold, 26, fill, maxLines: 4, center: false, bottomAlign: false, middle: true);
        }

        // Cells
        for (var i = 0; i < grid.Cells.Length; i++)
        {
            var row = i / grid.Columns.Length;
            var column = i % grid.Columns.Length;
            var cellRect = SKRect.Create(gridLeft + column * CellSize, gridTop + row * CellSize, CellSize, CellSize);
            DrawCell(canvas, grid.Cells[i], coverBytes[i], cellRect, regular, bold, fill);
            canvas.DrawRect(cellRect, stroke);
        }

        // Footer
        using var muted = new SKPaint { IsAntialias = true, Color = MutedGrey };
        DrawText(canvas, grid.Footer, Margin, height - Margin - 18, regular, 28, muted);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawCell(SKCanvas canvas, GridImageCell cell, byte[]? cover, SKRect rect, SKTypeface regular,
        SKTypeface bold, SKPaint fill)
    {
        if (cell.Title == null && cell.Score is { } hiddenScore && cell.Tier is { } hiddenTier)
        {
            // A filled cell drawn without its anime (share previews): the tier colour and the score only.
            using var tierFill = new SKPaint { Color = TierColor(hiddenTier) };
            canvas.DrawRect(rect, tierFill);
            using var white = new SKPaint { IsAntialias = true, Color = White };
            DrawText(canvas, hiddenScore.ToString(), rect.MidX, rect.MidY + 20, bold, 56, white, SKTextAlign.Center);
            return;
        }

        if (cell.Title == null)
        {
            using var empty = new SKPaint { Color = EmptyGrey };
            canvas.DrawRect(rect, empty);
            using var dash = new SKPaint { IsAntialias = true, Color = MutedGrey };
            DrawText(canvas, "-", rect.MidX, rect.MidY + 20, regular, 56, dash, SKTextAlign.Center);
            return;
        }

        var imageRect = new SKRect(rect.Left, rect.Top, rect.Right, rect.Bottom - TitleArea);
        using var bitmap = Decode(cover);
        if (bitmap != null)
        {
            using var image = SKImage.FromBitmap(bitmap);
            canvas.Save();
            canvas.ClipRect(imageRect);
            canvas.DrawImage(image, CoverSource(bitmap.Width, bitmap.Height, imageRect), imageRect,
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.Restore();
        }
        else
        {
            // No cover: the title gets the whole cell.
            using var plain = new SKPaint { Color = new SKColor(0xF6, 0xF6, 0xF6) };
            canvas.DrawRect(imageRect, plain);
        }

        var titleRect = new SKRect(rect.Left + 10, rect.Bottom - TitleArea + 4, rect.Right - 10, rect.Bottom - 4);
        if (bitmap == null)
            titleRect = new SKRect(rect.Left + 14, rect.Top + 60, rect.Right - 14, rect.Bottom - 10);
        DrawWrapped(canvas, cell.Title, titleRect, regular, 22, fill, maxLines: bitmap == null ? 5 : 2, center: true,
            bottomAlign: false, middle: true);

        if (cell.Score is { } score && cell.Tier is { } tier)
        {
            var text = score.ToString();
            using var font = new SKFont(bold, 24);
            var pillWidth = font.MeasureText(text) + 24;
            var pill = SKRect.Create(rect.Right - pillWidth - 8, rect.Top + 8, pillWidth, 36);
            using var pillPaint = new SKPaint { IsAntialias = true, Color = TierColor(tier) };
            canvas.DrawRoundRect(pill, 18, 18, pillPaint);
            using var white = new SKPaint { IsAntialias = true, Color = White };
            canvas.DrawText(text, pill.MidX, pill.MidY + 8, SKTextAlign.Center, font, white);
        }
    }

    /// <summary>
    /// The cover as a bitmap, or null when it isn't an image Skia can read.
    /// </summary>
    private static SKBitmap? Decode(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0)
            return null;
        try
        {
            return SKBitmap.Decode(bytes);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The part of the source image that fills <paramref name="target"/> without distortion ("cover" fit).
    /// </summary>
    private static SKRect CoverSource(int width, int height, SKRect target)
    {
        var scale = Math.Max(target.Width / width, target.Height / height);
        var w = target.Width / scale;
        var h = target.Height / scale;
        // Keep the top of posters (faces are usually there).
        return SKRect.Create((width - w) / 2, 0, w, h);
    }

    private static void DrawText(SKCanvas canvas, string text, float x, float y, SKTypeface typeface, float size,
        SKPaint paint, SKTextAlign align = SKTextAlign.Left)
    {
        using var font = FontFor(text, typeface, size);
        canvas.DrawText(text, x, y, align, font, paint);
    }

    private static void DrawWrapped(SKCanvas canvas, string text, SKRect box, SKTypeface typeface, float size, SKPaint paint,
        int maxLines, bool center, bool bottomAlign, bool middle = false)
    {
        using var font = FontFor(text, typeface, size);
        var lines = Wrap(text, font, box.Width, maxLines);
        var lineHeight = size * 1.25f;
        var blockHeight = lines.Count * lineHeight;
        var top = bottomAlign ? box.Bottom - blockHeight - 8 : middle ? box.MidY - blockHeight / 2 : box.Top;

        for (var i = 0; i < lines.Count; i++)
        {
            var baseline = top + (i + 1) * lineHeight - size * 0.3f;
            canvas.DrawText(lines[i], center ? box.MidX : box.Left, baseline, center ? SKTextAlign.Center : SKTextAlign.Left,
                font, paint);
        }
    }

    /// <summary>
    /// A font for the text: the given typeface, or a system font that has the characters it is missing.
    /// </summary>
    public static SKFont FontFor(string text, SKTypeface typeface, float size)
    {
        var font = new SKFont(typeface, size) { Subpixel = true };
        if (font.ContainsGlyphs(text))
            return font;

        foreach (var rune in text.EnumerateRunes())
        {
            using var single = new SKFont(typeface, size);
            if (single.ContainsGlyphs(rune.ToString()))
                continue;

            var fallback = SKFontManager.Default.MatchCharacter(rune.Value);
            if (fallback != null)
            {
                font.Dispose();
                return new SKFont(fallback, size) { Subpixel = true };
            }

            break;
        }

        return font;
    }

    /// <summary>
    /// Greedy word wrap; words that don't fit on a line (and text without spaces, like Japanese) break anywhere. The
    /// last line ends in an ellipsis when the text doesn't fit in <paramref name="maxLines"/>.
    /// </summary>
    public static List<string> Wrap(string text, SKFont font, float width, int maxLines)
    {
        var lines = new List<string>();
        var current = "";
        var tokens = SplitKeepingSpaces(text);

        foreach (var token in tokens)
        {
            var candidate = current + token;
            if (font.MeasureText(candidate.TrimEnd()) <= width)
            {
                current = candidate;
                continue;
            }

            if (current.Trim().Length > 0)
            {
                lines.Add(current.TrimEnd());
                current = token.TrimStart();
            }
            else
            {
                current = token.TrimStart();
            }

            // A single token wider than the line: break it by characters.
            while (font.MeasureText(current) > width && current.Length > 1)
            {
                var fit = current.Length - 1;
                while (fit > 1 && font.MeasureText(current[..fit]) > width)
                    fit--;
                lines.Add(current[..fit]);
                current = current[fit..];
            }
        }

        if (current.Trim().Length > 0)
            lines.Add(current.TrimEnd());

        if (lines.Count <= maxLines)
            return lines;

        var kept = lines.Take(maxLines).ToList();
        var last = kept[^1];
        while (last.Length > 0 && font.MeasureText(last + "…") > width)
            last = last[..^1];
        kept[^1] = last.TrimEnd() + "…";
        return kept;
    }

    private static IEnumerable<string> SplitKeepingSpaces(string text)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != ' ')
                continue;
            yield return text[start..(i + 1)];
            start = i + 1;
        }

        if (start < text.Length)
            yield return text[start..];
    }
}
