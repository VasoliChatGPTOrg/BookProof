using Vipl.BookProof.BlockEditing;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Replaces one paragraph's text range and splits inline wrappers without duplicating existing IDs.</summary>
public static class SourcePaste
{
    public static SourceStructureResult Apply( string source, int anchor, int active, ClipboardContent content, PasteMode mode, ValidationProfile profile, CancellationToken ct = default )
    {
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var runs = SourceTextRuns.Read( source, start, end, ct );
        var before = Path( start );
        var after = Path( end );
        var block = before.LastOrDefault( element => HtmlGrammar.DesignBlocks.Contains( element.Local ) );
        if ( block is null || after.LastOrDefault( element => HtmlGrammar.DesignBlocks.Contains( element.Local ) )?.Start != block.Start ||
            !new SourceTextRun( start, end, before ).Supported || !new SourceTextRun( start, end, after ).Supported ||
            elements.Any( element => element.Start < end && element.End > start && ( Protected( element ) ||
                element.Attributes.Any( IsId ) && element.Start >= start && element.End <= end ) ) ||
            start == end && before.Any( Protected ) )
        {
            throw new InvalidDataException( SourceEditingErrors.PasteRequiresParagraphText );
        }
        var fragment = ClipboardSanitizer.Prepare( content, mode, profile, ct );
        var retained = mode == PasteMode.MatchTargetStyle ? before.Last( element => after.Any( other => other.Start == element.Start ) ) : block;
        var left = before.Where( element => element.Start > retained.Start ).ToArray();
        var right = after.Where( element => element.Start > retained.Start ).ToArray();
        var close = string.Concat( left.Reverse().Select( element => "</" + element.Name + ">" ) );
        var reopen = string.Concat( right.Select( element => Opening( source, element, element.Start <= start ) ) );
        var matchedOpen = mode == PasteMode.MatchTargetStyle ? string.Concat( left.Select( element => Opening( source, element, true ) ) ) : "";
        var matchedClose = mode == PasteMode.MatchTargetStyle ? close : "";
        var inserted = matchedOpen + fragment.Xhtml + matchedClose;
        var updated = SourceText.ApplyEdits( source, [ ( start, end - start, close + inserted + reopen ) ], ct );
        var caret = start + close.Length + inserted.Length;
        return new( updated, caret, caret );

        SourceElement[] Path( int offset )
        {
            if ( runs.Any( run => run.Start <= offset && run.End >= offset ) )
                return Enclosing( offset );
            if ( start != end )
            {
                throw new InvalidDataException( SourceEditingErrors.PasteRequiresParagraphText );
            }
            SourceStructure.PhrasingParent( elements, start, end, SourceEditingErrors.PasteRequiresParagraphText );
            return Enclosing( offset );
        }

        SourceElement[] Enclosing( int offset ) =>
        [
            .. elements
                .Where( element => !element.Empty && element.OpenEnd <= offset && element.CloseStart >= offset )
                .OrderBy( element => element.Depth )
        ];
    }

    private static string Opening( string source, SourceElement element, bool removeId )
    {
        var opening = source[ element.Start .. element.OpenEnd ];
        var ids = element.Attributes.Where( attribute => removeId && IsId( attribute ) );
        return SourceText.Splice( opening, ids.Select( attribute => ( attribute.Start - element.Start, attribute.End - attribute.Start, "" ) ) );
    }

    private static bool IsId( SourceAttribute attribute ) => attribute.Local == MarkupAttributes.Id &&
        ( attribute.Namespace.Length == 0 || attribute.Namespace == XmlNamespaces.Xml );

    private static bool Protected( SourceElement element ) => element.IsSemanticReference;
}
