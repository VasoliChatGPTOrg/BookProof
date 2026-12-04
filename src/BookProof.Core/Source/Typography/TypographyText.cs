using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>Author-text groups with one source range per decoded UTF-16 character; inline markup counts nothing.</summary>
internal sealed record TypographyText( string Text, ImmutableArray<SourceTextRange> Origins, string Language )
{
    /// <summary>Accumulates the decoded characters of consecutive text nodes in one block and language with their source ranges.</summary>
    internal sealed class Group( int block, string language )
    {
        internal int Block { get; } = block;
        internal string Language { get; } = language;
        internal int End { get; private set; }

        private readonly StringBuilder _text = new();
        private readonly ImmutableArray<SourceTextRange>.Builder _origins = ImmutableArray.CreateBuilder<SourceTextRange>();

        internal void Append( string source, int start, int end, CancellationToken ct )
        {
            Decode( source, start, end, _text, _origins, ct );
            End = end;
        }

        internal TypographyText Complete() => new( _text.ToString(), _origins.ToImmutable(), Language );
    }

    /// <summary>Appends the decoded text of a source range without markup, with the source range behind every UTF-16 character.</summary>
    internal static void Decode( string source, int start, int end, StringBuilder text, ImmutableArray<SourceTextRange>.Builder origins, CancellationToken ct )
    {
        for ( var offset = start; offset < end; )
        {
            ct.ThrowIfCancellationRequested();
            var unit = SourceCharacterUnits.At( source, offset, end );
            if ( unit.Decoded is { } decoded )
            {
                text.Append( decoded );
            }
            else
            {
                text.Append( source[ offset ] );
            }
            for ( var index = 0; index < unit.Characters; index ++ )
            {
                origins.Add( new( offset, unit.Length ) );
            }
            offset += unit.Length;
        }
    }

    internal static IReadOnlyList<TypographyText> ReadSelection( string source, int anchor, int active, CancellationToken ct )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        return Read( source, start, end, "", ct );
    }

    internal static IReadOnlyList<TypographyText> Read( string source, int start, int end, string language, CancellationToken ct )
    {
        var elements = SourceXml.Read( source, ct ).ToArray();
        var groups = new List<Group>();
        Group? current = null;
        var runs = start == 0 && end == source.Length ? SourceTextRuns.Scan( source, ct ) : SourceTextRuns.Read( source, start, end, ct );
        foreach ( var run in runs.Where( run => run.Start < end && run.End > start ) )
        {
            if ( !run.Supported || run.Ancestors.Any( element => element.IsSemanticReference || element.Local is HtmlTags.Code or HtmlTags.Preformatted ) )
            {
                current = null;
                continue;
            }
            var declared = run.Ancestors.LastOrDefault()?.Effective;
            var effective = declared is null ? language : LanguageTag.NormalizeOrNull( declared );
            if ( effective is null || language.Length > 0 && !MatchesLanguage( effective, language ) )
            {
                current = null;
                continue;
            }
            var block = run.Ancestors.LastOrDefault( element => HtmlGrammar.DesignBlocks.Contains( element.Local ) ||
                HtmlGrammar.ProjectionBlocks.Contains( element.Local ) || element.Local == HtmlTags.Body )?.Start;
            if ( block is null )
            {
                current = null;
                continue;
            }
            var first = Math.Max( start, run.Start );
            var last = Math.Min( end, run.End );
            var previousEnd = current?.End ?? 0;
            var barrier = current is not null && ( source.AsSpan( previousEnd, first - previousEnd ).Contains( XmlSyntax.CDataStart, StringComparison.Ordinal ) ||
                elements.Any( element => element.Start >= previousEnd && element.End <= first && Barrier( element ) ) );
            if ( current is null || current.Block != block || current.Language != effective || barrier )
            {
                current = new( block.Value, effective );
                groups.Add( current );
            }
            current.Append( source, first, last, ct );
        }
        return groups.Select( group => group.Complete() ).ToArray();
    }

    private static bool MatchesLanguage( string actual, string requested ) => actual.Equals( requested, StringComparison.OrdinalIgnoreCase ) ||
        actual.StartsWith( requested + "-", StringComparison.OrdinalIgnoreCase ) || requested.StartsWith( actual + "-", StringComparison.OrdinalIgnoreCase );

    private static bool Barrier( SourceElement element ) => !element.IsPageMarker &&
        ( element.IsNoteReference || element.IsNoteBacklink || element.Namespace != XmlNamespaces.Xhtml ||
            !HtmlGrammar.EditableInline.Contains( element.Local ) && element.Local is not ( HtmlTags.Anchor or HtmlTags.WordBreak ) );

    internal ProofingDiagnostic Diagnostic( string path, string source, int offset, int length, string match, string evidence,
        string? replacement, ProofingDiagnosticKind kind )
    {
        var ranges = Ranges( offset, length );
        var start = ranges[ 0 ].Offset;
        var range = new SourceTextRange( start, ranges[ ^ 1 ].Offset + ranges[ ^ 1 ].Length - start );
        var suggestion = ranges.Length == 1 && replacement is not null
            ? new SourceCleanupChange( start, range.Length, source.Substring( start, range.Length ), replacement, evidence ) : null;
        return new( path, range, evidence, Language: Language, MatchText: match, Suggestion: suggestion, Kind: kind );
    }

    internal ImmutableArray<SourceTextRange> Ranges( int start, int length )
    {
        var result = ImmutableArray.CreateBuilder<SourceTextRange>();
        foreach ( var range in Origins.Skip( start ).Take( length ).Distinct() )
        {
            if ( result.Count > 0 && result[ ^ 1 ].Offset + result[ ^ 1 ].Length == range.Offset )
            {
                result[ ^ 1 ] = result[ ^ 1 ] with
                {
                    Length = result[ ^ 1 ].Length + range.Length
                };
            }
            else
            {
                result.Add( range );
            }
        }
        return result.ToImmutable();
    }
}
