using System.Text;

namespace Vipl.BookProof.StyleEngine;

/// <summary>
/// The book's color stylesheet as the kernel knows it: a stylesheet that starts with <see cref="Marker"/> and stays the
/// last one linked in every document, so a design linked later never overrides the book's colors. Formatting owns what
/// the stylesheet says.
/// </summary>
public static class BookColorStylesheet
{
    public const string Marker = "/* BookProof palette: ";

    /// <summary>The color stylesheet, found by its marker among the book's stylesheets.</summary>
    public static string? Path( Book book ) => book.Resources
        .Where( pair => pair.Key.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase ) && pair.Value.AsSpan().StartsWith( Encoding.UTF8.GetBytes( Marker ) ) )
        .Select( pair => pair.Key )
        .Order( StringComparer.Ordinal )
        .FirstOrDefault();
}
