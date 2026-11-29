using System.Collections.Immutable;
using Ave.Extensions.Documents;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.Html;
using Ave.Extensions.Documents.Html.Boxes;
using Ave.Extensions.Documents.Html.Parsing;
using Ave.Extensions.Documents.PageModel;
using Ave.Extensions.Documents.TestSupport;
using Ave.Extensions.ErrorPaths;
using Ave.Extensions.Functional;

namespace UnitTests.Extensions.Documents.Html.Boxes;

/// <summary>
/// What the resource resolver is asked, with the default options, for a reference in every place that names a resource:
/// an <c>img</c>, a <c>link</c>, <c>@import</c> with a string and with <c>url()</c>, an <c>@font-face</c> source and an
/// image in a page-margin box. One rule for all of them: with a base URL only an absolute URL of an allowed scheme, without
/// one also a reference without a scheme and without a host, as written, when it neither starts nor ends with white space
/// or a control character.
/// </summary>
public class ResourceUrlTests
{
    private const string Https = "https://e.test/d/doc.html";

    /// <summary>The places, each as the document text around a reference written as the place needs it.</summary>
    public static readonly TheoryData<string> Places = ["img", "link", "import-string", "import-url", "font-face", "margin-box"];

    public static TheoryData<string, string, string?, string> Rows()
    {
        var rows = new TheoryData<string, string, string?, string>();
        foreach (var place in Places)
        {
            // With an https base: a reference that names a host it cannot resolve, a device path, a backslash, three
            // slashes, or a scheme of its own, asks nothing.
            foreach (var reference in new[]
            {
                @"\\?\UNC\host\share\x.png", @"\\?\C:\x.png", @"\\.\pipe\x.png", "//?/C:/x.png", "///etc/passwd.png", "////host/x.png",
                "//host:99999/x.png", "//ho st/x.png", @"\\host\share\x.png", @"/\host/x.png", @"\/host/x.png", @"\\\\host\x.png",
                "\u00a0//host/x.png", "x:", "x:y.png", @"C:\x.png", "c:/x.png", "file:///etc/passwd.png", "images\\x.png",
            })
            {
                rows.Add(place, reference, Https, string.Empty);
            }

            rows.Add(place, "//host/x.png", Https, "https://host/x.png");
            rows.Add(place, "a.png", Https, "https://e.test/d/a.png");
            rows.Add(place, "/images/x.png", Https, "https://e.test/images/x.png");
            rows.Add(place, "a.png", "file:///d/doc.html", string.Empty);

            // Without a base: a reference that names a host is refused, also past white space .NET trims; a path is handed
            // on as written.
            foreach (var reference in new[]
            {
                @"\\host\share\x.png", "//host/x.png", @"/\host/x.png", @"\/host/x.png", "////host/x.png", "///etc/passwd.png",
                @"\\?\UNC\host\share\x.png", "\u00a0\\\\host\\share\\x.png", "\u3000//host/x.png", "\u2028//host/x.png", "x:", @"C:\x.png",
            })
            {
                rows.Add(place, reference, null, string.Empty);
            }

            // Without a base: a reference that starts or ends with white space or a control character the URL Standard
            // does not trim is refused (in front of a scheme it leaves none); with one it resolves, the character encoded.
            foreach (var blank in new[] { "\u00a0", "\u0085", "\u2028", "\u3000" })
            {
                foreach (var reference in new[] { "file:///etc/passwd.png", @"C:\x.png", "/etc/passwd.png", "x.png" })
                {
                    rows.Add(place, blank + reference, null, string.Empty);
                    rows.Add(place, reference + blank, null, string.Empty);
                }
            }

            // With or without a base: a reference with an allowed scheme that is not an absolute URL .NET reads asks
            // nothing.
            foreach (var reference in new[] { "http:x.png", "https:x.png", "http:", "https:/x.png", "http:///etc/passwd.png", "http://e.test:99999/x.png" })
            {
                rows.Add(place, reference, null, string.Empty);
                rows.Add(place, reference, Https, string.Empty);
            }

            // Without a base: the ends are tested on the reference without its fragment, and every place asks the same.
            foreach (var reference in new[] { "x.png #f", "/etc/passwd.png #", "x.png\u00a0#f", "/etc/passwd.png\u00a0#", "x.png\u3000#f" })
            {
                rows.Add(place, reference, null, string.Empty);
            }

            rows.Add(place, "x.png#f", null, "x.png");
            rows.Add(place, "\u00a0x.png", Https, "https://e.test/d/%C2%A0x.png");
            rows.Add(place, "x.png\u00a0", Https, "https://e.test/d/x.png%C2%A0");
            rows.Add(place, "/images/x.png", null, "/images/x.png");
            rows.Add(place, "../x.png", null, "../x.png");
            rows.Add(place, "https://e.test/a.png", null, "https://e.test/a.png");
        }

        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_place_that_names_a_resource_asks_the_resolver_only_what_the_rule_allows(string place, string reference, string? baseUrl, string expected)
    {
        var asked = Asked(place, reference, baseUrl);

        asked.Should().Equal(expected.Length == 0 ? [] : [expected]);
        asked.Where(url => !AbsoluteOfItsScheme(url)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"http:\\host\x.png")]
    [InlineData(@"https:\\host\x.png")]
    [InlineData(@"http://e.test\@evil.test/x.png")]
    [InlineData("http://e.test%2F@evil.test/x.png")]
    [InlineData("http://[bad/x.png")]
    [InlineData(@"http:\\?\C:\x.png")]
    public void What_the_resolver_is_handed_with_an_allowed_scheme_is_an_absolute_URL_of_that_scheme(string reference)
    {
        foreach (var place in Places)
        {
            Asked(place, reference, null).Where(url => !AbsoluteOfItsScheme(url)).Should().BeEmpty(place);
            Asked(place, reference, Https).Where(url => !AbsoluteOfItsScheme(url)).Should().BeEmpty(place);
        }
    }

    [Theory]
    [InlineData(@"\\host\share\x.png", null, "names a host (it starts with two slashes or backslashes), which cannot be resolved without a base URL, so the resolver is not asked: give a BaseUrl, or name the resource with a path")]
    [InlineData("\u00a0//host/x.png", null, "names a host (it starts with two slashes or backslashes)")]
    [InlineData(@"/\host/x.png", Https, "has a backslash before its query or fragment, which a browser reads as a slash and the engine does not, so the resolver is not asked: write a slash")]
    [InlineData("///etc/passwd.png", Https, "starts with three or more slashes, so it names no host, and the resolver is not asked")]
    [InlineData("\u00a0file:///etc/passwd.png", null, "starts with the character U+00A0, which a browser keeps as part of the name, so the resolver is not asked: remove it")]
    [InlineData("x.png\u2028", null, "ends with the character U+2028, which a browser keeps as part of the name, so the resolver is not asked: remove it")]
    [InlineData("\u00a0//host/x.png", Https, "has white space or a control character before the two slashes that name a host")]
    [InlineData("//host:99999/x.png", Https, "cannot be resolved against the base URL 'https://e.test/d/doc.html', so it is not there")]
    [InlineData("x:y.png", Https, "has the scheme 'x', which the caller does not allow for resources")]
    [InlineData("http:x.png", null, "has the scheme 'http' but is not a URL the engine can read, so the resolver is not asked: write it in full, such as http://host/path")]
    [InlineData("https:///x.png", Https, "has the scheme 'https' but is not a URL the engine can read")]
    [InlineData("x.png #f", null, "ends with the character U+0020, which a browser keeps as part of the name, so the resolver is not asked: remove it")]
    public void A_refused_reference_says_why_and_where(string reference, string? baseUrl, string why)
    {
        foreach (var place in Places)
        {
            var errors = Render(place, reference, baseUrl, UnsupportedPolicy.Refuse, []).Error.Parts().ToList();

            errors.Should().Contain(error => error.Message.Contains(why, StringComparison.Ordinal), place);
            errors.Where(error => error.Message.Contains(why, StringComparison.Ordinal)).Should().OnlyContain(error => error.Metadata != null && error.Metadata.ContainsKey(ErrorMetadataKeys.SourceLine), place);
        }
    }

    [Fact]
    public void A_link_and_a_base_element_are_cleaned_as_every_other_URL()
    {
        // The URL Standard trims C0 controls and space only (§4.4); a no-break space is part of the URL.
        Asked("link", "https://e.test/x.css\u00a0", null).Should().Equal("https://e.test/x.css%C2%A0");
        Asked("img", "https://e.test/x.png\u00a0", null).Should().Equal("https://e.test/x.png%C2%A0");

        var asked = new List<string>();
        var html = "<!doctype html><html lang=\"en\"><head><title>T</title><base href=\"\u00a0https://e.test/b/\"><style>@font-face { font-family: Body; src: url(lato.ttf) } body { font-family: Body }</style></head><body><p>x<img alt=x width=10 src=\"a.png\"></p></body></html>";
        HtmlRendering.ToPages(html, new HtmlRenderOptions { Style = HtmlStyleOptions.Default with { AllowBaseElement = true, Unsupported = UnsupportedPolicy.Warn, Resources = Recorder(asked) } });

        asked.Distinct().Should().Equal("a.png");
    }

    [Theory]
    [InlineData(@"\\host\share\", Https, "has a backslash before its query or fragment", "https://e.test/d/a.png")]
    [InlineData("//host/d/", null, "names a host", "a.png")]
    public void A_base_element_the_rule_refuses_is_reported_and_the_callers_base_URL_is_used(string href, string? baseUrl, string why, string expected)
    {
        var asked = new List<string>();
        var html = $"<!doctype html><html lang=\"en\"><head><title>T</title><base href=\"{href}\"><style>@font-face {{ font-family: Body; src: url(lato.ttf) }} body {{ font-family: Body }}</style></head><body><p>x<img alt=x width=10 src=\"a.png\"></p></body></html>";
        var style = HtmlStyleOptions.Default with { AllowBaseElement = true, BaseUrl = baseUrl, Unsupported = UnsupportedPolicy.Warn, Resources = Recorder(asked) };

        var rendered = HtmlRendering.ToPages(html, new HtmlRenderOptions { Style = style });

        asked.Distinct().Should().Equal(expected);
        rendered.Value.Diagnostics.Should().Contain(error => error.Message.StartsWith($"The <base href=\"{href}\"> {why}", StringComparison.Ordinal)
            && error.Message.EndsWith("the document's URLs are resolved against the caller's base URL instead.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("file:")]
    [InlineData("file://")]
    [InlineData(" file ")]
    [InlineData("*")]
    [InlineData("")]
    [InlineData("1file")]
    [InlineData("fi le")]
    public void A_scheme_name_that_is_not_a_scheme_is_the_callers_error(string name)
    {
        var set = ImmutableHashSet.Create("http", name);

        var style = () => HtmlStyleOptions.Default with { AllowedResourceSchemes = set };
        var box = () => HtmlBoxOptions.Default with { AllowedResourceSchemes = set };

        style.Should().Throw<ArgumentException>().Where(error => error.Message.Contains($"'{name}' is not a scheme name", StringComparison.Ordinal) && error.ParamName == "AllowedResourceSchemes");
        box.Should().Throw<ArgumentException>().Where(error => error.Message.Contains($"'{name}' is not a scheme name", StringComparison.Ordinal) && error.ParamName == "AllowedResourceSchemes");
    }

    [Fact]
    public void A_null_scheme_name_or_set_is_the_callers_error()
    {
        var set = ImmutableHashSet.Create<string>(StringComparer.Ordinal, "http", null!);

        var name = () => HtmlStyleOptions.Default with { AllowedResourceSchemes = set };
        var none = () => HtmlStyleOptions.Default with { AllowedResourceSchemes = null! };

        name.Should().Throw<ArgumentException>().Where(error => error.Message.Contains("A scheme name is null", StringComparison.Ordinal));
        none.Should().Throw<ArgumentNullException>().Where(error => error.ParamName == "AllowedResourceSchemes");
        (HtmlStyleOptions.Default with { AllowedResourceSchemes = ImmutableHashSet.Create("HTTP", "x-app+v1.2") }).AllowedResourceSchemes.Should().BeEquivalentTo(["http", "x-app+v1.2"]);
    }

    [Fact]
    public void Box_generation_takes_the_schemes_the_document_was_styled_with_unless_it_is_given_others()
    {
        HtmlBoxOptions.Default.AllowedResourceSchemes.Should().BeNull();
        var html = "<!doctype html><html><head><title>T</title><style>@font-face { font-family: F; src: url(f.ttf) }</style></head><body><p style=\"font-family: F\">x</p></body></html>";
        var style = new HtmlStyleOptions { Resources = _ => null, BaseUrl = "file:///d/doc.html", AllowedResourceSchemes = HtmlCases.FileSchemes, Unsupported = UnsupportedPolicy.Warn };
        var styled = HtmlParser.Parse(html).OnSuccessBind(parsed => HtmlStyleResolver.Resolve(parsed, style)).Value;

        List<string> Generated(ImmutableHashSet<string>? schemes, StyledHtmlDocument? document = null)
        {
            var asked = new List<string>();
            HtmlBoxGenerator.Generate(document ?? styled, new HtmlBoxOptions { Resources = Recorder(asked), BaseUrl = "file:///d/doc.html", AllowedResourceSchemes = schemes, Unsupported = UnsupportedPolicy.Warn });
            return [.. asked.Distinct()];
        }

        Generated(null).Should().Equal("file:///d/f.ttf");
        Generated(ImmutableHashSet.Create("http", "https")).Should().BeEmpty();
        Generated(null, styled with { }).Should().Equal("file:///d/f.ttf");
    }

    [Fact]
    public void A_copy_of_the_styled_document_keeps_the_schemes_it_was_styled_with()
    {
        var html = "<!doctype html><html lang=\"en\"><head><title>T</title><style>@font-face { font-family: Body; src: url(lato.ttf) } body { font-family: Body }</style></head><body><p>x<img alt=x width=10 src=\"http://e.test/j.png\"><img alt=x width=10 src=\"https://e.test/k.png\"></p></body></html>";
        var style = new HtmlStyleOptions { Resources = _ => null, AllowedResourceSchemes = ImmutableHashSet.Create("https"), Unsupported = UnsupportedPolicy.Warn };
        var styled = HtmlParser.Parse(html).OnSuccessBind(parsed => HtmlStyleResolver.Resolve(parsed, style)).Value;
        var asked = new List<string>();

        var generated = HtmlBoxGenerator.Generate(styled with { }, new HtmlBoxOptions { Resources = Recorder(asked), Unsupported = UnsupportedPolicy.Warn });

        generated.IsSuccess.Should().BeTrue();
        asked.Distinct().Should().Equal("https://e.test/k.png");
        (styled with { }).Should().Be(styled);
    }

    private const string WithBase = "<!DOCTYPE html><html lang=\"en\"><head><title>t</title><base href=\"http://b.example/dir/\"><link rel=\"stylesheet\" href=\"s.css\"><style>body { font-family: Lato }</style></head><body><p><img src=\"x.png\" alt=\"a\"> <a href=\"page.html\">l</a></p></body></html>";

    /// <summary>Styles <see cref="WithBase"/> with a base URL and a resolver, then generates its boxes with other box
    /// options: what the resolver was asked, and the diagnostics.</summary>
    private static (List<string> Asked, List<Error> Diagnostics) Layered(bool allowBaseElement, Func<ResourceResolver, HtmlBoxOptions> boxes, bool copy = false)
    {
        var asked = new List<string>();
        var resolver = Recorder(asked);
        var style = HtmlStyleOptions.Default with { BaseUrl = "http://a.example/", AllowBaseElement = allowBaseElement, Resources = resolver, Unsupported = UnsupportedPolicy.Warn };
        var styled = HtmlParser.Parse(WithBase).OnSuccessBind(parsed => HtmlStyleResolver.Resolve(parsed, style)).Value;

        var generated = HtmlBoxGenerator.Generate(copy ? styled with { } : styled, boxes(resolver) with { Fonts = TestFonts.Set, Unsupported = UnsupportedPolicy.Warn });

        generated.IsSuccess.Should().BeTrue(generated.IsFailure ? generated.Error.ToString() : string.Empty);
        return ([.. asked], [.. generated.Value.Diagnostics]);
    }

    /// <summary>
    /// Box generation takes the resolver, the base URL and whether the base element replaces it from the styled document
    /// when its own options leave them at their defaults, as it takes the schemes: the image is resolved against the
    /// base element as the style sheet was, and the link is made against it, with or without the resolver repeated.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Box_generation_resolves_against_what_the_document_was_styled_with(bool repeatResolver, bool copy)
    {
        var (asked, diagnostics) = Layered(allowBaseElement: true, resolver => repeatResolver ? new HtmlBoxOptions { Resources = resolver } : new HtmlBoxOptions(), copy);

        asked.Should().Equal("http://b.example/dir/s.css", "http://b.example/dir/x.png");
        diagnostics.Should().NotContain(error => error.Code == HtmlStyleErrorCodes.Unsupported.Link);
    }

    [Fact]
    public void Without_the_base_element_allowed_in_the_style_options_box_generation_resolves_against_their_base_url()
    {
        var (asked, diagnostics) = Layered(allowBaseElement: false, _ => new HtmlBoxOptions());

        asked.Should().Equal("http://a.example/s.css", "http://a.example/x.png");
        diagnostics.Should().NotContain(error => error.Code == HtmlStyleErrorCodes.Unsupported.Link);
    }

    [Fact]
    public void A_base_url_in_the_box_options_replaces_the_one_the_document_was_styled_with()
    {
        // The box options' own base URL, without the base element (their default): the image goes there.
        var (asked, _) = Layered(allowBaseElement: true, _ => new HtmlBoxOptions { BaseUrl = "http://c.example/" });

        asked.Should().Equal("http://b.example/dir/s.css", "http://c.example/x.png");
    }

    [Fact]
    public void A_resolver_in_the_box_options_replaces_the_one_the_document_was_styled_with()
    {
        var other = new List<string>();
        var (asked, _) = Layered(allowBaseElement: true, _ => new HtmlBoxOptions { Resources = Recorder(other) });

        asked.Should().Equal("http://b.example/dir/s.css");
        other.Should().Equal("http://b.example/dir/x.png");
    }

    /// <summary>What the resolver is asked for one reference in one place, the body font aside, under Warn.</summary>
    private static List<string> Asked(string place, string reference, string? baseUrl)
    {
        var asked = new List<string>();
        Render(place, reference, baseUrl, UnsupportedPolicy.Warn, asked);
        return [.. asked.Distinct()];
    }

    private static Result<HtmlRendered<PageDocument>, Error> Render(string place, string reference, string? baseUrl, UnsupportedPolicy policy, List<string> asked)
    {
        var css = reference.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        var attribute = reference.Replace("&", "&amp;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
        var (head, body) = place switch
        {
            "img" => (string.Empty, $"<img alt=x width=10 src=\"{attribute}\">"),
            "link" => ($"<link rel=stylesheet href=\"{attribute}\">", string.Empty),
            "import-string" => ($"<style>@import \"{css}\";</style>", string.Empty),
            "import-url" => ($"<style>@import url(\"{css}\");</style>", string.Empty),
            "font-face" => ($"<style>@font-face {{ font-family: F; src: url(\"{css}\") }} .f {{ font-family: F }}</style>", "<span class=f>y</span>"),
            "margin-box" => ($"<style>@page {{ font-family: Body; @top-center {{ content: url(\"{css}\") }} }}</style>", string.Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(place)),
        };
        var html = "<!doctype html><html lang=\"en\"><head><title>T</title>" + head + "<style>@font-face { font-family: Body; src: url(lato.ttf) }" +
            " @page { size: 300pt 174pt; margin: 24pt } body { font-family: Body; margin: 0 }</style></head><body><p>x" + body + "</p></body></html>";
        var style = HtmlStyleOptions.Default with { BaseUrl = baseUrl, Unsupported = policy, Resources = Recorder(asked) };
        return HtmlRendering.ToPages(html, new HtmlRenderOptions { Style = style, SourceName = "doc.html" });
    }

    /// <summary>Whether a URL the resolver was handed with an allowed scheme (<c>http</c>, <c>https</c>) is one .NET reads
    /// as an absolute URL of that scheme; true for a URL without one.</summary>
    private static bool AbsoluteOfItsScheme(string url) =>
        !(url.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
        || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && url.StartsWith(uri.Scheme + ":", StringComparison.OrdinalIgnoreCase));

    private static ResourceResolver Recorder(List<string> asked) => url =>
    {
        if (url.EndsWith("lato.ttf", StringComparison.Ordinal))
        {
            return new HtmlResource(TestFonts.Bytes("Lato-Regular.ttf"));
        }

        asked.Add(url);
        return null;
    };
}
