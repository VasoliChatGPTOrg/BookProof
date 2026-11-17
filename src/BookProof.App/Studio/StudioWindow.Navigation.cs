using Avalonia.Controls;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<( BookSide Side, string Path, int Index ), Control> _designAnchors = [ ];

    private async Task OpenExplorerLocationAsync( object? selected )
    {
        var location = selected switch
        {
            DocumentLocation direct=>direct,
            ExplorerHeading heading=>heading.Location,
            _=>null
        };
        if ( location == null )
            return;
        var buffer = Session.Open( location.Side, location.Path );
        var view = State.ViewFor( location.Side, location.Path );
        if ( selected is ExplorerHeading landmark )
        {
            if ( buffer.Error != null && view.Editor is EditorView.Code or EditorView.Split )
            {
                throw new InvalidOperationException( "Fix or discard the invalid source draft before navigating to a heading. The outline describes the last valid preview." );
            }

            if ( buffer.Revision != landmark.Revision )
            {
                var matches = Book.GetSourceOutline( buffer.ValidPreview ).Where( m=>location.ElementId != null ? m.Id == location.ElementId:m.Label == landmark.Label ).ToArray( );
                if ( matches.Length != 1 )
                {
                    RefreshBookOutline( );
                    throw new InvalidOperationException( "This heading changed or is ambiguous in the current draft. The Book outline was refreshed; select the current heading again." );
                }
                location = location with
                {
                    ElementId = matches[ 0 ].Id,
                    SourceOffset = matches[ 0 ].Offset
                };
            }
        }
        ActivateBookSource( location.Side, location.Path );
        if ( location.SourceOffset is { } offset )
        {
            view.Position = location;
            view.Selection = new( location, location );
            view.SelectionStart = view.SelectionEnd = offset;
        }
        await RefreshLiveAsync( );
        if ( location.SourceOffset != null || location.ElementId != null )
        {
            NavigateToBookLocation( location, buffer );
        }
    }

    private void NavigateToBookLocation( DocumentLocation location, SourceBuffer buffer )
    {
        var restoring = _restoringLocations;
        _restoringLocations = true;
        SuppressBookRevealReads( location.Side );
        var found = false;
        var reading = SourceLocation( buffer, ResolveSourceOffset( buffer, location, location.SourceOffset ?? 0 ) );
        try
        {
            UpdateLayout( );
            if ( State.Editor is EditorView.Code or EditorView.Split && CodeEditors.TryGetValue( location.Side + ":" + location.Path, out var editor ) )
            {
                if ( location.SourceOffset is { } offset )
                {
                    editor.Select( Math.Clamp( offset, 0, editor.Text.Length ), 0 );
                }

                editor.TextArea.Focus( );
                found = true;
                RevealCodeCaret( location.Side, editor );
            }
            if ( State.Editor is EditorView.Design or EditorView.Split )
            {
                using var model = new DesignDocument( buffer.ValidPreview, Session.BookFor( location.Side ), location.Path );
                if ( model.BlockAtAnchor( location.ElementId, location.SourceOffset ) is { } index && _designAnchors.TryGetValue( ( location.Side, location.Path, index ), out var target ) )
                {
                    target.BringIntoView( );
                    SelectParagraph( buffer, index );
                    reading = reading with
                    {
                        BlockIndex = index
                    };
                    found = true;
                }
            }
            UpdateLayout( );
        }
        finally
        {
            _restoringLocations = restoring;
        }
        State.ViewFor( location.Side, location.Path ).Position = location;
        if ( found )
        {
            StoreReading( new( reading ) );
        }

        GlobalStatus.Text = found ? $"{location.Side} · {location.Path}" + ( location.ElementId != null ? " #" + location.ElementId:"" ) + " · location selected":
                    "This element has no visible Design block. Use Code to inspect its source.";
        NavigationChanged( location.Side, false, true );
        QueuePositionStatus( );
    }
}
