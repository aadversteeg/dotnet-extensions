using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Ave.Extensions.Documents.Core;
using Ave.Extensions.Documents.DocumentModel;
using Ave.Extensions.Documents.Layout;
using Ave.Extensions.ErrorPaths;

namespace Ave.Extensions.Documents;

/// <summary>The errors of the back-ends as the caller of an entry reads them: with the document's own places.</summary>
internal static class RenderErrors
{
    /// <summary>The longest image name a message quotes.</summary>
    private const int MaxNameLength = 80;

    /// <summary>The option of the page limit in the layout's errors (metadata Property).</summary>
    private const string LayoutMaxPages = $"{nameof(LayoutEnvironment)}.{nameof(LayoutEnvironment.MaxPages)}";

    /// <summary>The layout's page-limit errors (<c>Documents.Layout.TooManyPages</c> and
    /// <c>Documents.Layout.InvalidOptions</c>, both with Property <see cref="LayoutEnvironment.MaxPages"/>) with the option
    /// of the entry that was called, which says how to raise the limit; the code stays. Every other error as it is.</summary>
    /// <param name="error">The error of the layout.</param>
    /// <param name="option">The option of the entry that sets the limit, for example <c>HtmlRenderOptions.MaxPages</c>.</param>
    public static Error PageLimit(Error error, string option)
    {
        if (error.Metadata is not { } metadata || !metadata.TryGetValue(ErrorMetadataKeys.Property, out var property) || property as string != LayoutMaxPages)
        {
            return error;
        }

        const string invalid = "The page limit of this render call is ";
        const string raise = "Raise the page limit of the render call";
        var message = error.Message.StartsWith(invalid, StringComparison.Ordinal)
            ? $"{option} is {error.Message[invalid.Length..]}"
            : error.Message.Replace(raise, $"Raise the limit with {option}", StringComparison.Ordinal);
        return Renamed(error, message, option);
    }

    /// <summary>The layout's refusal of a report's page area (<c>Documents.Layout.DoesNotFit</c> at the root, the page
    /// area or the body's frame, the only boxes of a report that can fail to fit: a placed child gets all the height it
    /// needs) in a report's words: the report needs a second page, which this version does not print yet. The code and
    /// the metadata stay; the layout's message follows. Every other error as it is.</summary>
    /// <param name="error">The error of the layout.</param>
    /// <param name="document">The document the report was translated to.</param>
    public static Error SecondPage(Error error, StyledDocument document)
    {
        var area = document.Root.Children.OfType<Box>().FirstOrDefault();
        var frame = area?.Children.OfType<Box>().FirstOrDefault();
        var node = error.Metadata is { } metadata && metadata.TryGetValue(ErrorMetadataKeys.Node, out var value) ? value as string : null;
        if (node is null || !new[] { document.Root, area, frame }.Any(box => box is not null && box.Id.ToString() == node))
        {
            return error;
        }

        return Renamed(error, $"The report needs a second page, which this version does not print yet: its content grows past the page area. {error.Message}", null);
    }

    /// <summary>A raster refusal of an image (<see cref="ErrorMetadataKeys.Image"/>) with the image's name and place in
    /// the document, its source and node; every other error as it is.</summary>
    /// <param name="error">The error of the raster back-end.</param>
    /// <param name="document">The document the pages were laid out from.</param>
    public static Error ImagePlace(Error error, StyledDocument document)
    {
        if (error.Metadata is not { } metadata || !metadata.TryGetValue(ErrorMetadataKeys.Image, out var digest) || Find(document, digest as string) is not { } image)
        {
            return error;
        }

        var name = image.Name is { } url ? $" '{Shortened(url)}'" : string.Empty;
        var place = image.Source.Column > 0
            ? $"{image.Source}:{image.Source.Column.ToString(CultureInfo.InvariantCulture)}"
            : image.Source.ToString();
        const string start = "The image (";
        var message = error.Message.StartsWith(start, StringComparison.Ordinal)
            ? $"The image{name} at {place} ({error.Message[start.Length..]}"
            : error.Message;
        return Renamed(error, message, null).With(ErrorMetadataKeys.Node, image.Id.ToString()).WithSource(image.Source);
    }

    /// <summary>The first image node of the document, in document order, whose image has the digest, or null: the body,
    /// then the page areas, walked with an explicit stack (each list of children pushed last to first, so that it is
    /// popped first to last).</summary>
    private static ImageNode? Find(StyledDocument document, string? digest)
    {
        if (digest is null)
        {
            return null;
        }

        var pending = new Stack<Node>();
        foreach (var template in new[] { document.Page.FirstPage, document.Page.Template })
        {
            foreach (var area in new[] { template?.Footer, template?.Header })
            {
                if (area is not null)
                {
                    pending.Push(area.Content);
                }
            }
        }

        pending.Push(document.Root);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case ImageNode image when image.Image.Id.Digest == digest:
                    return image;
                case Box box:
                    for (var child = box.Children.Count - 1; child >= 0; child--)
                    {
                        pending.Push(box.Children[child]);
                    }

                    break;
                case InlineGroup group:
                    for (var child = group.Children.Count - 1; child >= 0; child--)
                    {
                        pending.Push(group.Children[child]);
                    }

                    break;
            }
        }

        return null;
    }

    private static string Shortened(string text) => text.Length <= MaxNameLength ? text : string.Concat(text.AsSpan(0, MaxNameLength - 1), "…");

    private static Error Renamed(Error error, string message, string? property)
    {
        var metadata = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, value) in error.Metadata ?? new Dictionary<string, object>())
        {
            metadata[key] = value;
        }

        if (property is not null)
        {
            metadata[ErrorMetadataKeys.Property] = property;
        }

        return new Error(error.Code, message, metadata, error.Inner);
    }
}
