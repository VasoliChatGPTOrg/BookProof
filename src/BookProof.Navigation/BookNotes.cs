using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.Navigation;

public enum NoteKind
{
    Footnote, Endnote, Unknown
}

/// <summary>What is wrong with a note or its reference, if anything.</summary>
public enum NoteProblem
{
    None, MissingNote, UnidentifiedReference, Unreferenced
}

/// <summary>
/// One note reference with the note it leads to, or one note nothing refers to. The reference and note positions are
/// the resource and element identifier each can be opened by; either is null where the book does not have it.
/// </summary>
public sealed record NoteEntry( NoteKind Kind, string Label, string Text, string? ReferencePath, string? ReferenceId, string? NotePath, string? NoteId, NoteProblem Problem );

/// <summary>
/// Lists a book's notes from its committed documents in reading order: every note reference with its note, then the
/// notes that no reference leads to. It reads only; notes keep living in the EPUB and nowhere else.
/// </summary>
public static partial class BookNotes
{
    private const int ExcerptLength = 140;

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    public static ImmutableArray<NoteEntry> Read( Book book )
    {
        var entries = ImmutableArray.CreateBuilder<NoteEntry>();
        var referenced = new HashSet<( string Path, string Id )>();
        foreach ( var document in book.Documents )
        {
            foreach ( var reference in document.Dom.QuerySelectorAll( HtmlTags.Anchor ).Where( IsReference ) )
            {
                var ( path, id ) = Target( document.Path, reference.GetAttribute( MarkupAttributes.Href ) );
                var note = path is null || id is null ? null : book.FindDocument( path )?.Dom.GetElementById( id );
                if ( note is not null )
                {
                    referenced.Add( ( path!, id! ) );
                }

                var referenceId = string.IsNullOrEmpty( reference.Id ) ? null : reference.Id;
                entries.Add( new( note is null ? NoteKind.Unknown : KindOf( note ),
                    Excerpt( reference.TextContent ),
                    note is null ? "" : Excerpt( note.TextContent ),
                    document.Path,
                    referenceId,
                    note is null ? null : path,
                    note is null ? null : id,
                    note is null ? NoteProblem.MissingNote : referenceId is null ? NoteProblem.UnidentifiedReference : NoteProblem.None ) );
            }
        }

        foreach ( var document in book.AllDocuments )
        {
            entries.AddRange( document.Dom.All
                .Where( element => IsNote( element ) && !string.IsNullOrEmpty( element.Id ) && !referenced.Contains( ( document.Path, element.Id! ) ) )
                .Select( note => new NoteEntry( KindOf( note ), "", Excerpt( note.TextContent ), null, null, document.Path, note.Id, NoteProblem.Unreferenced ) ) );
        }
        return entries.ToImmutable();
    }

    private static bool IsReference( IElement element ) => NoteSemantics.IsReference( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) );

    private static bool IsNote( IElement element ) => NoteSemantics.IsNote( element.GetAttribute( MarkupAttributes.EpubType ), element.GetAttribute( MarkupAttributes.Role ) );

    private static NoteKind KindOf( IElement note )
    {
        var types = note.GetAttribute( MarkupAttributes.EpubType );
        var role = note.GetAttribute( MarkupAttributes.Role );
        if ( NoteSemantics.HasType( types, NoteSemantics.Endnote ) || role == NoteSemantics.EndnoteRole )
            return NoteKind.Endnote;
        return NoteSemantics.HasType( types, NoteSemantics.Footnote ) || role == NoteSemantics.FootnoteRole ? NoteKind.Footnote : NoteKind.Unknown;
    }

    /// <summary>The resource and fragment a reference's link names inside the book, or nulls for a remote or fragment-less link.</summary>
    private static ( string? Path, string? Id ) Target( string from, string? href )
    {
        var mark = href?.IndexOf( '#' ) ?? - 1;
        if ( href is null || mark < 0 || mark == href.Length - 1 || Book.IsRemote( href ) )
            return ( null, null );
        return ( mark == 0 ? from : Book.ResolvePath( from, href ), Uri.UnescapeDataString( href[ ( mark + 1 ) .. ] ) );
    }

    private static string Excerpt( string text )
    {
        var plain = Whitespace().Replace( text, " " ).Trim();
        return plain.Length <= ExcerptLength ? plain : plain[ .. ExcerptLength ].TrimEnd() + "…";
    }
}
