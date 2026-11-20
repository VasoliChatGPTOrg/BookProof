namespace BookProof.Core;

/// <summary>Toggles semantic marks in exact text ranges without splitting links or duplicating element IDs.</summary>
public static class SourceInlineFormatting
{
    private sealed record TextRun( int Start, int End, SourceElement[] Ancestors )
    {
        internal bool Has( InlineFormat format ) => Ancestors.Any( element => InlineFormats.ForTag( element.Local ) == format );

        internal bool Supported => Ancestors.Any( element => element.Local == HtmlTags.Body && element.Namespace == XmlNamespaces.Xhtml ) &&
            Ancestors.Where( element => element.InBody ).All( element => element.Namespace == XmlNamespaces.Xhtml && HtmlGrammar.DesignSupportedElements.Contains( element.Local ) );
    }

    public static SourceStructureResult Toggle( string source, int anchor, int active, InlineFormat format, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        SourceBuffer.ValidateXhtml( source );
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( start < 0 || end > source.Length || start == end )
        {
            throw new InvalidDataException( ErrorText.SelectTextForInlineFormatting );
        }
        var tag = InlineFormats.TagFor( format );
        var runs = ReadText( source, start, end, ct );
        var selected = runs.Where( run => run.Start < end && run.End > start ).ToArray();
        if ( selected.Length == 0 || selected.Any( run => !run.Supported ) )
        {
            throw new InvalidDataException( ErrorText.InlineFormattingRequiresBodyText );
        }
        foreach ( var offset in new[] { start, end } )
        {
            CheckTextBoundary( source, offset );
        }

        var changes = new List<SourceCleanupChange>();
        if ( selected.All( run => run.Has( format ) ) )
        {
            RemoveFormat( source, runs, selected, format, start, end, changes );
        }
        else
        {
            foreach ( var run in selected.Where( run => !run.Has( format ) ) )
            {
                Wrap( run, Math.Max( start, run.Start ), Math.Min( end, run.End ), tag, changes );
            }
        }
        var ordered = changes.OrderBy( change => change.Start ).ThenBy( change => change.Length );
        var preview = SourceCleanupPreview.Apply( source, ordered, ct );
        var mappedStart = preview.MapOffset( start );
        var mappedEnd = preview.MapOffset( end ) - changes.Where( change => change.Start == end && change.Length == 0 ).Sum( change => change.After.Length );
        return anchor < active ? new( preview.After, mappedStart, mappedEnd ) : new( preview.After, mappedEnd, mappedStart );
    }

    private static void RemoveFormat( string source, IReadOnlyList<TextRun> runs, IReadOnlyList<TextRun> selected,
        InlineFormat format, int start, int end, List<SourceCleanupChange> changes )
    {
        var removed = selected
            .SelectMany( run => run.Ancestors )
            .Where( element => InlineFormats.ForTag( element.Local ) == format )
            .DistinctBy( element => element.Start )
            .ToDictionary( element => element.Start );
        foreach ( var element in removed.Values )
        {
            Neutralize( source, element, changes );
        }
        foreach ( var run in runs )
        {
            if ( !run.Ancestors.Any( element => removed.ContainsKey( element.Start ) ) ||
                run.Ancestors.Any( element => InlineFormats.ForTag( element.Local ) == format && !removed.ContainsKey( element.Start ) ) )
                continue;
            if ( !run.Supported )
            {
                throw new InvalidDataException( ErrorText.InlineFormattingRequiresBodyText );
            }
            Wrap( run, run.Start, Math.Min( start, run.End ), InlineFormats.TagFor( format ), changes );
            Wrap( run, Math.Max( end, run.Start ), run.End, InlineFormats.TagFor( format ), changes );
        }
    }

    private static void Neutralize( string source, SourceElement element, List<SourceCleanupChange> changes )
    {
        if ( element.AttributeCount == 0 )
        {
            changes.Add( new( element.Start, element.OpenEnd - element.Start, source[ element.Start .. element.OpenEnd ], "", ErrorText.RemoveOpeningTag ) );
            changes.Add( new( element.CloseStart, element.End - element.CloseStart, source[ element.CloseStart .. element.End ], "", ErrorText.RemoveClosingTag ) );
            return;
        }
        // A span keeps anchors, language, classes and other author attributes exactly once.
        var name = Qualified( element.Name, HtmlTags.Span );
        changes.Add( new( element.NameStart, element.Name.Length, element.Name, name, ErrorText.InlineFormattingChange ) );
        changes.Add( new( element.CloseStart + 2, element.Name.Length, element.Name, name, ErrorText.InlineFormattingChange ) );
    }

    private static void Wrap( TextRun run, int start, int end, string tag, List<SourceCleanupChange> changes )
    {
        if ( start >= end )
            return;
        var name = Qualified( run.Ancestors[ ^ 1 ].Name, tag );
        changes.Add( new( start, 0, "", "<" + name + ">", ErrorText.InlineFormattingChange ) );
        changes.Add( new( end, 0, "", "</" + name + ">", ErrorText.InlineFormattingChange ) );
    }

    private static string Qualified( string name, string local ) => name[ .. ( name.IndexOf( ':' ) + 1 ) ] + local;

    private static List<TextRun> ReadText( string source, int start, int end, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToDictionary( element => element.Start );
        var ancestors = new List<SourceElement>();
        var runs = new List<TextRun>();
        for ( var offset = 0; offset < source.Length; )
        {
            ct.ThrowIfCancellationRequested();
            if ( source[ offset ] != '<' )
            {
                var next = source.IndexOf( '<', offset );
                next = next < 0 ? source.Length : next;
                if ( !string.IsNullOrWhiteSpace( source[ offset .. next ] ) )
                {
                    runs.Add( new( offset, next, ancestors.ToArray() ) );
                }
                offset = next;
                continue;
            }
            var finish = SourceFormatting.TagEnd( source, offset );
            if ( ( start > offset && start < finish ) || ( end > offset && end < finish ) ||
                source.AsSpan( offset ).StartsWith( XmlSyntax.CDataStart ) && offset < end && finish > start )
            {
                throw new InvalidDataException( ErrorText.InlineFormattingRequiresBodyText );
            }
            if ( elements.TryGetValue( offset, out var element ) && !element.Empty )
            {
                ancestors.Add( element );
            }
            else if ( source.AsSpan( offset ).StartsWith( "</" ) )
            {
                ancestors.RemoveAt( ancestors.Count - 1 );
            }
            offset = finish;
        }
        return runs;
    }

    private static void CheckTextBoundary( string source, int offset )
    {
        if ( SourceText.SplitsSurrogate( source, offset ) )
        {
            throw new InvalidDataException( ErrorText.TheSelectionSplitsAUnicodeCharacter );
        }
        var ampersand = source.LastIndexOf( '&', Math.Max( 0, offset - 1 ) );
        if ( ampersand >= 0 && source.IndexOf( ';', ampersand ) is var semicolon && semicolon >= offset )
        {
            throw new InvalidDataException( ErrorText.InlineFormattingSplitsAnEntity );
        }
    }
}
