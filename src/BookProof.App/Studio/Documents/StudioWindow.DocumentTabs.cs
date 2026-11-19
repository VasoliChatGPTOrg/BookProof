using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _closingDocument;
    internal Func<DocumentLocation, Task<ConfirmationChoice>>? CloseDocumentChoiceOverride;

    internal Task DocumentTabActionTask { get; private set; } = Task.CompletedTask;

    private void UpdateActiveDocumentTabs()
    {
        var side = State.ActiveSide;
        var paths = Session.BookFor( side ) is { } book ? State.OpenDocumentPathsFor( side, book ) : [];
        var existing = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var existingPaths = existing.Select( tab => tab.Tag is DocumentLocation location && location.Side == side ? location.Path : null );
        var rendering = _rendering;
        _rendering = true;
        try
        {
            if ( !existingPaths.SequenceEqual( paths ) )
            {
                var byLocation = existing.Where( tab => tab.Tag is DocumentLocation ).ToDictionary( tab => ( DocumentLocation ) tab.Tag! );
                DocumentTabs.Items.Clear();
                foreach ( var path in paths )
                {
                    var location = new DocumentLocation( side, path );
                    DocumentTabs.Items.Add( byLocation.GetValueOrDefault( location ) ?? DocumentTab( location ) );
                }
            }

            DocumentTabs.SelectedItem = DocumentTabs.Items.OfType<TabItem>().FirstOrDefault( tab =>
                tab.Tag is DocumentLocation location && location.Side == side && location.Path == State.ActivePath );
        }
        finally
        {
            _rendering = rendering;
        }
        UpdateDocumentTabStates();
    }

    private void AttachDocumentTabActions()
    {
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            var command = e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta );
            if ( command && e.KeyModifiers.HasFlag( KeyModifiers.Shift ) && !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && e.Key is Key.PageUp or Key.PageDown )
            {
                e.Handled = true;
                DocumentTabActionTask = ExecuteAsync( e.Key == Key.PageUp ? "move-tab-left" : "move-tab-right" );
                await DocumentTabActionTask;
                return;
            }
            if ( e.Key != Key.W || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || e.KeyModifiers.HasFlag( KeyModifiers.Shift ) || !command )
                return;
            e.Handled = true;
            DocumentTabActionTask = ExecuteAsync( "close-document" );
            await DocumentTabActionTask;
        },
            RoutingStrategies.Tunnel,
            true );
    }

    private void AttachDocumentTab( TabItem tab, DocumentLocation location )
    {
        var close = new MenuItem
        {
            Header = UiText.CloseDocument,
            InputGesture = new KeyGesture( Key.W, KeyModifiers.Control )
        };
        close.Click += async ( _, e ) =>
        {
            e.Handled = true;
            DocumentTabActionTask = CloseDocumentTabAsync( location );
            await DocumentTabActionTask;
        };
        tab.ContextMenu = new ContextMenu
        {
            Items = { close }
        };
        tab.ContextMenu.Opening += ( _, _ ) => close.IsEnabled = !FileWriteInProgress && !_closingDocument;
        AttachDocumentTabOrdering( tab, location );
        Button? closeButton = null;
        async void CloseButtonClicked( object? sender, RoutedEventArgs args )
        {
            args.Handled = true;
            DocumentTabActionTask = CloseDocumentTabAsync( location );
            await DocumentTabActionTask;
        }
        tab.TemplateApplied += ( _, e ) =>
        {
            if ( closeButton is not null )
            {
                closeButton.Click -= CloseButtonClicked;
            }
            closeButton = e.NameScope.Find( "CloseDocumentButton" ) as Button;
            if ( closeButton is not { } button )
                return;
            button.Content = Glyph( "close" );
            AutomationProperties.SetName( button, UiText.Format( UiText.CloseDocument2, location.Side, location.Path ) );
            ToolTip.SetTip( button, UiText.Format( UiText.Close, location.Path ) );
            button.Click += CloseButtonClicked;
        };
    }

    internal async Task CloseDocumentTabAsync( DocumentLocation location )
    {
        if ( _closingDocument || FileWriteInProgress )
        {
            GlobalStatus.Text = UiText.WaitForTheCurrentDocumentOrFileOperation;
            return;
        }
        var session = Session;
        var book = session.BookFor( location.Side );
        if ( book is null || !State.OpenDocumentPathsFor( location.Side, book ).Contains( location.Path ) )
            return;
        _closingDocument = true;
        try
        {
            CaptureWorkspaceReading();
            CancelSynchronization();
            CancelSourceNavigation();
            ActiveSourceCompletion?.Close();
            var buffer = session.FindBuffer( location.Side, location.Path );
            var revision = buffer?.Revision;
            var draft = buffer?.Draft;
            if ( buffer?.Modified == true )
            {
                var choice = CloseDocumentChoiceOverride is not null ? await CloseDocumentChoiceOverride( location ) : await ShowCloseDocumentDialogAsync( location );
                if ( _closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( book, Session.BookFor( location.Side ) ) || buffer.Revision != revision || buffer.Draft != draft || FileWriteInProgress )
                {
                    GlobalStatus.Text = UiText.TheDocumentChangedWhileTheClosePromptWasOpen;
                    return;
                }
                if ( choice == ConfirmationChoice.Save )
                {
                    await SaveLiveAsync();
                    if ( _closed || !ReferenceEquals( session, Session ) || session.Dirty || session.HasDrafts )
                    {
                        GlobalStatus.Text = UiText.TheProjectWasNotFullySavedTheDocumentRemains;
                        return;
                    }
                }
                else if ( choice == ConfirmationChoice.Discard )
                {
                    buffer.Discard();
                }
                else
                {
                    GlobalStatus.Text = UiText.CloseDocumentCanceled;
                    return;
                }
            }
            if ( session.BookFor( location.Side ) is not { } current || !State.CloseOpenDocument( current, location ) )
                return;

            _focusRestoredDocument = true;
            await RefreshLiveAsync( false );
            GlobalStatus.Text = UiText.Format( UiText.ClosedEPUBResourceRetained, location.Path );
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = UiText.Format( UiText.CloseDocumentFailedMessage, ex.Message );
        }
        finally
        {
            _closingDocument = false;
        }
    }

    private Task<ConfirmationChoice> ShowCloseDocumentDialogAsync( DocumentLocation location ) =>
        new ConfirmationDialog( "StudioCloseDocumentDialog",
            "studio-close-document-dialog",
            UiText.CloseDocument,
            UiText.Format( UiText.ThisDocumentHasAnUnappliedDraftSaveProjectIncludes, SideCaption( location.Side ), location.Path ),
            ( UiText.SaveProjectThenClose, ConfirmationChoice.Save ),
            ( UiText.DiscardThisDraft, ConfirmationChoice.Discard ),
            fixedHeight: true ).ShowDialog<ConfirmationChoice>( this );

    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction ) =>
        ReorderDocumentTabAsync( location, direction, relative: true );

    internal Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false )
    {
        if ( FileWriteInProgress || _closingDocument || Session.BookFor( location.Side ) is not { } book )
            return Task.CompletedTask;
        var paths = State.OpenDocumentPathsFor( location.Side, book ).ToList();
        var old = paths.IndexOf( location.Path );
        var index = relative ? old + position : position;
        if ( old < 0 || index < 0 || index >= paths.Count || old == index )
            return Task.CompletedTask;
        CaptureWorkspaceReading();
        CancelSynchronization();
        paths.RemoveAt( old );
        paths.Insert( index, location.Path );
        State.OpenDocuments[ location.Side ] = paths;
        UpdateActiveDocumentTabs();
        GlobalStatus.Text = UiText.Format( UiText.MovedToTabDraftsRetained, location.Path, index + 1 );
        return Task.CompletedTask;
    }

    internal async Task OpenDocumentTabAsync( DocumentLocation location )
    {
        if ( FileWriteInProgress || _closingDocument || Session.BookFor( location.Side ) is not { } book || !WorkspaceState.IsTextResource( book, location.Path ) )
            return;
        CaptureWorkspaceReading();
        CancelSynchronization();
        ActivateBookSource( location.Side, location.Path );
        State.OpenDocumentPathsFor( location.Side, book );
        _focusRestoredDocument = true;
        await RefreshLiveAsync( false );
    }

    private void AttachDocumentTabOrdering( TabItem tab, DocumentLocation location )
    {
        AttachDocumentTabMoveMenu( tab, location );
        if ( tab.Header is Control handle )
        {
            AttachDocumentTabDrag( tab, location, handle );
        }
    }

    /// <summary>Move Left/Right items stay enabled only while the tab can move and no file write or close is running.</summary>
    private void AttachDocumentTabMoveMenu( TabItem tab, DocumentLocation location )
    {
        var left = MoveItem( UiText.MoveTabLeft, Key.PageUp, - 1 );
        var right = MoveItem( UiText.MoveTabRight, Key.PageDown, 1 );
        tab.ContextMenu!.Items.Add( new Separator() );
        tab.ContextMenu.Items.Add( left );
        tab.ContextMenu.Items.Add( right );
        tab.ContextMenu.Opening += ( _, _ ) =>
        {
            var paths = Session.BookFor( location.Side ) is { } book ? State.OpenDocumentPathsFor( location.Side, book ) : [];
            var index = paths.ToList().IndexOf( location.Path );
            left.IsEnabled = !FileWriteInProgress && !_closingDocument && index > 0;
            right.IsEnabled = !FileWriteInProgress && !_closingDocument && index >= 0 && index < paths.Count - 1;
        };

        MenuItem MoveItem( string header, Key key, int direction )
        {
            var item = new MenuItem
            {
                Header = header,
                InputGesture = new KeyGesture( key, KeyModifiers.Control | KeyModifiers.Shift )
            };
            item.Click += async ( _, _ ) =>
            {
                DocumentTabActionTask = MoveDocumentTabAsync( location, direction );
                await DocumentTabActionTask;
            };
            return item;
        }
    }

    /// <summary>A click opens the tab; a drag past the threshold that ends inside the tab strip reorders it.</summary>
    private void AttachDocumentTabDrag( TabItem tab, DocumentLocation location, Control handle )
    {
        Point? start = null;
        var dragging = false;
        handle.PointerPressed += ( _, e ) =>
        {
            if ( FileWriteInProgress || _closingDocument || !e.GetCurrentPoint( handle ).Properties.IsLeftButtonPressed )
                return;
            start = e.GetPosition( DocumentTabs );
            dragging = false;
            e.Pointer.Capture( handle );
            e.Handled = true;
        };
        handle.PointerMoved += ( _, e ) =>
        {
            if ( start is not { } origin )
                return;
            var point = e.GetPosition( DocumentTabs );
            dragging |= ExceedsDragThreshold( origin, point );
            tab.Classes.Set( "studio-tab-dragging", dragging );
        };
        handle.PointerReleased += async ( _, e ) =>
        {
            if ( start is null )
                return;
            var moved = dragging;
            var point = e.GetPosition( DocumentTabs );
            EndDrag();
            e.Pointer.Capture( null );
            e.Handled = true;
            if ( !moved )
            {
                DocumentTabActionTask = OpenDocumentTabAsync( location );
                await DocumentTabActionTask;
                return;
            }
            if ( !new Rect( DocumentTabs.Bounds.Size ).Contains( point ) )
                return;
            DocumentTabActionTask = ReorderDocumentTabAsync( location, DocumentTabDropIndex( tab, point ) );
            await DocumentTabActionTask;
        };
        handle.PointerCaptureLost += ( _, _ ) => EndDrag();

        void EndDrag()
        {
            start = null;
            dragging = false;
            tab.Classes.Remove( "studio-tab-dragging" );
        }
    }

    /// <summary>The drop lands before the first tab whose center lies right of the pointer, not counting the dragged tab.</summary>
    private int DocumentTabDropIndex( TabItem tab, Point point )
    {
        var tabs = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var old = Array.IndexOf( tabs, tab );
        var insertion = tabs.TakeWhile( item => item.TranslatePoint( new( item.Bounds.Width / 2, 0 ), DocumentTabs ) is not { } center || point.X > center.X ).Count();
        if ( insertion > old )
        {
            insertion --;
        }

        return Math.Clamp( insertion, 0, tabs.Length - 1 );
    }
}
