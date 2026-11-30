namespace BookProof.Core;

/// <summary>Edits paragraph boundaries without serializing untouched XHTML.</summary>
public static partial class SourceParagraphKeys
{
    public static SourceStructureResult Break( string source, int anchor, int active, bool soft, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var block = elements.Where( element => element.InBody && element.Namespace == XmlNamespaces.Xhtml &&
            HtmlGrammar.DesignBlocks.Contains( element.Local ) && element.OpenEnd <= start && end <= element.CloseStart ).MaxBy( element => element.Depth );
        if ( block is null || !AllowsBreak( block, soft ) || elements.Any( element => element.Start < end && start < element.End &&
            ( element.IsSemanticReference || element.Namespace != XmlNamespaces.Xhtml ) && element.Depth > block.Depth ) )
        {
            throw new InvalidDataException( ErrorText.DesignParagraphBreakUnavailable );
        }

        var runs = SourceTextRuns.Read( source, start, end, ct );
        var ancestors = elements
            .Where( element => element.Depth > block.Depth && !element.Empty && element.OpenEnd <= start && start <= element.CloseStart )
            .OrderBy( element => element.Depth )
            .ToArray();
        if ( ancestors.Any( element => element.Namespace != XmlNamespaces.Xhtml || element.IsSemanticReference ||
            !HtmlGrammar.EditableInline.Contains( element.Local ) && element.Local != HtmlTags.Anchor ) )
        {
            throw new InvalidDataException( ErrorText.DesignParagraphBreakUnavailable );
        }

        var deleted = new List<( int Start, int Length, string Text )>();
        foreach ( var run in runs.Where( run => run.Start < end && start < run.End ) )
        {
            var first = Math.Max( start, run.Start );
            deleted.Add( ( first, Math.Min( end, run.End ) - first, "" ) );
        }

        foreach ( var lineBreak in elements.Where( element => element.Local == HtmlTags.LineBreak && element.Namespace == XmlNamespaces.Xhtml &&
            element.AttributeCount == 0 && start <= element.Start && element.End <= end ) )
        {
            deleted.Add( ( lineBreak.Start, lineBreak.End - lineBreak.Start, "" ) );
        }

        var prefix = block.Name[ .. ( block.Name.IndexOf( ':' ) + 1 ) ];
        var inserted = soft ? "<" + prefix + HtmlTags.LineBreak + "/>" : SplitMarkup( source, block, ancestors );
        var edited = SourceText.Splice( source, deleted.OrderBy( change => change.Start ), ct );
        edited = edited.Insert( start, inserted );
        SourceBuffer.ValidateXhtml( edited );
        var caret = start + inserted.Length;
        return new( edited, caret, caret );
    }

    private static bool AllowsBreak( SourceElement block, bool soft ) => block.Local == HtmlTags.Paragraph ||
        soft && block.Local is not ( HtmlTags.Preformatted or HtmlTags.Blockquote );

    private static string SplitMarkup( string source, SourceElement block, SourceElement[] inline )
    {
        var lineage = inline.Prepend( block ).ToArray();
        var closing = string.Concat( lineage.Reverse().Select( item => "</" + item.Name + ">" ) );
        return closing + string.Concat( lineage.Select( item => Reopen( source, item ) ) );
    }

    private static string Reopen( string source, SourceElement element )
    {
        var opening = source[ element.Start .. element.OpenEnd ];
        foreach ( var identity in element.Attributes.Where( attribute => attribute.Local == MarkupAttributes.Id &&
            attribute.Namespace is "" or XmlNamespaces.Xml ).Reverse() )
        {
            var start = identity.Start - element.Start;
            opening = opening.Remove( start, identity.End - identity.Start );
        }
        return opening;
    }
}
