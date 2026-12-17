using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.DocumentNavigation.Localization;
using System.Net;
using System.Text;

namespace Vipl.BookProof.DocumentNavigation;

public sealed record DraftReplacementEdit( string Path, string Before, string After, int Matches );

/// <summary>An immutable, source-bound preview; applying its inverse undoes the whole batch.</summary>
public sealed class DraftReplacementPlan
{
    internal EditingSession Owner { get; }
    internal Book Book { get; }
    public IReadOnlyList<DraftReplacementEdit> Edits { get; }

    public int Matches => Edits.Sum( edit => edit.Matches );

    internal DraftReplacementPlan( EditingSession owner, Book book, IEnumerable<DraftReplacementEdit> edits )
    {
        Owner = owner;
        Book = book;
        Edits = [ .. edits ];
    }
}

public static class DraftReplacement
{
    public static DraftReplacementPlan PreviewReplacement( this EditingSession session, IReadOnlyList<SourceSearchMatch> matches, string replacement )
    {
        var book = session.Project.After ?? throw new BookOperationRefusedException( DocumentNavigationErrors.OpenAnEditableRevisionEPUBFirst );
        if ( matches.Count == 0 )
        {
            throw new BookOperationRefusedException( DocumentNavigationErrors.SelectARevisionSearchResultFirst );
        }

        var edits = matches
            .GroupBy( hit => hit.Document.Path, StringComparer.Ordinal )
            .Select( group => PreviewDocumentReplacement( session, group, replacement ) )
            .ToList();
        return new( session, book, edits );
    }

    /// <summary>Replaces every match in one editable revision document whose draft still equals the searched source.</summary>
    private static DraftReplacementEdit PreviewDocumentReplacement( EditingSession session, IGrouping<string, SourceSearchMatch> group, string replacement )
    {
        if ( group.Any( hit => hit.Document.ReadOnly || hit.Document.Side != BookSide.Revision ) )
        {
            throw new BookOperationRefusedException( DocumentNavigationErrors.ReplacementIsAvailableOnlyForEditableRevisionContent );
        }

        var buffer = session.Open( BookSide.Revision, group.Key );
        if ( buffer.ReadOnly )
        {
            throw new BookOperationRefusedException( ErrorText.Format( BookModelErrors.ThisResourceIsReadOnly, group.Key ) );
        }

        if ( group.Any( hit => hit.Document.Source != buffer.Draft ) )
        {
            throw new BookOperationRefusedException( ErrorText.Format( DocumentNavigationErrors.TheSourceChangedSinceSearchRunFindAgain, group.Key ) );
        }

        var source = buffer.Draft;
        var after = ApplySpans( source, ReplacementSpans( group, source, replacement ), group.Key );
        buffer.RequireValidSource( after );
        return new( group.Key, source, after, group.Count() );
    }

    /// <summary>Source spans to replace, from the last match backwards so matches can be checked against the ones after them.</summary>
    private static List<( int Offset, int Length, string Text )> ReplacementSpans( IGrouping<string, SourceSearchMatch> group, string source, string replacement )
    {
        var end = source.Length + 1;
        var seen = new HashSet<( int, int )>();
        var spans = new List<( int Offset, int Length, string Text )>();
        foreach ( var hit in group.OrderByDescending( hit => hit.Offset ) )
        {
            if ( hit.UsesRegex && HasRegexSubstitution( replacement ) )
            {
                throw new BookOperationRefusedException( DocumentNavigationErrors.RegexCaptureContextSubstitutionsAreNotSupportedInReplacement );
            }

            if ( hit.Offset < 0 || hit.Length < 0 || hit.Offset > source.Length - hit.Length || hit.Offset + hit.Length > end || !seen.Add( ( hit.Offset, hit.Length ) ) )
            {
                throw new BookOperationRefusedException( ErrorText.Format( DocumentNavigationErrors.OverlappingOrInvalidReplacementRangesIn, group.Key ) );
            }

            if ( hit.Selection is null )
            {
                spans.Add( ( hit.Offset, hit.Length, replacement ) );
            }
            else
            {
                spans.AddRange( RenderedSpans( hit, group.Key, source, replacement ) );
            }

            end = hit.Offset;
        }
        return spans;
    }

    /// <summary>A rendered match writes the encoded replacement into its first text range and empties the others.</summary>
    private static IEnumerable<( int Offset, int Length, string Text )> RenderedSpans( SourceSearchMatch hit, string path, string source, string replacement )
    {
        var selection = hit.Selection!;
        if ( selection.Anchor.Path != path || selection.Active.Path != path )
        {
            throw new BookOperationRefusedException( DocumentNavigationErrors.AReplacementCannotCrossXHTMLFileBoundariesReplaceEach );
        }

        if ( hit.TextRanges is not { Count: > 0 } ranges )
        {
            throw new BookOperationRefusedException( DocumentNavigationErrors.ThisRenderedMatchIncludesAGeneratedSeparatorOrAn );
        }

        var spans = new List<( int Offset, int Length, string Text )>();
        foreach ( var range in ranges )
        {
            if ( range.Offset < hit.Offset || range.Length < 0 || range.Offset > source.Length - range.Length || range.Offset + range.Length > hit.Offset + hit.Length || source.AsSpan( range.Offset, range.Length ).Contains( '<' ) )
            {
                throw new BookOperationRefusedException( DocumentNavigationErrors.TheRenderedTextRangeIsNotSafelyMappedRun );
            }

            spans.Add( ( range.Offset, range.Length, spans.Count == 0 ? WebUtility.HtmlEncode( replacement ) : "" ) );
        }
        return spans;
    }

    /// <summary>Writes the spans in source order; overlapping spans and split surrogate pairs are rejected.</summary>
    private static string ApplySpans( string source, List<( int Offset, int Length, string Text )> spans, string path )
    {
        var builder = new StringBuilder();
        var cursor = 0;
        var seen = new HashSet<( int, int )>();
        foreach ( var span in spans.OrderBy( span => span.Offset ).ThenBy( span => span.Length ) )
        {
            if ( span.Offset < cursor || !seen.Add( ( span.Offset, span.Length ) ) )
            {
                throw new BookOperationRefusedException( ErrorText.Format( DocumentNavigationErrors.OverlappingRenderedTextRangesIn, path ) );
            }

            if ( SourceText.SplitsSurrogate( source, span.Offset ) || SourceText.SplitsSurrogate( source, span.Offset + span.Length ) )
            {
                throw new BookOperationRefusedException( DocumentNavigationErrors.ReplacementCannotSplitAUnicodeScalarAdjustTheRegex );
            }

            builder.Append( source, cursor, span.Offset - cursor );
            builder.Append( span.Text );
            cursor = span.Offset + span.Length;
        }
        builder.Append( source, cursor, source.Length - cursor );
        return builder.ToString();
    }

    private static bool HasRegexSubstitution( string replacement )
    {
        for ( var i = 0; i + 1 < replacement.Length; i ++ )
        {
            if ( replacement[ i ] == '$' && ( char.IsAsciiDigit( replacement[ i + 1 ] ) || "{&$`'+_".Contains( replacement[ i + 1 ] ) ) )
                return true;
        }

        return false;
    }

    public static DraftReplacementPlan ApplyReplacement( this EditingSession session, DraftReplacementPlan plan )
    {
        if ( !ReferenceEquals( plan.Owner, session ) || !ReferenceEquals( plan.Book, session.Project.After ) )
        {
            throw new BookOperationRefusedException( DocumentNavigationErrors.TheRevisionChangedPreviewReplacementAgain );
        }

        var buffers = plan.Edits.Select( edit => ( Edit: edit, Buffer: session.Open( BookSide.Revision, edit.Path ) ) ).ToArray();
        foreach ( var ( edit, buffer ) in buffers )
        {
            if ( buffer.ReadOnly || buffer.Draft != edit.Before )
            {
                throw new BookOperationRefusedException( ErrorText.Format( DocumentNavigationErrors.TheSourceChangedNothingWasReplacedPreviewAgain, edit.Path ) );
            }
        }
        foreach ( var ( edit, buffer ) in buffers )
        {
            session.UpdateDraft( buffer, edit.After );
        }

        return new( session, plan.Book, plan.Edits.Select( edit => edit with
        {
            Before = edit.After,
            After = edit.Before
        } ) );
    }
}
