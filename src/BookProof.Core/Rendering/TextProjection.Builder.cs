using System.Collections.ObjectModel;
using System.Text;
using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public sealed partial class TextProjection
{
    private sealed class Builder( Book book, CompareOptions options, CancellationToken cancellationToken )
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
            cancellationToken.ThrowIfCancellationRequested();
            if ( options.Scope == TextScope.Footnotes )
            {
                var main = new Builder( book, options, cancellationToken );
                main.AppendMainText();
                _referencePages = main._referencePages;
            }
            else
            {
                AppendMainText();
            }
            var mainTextLength = options.Scope == TextScope.Footnotes ? 0 : _text.Length;
            if ( options.Scope != TextScope.MainText )
            {
                AppendNotes();
            }
            var raw = _text.ToString();
            return new TextProjection
            {
                Book = book,
                Text = raw,
                Segments = _segments.AsReadOnly(),
                Blocks = _blocks.AsReadOnly(),
                Pages = _pages.AsReadOnly(),
                Tokens = Tokenize( raw, options, cancellationToken ).AsReadOnly(),
                ReferencePages = new ReadOnlyDictionary<string, PageMarker?>( _referencePages ),
                ReferencePositions = new ReadOnlyDictionary<string, int>( _referencePositions ),
                Annotations = _annotations.AsReadOnly(),
                MainTextLength = mainTextLength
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
                _blockLabel = ErrorText.Format( ErrorText.FootnoteBlockLabel, label );
                _blockKind = HtmlTags.Aside;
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
                cancellationToken.ThrowIfCancellationRequested();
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
                cancellationToken.ThrowIfCancellationRequested();
                foreach ( var note in document.Dom.All.Where( Semantics.IsNote ) )
                {
                    if ( seen.Add( note ) )
                    {
                        yield return ( document, note, ErrorText.Format( ErrorText.UnreferencedNoteLabel, note.Id ), null );
                    }
                }
            }
        }

        private void Visit( INode node, TextStyle inherited, IElement? root = null )
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            // Every style flag is the inherited one or the element's own, so the style is built from all of them.
            var style = new TextStyle( Bold: inherited.Bold || HtmlGrammar.BoldElements.Contains( element.LocalName ),
                Italic: inherited.Italic || HtmlGrammar.ItalicElements.Contains( element.LocalName ),
                Superscript: inherited.Superscript || element.LocalName == HtmlTags.Superscript,
                Subscript: inherited.Subscript || element.LocalName == HtmlTags.Subscript );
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
            _annotations.Add( new InlineAnnotation( _text.Length, InlineAnnotation.PageKind, label, key, "" ) );
        }

        private void AppendReference( IElement element )
        {
            if ( _readingNotes )
                return;
            var key = Semantics.Key( Document.Path, element );
            _referencePages[ key ] = _pages.LastOrDefault();
            _referencePositions[ key ] = _text.Length;
            var target = Semantics.ResolveLink( book, Document, element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            _annotations.Add( new InlineAnnotation( _text.Length, InlineAnnotation.FootnoteKind, element.TextContent.Trim(), key, target?.TextContent ?? ErrorText.InspectionRuleBrokenFootnoteReference ) );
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
                result |= CssRules.HidesContent( style );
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
