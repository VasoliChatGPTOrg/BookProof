namespace Vipl.BookProof.App.Documents.Guides;

/// <summary>Immutable view-only drawing preferences shared by displayed and editable paragraphs.</summary>
internal sealed record TextGuideOptions( bool Whitespace, bool Formatting, IBrush Ink );
