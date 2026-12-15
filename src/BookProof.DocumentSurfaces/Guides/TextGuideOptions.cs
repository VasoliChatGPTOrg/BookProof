namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Immutable view-only drawing preferences shared by displayed and editable paragraphs.</summary>
public sealed record TextGuideOptions( bool Whitespace, bool Formatting, IBrush Ink );
