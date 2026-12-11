using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;
using Xunit;

namespace Scrimshot.Tests;

public class WebSearchTests
{
    [Theory]
    [InlineData("google", "https://www.google.com/search?q=")]
    [InlineData("bing", "https://www.bing.com/search?q=")]
    [InlineData("duckduckgo", "https://duckduckgo.com/?q=")]
    [InlineData("yandex", "https://yandex.com.tr/search/?text=")]
    [InlineData("bilinmeyen", "https://www.google.com/search?q=")]
    public void BuildTextSearchUri_UsesEngine(string engine, string prefix)
    {
        var uri = WebSearchService.BuildTextSearchUri(engine, "merhaba dünya");
        Assert.NotNull(uri);
        Assert.StartsWith(prefix, uri!.AbsoluteUri);
    }

    [Fact]
    public void BuildTextSearchUri_EncodesSpecialCharacters()
    {
        var uri = WebSearchService.BuildTextSearchUri("google", "C# & .NET 8?\nşğü")!;
        Assert.Equal("https://www.google.com/search?q=C%23%20%26%20.NET%208%3F%20%C5%9F%C4%9F%C3%BC", uri.AbsoluteUri);
    }

    [Fact]
    public void BuildTextSearchUri_EmptyTextReturnsNull()
    {
        Assert.Null(WebSearchService.BuildTextSearchUri("google", "  \r\n\t "));
    }

    [Fact]
    public void NormalizeQuery_CollapsesWhitespaceAndCutsAtWordBoundary()
    {
        Assert.Equal("satır bir satır iki", WebSearchService.NormalizeQuery("  satır   bir\r\n\nsatır\tiki  "));

        var longText = string.Join(' ', Enumerable.Repeat("kelime", 200));
        var q = WebSearchService.NormalizeQuery(longText);
        Assert.True(q.Length <= WebSearchService.MaxQueryLength);
        Assert.EndsWith("kelime", q);
    }

    [Fact]
    public void SettingsNormalizeFixesUnknownEngine()
    {
        Assert.Equal("google", new AppSettings { SearchEngine = "altavista" }.Normalize(@"C:\x").SearchEngine);
        Assert.Equal("bing", new AppSettings { SearchEngine = "BING" }.Normalize(@"C:\x").SearchEngine);
    }

    [Theory]
    [InlineData("https://consent.google.com/m?continue=x", true)]
    [InlineData("https://www.google.com/sorry/index?continue=x", true)]
    [InlineData("https://www.google.com/search?q=test", false)]
    [InlineData("https://lens.google.com/search?ep=ccm", false)]
    public void IsConsentOrChallengeUri_DetectsBlockedPages(string url, bool expected) =>
        Assert.Equal(expected, WebSearch.IsConsentOrChallengeUri(new Uri(url)));

    [Fact]
    public void PrepareUpload_DownscalesLargeImagesToPng()
    {
        var big = BitmapHelper.FromPixels(4000, 1000, new byte[4000 * 1000 * 4], PixelFormats.Bgr32);
        var bytes = WebSearchService.PrepareUpload(big);

        using var ms = new MemoryStream(bytes);
        var frame = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(WebSearchService.MaxUploadDimension, frame.PixelWidth);
        Assert.Equal(500, frame.PixelHeight);
        Assert.Equal(0x89, bytes[0]); // PNG imzası
    }

    /// <summary>
    /// Gerçek Google Lens yüklemesi. Ağa çıktığı için yalnızca SCRIMSHOT_NETWORK_TESTS=1 iken çalışır;
    /// görüntü yapay bir test desenidir.
    /// </summary>
    [Fact]
    public async Task UploadToLens_ReturnsGoogleResultPage()
    {
        if (Environment.GetEnvironmentVariable("SCRIMSHOT_NETWORK_TESTS") != "1")
        {
            return;
        }

        var pixels = new byte[320 * 120 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var x = i / 4 % 320;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = (byte)(x / 40 % 2 == 0 ? 30 : 230);
        }

        var image = BitmapHelper.FromPixels(320, 120, pixels, PixelFormats.Bgr32);
        var uri = await WebSearchService.UploadToLensAsync(image);
        Assert.Contains("google.", uri.Host);
        Assert.Equal("/search", uri.AbsolutePath);
    }
}
