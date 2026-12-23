using AngleSharp.Dom;

namespace Vipl.BookProof.WorkspaceModel;

public sealed partial class WorkspaceState
{
    private sealed record DocumentViewRestore( BookSide Side, string Path, string Source, ContentDocument? Document, IReadOnlyList<IElement> Blocks )
    {
        internal DocumentLocation? Location( DocumentLocation? value )
        {
            if ( value is null )
                return null;
            var id = value.ElementId;
            var target = string.IsNullOrEmpty( id ) ? null : Document?.Dom.GetElementById( id );
            int? index = value.BlockIndex is { } candidate and >= 0 && candidate < Blocks.Count && ( id is null || target is not null ) ? candidate : null;
            if ( index is null && target is not null )
            {
                index = DocumentBlocks.BlockContaining( Blocks, target );
            }

            var length = target?.TextContent.Length ?? ( index is { } block ? Blocks[ block ].TextContent.Length : Document?.Dom.Body?.TextContent.Length ?? Source.Length );
            return new( Side, Path, target?.Id, Math.Clamp( value.TextOffset, 0, length ) )
            {
                SourceOffset = value.SourceOffset is { } offset ? Math.Clamp( offset, 0, Source.Length ) : null,
                BlockIndex = index
            };
        }

        internal ( DocumentSelection Value, int Start, int End ) Selection( DocumentViewState view, DocumentLocation? position )
        {
            var selectionStart = Math.Clamp( view.SelectionStart, 0, Source.Length );
            var selectionEnd = Math.Clamp( view.SelectionEnd, 0, Source.Length );
            var selection = view.Selection is { Anchor: { } savedAnchor, Active: { } savedActive } && savedAnchor.Side == Side && savedActive.Side == Side && savedAnchor.Path == Path && savedActive.Path == Path
                ? new( Location( savedAnchor )!, Location( savedActive )! )
                : SelectionOfOffsets();

            return selection.Anchor.SourceOffset is { } anchor && selection.Active.SourceOffset is { } activeOffset
                ? ( selection, Math.Min( anchor, activeOffset ), Math.Max( anchor, activeOffset ) )
                : ( selection, selectionStart, selectionEnd );

            DocumentSelection SelectionOfOffsets()
            {
                var start = Math.Min( selectionStart, selectionEnd );
                var end = Math.Max( selectionStart, selectionEnd );
                var backward = position?.SourceOffset == start && start < end;
                return new( new( Side, Path )
                {
                    SourceOffset = backward ? end : start
                }, new( Side, Path )
                {
                    SourceOffset = backward ? start : end
                } );
            }
        }

        internal ReadingPosition? Reading( ReadingPosition? reading ) => reading?.Location is { } location
            ? new( Location( location )!, Finite( reading.Fraction, 0, 1, 0 ) )
            {
                OffBand = reading.OffBand
            } : null;
    }
}
