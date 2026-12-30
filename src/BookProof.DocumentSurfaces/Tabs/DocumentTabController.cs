using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Owns tab presentation, keyboard and pointer input, reordering and draft-safe close decisions.</summary>
public sealed class DocumentTabController( IDocumentTabHost host )
{
    private readonly Border _dropMark = new()
    {
        Classes = { StudioClasses.TabDropMark }
    };

    private bool CanChangeTabs => host is { Writing: false, Closing.Suppressed: false };

    private TabControl DocumentTabs => host.Files;

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private DocumentSurfacesSession? TabSession => host.TabSession;

    private EventWork Events => host.Events;

    public void UpdateActiveDocumentTabs()
    {
        host.UpdateBookTabs();
        if ( host.BooksOnly )
        {
            host.UpdateBookTabStates();
            return;
        }

        var side = State.ActiveSide;
        var paths = Session.BookFor( side ) is { } book ? State.OpenDocumentPathsFor( side, book ) : [];
        var existing = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var existingPaths = existing.Select( tab => tab.Tag is DocumentLocation location && location.Side == side ? location.Path : null );
        using ( host.Rendering.Enter() )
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

    public async Task SelectAdjacentDocumentTabAsync( int direction )
    {
        var strip = host.BooksOnly ? host.Books : DocumentTabs;
        var tabs = strip.Items.OfType<TabItem>().ToArray();
        var locations = tabs.Select( tab => tab.Tag as DocumentLocation ).ToArray();
        var selected = Array.IndexOf( tabs, strip.SelectedItem as TabItem );
        if ( TabSession?.Adjacent( locations, selected, direction ) is not { } index )
            return;
        var target = tabs[ index ];
        if ( target.Tag is not DocumentLocation location )
        {
            SelectBook( target );
            return;
        }

        if ( Session.BookFor( location.Side ) is not { } book )
            return;
        Show( book, location );
        await host.RefreshAfterDraftEditAsync();
    }

    // #709. A keyboard menu must reopen on the new book. Leave focus in the editor when switching from there.
    private void SelectBook( TabItem target )
    {
        var follow = host.Books.IsKeyboardFocusWithin;
        host.Books.SelectedItem = target;
        if ( follow )
        {
            target.Focus( NavigationMethod.Directional );
        }
    }

    private void NavigateBookTabs( object? sender, KeyEventArgs e )
    {
        var books = host.Books;
        if ( host.Closed || !CanChangeTabs || host.Rendering.Suppressed || e.KeyModifiers != KeyModifiers.None ||
            e.Source is not TabItem { Tag: BookSide } tab || books.ItemCount < 2 )
            return;

        var index = books.Items.IndexOf( tab );
        if ( index < 0 )
            return;

        var step = books.FlowDirection == FlowDirection.RightToLeft ? - 1 : 1;
        var next = e.Key switch
        {
            Key.Home => 0,
            Key.End => books.ItemCount - 1,
            Key.Left => ( index - step + books.ItemCount ) % books.ItemCount,
            Key.Right => ( index + step + books.ItemCount ) % books.ItemCount,
            _ => - 1
        };
        if ( next < 0 || books.Items[ next ] is not TabItem target )
            return;

        e.Handled = true;
        SelectBook( target );
    }

    public void Attach( Control root, Func<KeyEventArgs, string?> shortcut )
    {
        host.Books.AddHandler( InputElement.KeyDownEvent, NavigateBookTabs, RoutingStrategies.Tunnel );
        host.Books.SelectionChanged += ( _, _ ) =>
        {
            if ( host.Closed || host.Rendering.Suppressed || host.Books.SelectedItem is not TabItem { Tag: BookSide side } )
                return;
            if ( Session.BookFor( side ) is { } book && State.ResourceFor( side, book ) is { } path )
            {
                host.ActivateBookSource( side, path );
            }
        };
        DocumentTabs.SelectionChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( host.Closed || host.Rendering.Suppressed || host.BooksOnly )
                return;
            if ( DocumentTabs.SelectedItem is not TabItem { Tag: DocumentLocation location } )
                return;
            if ( location.Side == State.ActiveSide && location.Path == State.ActivePath || Session.BookFor( location.Side ) is not { } book )
                return;
            Show( book, location );
            await host.RefreshAfterDraftEditAsync();
        } );
        root.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( e.Key is not ( Key.PageUp or Key.PageDown or Key.W ) || shortcut( e ) is not { } id ||
                !DocumentTabCommands.Navigation.Any( entry => entry.Id == id ) )
                return;
            e.Handled = true;
            await host.ExecuteAsync( id );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    private void AttachDocumentTab( TabItem tab, DocumentLocation location )
    {
        var close = new MenuItem
        {
            Header = DocumentSurfacesText.CloseDocument,
            InputGesture = new KeyGesture( Key.W, ShortcutConvention.Current.CommandKey )
        };
        close.Click += ( _, e ) => Events.Start( async () =>
        {
            e.Handled = true;
            await CloseDocumentTabAsync( location );
        } );
        tab.ContextMenu = new ContextMenu
        {
            Items = { close }
        };
        tab.ContextMenu.Opening += ( _, _ ) => close.IsEnabled = CanChangeTabs;
        AttachDocumentTabOrdering( tab, location );
        AttachCloseButton( tab,
            button =>
        {
            AutomationProperties.SetName( button, ControlsText.Format( DocumentSurfacesText.CloseDocument2, location.Side, location.Path ) );
            ToolTip.SetTip( button, ControlsText.Format( DocumentSurfacesText.Close, location.Path ) );
        },
            () => CloseDocumentTabAsync( location ) );
    }

    public void AttachCloseButton( TabItem tab, Action<Button> configure, Func<Task> close )
    {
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
            configure( button );
            button.Click += CloseButtonClicked;
        };
        return;

        void CloseButtonClicked( object? sender, RoutedEventArgs args )
        {
            args.Handled = true;
            Events.Start( close );
        }
    }

    public async Task CloseDocumentTabAsync( DocumentLocation location )
    {
        if ( !CanChangeTabs )
        {
            host.ShowStatus( DocumentSurfacesText.WaitForTheCurrentDocumentOrFileOperation );
            return;
        }
        var session = Session;
        var book = session.BookFor( location.Side );
        if ( book is null || !State.OpenDocumentPathsFor( location.Side, book ).Contains( location.Path ) )
            return;
        var closing = host.Closing.Enter();
        try
        {
            BeforeTabMove();
            host.CancelSourceInput();
            var buffer = session.FindBuffer( location.Side, location.Path );
            if ( buffer?.Modified == true )
            {
                var choice = await host.ConfirmCloseAsync( buffer, location );
                if ( choice is null )
                {
                    host.ShowStatus( DocumentSurfacesText.TheDocumentChangedWhileTheClosePromptWasOpen );
                    return;
                }
                switch ( choice )
                {
                    case ConfirmationChoice.Save:
                        await host.SaveLiveAsync();
                        if ( host.Closed || !ReferenceEquals( session, Session ) || session.Dirty || session.HasDrafts )
                        {
                            host.ShowStatus( DocumentSurfacesText.TheProjectWasNotFullySavedTheDocumentRemains );
                            return;
                        }
                        break;
                    case ConfirmationChoice.Discard:
                        buffer.Discard();
                        break;
                    case ConfirmationChoice.Cancel:
                    case ConfirmationChoice.Replace:
                        host.ShowStatus( DocumentSurfacesText.CloseDocumentCanceled );
                        return;
                    default:
                        throw new UnreachableException();
                }
            }
            var active = State.ActiveSide == location.Side && State.ActivePath == location.Path;
            if ( session.BookFor( location.Side ) is not { } current || !State.CloseOpenDocument( current, location ) )
                return;
            if ( active && State.ActivePath is { } next )
            {
                DocumentViewport.Choose( State, location.Side, current, next );
            }

            if ( location.Side == BookSide.Revision )
            {
                host.StopLiveProofing();
            }
            host.RestoreDocumentFocus();
            await host.RefreshAfterDraftEditAsync();
            host.ShowStatus( ControlsText.Format( DocumentSurfacesText.ClosedEPUBResourceRetained, location.Path ) );
        }
        catch ( Exception ex )
        {
            host.ReportFailure( ex, DocumentSurfacesText.CloseDocumentFailedMessage );
        }
        finally
        {
            closing.Dispose();
        }
    }

    public Task MoveDocumentTabAsync( DocumentLocation location, int direction ) =>
        ReorderDocumentTabAsync( location, direction, relative: true );

    public Task ReorderDocumentTabAsync( DocumentLocation location, int position, bool relative = false )
    {
        if ( !CanChangeTabs ||
            TabSession?.Reorder( location, position, relative, BeforeTabMove ) is not { } index )
            return Task.CompletedTask;
        UpdateActiveDocumentTabs();
        host.ShowStatus( ControlsText.Format( DocumentSurfacesText.MovedToTabDraftsRetained, location.Path, index + 1 ) );
        return Task.CompletedTask;
    }

    private void BeforeTabMove()
    {
        host.PrepareMove();
    }

    public async Task OpenDocumentTabAsync( DocumentLocation location )
    {
        if ( !CanChangeTabs || Session.BookFor( location.Side ) is not { } book || !WorkspaceState.IsTextResource( book, location.Path ) )
            return;
        Show( book, location );
        State.OpenDocumentPathsFor( location.Side, book );
        host.RestoreDocumentFocus();
        await host.RefreshAfterDraftEditAsync();
    }

    /// <summary>Makes the document of a tab the active one. Its place is chosen after the place that the reader leaves has been captured.</summary>
    private void Show( Book book, DocumentLocation location )
    {
        host.PrepareMove();
        host.ActivateBookSource( location.Side, location.Path );
        DocumentViewport.Choose( State, location.Side, book, location.Path );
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
        var left = MoveItem( DocumentSurfacesText.MoveTabLeft, Key.PageUp, - 1 );
        var right = MoveItem( DocumentSurfacesText.MoveTabRight, Key.PageDown, 1 );
        tab.ContextMenu!.Items.Add( new Separator() );
        tab.ContextMenu.Items.Add( left );
        tab.ContextMenu.Items.Add( right );
        tab.ContextMenu.Opening += ( _, _ ) =>
        {
            var view = CanChangeTabs ? TabSession : null;
            left.IsEnabled = view?.CanMove( location, - 1 ) == true;
            right.IsEnabled = view?.CanMove( location, 1 ) == true;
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
                await MoveDocumentTabAsync( location, direction );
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
        var closeOthers = Item( DocumentSurfacesText.CloseOtherTabs, () => CloseOtherDocumentTabsAsync( location ) );
        menu.Items.Add( new Separator() );
        menu.Items.Add( closeOthers );
        var pin = Item( State.IsPinned( location.Side, location.Path ) ? DocumentSurfacesText.UnpinTab : DocumentSurfacesText.PinTab, () => ToggleDocumentTabPinAsync( location ) );
        pin.Tag = PinMenuItem;
        menu.Items.Add( pin );
        menu.Items.Add( Item( DocumentSurfacesText.SplitRight, () => host.ExecuteAsync( "split-document-right" ) ) );
        menu.Items.Add( Item( DocumentSurfacesText.SplitDown, () => host.ExecuteAsync( "split-document-down" ) ) );
        menu.Items.Add( Item( DocumentSurfacesText.FloatDocument, () => host.ExecuteAsync( "float-document" ) ) );
        menu.Items.Add( Item( DocumentSurfacesText.MaximizeEditor, () => host.ExecuteAsync( "maximize-editor" ) ) );
        menu.Items.Add( Item( DocumentSurfacesText.RevealInResources, async () =>
        {
            host.ActivateBookSource( location.Side, location.Path );
            await host.ExecuteAsync( "focus-book" );
        } ) );
        menu.Opening += ( _, _ ) =>
        {
            var open = Session.BookFor( location.Side ) is { } book ? State.OpenDocumentPathsFor( location.Side, book ).Count : 0;
            closeOthers.IsEnabled = CanChangeTabs && open > 1;
            pin.IsEnabled = CanChangeTabs;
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
                await action();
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
            if ( host.Closed || Session.BookFor( keep.Side ) is not { } current || State.OpenDocumentPathsFor( keep.Side, current ).Contains( path ) )
                return;
        }
        if ( State.ActiveSide != keep.Side || State.ActivePath != keep.Path )
        {
            Show( book, keep );
        }

        await host.RefreshAfterDraftEditAsync();
    }

    /// <summary>
    /// Pins a document tab to the start of its strip or releases it. Only the workspace changes: no document, draft,
    /// selection or history is touched.
    /// </summary>
    public async Task ToggleDocumentTabPinAsync( DocumentLocation location )
    {
        if ( !CanChangeTabs || Session.BookFor( location.Side ) is not { } book )
            return;
        var pinned = State.TogglePinned( book, location );
        Session.Touch();
        await host.RefreshAfterDraftEditAsync();
        host.ShowStatus( ControlsText.Format( pinned ? DocumentSurfacesText.TabPinned : DocumentSurfacesText.TabUnpinned, Path.GetFileName( location.Path ) ) );
    }

    private const string PinMenuItem = "pin";

    /// <summary>A click opens the tab; a drag that ends inside the tab strip reorders it.</summary>
    private void AttachDocumentTabDrag( TabItem tab, DocumentLocation location, Control handle ) => AttachDrag( handle,
        () => tab,
        point => ReorderDocumentTabAsync( location, DocumentTabDropIndex( tab, point ) ),
        () => Events.Start( () => OpenDocumentTabAsync( location ) ) );

    /// <summary>
    /// The name of a document in its own window, which drags the document back to the strip (#623): its tab then stands where it was dropped, and the document returns to the pane. While two books
    /// are compared the strip has no tab for the document, so only its window closes.
    /// </summary>
    public Control RedockHandle( DocumentLocation location, Func<Visual?> window, Func<Task> redock )
    {
        // Without a background only the letters of the name would take the pointer.
        Border handle = new()
        {
            Background = Brushes.Transparent,
            Cursor = new( StandardCursorType.SizeAll ),
            Child = Row( Glyph( "document" ), Text( location.Path, StudioClasses.Strong ) )
        };
        Describe( handle, location.Path, DocumentSurfacesText.DragToRedock );
        AttachDrag( handle, Tab, RedockAsync, window: window );
        return handle;

        TabItem? Tab() => DocumentTabs.Items.OfType<TabItem>().FirstOrDefault( tab => location.Equals( tab.Tag ) );

        async Task RedockAsync( Point point )
        {
            if ( Tab() is { } tab )
            {
                await ReorderDocumentTabAsync( location, DocumentTabDropIndex( tab, point ) );
            }

            await redock();
        }
    }

    private void AttachDrag( Control handle, Func<TabItem?> tab, Func<Point, Task> drop, Action? click = null, Func<Visual?>? window = null )
    {
        new HeaderDrag( DocumentTabs )
        {
            CanStart = () => CanChangeTabs,
            Cover = window,
            Clicked = click,
            Moved = point =>
            {
                tab()?.Classes.Set( StudioClasses.TabDragging, true );
                MarkDrop( InStrip( point ) );
            },
            Ended = () =>
            {
                tab()?.Classes.Set( StudioClasses.TabDragging, false );
                MarkDrop( null );
            },
            Dropped = point =>
            {
                if ( InStrip( point ) is { } place )
                {
                    Events.Start( () => drop( place ) );
                }
            }
        }.Attach( handle );
    }

    private Point? InStrip( Point? point ) => point is { } place && new Rect( DocumentTabs.Bounds.Size ).Contains( place ) ? place : null;

    /// <summary>Shows between which tabs a dropped tab will stand, or takes the mark away.</summary>
    private void MarkDrop( Point? point )
    {
        AdornerLayer.SetAdorner( DocumentTabs, point is null ? null : _dropMark );
        if ( point is not { } place || DocumentTabs.Items.OfType<TabItem>().ToArray() is not { Length: > 0 } tabs )
            return;
        var before = TabsBefore( tabs, place );
        var edge = before < tabs.Length ? tabs[ before ].TranslatePoint( default, DocumentTabs ) : tabs[ ^ 1 ].TranslatePoint( new( tabs[ ^ 1 ].Bounds.Width, 0 ), DocumentTabs );
        _dropMark.Margin = new( edge?.X ?? 0, 0, 0, 0 );
    }

    /// <summary>The number of tabs whose center lies left of the pointer.</summary>
    private int TabsBefore( IEnumerable<TabItem> tabs, Point point ) =>
        tabs.TakeWhile( item => item.TranslatePoint( new( item.Bounds.Width / 2, 0 ), DocumentTabs ) is not { } center || point.X > center.X ).Count();

    /// <summary>The drop lands before the first tab whose center lies right of the pointer, not counting the dragged tab.</summary>
    private int DocumentTabDropIndex( TabItem tab, Point point )
    {
        var tabs = DocumentTabs.Items.OfType<TabItem>().ToArray();
        var insertion = TabsBefore( tabs, point );
        if ( insertion > Array.IndexOf( tabs, tab ) )
        {
            insertion --;
        }

        return Math.Clamp( insertion, 0, tabs.Length - 1 );
    }

    private void UpdateDocumentTabState( TabItem tab, SourceBuffer? buffer, bool readOnly )
    {
        var location = ( DocumentLocation ) tab.Tag!;
        var draft = buffer?.Modified == true;
        var invalid = draft && buffer?.Error is not null;
        SetDocumentTabState( tab, Path.GetFileName( location.Path ), readOnly, draft, invalid );
        var pinned = State.IsPinned( location.Side, location.Path );
        tab.Classes.Set( StudioClasses.Pinned, pinned );
        // The tab's menu names the action that is possible now.
        tab.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault( item => Equals( item.Tag, PinMenuItem ) )?.Header = pinned ? DocumentSurfacesText.UnpinTab : DocumentSurfacesText.PinTab;
        if ( pinned )
        {
            AutomationProperties.SetHelpText( tab, DocumentSurfacesText.PinnedTabHelpPrefix + AutomationProperties.GetHelpText( tab ) );
        }
    }

    public static void SetDocumentTabState( TabItem tab, string title, bool readOnly, bool draft, bool invalid )
    {
        tab.Classes.Set( StudioClasses.Draft, draft );
        tab.Classes.Set( StudioClasses.ReadOnly, readOnly );
        if ( tab.Header is TextBlock label )
        {
            label.Text = title + ( draft ? " ●" : "" );
        }

        var state = readOnly ? DocumentSurfacesText.ReadOnlyTabHelp : invalid ? DocumentSurfacesText.InvalidDraftTabHelp : draft ? DocumentSurfacesText.UnappliedDraftTabHelp : DocumentSurfacesText.WritableTabHelp;
        AutomationProperties.SetHelpText( tab, ( tab.IsSelected ? DocumentSurfacesText.ActiveDocumentHelpPrefix : "" ) + state );
    }

    public void UpdateDocumentTabStates()
    {
        host.UpdateBookTabStates();
        if ( host.BooksOnly )
            return;

        var buffers = Session.Buffers.ToDictionary( buffer => ( buffer.Side, buffer.Path ) );
        var editable = Session.Project.After?.AllDocuments.Select( document => document.Path ).ToHashSet( StringComparer.Ordinal ) ?? [];
        foreach ( var tab in DocumentTabs.Items.OfType<TabItem>() )
        {
            if ( tab.Tag is not DocumentLocation location )
                continue;
            var buffer = buffers.GetValueOrDefault( ( location.Side, location.Path ) );
            UpdateDocumentTabState( tab, buffer, buffer?.ReadOnly ?? ( location.Side == BookSide.Original || !editable.Contains( location.Path ) ) );
        }
    }

    private TabItem DocumentTab( DocumentLocation location )
    {
        var header = ChromeText( Path.GetFileName( location.Path ), StudioClasses.DocumentTabTitle );
        var tab = new TabItem
        {
            Classes = { StudioClasses.DocumentTab },
            Header = header,
            Tag = location
        };
        var label = ControlsText.Format( DocumentSurfacesText.BookTabIdentity, location.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision, location.Path );
        Describe( tab, label );
        AttachDocumentTab( tab, location );
        return tab;
    }
}
