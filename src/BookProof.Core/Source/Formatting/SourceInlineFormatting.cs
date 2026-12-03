using System.Security;

namespace Vipl.BookProof.Core;

/// <summary>Toggles visual marks and applies managed classes without removing author emphasis, splitting links or duplicating IDs.</summary>
public static class SourceInlineFormatting
{
    private sealed record InlineRange( int Start, int End, SourceTextRun[] Runs, SourceTextRun[] Selected );

    public static SourceStructureResult Toggle( string source, int anchor, int active, InlineFormat format, CancellationToken ct = default )
    {
        var conflicting = format switch
        {
            InlineFormat.Superscript => InlineFormat.Subscript,
            InlineFormat.Subscript => InlineFormat.Superscript,
            _ => InlineFormat.None
        };
        if ( conflicting != InlineFormat.None )
        {
            var cleared = Change( source, anchor, active, conflicting, true, ct );
            return Change( cleared.Text, cleared.Anchor, cleared.Active, format, false, ct );
        }
        return Change( source, anchor, active, format, false, ct );
    }

    /// <summary>Copies the direct semantic marks at the first selected text character, or at a text caret.</summary>
    public static InlineFormat Capture( string source, int anchor, int active, CancellationToken ct = default )
    {
        var range = ReadSelection( source, anchor, active, true, ct );
        return range.Selected[ 0 ].Ancestors.Aggregate( InlineFormat.None, ( formats, element ) => formats | InlineFormats.ForTag( element.Local ) );
    }

    public static ( InlineFormat Common, InlineFormat Present ) Inspect( string source, int anchor, int active, CancellationToken ct = default )
    {
        var selection = ReadSelection( source, anchor, active, false, ct );
        var common = InlineFormats.All;
        var present = InlineFormat.None;
        foreach ( var run in selection.Selected )
        {
            var formats = run.Ancestors.Aggregate( InlineFormat.None, ( flags, element ) => flags | InlineFormats.ForTag( element.Local ) );
            common &= formats;
            present |= formats;
        }
        return ( common, present );
    }

    public static SourceStructureResult Clear( string source, int anchor, int active, CancellationToken ct = default )
    {
        var result = new SourceStructureResult( source, anchor, active );
        foreach ( var format in InlineFormats.Individual )
        {
            result = Change( result.Text, result.Anchor, result.Active, format, true, ct );
        }
        return result;
    }

    public static SourceStructureResult Paint( string source, int anchor, int active, InlineFormat formats, ValidationProfile profile, CancellationToken ct = default )
    {
        profile.ValidateConfiguration();
        if ( ( formats & ~ InlineFormats.All ) != InlineFormat.None )
        {
            throw new InvalidDataException( ErrorText.UnknownInlineFormatting );
        }
        var marks = InlineFormats.Individual.Where( format => formats.HasFlag( format ) ).ToArray();
        if ( marks.Any( format => !profile.AllowedElements.Contains( InlineFormats.TagFor( format ) ) ) )
        {
            throw new InvalidDataException( ErrorText.ProfileDisallowsInlineFormatting );
        }
        var result = Clear( source, anchor, active, ct );
        foreach ( var format in marks )
        {
            result = Toggle( result.Text, result.Anchor, result.Active, format, ct );
        }
        return result;
    }

    /// <summary>
    /// Gives the selected text one class. A span whose whole text the selection covers takes the class in place of the classes
    /// <paramref name="replaces"/> accepts; any other selected text is wrapped in a new span with the class, inside its marks.
    /// </summary>
    public static SourceStructureResult ApplyClass( string source, int anchor, int active, string className, Func<string, bool> replaces, CancellationToken ct = default )
        => ApplyClasses( source, anchor, active, [ className ], classes => classes
            .Where( token => token != className && !replaces( token ) ).Append( className ).ToArray(), ct );

    internal static SourceStructureResult ApplyClasses( string source, int anchor, int active, IReadOnlyList<string> classes,
        Func<IReadOnlyList<string>, IReadOnlyList<string>> rewrite, CancellationToken ct )
    {
        var range = ReadSelection( source, anchor, active, false, ct );
        var changes = new List<SourceCleanupChange>();
        if ( CoveredSpan( range ) is { } span )
        {
            ReplaceClasses( source, span, classes, rewrite, changes );
        }
        else
        {
            var attributes = " " + MarkupAttributes.Class + "=\"" + SecurityElement.Escape( string.Join( ' ', classes ) ) + "\"";
            foreach ( var run in range.Selected )
            {
                Wrap( run, Math.Max( range.Start, run.Start ), Math.Min( range.End, run.End ), HtmlTags.Span, changes, attributes );
            }
        }
        return Result( source, anchor, active, range, changes, ct );
    }

    private static SourceStructureResult Change( string source, int anchor, int active, InlineFormat format, bool clear, CancellationToken ct )
    {
        var range = ReadSelection( source, anchor, active, false, ct );
        var tag = InlineFormats.TagFor( format );
        var changes = new List<SourceCleanupChange>();
        bool Visual( SourceTextRun run ) => run.Ancestors.Any( element => InlineFormats.VisualForTag( element.Local ) == format );
        if ( clear || range.Selected.All( Visual ) )
        {
            RemoveFormat( source, range.Runs, range.Selected, format, range.Start, range.End, changes );
        }
        else
        {
            foreach ( var run in range.Selected.Where( run => !Visual( run ) ) )
            {
                Wrap( run, Math.Max( range.Start, run.Start ), Math.Min( range.End, run.End ), tag, changes );
            }
        }
        return Result( source, anchor, active, range, changes, ct );
    }

    private static SourceStructureResult Result( string source, int anchor, int active, InlineRange range, List<SourceCleanupChange> changes, CancellationToken ct )
    {
        var ordered = changes.OrderBy( change => change.Start ).ThenBy( change => change.Length );
        var preview = SourceCleanupPreview.Apply( source, ordered, ct );
        var mappedStart = preview.MapOffset( range.Start );
        var mappedEnd = preview.MapOffset( range.End ) - changes.Where( change => change.Start == range.End && change.Length == 0 ).Sum( change => change.After.Length );
        return anchor < active ? new( preview.After, mappedStart, mappedEnd ) : new( preview.After, mappedEnd, mappedStart );
    }

    private static InlineRange ReadSelection( string source, int anchor, int active, bool allowCaret, CancellationToken ct )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        if ( start == end && !allowCaret )
        {
            throw new InvalidDataException( ErrorText.SelectTextForInlineFormatting );
        }
        var runs = SourceTextRuns.Read( source, start, end, ct )
            .Where( run => !string.IsNullOrWhiteSpace( source[ run.Start .. run.End ] ) )
            .ToArray();
        var selected = runs.Where( run => start == end ? run.Start <= start && run.End >= start : run.Start < end && run.End > start ).ToArray();
        if ( selected.Length == 0 || selected.Any( run => !run.Supported ) )
        {
            throw new InvalidDataException( ErrorText.InlineFormattingRequiresBodyText );
        }
        SourceTextRuns.CheckBoundary( source, start );
        SourceTextRuns.CheckBoundary( source, end );
        return new( start, end, runs, selected );
    }

    private static void RemoveFormat( string source, IReadOnlyList<SourceTextRun> runs, IReadOnlyList<SourceTextRun> selected,
        InlineFormat format, int start, int end, List<SourceCleanupChange> changes )
    {
        var removed = selected
            .SelectMany( run => run.Ancestors )
            .Where( element => InlineFormats.VisualForTag( element.Local ) == format )
            .DistinctBy( element => element.Start )
            .ToDictionary( element => element.Start );
        foreach ( var element in removed.Values )
        {
            Neutralize( source, element, changes );
        }
        foreach ( var run in runs )
        {
            if ( !run.Ancestors.Any( element => removed.ContainsKey( element.Start ) ) ||
                run.Ancestors.Any( element => InlineFormats.VisualForTag( element.Local ) == format && !removed.ContainsKey( element.Start ) ) )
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

    /// <summary>The innermost XHTML span around the whole selection whose every nonblank text run lies inside the selection.</summary>
    private static SourceElement? CoveredSpan( InlineRange range ) => range.Selected[ 0 ].Ancestors
        .Where( element => element.Local == HtmlTags.Span && element.Namespace == XmlNamespaces.Xhtml && element.InBody )
        .Where( span => range.Selected.All( run => run.Ancestors.Contains( span ) ) )
        .Where( span => range.Runs.Where( run => run.Ancestors.Contains( span ) ).All( run => run.Start >= range.Start && run.End <= range.End ) )
        .LastOrDefault();

    private static void ReplaceClasses( string source, SourceElement span, IReadOnlyList<string> classes,
        Func<IReadOnlyList<string>, IReadOnlyList<string>> rewrite, List<SourceCleanupChange> changes )
    {
        var written = span.Attribute( MarkupAttributes.Class, "" );
        var tokens = written is null ? classes : rewrite( written.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        if ( SourceClassEditing.Replace( source, span, tokens, ErrorText.InlineFormattingChange ) is { } change )
        {
            changes.Add( change );
        }
    }

    private static void Wrap( SourceTextRun run, int start, int end, string tag, List<SourceCleanupChange> changes, string attributes = "" )
    {
        if ( start >= end )
            return;
        var name = Qualified( run.Ancestors[ ^ 1 ].Name, tag );
        changes.Add( new( start, 0, "", "<" + name + attributes + ">", ErrorText.InlineFormattingChange ) );
        changes.Add( new( end, 0, "", "</" + name + ">", ErrorText.InlineFormattingChange ) );
    }

    private static string Qualified( string name, string local ) => name[ .. ( name.IndexOf( ':' ) + 1 ) ] + local;
}
