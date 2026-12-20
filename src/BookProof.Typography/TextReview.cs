using System.Text;
using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Typography;

/// <summary>
/// Collects the changes of one text-normalization preview, such as transliteration, punctuation or ASCII spelling, together with the
/// places it leaves as written and why. Changes are written into the source of the characters they replace, so markup, attributes,
/// comments and every byte outside a changed piece of text stay as they are.
/// </summary>
public sealed class TextReview( string source )
{
    /// <summary>Changes and unchanged places one preview may list before it asks for a smaller range.</summary>
    public const int MaximumEntries = 250_000;

    private readonly List<SourceCleanupChange> _changes = [];
    private readonly List<SourceCleanupChange> _unchanged = [];

    /// <summary>
    /// Writes <paramref name="pieces"/>, which cover group.Text[start..start+length) in order, each into the source of its own characters,
    /// so markup between two pieces stays between their replacements. When markup or one entity splits a piece, nothing in the range
    /// changes and the range is listed as unchanged instead.
    /// </summary>
    internal void Change( TypographyText group, int start, int length, IReadOnlyList<TypographyReplacement> pieces, string description, string? warning )
    {
        if ( Edits( group, pieces, description, warning ) is not { } edits )
        {
            Keep( group, start, length, description, TypographyErrors.TextChangeSplitByMarkup );
            return;
        }
        Count( edits.Count );
        _changes.AddRange( edits );
    }

    /// <summary>Lists group.Text[start..start+length) as deliberately left as written, with the reason.</summary>
    internal void Keep( TypographyText group, int start, int length, string description, string warning )
    {
        Count( 1 );
        var span = group.Span( start, length );
        var text = source.Substring( span.Offset, span.Length );
        _unchanged.Add( new( span.Offset, span.Length, text, text, description )
        {
            Warning = warning
        } );
    }

    internal SourceCleanupPreview Preview( CancellationToken ct ) => SourceCleanupPreview.Apply( source, _changes, ct ) with
    {
        Unchanged = [ .. _unchanged.OrderBy( place => place.Start ) ]
    };

    private void Count( int added )
    {
        if ( _changes.Count + _unchanged.Count + added > MaximumEntries )
        {
            throw new InvalidDataException( TypographyErrors.TypographyChangeLimit );
        }
    }

    /// <summary>The source edits for the pieces, one per stretch of source without markup; null when a piece cannot be written alone.</summary>
    private List<SourceCleanupChange>? Edits( TypographyText group, IReadOnlyList<TypographyReplacement> pieces, string description, string? warning )
    {
        var edits = new List<SourceCleanupChange>();
        var replacement = new StringBuilder();
        SourceTextRange? stretch = null;
        foreach ( var piece in pieces )
        {
            var ranges = group.Ranges( piece.Start, piece.Length );
            if ( ranges.Length != 1 )
                return null;
            var range = ranges[ 0 ];
            switch ( stretch )
            {
                case { } current when current.Offset + current.Length == range.Offset:
                    stretch = current with
                    {
                        Length = current.Length + range.Length
                    };
                    break;
                case not null when range.Offset < stretch.Offset + stretch.Length:
                    return null;
                default:
                    Write();
                    stretch = range;
                    break;
            }
            replacement.Append( piece.Text );
        }
        Write();
        return edits;

        void Write()
        {
            if ( stretch is null )
                return;
            var before = source.Substring( stretch.Offset, stretch.Length );
            var after = XmlSyntax.EscapeText( replacement.ToString() );
            if ( after != before )
            {
                edits.Add( new( stretch.Offset, stretch.Length, before, after, description )
                {
                    Warning = warning
                } );
            }
            replacement.Clear();
        }
    }
}
