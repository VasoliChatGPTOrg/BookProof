namespace Vipl.BookProof.StyleEngine;

/// <summary>
/// What the book's generated direct-formatting layer states, for a feature that reads it: the stylesheet that holds
/// the layer and the properties its classes give an element. Only the direct-formatting kernel changes the layer.
/// </summary>
public sealed class DirectFormattingLayer
{
    private readonly DirectStylesheet _stylesheet;

    private DirectFormattingLayer( DirectStylesheet stylesheet ) => _stylesheet = stylesheet;

    /// <summary>The layer as the book holds it now; a book without one reads as an empty layer at the path it would take.</summary>
    public static DirectFormattingLayer Read( Book book, CancellationToken ct ) => new( DirectStylesheet.Open( book, ct ) );

    /// <summary>The stylesheet that holds the layer.</summary>
    public string Path => _stylesheet.Path;

    /// <summary>The properties the layer's classes among <paramref name="classes"/> give their element.</summary>
    public IReadOnlyDictionary<string, string> PropertiesFor( IReadOnlyList<string> classes ) => _stylesheet.PropertiesFor( classes );
}
