using Ave.Extensions.Documents.Core;

namespace Ave.Extensions.Documents.PageModel;

/// <summary>
/// The laid-out document: every page with what to draw on it. The output of layout and the input of every
/// back-end: the PDF back-end (Ave.Extensions.Documents.Render.Pdf) and the raster back-end
/// (Ave.Extensions.Documents.Render.Raster) read it. It does not depend on the document model.
/// </summary>
/// <param name="Metadata">What the document says about itself (title, author, language) and its attachments, for
/// the output file.</param>
/// <param name="Pages">The pages, in order.</param>
public sealed record PageDocument(DocumentMetadata Metadata, ValueList<Page> Pages);

/// <summary>
/// One page: its size and its display list.
/// </summary>
/// <param name="Size">The page size in points.</param>
/// <param name="Items">What to draw, in painting order: later items are painted over earlier ones.</param>
public sealed record Page(Size Size, ValueList<DrawItem> Items);
