using AngleSharp.Dom;
using Vipl.BookProof.ReviewEngine.Localization;

namespace Vipl.BookProof.ReviewEngine;

/// <summary>
/// Puts text that the revision has lost back where the original has it. The comparison knows only the words around it, so the
/// original says whether it ends a paragraph, begins one or is one, and which spaces and line breaks stand beside it (#34).
/// </summary>
internal sealed class LostText
{
    private const string Space = " ";

    /// <summary>Stands for a line break in the text that is put into a paragraph.</summary>
    private const char LineBreak = '\n';

    private readonly TextProjection _original;
    private readonly TextProjection _revision;
    private readonly TextGap _before;
    private readonly TextGap _after;

    /// <summary>The place in the revision where the text is missing, and the text of the revision on both sides of it.</summary>
    private readonly TextGap _place;
    private readonly TextSegment? _left;
    private TextSegment? _right;
    private bool _divided;

    private LostText( Comparison comparison, TextChange change, int place )
    {
        _original = comparison.Before;
        _revision = comparison.After;
        var ( start, end ) = TextLine.Trim( _original.Text, change.BeforeStart, change.BeforeLength );
        _before = TextGap.At( _original, start );
        _after = TextGap.At( _original, end );
        _place = TextGap.At( _revision, place );
        _left = _place.Left;
        _right = _place.Right;
        _divided = _place.Break == GapBreak.Block;
    }

    /// <summary>Restores the original text of the difference before the revision token <paramref name="token"/>.</summary>
    internal static void Restore( Comparison comparison, TextChange change, int token )
    {
        var tokens = comparison.After.Tokens;
        new LostText( comparison, change, token < tokens.Count ? tokens[ token ].Start : comparison.After.Text.Length )
            .Restore( Paragraphs( TextLine.Of( comparison.Before, change.BeforeStart, change.BeforeLength ) ) );
    }

    /// <summary>Writes the text of a correction, or the original text, where the revision has none.</summary>
    internal static void Restore( Comparison comparison, TextChange change, string text )
    {
        var lines = text == change.BeforeText
            ? TextLine.Of( comparison.Before, change.BeforeStart, change.BeforeLength )
            : [ new( TextLine.Trim( comparison.Before.Text, change.BeforeStart, change.BeforeLength ).Start, text.Trim(), GapBreak.None ) ];
        new LostText( comparison, change, change.AfterStart ).Restore( Paragraphs( lines ) );
    }

    private static List<List<TextLine>> Paragraphs( ImmutableArray<TextLine> lines )
    {
        List<List<TextLine>> paragraphs = [];
        foreach ( var line in lines )
        {
            if ( paragraphs.Count == 0 || line.Before == GapBreak.Block )
            {
                paragraphs.Add( [] );
            }

            paragraphs[ ^ 1 ].Add( line );
        }

        return paragraphs;
    }

    private void Restore( List<List<TextLine>> paragraphs )
    {
        var endsParagraph = _before.Break != GapBreak.Block;
        var beginsParagraph = _after.Break != GapBreak.Block;
        if ( !_divided && ( paragraphs.Count > 1 || !endsParagraph && !beginsParagraph ) )
        {
            Divide();
        }

        if ( !_divided || paragraphs.Count == 1 && ( endsParagraph || beginsParagraph ) )
        {
            RestoreWithin( string.Join( Space, paragraphs.Select( Content ) ) );
            return;
        }

        var whole = paragraphs[ ( endsParagraph ? 1 : 0 ) .. ( beginsParagraph ? ^ 1 : ^ 0 ) ];
        if ( whole.Count > 0 )
        {
            RestoreParagraphs( whole );
        }

        if ( beginsParagraph )
        {
            RestoreBefore( Content( paragraphs[ ^ 1 ] ) );
        }

        if ( endsParagraph )
        {
            RestoreAfter( Content( paragraphs[ 0 ] ) );
        }
    }

    private static string Content( List<TextLine> lines ) =>
        string.Join( LineBreak, lines.Select( line => line.Text.ReplaceLineEndings( Space ) ) );

    /// <summary>Divides the paragraph of the revision at the place, because the original has the end of a paragraph in the lost text.</summary>
    private void Divide()
    {
        if ( _left is not { } left || _right is not { } right || BlockOf( left ) is not { } block || block != BlockOf( right ) || block.LocalName == HtmlTags.TableRow )
            return;
        var kind = BlockOf( _after.Right )?.LocalName;
        TextEditor.Delete( _revision, _place.Start, _place.End );
        right.Document.Edit( dom =>
        {
            var offset = Math.Max( 0, ( ReferenceEquals( left.Node, right.Node ) ? _place.Start : _place.End ) - right.Start );
            var rest = right.Node.Split( offset );
            INode moved = rest;
            for ( var inside = true; inside; )
            {
                var parent = moved.ParentElement!;
                inside = parent != block;
                var half = !inside && kind is not null && HtmlGrammar.Paragraphs.Contains( kind ) && HtmlGrammar.Paragraphs.Contains( parent.LocalName ) && kind != parent.LocalName
                    ? dom.CreateElement( kind )
                    : ( IElement ) parent.Clone( false );
                half.RemoveAttribute( MarkupAttributes.Id );
                while ( moved.NextSibling is { } next )
                {
                    half.Append( next );
                }

                half.Prepend( moved );
                parent.After( half );
                moved = half;
            }

            if ( block.LastChild is IElement { LocalName: HtmlTags.LineBreak } ending )
            {
                ending.Remove();
            }

            TextEditor.RemoveEmptied( right.Node );
            _right = right with
            {
                Node = rest,
                Start = _place.End,
                Length = rest.Data.Length
            };
        } );
        _divided = true;
    }

    /// <summary>Joins the text to the words before it or after it, whichever share its paragraph, its page and its formatting.</summary>
    private void RestoreWithin( string text )
    {
        if ( _left is not { } left || _right is not null && _before.Break > _after.Break )
        {
            RestoreBefore( text );
            return;
        }

        if ( _right is not { } right || _before.Break < _after.Break )
        {
            RestoreAfter( text );
            return;
        }

        if ( StartsPage( _before ) && StartsPage( _place ) )
        {
            RestoreBefore( text );
            return;
        }

        var likeLeft = Likeness( _before.End, left );
        var likeRight = Likeness( _after.Start - 1, right );
        var spaces = _divided ? [] : _revision.PartsIn( _place.Start, _place.End ).ToArray();
        if ( spaces is [ var space ] && Likeness( _before.End, space.Segment ) > Math.Max( likeLeft, likeRight ) )
        {
            TextEditor.Delete( _revision, _place.Start, _place.End );
            Insert( space.Segment, _place.Start, SpaceOf( _before ) + text + SpaceOf( _after ) );
        }
        else if ( likeRight > likeLeft )
        {
            RestoreBefore( text );
        }
        else
        {
            RestoreAfter( text );
        }
    }

    /// <summary>Continues the text before the place.</summary>
    private void RestoreAfter( string text )
    {
        var missing = CloseGap( _after );
        Insert( _left!, _place.Start, SpaceOf( _before ) + text + missing );
    }

    /// <summary>Precedes the text after the place.</summary>
    private void RestoreBefore( string text )
    {
        var right = _right ?? throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeIsStaleCompareAgain );
        // The text goes in first, because closing the gap moves what follows it.
        Insert( right, _place.End, ( _divided || _place.Separates ? "" : SpaceOf( _before ) ) + text + SpaceOf( _after ) );
        CloseGap( _before );
    }

    /// <summary>Takes the space at the place away when the original has none on this side of the text, and returns the one that is missing.</summary>
    private string CloseGap( TextGap wanted )
    {
        if ( _divided || _place.Break != GapBreak.None || _place.Separates == wanted.Separates )
            return "";
        if ( !_place.Separates )
            return SpaceOf( wanted );
        TextEditor.Delete( _revision, _place.Start, _place.End );
        return "";
    }

    private static string SpaceOf( TextGap gap ) => gap switch
    {
        { Break: GapBreak.Line } => LineBreak.ToString(),
        { Separates: false } => "",
        { Break: GapBreak.None, Space: { Length: > 0 } space } when !space.Any( char.IsControl ) => space,
        _ => Space
    };

    private static bool StartsPage( TextGap gap ) => gap.Projection.Pages.Any( page => page.Position >= gap.Start && page.Position <= gap.End );

    /// <summary>How much the formatting of a place in the revision resembles that of a character of the original.</summary>
    private int Likeness( int position, TextSegment place )
    {
        if ( _original.TextAt( position ) is not { } source )
            return 0;
        return ( source.Style == place.Style ? 1 : 0 ) + ( source.Node.ParentElement?.LocalName == place.Node.ParentElement?.LocalName ? 1 : 0 );
    }

    private static void Insert( TextSegment segment, int position, string text ) => segment.Document.Edit( dom =>
    {
        var offset = position - segment.Start;
        var lines = text.Split( LineBreak );
        if ( lines.Length == 1 )
        {
            segment.Node.Data = segment.Node.Data.Insert( offset, text );
            return;
        }

        segment.Node.Split( offset ).Before( Lines( dom, lines ) );
    } );

    private static INode[] Lines( IDocument dom, IEnumerable<string> lines ) =>
        [ .. lines.SelectMany( ( line, index ) => index == 0 ? new INode[] { dom.CreateTextNode( line ) } : [ dom.CreateElement( HtmlTags.LineBreak ), dom.CreateTextNode( line ) ] ) ];

    /// <summary>Adds the paragraphs beside the one that is their neighbor in the original too.</summary>
    private void RestoreParagraphs( List<List<TextLine>> paragraphs )
    {
        var source = paragraphs.ConvertAll( lines => BlockOf( _original.TextAt( lines[ 0 ].Start ) ) );
        if ( _revision.Segments.Count == 0 )
        {
            _revision.Book.Documents[ 0 ].Edit( dom => dom.Body!.Append( [ .. source.Select( ( block, index ) => Paragraph( dom, block, null, paragraphs[ index ] ) ) ] ) );
            return;
        }

        var follows = Follows( source[ 0 ] );
        var place = ( follows ? _left : _right )!;
        var neighbor = BlockOf( place ) ?? throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
        var beside = Beside( neighbor, BlockOf( follows ? _before.Left : _after.Right ), source );
        place.Document.Edit( dom =>
        {
            var indentation = ( follows ? beside.NextSibling : beside.PreviousSibling ) is IText { Data: var space } && string.IsNullOrWhiteSpace( space ) ? space : "";
            foreach ( var ( block, lines ) in follows ? source.Zip( paragraphs ).Reverse() : source.Zip( paragraphs ) )
            {
                var paragraph = Paragraph( dom, block, beside, lines );
                if ( follows )
                {
                    beside.After( dom.CreateTextNode( indentation ), paragraph );
                }
                else
                {
                    beside.Before( paragraph, dom.CreateTextNode( indentation ) );
                }
            }
        } );
    }

    /// <summary>Whether the lost paragraph belongs to the text before the place rather than to that after it.</summary>
    private bool Follows( IElement? lost )
    {
        var left = Neighbor( _before.Left, _left );
        var right = Neighbor( _after.Right, _right );
        if ( left is null && right is null )
        {
            // A whole note has no paragraph beside it that is its own.
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
        }

        if ( left is null || right is null )
            return right is null;
        var besideLeft = left.ParentElement == lost?.ParentElement;
        var besideRight = right.ParentElement == lost?.ParentElement;
        if ( besideLeft != besideRight )
            return besideLeft;
        return besideLeft ? !StartsPage( _before ) : left.Owner == lost?.Owner;

        IElement? Neighbor( TextSegment? source, TextSegment? place ) =>
            BlockOf( source ) is { } block && place is not null && NoteOf( block ) == NoteOf( lost ) ? block : null;
    }

    private static IElement Paragraph( IDocument dom, IElement? source, IElement? neighbor, List<TextLine> lines )
    {
        var same = source?.LocalName == neighbor?.LocalName;
        var name = source?.LocalName is { } kind && ( same || HtmlGrammar.Paragraphs.Contains( kind ) || kind is HtmlTags.Preformatted or HtmlTags.Blockquote or HtmlTags.Div )
            ? kind : HtmlTags.Paragraph;
        var paragraph = dom.CreateElement( name );
        if ( same && neighbor?.ClassName is { Length: > 0 } style )
        {
            paragraph.ClassName = style;
        }

        if ( name == HtmlTags.TableRow )
        {
            foreach ( var cell in source!.Children )
            {
                var copy = dom.CreateElement( cell.LocalName );
                copy.TextContent = cell.TextContent;
                paragraph.AppendChild( copy );
            }
        }
        else
        {
            paragraph.Append( Lines( dom, Content( lines ).Split( LineBreak ) ) );
        }

        return paragraph;
    }

    private static IElement? BlockOf( TextSegment? segment )
    {
        var element = segment?.Node.ParentElement;
        while ( element is not null && !HtmlGrammar.ProjectionBlocks.Contains( element.LocalName ) )
        {
            element = element.ParentElement;
        }

        return element;
    }

    private static IElement? NoteOf( IElement? element )
    {
        while ( element is not null && !Semantics.IsNote( element ) )
        {
            element = element.ParentElement;
        }

        return element;
    }

    /// <summary>
    /// The element of the revision that the lost paragraphs stand beside: the neighbor, or the quotation or list around it when the
    /// original has the paragraphs outside it.
    /// </summary>
    private static IElement Beside( IElement neighbor, IElement? original, List<IElement?> lost )
    {
        var place = neighbor;
        for ( var outer = original; outer?.ParentElement is { } parent && lost[ 0 ] is { } block && !parent.Contains( block ) && place.ParentElement is { LocalName: not HtmlTags.Body } around; outer = parent )
        {
            place = around;
        }

        while ( lost.Any( block => block?.LocalName != place.LocalName ) && place.ParentElement is { } parent &&
            parent.LocalName is not ( HtmlTags.Body or HtmlTags.Main ) && !HtmlGrammar.FlowContainers.Contains( parent.LocalName ) )
        {
            place = parent;
        }

        return place;
    }
}
