using System.Net;
using System.Text;

namespace BookProof.Core;

public sealed record DraftReplacementEdit( string Path, string Before, string After, int Matches );

/// <summary>An immutable, source-bound preview; applying its inverse undoes the whole batch.</summary>
public sealed class DraftReplacementPlan
{
    internal EditingSession Owner
    {
        get;
    }
    internal Book Book
    {
        get;
    }
    public IReadOnlyList<DraftReplacementEdit> Edits
    {
        get;
    }
    public int Matches=>Edits.Sum( edit=>edit.Matches );
    internal DraftReplacementPlan( EditingSession owner, Book book, IEnumerable<DraftReplacementEdit> edits )
    {
        Owner = owner;
        Book = book;
        Edits = Array.AsReadOnly( edits.ToArray( ) );
    }
}

public sealed partial class EditingSession
{
    public DraftReplacementPlan PreviewReplacement( IReadOnlyList<SourceSearchMatch> matches, string replacement )
    {
        var book = Project.After ?? throw new InvalidOperationException( "Open an editable revision EPUB first." );
        if ( matches.Count == 0 )
        {
            throw new InvalidOperationException( "Select a revision search result first." );
        }

        var edits = new List<DraftReplacementEdit>( );
        foreach ( var group in matches.GroupBy( hit=>hit.Document.Path, StringComparer.Ordinal ) )
        {
            if ( group.Any( hit=>hit.Document.ReadOnly || hit.Document.Side != BookSide.Revision ) )
            {
                throw new InvalidOperationException( "Replacement is available only for editable revision content." );
            }

            var buffer = Open( BookSide.Revision, group.Key );
            if ( buffer.ReadOnly )
            {
                throw new InvalidOperationException( "This resource is read only: " + group.Key );
            }

            if ( group.Any( hit=>hit.Document.Source != buffer.Draft ) )
            {
                throw new InvalidOperationException( "The source changed since search. Run Find again: " + group.Key );
            }

            var source = buffer.Draft;
            var end = source.Length + 1;
            var seen = new HashSet<( int, int )>( );
            var spans = new List<( int Offset, int Length, string Text )>( );
            foreach ( var hit in group.OrderByDescending( hit=>hit.Offset ) )
            {
                if ( hit.UsesRegex && HasRegexSubstitution( replacement ) )
                {
                    throw new InvalidOperationException( "Regex capture/context substitutions are not supported in replacement text. Use a literal replacement without $1, ${name}, $&, $$ or related substitution syntax." );
                }

                if ( hit.Offset < 0 || hit.Length < 0 || hit.Offset > source.Length - hit.Length || hit.Offset + hit.Length > end || ! seen.Add( ( hit.Offset, hit.Length ) ) )
                {
                    throw new InvalidOperationException( "Overlapping or invalid replacement ranges in " + group.Key );
                }

                if ( hit.Selection is { } selection )
                {
                    if ( selection.Anchor.Path != group.Key || selection.Active.Path != group.Key )
                    {
                        throw new InvalidOperationException( "A replacement cannot cross XHTML file boundaries. Replace each file separately." );
                    }

                    if ( hit.TextRanges is not { Count:> 0 } ranges )
                    {
                        throw new InvalidOperationException( "This rendered match includes a generated separator or an unsupported/partial text boundary. Select complete text within a file and retry." );
                    }

                    var first = true;
                    foreach ( var range in ranges )
                    {
                        if ( range.Offset < hit.Offset || range.Length < 0 || range.Offset > source.Length - range.Length || range.Offset + range.Length > hit.Offset + hit.Length || source.AsSpan( range.Offset, range.Length ).Contains( '<' ) )
                        {
                            throw new InvalidOperationException( "The rendered text range is not safely mapped. Run Find again." );
                        }

                        spans.Add( ( range.Offset, range.Length, first ? WebUtility.HtmlEncode( replacement ):"" ) );
                        first = false;
                    }
                }
                else
                {
                    spans.Add( ( hit.Offset, hit.Length, replacement ) );
                }

                end = hit.Offset;
            }
            var builder = new StringBuilder( );
            var cursor = 0;
            seen.Clear( );
            foreach ( var span in spans.OrderBy( span=>span.Offset ).ThenBy( span=>span.Length ) )
            {
                if ( span.Offset < cursor || ! seen.Add( ( span.Offset, span.Length ) ) )
                {
                    throw new InvalidOperationException( "Overlapping rendered text ranges in " + group.Key );
                }

                if ( SplitsScalar( source, span.Offset ) || SplitsScalar( source, span.Offset + span.Length ) )
                {
                    throw new InvalidOperationException( "Replacement cannot split a Unicode scalar. Adjust the regex to match complete characters." );
                }

                builder.Append( source, cursor, span.Offset - cursor );
                builder.Append( span.Text );
                cursor = span.Offset + span.Length;
            }
            builder.Append( source, cursor, source.Length - cursor );
            var after = builder.ToString( );
            SourceBuffer.ValidateXhtml( after );
            edits.Add( new( group.Key, source, after, group.Count( ) ) );
        }
        return new( this, book, edits );
    }

    private static bool SplitsScalar( string source, int offset )=>offset > 0 && offset < source.Length && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] );
    private static bool HasRegexSubstitution( string replacement )
    {
        for ( var i = 0; i + 1 < replacement.Length; i ++ )
        {
            if ( replacement[ i ] == '$' && ( char.IsAsciiDigit( replacement[ i + 1 ] ) || "{&$`'+_".Contains( replacement[ i + 1 ] ) ) )
                return true;
        }

        return false;
    }

    public DraftReplacementPlan ApplyReplacement( DraftReplacementPlan plan )
    {
        if ( ! ReferenceEquals( plan.Owner, this ) || ! ReferenceEquals( plan.Book, Project.After ) )
        {
            throw new InvalidOperationException( "The revision changed. Preview replacement again." );
        }

        var buffers = plan.Edits.Select( edit=>( Edit:edit, Buffer:Open( BookSide.Revision, edit.Path ) ) ).ToArray( );
        foreach ( var ( edit, buffer ) in buffers )
        {
            if ( buffer.ReadOnly || buffer.Draft != edit.Before )
            {
                throw new InvalidOperationException( "The source changed. Nothing was replaced; preview again: " + edit.Path );
            }
        }
        foreach ( var ( edit, buffer ) in buffers )
        {
            UpdateDraft( buffer, edit.After );
        }

        return new( this, plan.Book, plan.Edits.Select( edit=>new DraftReplacementEdit( edit.Path, edit.After, edit.Before, edit.Matches ) ) );
    }
}
