using Vipl.BookProof.BlockEditing.Localization;
using System.Xml;

namespace Vipl.BookProof.BlockEditing;

/// <summary>
/// Inserts a named link target at a caret in phrasing content: an empty span that carries only the new ID, so the
/// surrounding elements and their IDs stay as they are and the internal link picker offers the target.
/// </summary>
public static class SourceAnchors
{
    /// <summary>The IDs the resource already uses, which a new anchor must not repeat.</summary>
    public static ImmutableHashSet<string> UsedIds( string source, CancellationToken ct = default ) =>
        [ .. SourceXml.Read( source, ct ).Select( element => element.Id ).OfType<string>().Where( id => id.Length > 0 ) ];

    public static SourceStructureResult Insert( string source, int anchor, int active, string id, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var caret = Math.Max( anchor, active );
        try
        {
            XmlConvert.VerifyNCName( id );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( BlockEditingErrors.AnchorIdInvalid, error );
        }

        if ( elements.Any( element => element.Id == id ) )
        {
            throw new InvalidDataException( ErrorText.Format( BlockEditingErrors.AnchorIdAlreadyUsed, id ) );
        }

        var parent = SourceStructure.PhrasingParent( elements, caret, caret, BlockEditingErrors.PlaceTheCaretInTextForAnAnchor );
        var prefix = parent.Name[ .. ( parent.Name.IndexOf( ':' ) + 1 ) ];
        var markup = $"<{prefix}{HtmlTags.Span} {MarkupAttributes.Id}=\"{id}\"></{prefix}{HtmlTags.Span}>";
        var result = source[ .. caret ] + markup + source[ caret .. ];
        SourceText.ValidateXhtml( result );
        var after = caret + markup.Length;
        return new( result, after, after );
    }
}
