using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private async Task OpenExplorerLocationAsync( object? selected, Func<bool>? mayRestore = null )
    {
        var location = selected switch
        {
            DocumentLocation direct => direct,
            ExplorerHeading heading => heading.Location,
            _ => null
        };
        if ( location is null )
            return;
        var buffer = Session.Open( location.Side, location.Path );
        var view = State.ViewFor( location.Side, location.Path );
        if ( selected is ExplorerHeading landmark )
        {
            if ( buffer.Error is not null && view.Editor is EditorView.Code or EditorView.Split )
            {
                throw new BookOperationRefusedException( UiText.FixOrDiscardTheInvalidSourceDraftBeforeNavigating );
            }

            if ( buffer.Revision != landmark.Revision )
            {
                var matches = SourceOutline.Read( buffer.ValidPreview ).Where( m => location.ElementId is not null ? m.Id == location.ElementId : m.Label == landmark.Label ).ToArray();
                if ( matches.Length != 1 )
                {
                    RefreshBookOutline();
                    throw new BookOperationRefusedException( UiText.ThisHeadingChangedOrIsAmbiguousInTheCurrent );
                }
                location = location with
                {
                    ElementId = matches[ 0 ].Id,
                    SourceOffset = matches[ 0 ].Offset
                };
            }
        }
        CaptureWorkspaceReading();
        ActivateBookSource( location.Side, location.Path );
        if ( location.SourceOffset is { } offset )
        {
            var target = Linked.SourceLocation( buffer, offset );
            view.Position = target;
            view.Selection = new( target, target );
            view.SelectionStart = view.SelectionEnd = offset;
        }
        await RefreshAfterDraftEditAsync();
        if ( ( location.SourceOffset is not null || location.ElementId is not null ) && mayRestore?.Invoke() != false )
        {
            NavigateToBookLocation( location, buffer );
        }
    }

    private void NavigateToBookLocation( DocumentLocation location, SourceBuffer buffer )
    {
        var restoring = _restoringLocations.Enter();
        SuppressBookRevealReads( location.Side );
        var found = false;
        var reading = Linked.SourceLocation( buffer, Linked.ResolveSourceOffset( buffer, location, location.SourceOffset ?? 0 ) );
        try
        {
            UpdateLayout();
            if ( State.Editor is EditorView.Code or EditorView.Split && Views[ location.Side ].Editors.TryGetValue( location.Path, out var editor ) )
            {
                if ( location.SourceOffset is { } offset )
                {
                    var target = Math.Clamp( offset, 0, editor.Text.Length );
                    new SourceSelection( target, target ).Restore( editor );
                }

                editor.TextArea.Focus();
                found = true;
                Linked.RevealCodeCaret( location.Side, editor );
            }
            if ( State.Editor is EditorView.Design or EditorView.Split )
            {
                using var model = new DesignDocument( buffer.ValidPreview, Session.BookFor( location.Side ), location.Path );
                if ( model.BlockAtAnchor( location.ElementId, location.SourceOffset ) is { } index && Views[ location.Side ].TryGetDesignBlock( ( location.Path, index ), out var target ) )
                {
                    target.BringIntoView();
                    SelectParagraph( buffer, index );
                    reading = reading with
                    {
                        BlockIndex = index
                    };
                    found = true;
                }
            }
            UpdateLayout();
        }
        finally
        {
            restoring.Dispose();
        }
        State.ViewFor( location.Side, location.Path ).Position = location;
        if ( found )
        {
            StoreReading( new( reading ) );
        }

        GlobalStatus.Text = found ? UiText.Format( UiText.LocationSelected, location.Side, location.Path, location.ElementId is not null ? " #" + location.ElementId : "" ) :
                    UiText.ThisElementHasNoVisibleDesignBlockUseCode;
        NavigationChanged( location.Side, false, true );
        PositionIndicator.Queue();
    }
}
