using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

public static partial class SourceParagraphKeys
{
    public static SourceStructureResult? Merge( string source, int blockStart, bool backward, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, blockStart, blockStart, ct );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var block = elements.FirstOrDefault( item => item.Start == blockStart && item is { InBody: true, Namespace: XmlNamespaces.Xhtml } );
        if ( block?.Local is not ( HtmlTags.Paragraph or HtmlTags.ListItem ) || block.Empty )
        {
            throw new InvalidDataException( BlockEditingErrors.DesignParagraphMergeUnavailable );
        }
        var parent = ParentOf( elements, block );
        if ( parent is null )
            return null;

        var siblings = elements.Where( item => item.Depth == block.Depth && parent.OpenEnd <= item.Start && item.End <= parent.CloseStart ).ToArray();
        var index = Array.IndexOf( siblings, block );
        var neighbor = index + ( backward ? - 1 : 1 );
        if ( neighbor < 0 || neighbor >= siblings.Length )
            return null;
        var left = siblings[ Math.Min( index, neighbor ) ];
        var right = siblings[ Math.Max( index, neighbor ) ];
        if ( !ParagraphJoin.CompatibleMerge( elements, parent, left, right ) || !XmlSpaces( source.AsSpan( left.End, right.Start - left.End ) ) )
        {
            throw new InvalidDataException( BlockEditingErrors.DesignParagraphMergeUnavailable );
        }

        var identity = ParagraphJoin.IdentityAnchor( source, right );
        var merged = source[ .. left.CloseStart ] + identity + source[ right.OpenEnd .. right.CloseStart ] + source[ left.CloseStart .. left.End ] + source[ right.End .. ];
        SourceText.ValidateXhtml( merged );
        var caret = left.CloseStart;
        return new( merged, caret, caret );
    }

    private static SourceElement? ParentOf( SourceElement[] elements, SourceElement child ) =>
        elements.LastOrDefault( candidate => candidate.Depth == child.Depth - 1 && candidate.OpenEnd <= child.Start && child.End <= candidate.CloseStart );

    private static bool XmlSpaces( ReadOnlySpan<char> text )
    {
        foreach ( var character in text )
        {
            if ( character is not ( ' ' or '\t' or '\r' or '\n' ) )
                return false;
        }
        return true;
    }
}
