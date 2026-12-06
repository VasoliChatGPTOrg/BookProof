using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public sealed partial class DesignDocument
{
    private sealed record EditingRun( INode Node, int Start, int Length, int TextOffset )
    {
        internal int End => Start + Length;
    }

    public static string EditingText( IElement element ) => string.Concat( EditingRuns( element ).Select( run => run.Node is IText text ? text.Data : "\n" ) );

    public static IEnumerable<( IText Text, int Start )> EditingTextNodes( IElement element ) =>
        EditingRuns( element ).Where( run => run.Node is IText ).Select( run => ( ( IText ) run.Node, run.Start ) );

    public ( int TextOffset, int? SourceOffset ) EditingPosition( IElement element, int editingOffset )
    {
        var breaks = EditingRuns( element ).Where( run => run.Node is IElement ).ToArray();
        var logical = editingOffset - breaks.Count( run => run.End <= editingOffset );
        foreach ( var run in breaks )
        {
            if ( run.Node is IElement tag && SourceStart( tag ) is { } opening && _xhtml is { } xhtml )
            {
                if ( editingOffset == run.Start )
                    return ( logical, xhtml.CurrentOffset( opening ) );
                if ( editingOffset == run.End )
                    return ( logical, xhtml.CurrentOffset( xhtml.EndOf( opening ) ) );
            }
        }
        return ( logical, null );
    }

    public int EditingOffset( IElement element, int textOffset, int? sourceOffset ) => textOffset + EditingRuns( element ).Count( run =>
        run.Node is IElement tag && ( run.TextOffset < textOffset || run.TextOffset == textOffset &&
            sourceOffset is { } limit && SourceStart( tag ) is { } opening && _xhtml is { } xhtml && xhtml.CurrentOffset( xhtml.EndOf( opening ) ) <= limit ) );

    public void ReplaceEditingText( IElement element, string value )
    {
        var runs = EditingRuns( element ).ToArray();
        if ( runs.All( run => run.Node is IText ) || _xhtml is not { } xhtml )
        {
            ReplaceBlockText( element, value );
            return;
        }

        var original = EditingText( element );
        var changed = SourceBuffer.ChangedRange( original, value );
        var start = changed.Offset;
        var oldEnd = start + changed.Length + original.Length - value.Length;
        var inserted = value.Substring( start, changed.Length );
        // Choose an actual text node at the edit boundary first. An empty line instead gets a new node beside its break.
        var target = runs.FirstOrDefault( run => run.Node is IText && run.Start <= start && start <= run.End );
        if ( inserted.Length > 0 && target is null )
        {
            var neighbor = runs.First( run => run.Node is IElement && ( run.Start == start || run.End == start ) );
            var tag = ( IElement ) neighbor.Node;
            var startTag = SourceStart( tag )!.Value;
            var after = neighbor.End == start;
            var node = _document.CreateTextNode( inserted );
            tag.Parent!.InsertBefore( node, after ? tag.NextSibling : tag );
            xhtml.SetText( element, node, inserted, after ? xhtml.EndOf( startTag ) : startTag );
        }

        foreach ( var run in runs )
        {
            var overlaps = run.Start < oldEnd && start < run.End;
            if ( run.Node is IText text && ( overlaps || run == target && inserted.Length > 0 ) )
            {
                var first = Math.Clamp( start - run.Start, 0, run.Length );
                var last = Math.Clamp( oldEnd - run.Start, first, run.Length );
                var current = text.Data[ .. first ] + ( run == target ? inserted : "" ) + text.Data[ last .. ];
                xhtml.SetText( element, text, current );
                text.Data = current;
            }
            else if ( overlaps && run.Node is IElement tag && SourceStart( tag ) is { } opening )
            {
                xhtml.RemoveBreak( opening );
                tag.Remove();
            }
        }
    }

    private static IEnumerable<EditingRun> EditingRuns( INode root )
    {
        var editing = 0;
        var logical = 0;
        foreach ( var node in Nodes( root ) )
        {
            var length = node is IText text ? text.Data.Length : 1;
            yield return new( node, editing, length, logical );
            editing += length;
            logical += node is IText ? length : 0;
        }

        yield break;

        static IEnumerable<INode> Nodes( INode parent )
        {
            foreach ( var node in parent.ChildNodes )
            {
                if ( node is IText or IElement { LocalName: HtmlTags.LineBreak } )
                {
                    yield return node;
                    continue;
                }
                foreach ( var child in Nodes( node ) )
                {
                    yield return child;
                }
            }
        }
    }
}
