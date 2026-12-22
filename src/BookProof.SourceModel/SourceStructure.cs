using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.SourceModel;

public sealed record SourceStructureResult( string Text, int Anchor, int Active );

/// <summary>Conservative structural commands for exact, well-formed XHTML source ranges.</summary>
public static class SourceStructure
{
    public static void CheckRange( string source, int anchor, int active, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        SourceText.ValidateXhtml( source );
        if ( anchor < 0 || active < 0 || anchor > source.Length || active > source.Length )
        {
            throw new InvalidDataException( SourceModelErrors.TheSourceSelectionIsOutOfDate );
        }

        if ( new[] { anchor, active }.Any( offset => SourceText.SplitsSurrogate( source, offset ) ) )
        {
            throw new InvalidDataException( SourceModelErrors.TheSelectionSplitsAUnicodeCharacter );
        }
    }

    public static SourceElement PhrasingParent( SourceElement[] elements, int anchor, int active, string refusal ) =>
        ( anchor == active ? TextParent( elements, anchor, active ) : null ) ?? throw new InvalidDataException( refusal );

    /// <summary>
    /// The element whose text holds a range. The text of an inline element starts after its tag, so a range that starts directly before
    /// the element belongs to the text in front of it.
    /// </summary>
    public static SourceElement? TextParent( SourceElement[] elements, int start, int end )
    {
        var parent = SourceXml.At( elements.Where( element => element.Start != start || !HtmlGrammar.Phrasing.Contains( element.Local ) ), start, end );
        return parent is { Namespace: XmlNamespaces.Xhtml } && HtmlGrammar.PhrasingParents.Contains( parent.Local ) &&
            ( parent.InBody || parent.Local == HtmlTags.Body ) && start >= parent.OpenEnd && end <= parent.CloseStart ? parent : null;
    }

    public static SourceElement[] ReadRange( string source, int anchor, int active, CancellationToken ct )
    {
        CheckRange( source, anchor, active, ct );
        return [ .. SourceXml.Read( source, ct ) ];
    }

    public static SourceElement? FindBodyElement( string source, int anchor, int active, Func<SourceElement, bool> matches, CancellationToken ct ) =>
        SourceXml.At( ReadRange( source, anchor, active, ct ).Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } && matches( element ) ), anchor, active );
}
