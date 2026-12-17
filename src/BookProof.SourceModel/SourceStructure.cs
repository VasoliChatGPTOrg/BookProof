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

    public static SourceElement PhrasingParent( SourceElement[] elements, int anchor, int active, string refusal )
    {
        var parent = SourceXml.At( elements, anchor, active );
        if ( anchor != active || parent is null || parent.Namespace != XmlNamespaces.Xhtml || !HtmlGrammar.PhrasingParents.Contains( parent.Local ) ||
            !( parent.InBody || parent.Local == HtmlTags.Body ) || anchor < parent.OpenEnd || anchor > parent.CloseStart )
        {
            throw new InvalidDataException( refusal );
        }
        return parent;
    }

    public static SourceElement[] ReadRange( string source, int anchor, int active, CancellationToken ct )
    {
        CheckRange( source, anchor, active, ct );
        return [ .. SourceXml.Read( source, ct ) ];
    }

    public static SourceElement? FindBodyElement( string source, int anchor, int active, Func<SourceElement, bool> matches, CancellationToken ct ) =>
        SourceXml.At( ReadRange( source, anchor, active, ct ).Where( element => element is { InBody: true, Namespace: XmlNamespaces.Xhtml } && matches( element ) ), anchor, active );
}
