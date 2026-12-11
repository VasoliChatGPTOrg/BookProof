using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly SuppressionScope _closingDocument = new();

    internal Task DocumentTabActionTask { get; private set; } = Task.CompletedTask;

    private void UpdateActiveDocumentTabs()
    {
        if ( State.Mode == WorkMode.Compare )
        {
            UpdateBookTabs();
            return;
        }

        var side = State.ActiveSide;
        var paths = Session.BookFor( side ) is { } book ? State.OpenDocumentPathsFor( side, book ) : [];
        var existing = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var existingPaths = existing.Select( tab => tab.Tag is DocumentLocation location && location.Side == side ? location.Path : null );
        using ( _rendering.Enter() )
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
        UpdateDocumentTabStates();
    }

    /// <summary>
    /// Opens the document of the tab before or after the active document's, wrapping around. It counts from the active
    /// document, not from the selected tab, which can still name an earlier document after Design opens another one (#619).
    /// </summary>
    private async Task SelectAdjacentDocumentTabAsync( int direction )
    {
        var tabs = DocumentTabs.Items.OfType<TabItem>().ToArray();
        if ( tabs.Length < 2 )
            return;
        var index = Array.FindIndex( tabs, tab => tab.Tag is DocumentLocation tabLocation && tabLocation.Side == State.ActiveSide && tabLocation.Path == State.ActivePath );
        if ( index < 0 )
        {
            index = Array.IndexOf( tabs, DocumentTabs.SelectedItem as TabItem );
        }

        var target = tabs[ ( index + direction + tabs.Length ) % tabs.Length ];
        if ( target.Tag is not DocumentLocation location )
        {
            DocumentTabs.SelectedItem = target;
            return;
        }

        ActivateBookSource( location.Side, location.Path );
        await RefreshAfterStructureChangeAsync();
    }

    private void AttachDocumentTabActions()
    {
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            var command = ShortcutConvention.Current.IsCommand( e.KeyModifiers );
            if ( command && !e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && e.Key is Key.PageUp or Key.PageDown )
            {
                e.Handled = true;
                var shift = e.KeyModifiers.HasFlag( KeyModifiers.Shift );
                DocumentTabActionTask = ExecuteAsync( e.Key == Key.PageUp ? shift ? "move-tab-left" : "previous-document-tab" : shift ? "move-tab-right" : "next-document-tab" );
                await DocumentTabActionTask;
                return;
            }
            if ( e.Key != Key.W || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || e.KeyModifiers.HasFlag( KeyModifiers.Shift ) || !command )
                return;
            e.Handled = true;
            DocumentTabActionTask = ExecuteAsync( "close-document" );
            await DocumentTabActionTask;
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    private void AttachDocumentTab( TabItem tab, DocumentLocation location )
    {
        var close = new MenuItem
        {
            Header = UiText.CloseDocument,
            InputGesture = new KeyGesture( Key.W, ShortcutConvention.Current.CommandKey )
        };
        close.Click += ( _, e ) => Events.Start( async () =>
        {
            e.Handled = true;
            DocumentTabActionTask = CloseDocumentTabAsync( location );
            await DocumentTabActionTask;
        } );
        tab.ContextMenu = new ContextMenu
        {
            Items = { close }
        };
        tab.ContextMenu.Opening += ( _, _ ) => close.IsEnabled = !FileWriteInProgress && !_closingDocument.Suppressed;
        AttachDocumentTabOrdering( tab, location );
        Button? closeButton = null;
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
        return;

        void CloseButtonClicked( object? sender, RoutedEventArgs args )
        {
            args.Handled = true;
            Events.Start( () => DocumentTabActionTask = CloseDocumentTabAsync( location ) );
        }
    }

    internal async Task CloseDocumentTabAsync( DocumentLocation location )
    {
        if ( _closingDocument.Suppressed || FileWriteInProgress )
        {
            GlobalStatus.Text = UiText.WaitForTheCurrentDocumentOrFileOperation;
            return;
        }
        var session = Session;
        var book = session.BookFor( location.Side );
        if ( book is null || !State.OpenDocumentPathsFor( location.Side, book ).Contains( location.Path ) )
            return;
        var closing = _closingDocument.Enter();
        try
        {
            CaptureWorkspaceReading();
            CancelSynchronization();
            CancelSourceWork();
            ActiveSourceCompletion?.Close();
            var buffer = session.FindBuffer( location.Side, location.Path );
            if ( buffer?.Modified == true )
            {
                var snapshot = CaptureSource( buffer );
                var choice = await Choices.CloseDocumentAsync( this, location );
                if ( !SourceLive( snapshot ) || !snapshot.DraftUnchanged )
                {
                    GlobalStatus.Text = UiText.TheDocumentChangedWhileTheClosePromptWasOpen;
                    return;
                }
                switch ( choice )
                {
                    case ConfirmationChoice.Save:
                        await SaveLiveAsync();
                        if ( _closed || !ReferenceEquals( session, Session ) || session.Dirty || session.HasDrafts )
                        {
                            GlobalStatus.Text = UiText.TheProjectWasNotFullySavedTheDocumentRemains;
                            return;
                        }
                        break;
                    case ConfirmationChoice.Discard:
                        buffer.Discard();
                        break;
                    case ConfirmationChoice.Cancel:
                    case ConfirmationChoice.Replace:
                        GlobalStatus.Text = UiText.CloseDocumentCanceled;
                        return;
                    default:
                        throw new UnreachableException();
                }
            }
            if ( session.BookFor( location.Side ) is not { } current || !State.CloseOpenDocument( current, location ) )
                return;

            if ( location.Side == BookSide.Revision )
            {
                StopLiveProofing();
            }
            _focusRestoredDocument = true;
            await RefreshAfterDraftEditAsync();
            GlobalStatus.Text = UiText.Format( UiText.ClosedEPUBResourceRetained, location.Path );
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Document, UiText.CloseDocumentFailedMessage );
        }
        finally
        {
            closing.Dispose();
        }
    }

    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction ) =>
        ReorderDocumentTabAsync( location, direction, relative: true );

    internal Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false )
    {
        if ( FileWriteInProgress || _closingDocument.Suppressed || Session.BookFor( location.Side ) is not { } book )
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
        if ( FileWriteInProgress || _closingDocument.Suppressed || Session.BookFor( location.Side ) is not { } book || !WorkspaceState.IsTextResource( book, location.Path ) )
            return;
        CaptureWorkspaceReading();
        CancelSynchronization();
        ActivateBookSource( location.Side, location.Path );
        State.OpenDocumentPathsFor( location.Side, book );
        _focusRestoredDocument = true;
        await RefreshAfterDraftEditAsync();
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
            left.IsEnabled = !FileWriteInProgress && !_closingDocument.Suppressed && index > 0;
            right.IsEnabled = !FileWriteInProgress && !_closingDocument.Suppressed && index >= 0 && index < paths.Count - 1;
        };

        AttachDocumentTabActions( tab, location );
        return;

        MenuItem MoveItem( string header, Key key, int direction )
        {
            var item = new MenuItem
            {
                Header = header,
                InputGesture = new KeyGesture( key, ShortcutConvention.Current.CommandKey | KeyModifiers.Shift )
            };
            item.Click += ( _, _ ) => Events.Start( async () =>
            {
                DocumentTabActionTask = MoveDocumentTabAsync( location, direction );
                await DocumentTabActionTask;
            } );
            return item;
        }
    }

    /// <summary>
    /// The tab's other context actions. Each uses the live document of that tab; Pin, Split and Float name their tracked
    /// issue until the dock graph can hold documents.
    /// </summary>
    private void AttachDocumentTabActions( TabItem tab, DocumentLocation location )
    {
        var menu = tab.ContextMenu!;
        var closeOthers = Item( UiText.CloseOtherTabs, () => CloseOtherDocumentTabsAsync( location ) );
        menu.Items.Add( new Separator() );
        menu.Items.Add( closeOthers );
        var pin = Item( State.IsPinned( location.Side, location.Path ) ? UiText.UnpinTab : UiText.PinTab, () => ToggleDocumentTabPinAsync( location ) );
        pin.Tag = PinMenuItem;
        menu.Items.Add( pin );
        menu.Items.Add( Item( UiText.SplitRight, () => ExecuteAsync( "split-document-right" ) ) );
        menu.Items.Add( Item( UiText.SplitDown, () => ExecuteAsync( "split-document-down" ) ) );
        menu.Items.Add( Item( UiText.FloatDocument, () => ExecuteAsync( "float-document" ) ) );
        menu.Items.Add( Item( UiText.MaximizeEditor, () => ExecuteAsync( "maximize-editor" ) ) );
        menu.Items.Add( Item( UiText.RevealInResources, async () =>
        {
            ActivateBookSource( location.Side, location.Path );
            await ExecuteAsync( "focus-book" );
        } ) );
        menu.Opening += ( _, _ ) =>
        {
            var open = Session.BookFor( location.Side ) is { } book ? State.OpenDocumentPathsFor( location.Side, book ).Count : 0;
            closeOthers.IsEnabled = !FileWriteInProgress && !_closingDocument.Suppressed && open > 1;
            pin.IsEnabled = !FileWriteInProgress && !_closingDocument.Suppressed;
        };
        return;

        MenuItem Item( string header, Func<Task> action )
        {
            var item = new MenuItem
            {
                Header = header
            };
            item.Click += ( _, _ ) => Events.Start( async () =>
            {
                DocumentTabActionTask = action();
                await DocumentTabActionTask;
            } );
            return item;
        }
    }

    /// <summary>Closes every other tab of the same side one at a time, so each pending draft gets its own save, discard or cancel.</summary>
    private async Task CloseOtherDocumentTabsAsync( DocumentLocation keep )
    {
        if ( Session.BookFor( keep.Side ) is not { } book )
            return;
        // Pinned tabs are the ones a person asked to keep; Close others leaves them open.
        foreach ( var path in State.OpenDocumentPathsFor( keep.Side, book ).Where( path => path != keep.Path && !State.IsPinned( keep.Side, path ) ).ToArray() )
        {
            await CloseDocumentTabAsync( new( keep.Side, path ) );
            if ( _closed || Session.BookFor( keep.Side ) is not { } current || State.OpenDocumentPathsFor( keep.Side, current ).Contains( path ) )
                return;
        }
        ActivateBookSource( keep.Side, keep.Path );
        await RefreshAfterDraftEditAsync();
    }

    /// <summary>
    /// Pins a document tab to the start of its strip or releases it. Only the workspace changes: no document, draft,
    /// selection or history is touched.
    /// </summary>
    private async Task ToggleDocumentTabPinAsync( DocumentLocation location )
    {
        if ( FileWriteInProgress || _closingDocument.Suppressed || Session.BookFor( location.Side ) is not { } book )
            return;
        var pinned = State.TogglePinned( book, location );
        Session.Touch();
        await RefreshAfterDraftEditAsync();
        GlobalStatus.Text = UiText.Format( pinned ? UiText.TabPinned : UiText.TabUnpinned, Path.GetFileName( location.Path ) );
    }

    private const string PinMenuItem = "pin";

    private void RegisterDocumentTabPin() => _commandRouter.Register( "pin-document-tab",
        () => ToggleDocumentTabPinAsync( new( State.ActiveSide, State.ActivePath! ) ),
        () => HasActiveBookTab ? null : UiText.SelectAnOpenBookDocumentToReorder );

    /// <summary>A click opens the tab; a drag past the threshold that ends inside the tab strip reorders it.</summary>
    private void AttachDocumentTabDrag( TabItem tab, DocumentLocation location, Control handle )
    {
        Point? start = null;
        var dragging = false;
        handle.PointerPressed += ( _, e ) =>
        {
            if ( FileWriteInProgress || _closingDocument.Suppressed || !e.GetCurrentPoint( handle ).Properties.IsLeftButtonPressed )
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
            tab.Classes.Set( StudioClasses.TabDragging, dragging );
        };
        handle.PointerReleased += ( _, e ) => Events.Start( async () =>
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
        } );
        handle.PointerCaptureLost += ( _, _ ) => EndDrag();
        return;

        void EndDrag()
        {
            start = null;
            dragging = false;
            tab.Classes.Remove( StudioClasses.TabDragging );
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
