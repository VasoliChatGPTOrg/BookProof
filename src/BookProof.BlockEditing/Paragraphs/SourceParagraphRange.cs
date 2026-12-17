using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

public static partial class SourceParagraphKeys
{
    public static SourceStructureResult ReplaceAcrossBlocks( string source, int anchor, int active, string text, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        SourceTextRuns.Read( source, start, end, ct );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var left = BlockAt( elements, start );
        var right = BlockAt( elements, end );
        if ( left is null || right is null || left == right || left.Local is not ( HtmlTags.Paragraph or HtmlTags.ListItem ) ||
            ParentOf( elements, left ) is not { } parent || ParentOf( elements, right ) != parent ||
            !ParagraphJoin.CompatibleMerge( elements, parent, left, right ) ||
            source.AsSpan( start, end - start ).Contains( XmlSyntax.CommentStart, StringComparison.Ordinal ) ||
            source.AsSpan( start, end - start ).Contains( XmlSyntax.ProcessingInstructionStart, StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( BlockEditingErrors.DesignBlockRangeUnavailable );
        }
        var between = elements.Where( item => start <= item.Start && item.End <= end ).ToArray();
        if ( between.Any( item => item.IsSemanticReference || item.IsNote || item.Namespace != XmlNamespaces.Xhtml ||
            item.Attributes.Any( ParagraphJoin.IsIdentity ) || item.Depth == left.Depth && item.Local != left.Local ||
            !HtmlGrammar.EditableInline.Contains( item.Local ) && item.Local != left.Local && item.Local is not ( HtmlTags.Anchor or HtmlTags.LineBreak ) ) )
        {
            throw new InvalidDataException( BlockEditingErrors.DesignBlockRangeUnavailable );
        }
        EnsureBlockGaps( source, elements, left, right );
        var opening = InlineAt( elements, right, end );
        var closing = InlineAt( elements, left, start );
        if ( opening.Concat( closing ).Any( item => item.IsSemanticReference || item.Namespace != XmlNamespaces.Xhtml ||
            !HtmlGrammar.EditableInline.Contains( item.Local ) && item.Local != HtmlTags.Anchor ) )
        {
            throw new InvalidDataException( BlockEditingErrors.DesignBlockRangeUnavailable );
        }

        var replacement = XmlSyntax.EscapeText( text );
        var seam = replacement + string.Concat( closing.Reverse().Select( item => "</" + item.Name + ">" ) )
            + ParagraphJoin.IdentityAnchor( source, right ) + string.Concat( opening.Select( item => source[ item.Start .. item.OpenEnd ] ) );
        var output = source[ .. start ] + seam + source[ end .. right.CloseStart ] + source[ left.CloseStart .. left.End ] + source[ right.End .. ];
        SourceText.ValidateXhtml( output );
        var caret = start + replacement.Length;
        return new( output, caret, caret );
    }

    public static string? CopyBlockMarkup( string source, int anchor, int active )
    {
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var elements = SourceXml.Read( source, CancellationToken.None ).ToArray();
        if ( BlockAt( elements, start ) is not { } left || BlockAt( elements, end ) is not { } right ||
            left == right || ParentOf( elements, left ) != ParentOf( elements, right ) )
            return null;
        var heads = InlineAt( elements, left, start ).Prepend( left );
        var tails = InlineAt( elements, right, end ).Prepend( right ).Reverse();
        return string.Concat( heads.Select( item => source[ item.Start .. item.OpenEnd ] ) ) + source[ start .. end ]
            + string.Concat( tails.Select( item => "</" + item.Name + ">" ) );
    }

    private static SourceElement? BlockAt( SourceElement[] elements, int position ) =>
        elements.Where( item => item is { InBody: true, Namespace: XmlNamespaces.Xhtml } && ( HtmlGrammar.ContextTextBlocks.Contains( item.Local ) || HtmlGrammar.ContextParagraphContainers.Contains( item.Local ) ) &&
                                item.OpenEnd <= position && position <= item.CloseStart ).MaxBy( item => item.Depth );

    private static SourceElement[] InlineAt( SourceElement[] elements, SourceElement block, int position ) =>
        [ .. elements.Where( item => item.Depth > block.Depth && !item.Empty && item.OpenEnd <= position && position <= item.CloseStart ) ];

    private static void EnsureBlockGaps( string source, SourceElement[] elements, SourceElement left, SourceElement right )
    {
        var end = left.End;
        foreach ( var item in elements.Where( item => item.Depth == left.Depth && left.End <= item.Start && item.End <= right.End ) )
        {
            if ( !XmlSpaces( source.AsSpan( end, item.Start - end ) ) )
            {
                throw new InvalidDataException( BlockEditingErrors.DesignBlockRangeUnavailable );
            }
            end = item.End;
        }
    }
}
