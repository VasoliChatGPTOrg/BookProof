using Vipl.BookProof.BlockEditing.Localization;

namespace Vipl.BookProof.BlockEditing;

/// <summary>Edits legal XHTML text units without serializing untouched source.</summary>
public static partial class SourceParagraphKeys
{
    public static SourceStructureResult Break( string source, int anchor, int active, bool soft, CancellationToken ct = default )
    {
        // A selection is deleted before the break, first across blocks and then inside its block. Each deletion is read
        // again from the edited source, so the break goes in at the caret that remains.
        while ( true )
        {
            SourceStructure.CheckRange( source, anchor, active, ct );
            var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
            var elements = SourceXml.Read( source, ct ).ToArray();
            var block = BlockAt( elements, start );
            if ( block is null )
            {
                throw Refused();
            }
            if ( end > block.CloseStart )
            {
                ( source, anchor, active ) = ReplaceAcrossBlocks( source, anchor, active, "", ct );
                continue;
            }

            var runs = SourceTextRuns.Read( source, start, end, ct );
            if ( elements.Any( item => item.Depth > block.Depth && item.Start < end && start < item.End &&
                ( item.IsSemanticReference || item.Namespace != XmlNamespaces.Xhtml || IsIdentityElement( item ) && start <= item.Start && end >= item.End ) ) )
            {
                throw Refused();
            }
            if ( start != end )
            {
                var deleted = runs.Where( run => run.Start < end && start < run.End ).Select( run =>
                {
                    var from = Math.Max( start, run.Start );
                    return ( from, Math.Min( end, run.End ) - from, "" );
                } );
                var breaks = elements.Where( item => item.Name == NameIn( block, HtmlTags.LineBreak ) && item.AttributeCount == 0 &&
                    start <= item.Start && item.End <= end ).Select( item => ( item.Start, item.End - item.Start, "" ) );
                source = SourceText.Splice( source, deleted.Concat( breaks ).OrderBy( edit => edit.Item1 ), ct );
                ( anchor, active ) = ( start, start );
                continue;
            }

            var inside = InlineAt( elements, block, start );
            if ( inside.Any( ProtectedInline ) || elements.Any( item => item.Depth < block.Depth && item.IsSemanticReference &&
                item.OpenEnd <= start && start <= item.CloseStart ) )
            {
                throw Refused();
            }
            return BreakCollapsed( source, elements, block, inside, start, soft, ct );
        }
    }

    private static bool IsIdentityElement( SourceElement element ) => element.Attributes.Any( ParagraphJoin.IsIdentity );

    private static InvalidDataException Refused() => new( BlockEditingErrors.DesignParagraphBreakUnavailable );

    private static bool ProtectedInline( SourceElement element ) => element.Namespace != XmlNamespaces.Xhtml || element.IsSemanticReference ||
        !HtmlGrammar.EditableInline.Contains( element.Local ) && element.Local != HtmlTags.Anchor ||
        element.Local == HtmlTags.Anchor && element.Attribute( MarkupAttributes.Href, "" ) is null;

    private static string NameIn( SourceElement element, string name ) => element.Name[ .. ( element.Name.IndexOf( ':' ) + 1 ) ] + name;

    private static string Closed( string name ) => "</" + name + ">";

    private static SourceStructureResult InsertAt( string source, int offset, string value, int caret )
    {
        var output = source.Insert( offset, value );
        SourceText.ValidateXhtml( output );
        return new( output, caret, caret );
    }
}
