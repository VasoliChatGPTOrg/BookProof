using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace BookProof.Core;

public enum TextScope
{
    MainText, Footnotes, All
}
public sealed record CompareOptions( bool IgnoreWhitespace = true, bool IgnoreSoftHyphens = true, bool IncludeHidden = false, TextScope Scope = TextScope.MainText );
public sealed record TextStyle( bool Bold = false, bool Italic = false, bool Superscript = false, bool Subscript = false );
public sealed record TextSegment( IText Node, ContentDocument Document, int Start, int Length, TextStyle Style );
public sealed record ReadingBlock( int Index, string Document, string Kind, string Label, int Start, int Length );
public sealed record TextToken( string Value, string Key, int Start, int Length )
{
    public int End=>Start + Length;
}
public sealed record InlineAnnotation( int Position, string Kind, string Label, string Key, string Detail );

public sealed class TextProjection
{
    public required Book Book
    {
        get; init;
    }
    public required string Text
    {
        get; init;
    }
    public required List<TextSegment> Segments
    {
        get; init;
    }
    public required List<ReadingBlock> Blocks
    {
        get; init;
    }
    public required List<PageMarker> Pages
    {
        get; init;
    }
    public required List<TextToken> Tokens
    {
        get; init;
    }
    public Dictionary<string, PageMarker?> ReferencePages
    {
        get; init;
    } = [ ];
    public Dictionary<string, int> ReferencePositions
    {
        get; init;
    } = [ ];
    public List<InlineAnnotation> Annotations
    {
        get; init;
    } = [ ];
    public PageMarker? PageAt( int position )=>Pages.LastOrDefault( p=>p.Position <= position );
    public ReadingBlock? BlockAt( int position )=>Blocks.FirstOrDefault( b=>position >= b.Start && position <= b.Start + b.Length ) ?? Blocks.LastOrDefault( );

    public static TextProjection Build( Book book, CompareOptions options )
    {
        var text = new StringBuilder( );
        var segments = new List<TextSegment>( );
        var blocks = new List<ReadingBlock>( );
        var pages = new List<PageMarker>( );
        var hidden = new Dictionary<IElement, bool>( );
        var referencePages = new Dictionary<string, PageMarker?>( );
        var referencePositions = new Dictionary<string, int>( );
        var annotations = new List<InlineAnnotation>( );
        var blockStart = 0;
        var blockKind = "p";
        var blockLabel = "";
        ContentDocument? currentDocument = null;
        var skipNotes = true;

        bool IsHidden( IElement element )
        {
            if ( options.IncludeHidden )
                return false;
            if ( hidden.TryGetValue( element, out var result ) )
                return result;
            result = element.HasAttribute( "hidden" );
            try
            {
                var style = element.Owner?.DefaultView?.GetComputedStyle( element );
                result |= style?.GetPropertyValue( "display" ) == "none" || style?.GetPropertyValue( "visibility" ) is "hidden" or "collapse";
            }
            catch
            { /* Unknown CSS does not silently discard book text. */
            }
            hidden[ element ] = result;
            return result;
        }
        void Flush( )
        {
            var length = text.Length - blockStart;
            if ( length > 0 && ! string.IsNullOrWhiteSpace( text.ToString( blockStart, length ) ) )
            {
                blocks.Add( new ReadingBlock( blocks.Count, currentDocument !.Path, blockKind, blockLabel, blockStart, length ) );
            }

            if ( text.Length > 0 && text[ ^ 1 ] != '\n' )
            {
                text.Append( '\n' );
            }

            blockStart = text.Length;
        }
        void Visit( INode node, TextStyle inherited, IElement? root = null )
        {
            if ( node is IText t )
            {
                if ( t.Data.Length == 0 )
                    return;
                segments.Add( new TextSegment( t, currentDocument !, text.Length, t.Data.Length, inherited ) );
                text.Append( t.Data );
                return;
            }
            if ( node is not IElement element )
                return;
            if ( Semantics.IsPage( element ) )
            {
                if ( skipNotes )
                {
                    pages.Add( new PageMarker( Semantics.Key( currentDocument !.Path, element ), Semantics.PageLabel( element ), currentDocument.Path, text.Length, pages.Count ) );
                    annotations.Add( new InlineAnnotation( text.Length, "Page", Semantics.PageLabel( element ), Semantics.Key( currentDocument.Path, element ), "" ) );
                }
                return; // Page markers must never break a word or enter the lexical diff.

            }
            if ( element.LocalName is "script" or "style" or "template" or "head" or "noscript" )
                return;
            if ( skipNotes && Semantics.IsNote( element ) )
                return;
            if ( Semantics.IsNoteRef( element ) )
            {
                if ( skipNotes )
                {
                    var key = Semantics.Key( currentDocument !.Path, element );
                    referencePages[ key ] = pages.LastOrDefault( );
                    referencePositions[ key ] = text.Length;
                    var target = Semantics.ResolveLink( book, currentDocument, element.GetAttribute( "href" ) ?? "", out _ );
                    annotations.Add( new InlineAnnotation( text.Length, "Footnote", element.TextContent.Trim( ), key, target?.TextContent ?? "Broken footnote reference" ) );
                }
                return; // Reference labels are audited separately.

            }
            if ( ! skipNotes && element != root && Semantics.IsNote( element ) )
                return;
            if ( ! skipNotes && element.LocalName == "a" )
            {
                var target = Semantics.ResolveLink( book, currentDocument !, element.GetAttribute( "href" ) ?? "", out _ );
                if ( Semantics.IsBacklink( element ) || target != null && Semantics.IsNoteRef( target ) )
                    return;
            }
            if ( IsHidden( element ) )
                return;
            var isBlock = BlockTags.Contains( element.LocalName );
            var oldKind = blockKind;
            if ( isBlock )
            {
                Flush( );
                blockKind = element.LocalName;
            }
            if ( element.LocalName == "br" )
            {
                text.Append( '\n' );
            }

            var style = inherited with
            {
                Bold = inherited.Bold || element.LocalName is "b" or "strong",
                Italic = inherited.Italic || element.LocalName is "i" or "em" or "cite",
                Superscript = inherited.Superscript || element.LocalName == "sup",
                Subscript = inherited.Subscript || element.LocalName == "sub"
            };
            foreach ( var child in element.ChildNodes )
            {
                Visit( child, style, root );
            }

            if ( isBlock )
            {
                Flush( );
                blockKind = oldKind;
            }
        }

        if ( options.Scope != TextScope.Footnotes )
        {
            foreach ( var document in book.Documents )
            {
                currentDocument = document;
                blockStart = text.Length;
                if ( document.Dom.Body != null )
                {
                    Visit( document.Dom.Body, new TextStyle( ) );
                }

                Flush( );
            }
        }
        else
        {
            // Retain page positions for navigation when viewing only notes.
            var main = Build( book, options with
            {
                Scope = TextScope.MainText
            } );
            referencePages = main.ReferencePages;
        }
        if ( options.Scope != TextScope.MainText )
        {
            skipNotes = false;
            var ordered = new List<( ContentDocument Doc, IElement Note, string Label, PageMarker? Page )>( );
            var seen = new HashSet<IElement>( );
            foreach ( var document in book.AllDocuments )
            {
                foreach ( var reference in document.Dom.All.Where( Semantics.IsNoteRef ) )
                {
                    var note = Semantics.ResolveLink( book, document, reference.GetAttribute( "href" ) ?? "", out var doc );
                    if ( note != null && doc != null && Semantics.IsNote( note ) && seen.Add( note ) )
                    {
                        ordered.Add( ( doc, note, reference.TextContent.Trim( ), referencePages.GetValueOrDefault( Semantics.Key( document.Path, reference ) ) ) );
                    }
                }
            }

            foreach ( var document in book.AllDocuments )
            {
                foreach ( var note in document.Dom.All.Where( Semantics.IsNote ) )
                {
                    if ( seen.Add( note ) )
                    {
                        ordered.Add( ( document, note, "Unreferenced note " + note.Id, null ) );
                    }
                }
            }

            foreach ( var ( document, note, label, page ) in ordered )
            {
                Flush( );
                currentDocument = document;
                blockLabel = "Footnote " + label;
                blockKind = "aside";
                if ( page != null )
                {
                    pages.Add( page with
                    {
                        Position = text.Length
                    } );
                }

                Visit( note, new TextStyle( ), note );
                Flush( );
            }
        }
        var raw = text.ToString( );
        return new TextProjection
        {
            Book = book,
            Text = raw,
            Segments = segments,
            Blocks = blocks,
            Pages = pages,
            Tokens = Tokenize( raw, options ),
            ReferencePages = referencePages,
            ReferencePositions = referencePositions,
            Annotations = annotations
        };
    }

    public static List<TextToken> Tokenize( string raw, CompareOptions options )
    {
        var clean = new StringBuilder( raw.Length );
        var map = new List<int>( raw.Length );
        for ( var i = 0; i < raw.Length; i ++ )
        {
            if ( ! options.IgnoreSoftHyphens || raw[ i ] != '\u00ad' )
            {
                clean.Append( raw[ i ] );
                map.Add( i );
            }
        }

        var tokens = new List<TextToken>( );
        var pattern = options.IgnoreWhitespace ? @"[\p{L}\p{M}\p{N}_]+|[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s]":@"[\p{L}\p{M}\p{N}_]+|\s+|[\uD800-\uDBFF][\uDC00-\uDFFF]|[^\s]";
        foreach ( Match m in Regex.Matches( clean.ToString( ), pattern ) )
        {
            var start = map[ m.Index ];
            var end = map[ m.Index + m.Length - 1 ] + 1;
            // Keep a supplementary scalar together; malformed legacy input retains its exact token instead of crashing normalization.
            var key = m.Value.Length == 1 && char.IsSurrogate( m.Value[ 0 ] ) ? m.Value:m.Value.Normalize( NormalizationForm.FormC );
            tokens.Add( new TextToken( raw[ start .. end ], key.Replace( "\r\n", "\n" ), start, end - start ) );
        }
        return tokens;
    }
    private static readonly HashSet<string> BlockTags = [ "p",
"div",
"section",
"article",
"header",
"footer",
"h1",
"h2",
"h3",
"h4",
"h5",
"h6",
"blockquote",
"aside",
"li",
"dt",
"dd",
"pre",
"tr",
"figcaption",
"figure",
"nav" ];
}
