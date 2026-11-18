using System.Text;
using AngleSharp.Dom;

namespace BookProof.Core;

public sealed partial class TextProjection
{
    private sealed class Builder( Book book, CompareOptions options )
    {
        private readonly StringBuilder _text = new();
        private readonly List<TextSegment> _segments = [];
        private readonly List<ReadingBlock> _blocks = [];
        private readonly List<PageMarker> _pages = [];
        private readonly Dictionary<IElement, bool> _hidden = [];
        private Dictionary<string, PageMarker?> _referencePages = [];
        private readonly Dictionary<string, int> _referencePositions = [];
        private readonly List<InlineAnnotation> _annotations = [];
        private int _blockStart;
        private string _blockKind = HtmlTags.Paragraph, _blockLabel = "";
        private ContentDocument? _document;
        private bool _readingNotes;

        private ContentDocument Document => _document ?? throw new InvalidOperationException( ErrorText.ProjectionTraversalRequiresADocument );

        internal TextProjection Create()
        {
            if ( options.Scope == TextScope.Footnotes )
            {
                var main = new Builder( book, options );
                main.AppendMainText();
                _referencePages = main._referencePages;
            }
            else
            {
                AppendMainText();
            }
            if ( options.Scope != TextScope.MainText )
            {
                AppendNotes();
            }
            var raw = _text.ToString();
            return new TextProjection
            {
                Book = book,
                Text = raw,
                Segments = _segments,
                Blocks = _blocks,
                Pages = _pages,
                Tokens = Tokenize( raw, options ),
                ReferencePages = _referencePages,
                ReferencePositions = _referencePositions,
                Annotations = _annotations
            };
        }

        private void AppendMainText()
        {
            foreach ( var document in book.Documents )
            {
                _document = document;
                _blockStart = _text.Length;
                if ( document.Dom.Body is { } body )
                {
                    Visit( body, new TextStyle() );
                }
                Flush();
            }
        }

        private void AppendNotes()
        {
            _readingNotes = true;
            foreach ( var ( document, note, label, page ) in OrderedNotes() )
            {
                Flush();
                _document = document;
                _blockLabel = "Footnote " + label;
                _blockKind = "aside";
                if ( page is not null )
                {
                    _pages.Add( page with
                    {
                        Position = _text.Length
                    } );
                }
                Visit( note, new TextStyle(), note );
                Flush();
            }
        }

        private IEnumerable<( ContentDocument Document, IElement Note, string Label, PageMarker? Page )> OrderedNotes()
        {
            var seen = new HashSet<IElement>();
            foreach ( var document in book.AllDocuments )
            {
                foreach ( var reference in document.Dom.All.Where( Semantics.IsNoteRef ) )
                {
                    var note = Semantics.ResolveLink( book, document, reference.GetAttribute( MarkupAttributes.Href ) ?? "", out var targetDocument );
                    if ( note is not null && targetDocument is not null && Semantics.IsNote( note ) && seen.Add( note ) )
                    {
                        yield return ( targetDocument, note, reference.TextContent.Trim(), _referencePages.GetValueOrDefault( Semantics.Key( document.Path, reference ) ) );
                    }
                }
            }
            foreach ( var document in book.AllDocuments )
            {
                foreach ( var note in document.Dom.All.Where( Semantics.IsNote ) )
                {
                    if ( seen.Add( note ) )
                    {
                        yield return ( document, note, "Unreferenced note " + note.Id, null );
                    }
                }
            }
        }

        private void Visit( INode node, TextStyle inherited, IElement? root = null )
        {
            switch ( node )
            {
                case IText text when text.Data.Length > 0:
                    _segments.Add( new TextSegment( text, Document, _text.Length, text.Data.Length, inherited ) );
                    _text.Append( text.Data );
                    break;
                case IElement element when !Exclude( element, root ):
                    VisitElement( element, inherited, root );
                    break;
            }
        }

        private void VisitElement( IElement element, TextStyle inherited, IElement? root )
        {
            var isBlock = HtmlGrammar.ProjectionBlocks.Contains( element.LocalName );
            var previousKind = _blockKind;
            if ( isBlock )
            {
                Flush();
                _blockKind = element.LocalName;
            }
            if ( element.LocalName == HtmlTags.LineBreak )
            {
                _text.Append( '\n' );
            }
            var style = inherited with
            {
                Bold = inherited.Bold || HtmlGrammar.BoldElements.Contains( element.LocalName ),
                Italic = inherited.Italic || HtmlGrammar.ItalicElements.Contains( element.LocalName ),
                Superscript = inherited.Superscript || element.LocalName == HtmlTags.Superscript,
                Subscript = inherited.Subscript || element.LocalName == HtmlTags.Subscript
            };
            foreach ( var child in element.ChildNodes )
            {
                Visit( child, style, root );
            }
            if ( isBlock )
            {
                Flush();
                _blockKind = previousKind;
            }
        }

        private bool Exclude( IElement element, IElement? root )
        {
            if ( Semantics.IsPage( element ) )
            {
                AppendPage( element );
                return true;
            }
            if ( HtmlGrammar.ProjectionExcludedContainers.Contains( element.LocalName ) || !_readingNotes && Semantics.IsNote( element ) )
                return true;
            if ( Semantics.IsNoteRef( element ) )
            {
                AppendReference( element );
                return true;
            }
            if ( _readingNotes && element != root && Semantics.IsNote( element ) )
                return true;
            if ( _readingNotes && element.LocalName == HtmlTags.Anchor )
            {
                var target = Semantics.ResolveLink( book, Document, element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
                if ( Semantics.IsBacklink( element ) || target is not null && Semantics.IsNoteRef( target ) )
                    return true;
            }
            return IsHidden( element );
        }

        private void AppendPage( IElement element )
        {
            if ( _readingNotes )
                return;
            var key = Semantics.Key( Document.Path, element );
            var label = Semantics.PageLabel( element );
            _pages.Add( new PageMarker( key, label, Document.Path, _text.Length, _pages.Count ) );
            _annotations.Add( new InlineAnnotation( _text.Length, "Page", label, key, "" ) );
        }

        private void AppendReference( IElement element )
        {
            if ( _readingNotes )
                return;
            var key = Semantics.Key( Document.Path, element );
            _referencePages[ key ] = _pages.LastOrDefault();
            _referencePositions[ key ] = _text.Length;
            var target = Semantics.ResolveLink( book, Document, element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            _annotations.Add( new InlineAnnotation( _text.Length, "Footnote", element.TextContent.Trim(), key, target?.TextContent ?? "Broken footnote reference" ) );
        }

        private bool IsHidden( IElement element )
        {
            if ( options.IncludeHidden )
                return false;
            if ( _hidden.TryGetValue( element, out var result ) )
                return result;
            result = element.HasAttribute( MarkupAttributes.Hidden );
            try
            {
                var style = element.Owner?.DefaultView?.GetComputedStyle( element );
                result |= style?.GetPropertyValue( CssProperties.Display ) == "none" || style?.GetPropertyValue( CssProperties.Visibility ) is "hidden" or "collapse";
            }
            catch
            {
                // Unrecognized CSS must retain book text.
            }
            _hidden[ element ] = result;
            return result;
        }

        private void Flush()
        {
            var length = _text.Length - _blockStart;
            if ( length > 0 && !string.IsNullOrWhiteSpace( _text.ToString( _blockStart, length ) ) )
            {
                _blocks.Add( new ReadingBlock( _blocks.Count, Document.Path, _blockKind, _blockLabel, _blockStart, length ) );
            }
            if ( _text.Length > 0 && _text[ ^ 1 ] != '\n' )
            {
                _text.Append( '\n' );
            }
            _blockStart = _text.Length;
        }
    }
}
