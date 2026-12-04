using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>One numbered note reference: its stable key, the label digits it shows and the number renumbering gives it.</summary>
public sealed record FootnoteLabel( string Key, string Path, string Current, string Proposed, int Backlinks )
{
    public bool Changes => Current != Proposed;
}

/// <summary>The numbered references in reading order. References whose label has no digits keep their custom symbol and are not listed.</summary>
public sealed record FootnoteNumberingPreview( ImmutableArray<FootnoteLabel> Labels )
{
    public int Changed => Labels.Count( label => label.Changes );
}

/// <summary>
/// Renumbers note reference labels in reading order across the spine. A note referenced several times keeps one number; its
/// backlinks show the same number. Only the first run of digits in each label changes, so brackets, markup and IDs stay.
/// Excluded references keep their label and consume no number.
/// </summary>
public static class FootnoteNumbering
{
    private sealed record LabelDigits( int Start, int Length, string Value );

    private sealed record NumberedReference( NoteLocation Reference, LabelDigits Digits, string Note, NoteLocation? Body );

    public static FootnoteNumberingPreview Preview( FootnoteCatalog catalog, IReadOnlySet<string> excluded, CancellationToken ct = default )
    {
        using var sources = Open( catalog, ct );
        var ( references, numbers ) = Plan( sources, catalog, excluded, ct );
        // The backlinks are counted here, while the sources are open.
        var labels = ImmutableArray.CreateBuilder<FootnoteLabel>( references.Length );
        foreach ( var item in references )
        {
            var proposed = numbers.TryGetValue( item.Note, out var number ) && !excluded.Contains( Key( item.Reference ) ) ? Format( number ) : item.Digits.Value;
            labels.Add( new( Key( item.Reference ), item.Reference.Path, item.Digits.Value, proposed, BacklinksOf( sources, item ).Count() ) );
        }

        return new( labels.MoveToImmutable() );
    }

    internal static IReadOnlyList<TextResourceEdit> Renumber( FootnoteCatalog catalog, IReadOnlySet<string> excluded, CancellationToken ct )
    {
        using var sources = Open( catalog, ct );
        var ( references, numbers ) = Plan( sources, catalog, excluded, ct );
        var edits = new List<( string Path, LabelDigits Digits, string Text )>();
        foreach ( var item in references )
        {
            // An excluded reference keeps its label and so do the backlinks that return to it.
            if ( excluded.Contains( Key( item.Reference ) ) || !numbers.TryGetValue( item.Note, out var number ) )
                continue;
            var label = Format( number );
            edits.Add( ( item.Reference.Path, item.Digits, label ) );
            foreach ( var link in BacklinksOf( sources, item ) )
            {
                edits.Add( ( link.Path, link.Digits, label ) );
            }
        }

        var changedFiles = edits
            .Where( edit => edit.Digits.Value != edit.Text )
            .DistinctBy( edit => ( edit.Path, edit.Digits.Start ) )
            .GroupBy( edit => edit.Path, StringComparer.Ordinal )
            .ToArray();
        // Every file is rewritten here, while the sources are open.
        var rewritten = new List<TextResourceEdit>( changedFiles.Length );
        foreach ( var file in changedFiles )
        {
            var spans = file.OrderBy( edit => edit.Digits.Start ).Select( edit => ( edit.Digits.Start, edit.Digits.Length, edit.Text ) );
            rewritten.Add( new( file.Key, SourceText.ApplyEdits( sources.Source( file.Key ), spans, ct ) ) );
        }

        return rewritten;
    }

    private static FootnoteSources Open( FootnoteCatalog catalog, CancellationToken ct )
    {
        var first = catalog.ReadingOrder.FirstOrDefault() ?? throw new BookOperationRefusedException( ErrorText.NoNumberedFootnotes );
        return new FootnoteSources( catalog, first, 0, 0, ct );
    }

    /// <summary>Numbered references in reading order and the number of each note, given in the order of its first included reference.</summary>
    private static ( NumberedReference[] References, Dictionary<string, int> Numbers ) Plan( FootnoteSources sources, FootnoteCatalog catalog,
        IReadOnlySet<string> excluded, CancellationToken ct )
    {
        var references = new List<NumberedReference>();
        foreach ( var path in catalog.ReadingOrder )
        {
            foreach ( var reference in sources.ReferencesIn( path ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( DigitsOf( sources.Source( path ), reference.Span ) is not { } digits )
                    continue;
                var body = BodyOf( sources, reference );
                references.Add( new( reference, digits, body is null ? Key( reference ) : body.Path + "#" + body.Span.Start.ToString( CultureInfo.InvariantCulture ), body ) );
            }
        }

        var numbers = new Dictionary<string, int>( StringComparer.Ordinal );
        foreach ( var item in references.Where( item => !excluded.Contains( Key( item.Reference ) ) ) )
        {
            numbers.TryAdd( item.Note, numbers.Count + 1 );
        }

        return ( [ .. references ], numbers );
    }

    private static NoteLocation? BodyOf( FootnoteSources sources, NoteLocation reference )
    {
        try
        {
            var body = sources.Resolve( reference.Path, reference.Span.Attribute( MarkupAttributes.Href, "" ) ?? "" );
            return body.Span.IsNote ? body : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    /// <summary>The backlinks inside the note that return to this reference and show a number.</summary>
    private static IEnumerable<( string Path, LabelDigits Digits )> BacklinksOf( FootnoteSources sources, NumberedReference item )
    {
        if ( item.Body is not { } body || item.Reference.Span.Id is not { } id )
            return [];
        return sources.Within( body )
            .Where( link => link.Local == HtmlTags.Anchor && sources.Matches( body.Path, link.Attribute( MarkupAttributes.Href, "" ), item.Reference.Path, id ) )
            .Select( link => ( body.Path, Digits: DigitsOf( sources.Source( body.Path ), link ) ) )
            .Where( link => link.Digits is not null )
            .Select( link => ( link.Path, link.Digits! ) );
    }

    /// <summary>The first run of ASCII digits in an element's text, skipping markup and character references.</summary>
    private static LabelDigits? DigitsOf( string source, SourceElement element )
    {
        var index = element.OpenEnd;
        while ( index < element.CloseStart )
        {
            var character = source[ index ];
            if ( character is '<' or '&' )
            {
                var end = source.IndexOf( character == '<' ? '>' : ';', index );
                index = end < 0 ? element.CloseStart : end + 1;
                continue;
            }

            if ( !char.IsAsciiDigit( character ) )
            {
                index ++;
                continue;
            }

            var start = index;
            while ( index < element.CloseStart && char.IsAsciiDigit( source[ index ] ) )
            {
                index ++;
            }

            return new( start, index - start, source[ start .. index ] );
        }

        return null;
    }

    private static string Key( NoteLocation reference ) => reference.Span.Id is { } id ? reference.Path + "#" + id : reference.Path + "@" + reference.Span.Start.ToString( CultureInfo.InvariantCulture );

    private static string Format( int number ) => number.ToString( CultureInfo.InvariantCulture );
}
