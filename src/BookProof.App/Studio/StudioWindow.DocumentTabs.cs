using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private bool _closingDocument;
    internal Func<DocumentLocation, Task<string>>? CloseDocumentChoiceOverride;
    internal Task DocumentTabActionTask
    {
        get; private set;
    } = Task.CompletedTask;

    private void AttachDocumentTabActions( )
    {
        AddHandler( KeyDownEvent,
async ( _, e )=>
        {
            var command = e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta );
            if ( command && e.KeyModifiers.HasFlag( KeyModifiers.Shift ) && ! e.KeyModifiers.HasFlag( KeyModifiers.Alt ) && e.Key is Key.PageUp or Key.PageDown )
            {
                e.Handled = true;
                DocumentTabActionTask = ExecuteAsync( e.Key == Key.PageUp ? "move-tab-left":"move-tab-right" );
                await DocumentTabActionTask;
                return;
            }
            if ( e.Key != Key.W || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || e.KeyModifiers.HasFlag( KeyModifiers.Shift ) || ! command )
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
            Header = "Close document",
            InputGesture = new KeyGesture( Key.W, KeyModifiers.Control )
        };
        close.Click += async ( _, e )=>
        {
            e.Handled = true;
            DocumentTabActionTask = CloseDocumentTabAsync( location );
            await DocumentTabActionTask;
        };
        tab.ContextMenu = new ContextMenu
        {
            Items =
            {
                close
            }
        };
        tab.ContextMenu.Opening += ( _, _ )=>close.IsEnabled = ! FileWriteInProgress && ! _closingDocument;
        AttachDocumentTabOrdering( tab, location );
        tab.TemplateApplied += ( _, e )=>
        {
            if ( e.NameScope.Find( "CloseDocumentButton" ) is not Button button )
                return;
            button.Content = Glyph( "close" );
            AutomationProperties.SetName( button, $"Close {location.Side} document {location.Path}" );
            ToolTip.SetTip( button, "Close " + location.Path );
            button.Click += async ( _, args )=>
            {
                args.Handled = true;
                DocumentTabActionTask = CloseDocumentTabAsync( location );
                await DocumentTabActionTask;
            };
        };
    }
    internal async Task CloseDocumentTabAsync( DocumentLocation location )
    {
        if ( _closingDocument || FileWriteInProgress )
        {
            GlobalStatus.Text = "Wait for the current document or file operation.";
            return;
        }
        var session = Session;
        var book = session.BookFor( location.Side );
        if ( book == null || ! State.OpenDocumentPathsFor( location.Side, book ).Contains( location.Path ) )
            return;
        _closingDocument = true;
        try
        {
            CaptureWorkspaceReading( );
            CancelSynchronization( );
            CancelSourceNavigation( );
            ActiveSourceCompletion?.Close( );
            var buffer = session.Buffers.FirstOrDefault( item=>item.Side == location.Side && item.Path == location.Path );
            var revision = buffer?.Revision;
            var draft = buffer?.Draft;
            if ( buffer?.Modified == true )
            {
                var choice = CloseDocumentChoiceOverride != null ? await CloseDocumentChoiceOverride( location ):await ShowCloseDocumentDialogAsync( location );
                if ( _closed || ! ReferenceEquals( session, Session ) || ! ReferenceEquals( book, Session.BookFor( location.Side ) ) || buffer.Revision != revision || buffer.Draft != draft || FileWriteInProgress )
                {
                    GlobalStatus.Text = "The document changed while the close prompt was open. Close canceled.";
                    return;
                }
                if ( choice == "save" )
                {
                    await SaveLiveAsync( );
                    if ( _closed || ! ReferenceEquals( session, Session ) || session.Dirty || session.HasDrafts )
                    {
                        GlobalStatus.Text = "The project was not fully saved. The document remains open.";
                        return;
                    }
                }
                else if ( choice == "discard" )
                {
                    buffer.Discard( );
                }
                else
                {
                    GlobalStatus.Text = "Close document canceled.";
                    return;
                }
            }
            var paths = State.OpenDocumentPathsFor( location.Side, book ).ToList( );
            var index = paths.IndexOf( location.Path );
            if ( index < 0 )
                return;
            paths.RemoveAt( index );
            State.OpenDocuments[ location.Side ] = paths;
            if ( State.ActiveResources.GetValueOrDefault( location.Side ) == location.Path )
            {
                State.ActiveResources.Remove( location.Side );
            }

            foreach ( var readings in new[ ]
            {
                State.ReadingResources,
                State.CodeReadingResources,
                State.DesignReadingResources
            } )
            {
                if ( readings.GetValueOrDefault( location.Side ) == location.Path )
                {
                    readings.Remove( location.Side );
                }
            }

            if ( State.ActiveSide == location.Side && State.ActivePath == location.Path )
            {
                State.ActivePath = paths.Count == 0 ? null:paths[ Math.Min( index, paths.Count - 1 ) ];
            }

            if ( State.ActiveSide == location.Side && State.ActivePath is { } next )
            {
                State.ActiveResources[ location.Side ] = next;
            }

            _focusRestoredDocument = true;
            await RefreshLiveAsync( false );
            GlobalStatus.Text = "Closed " + location.Path + " · EPUB resource retained";
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = "Close document failed: " + ex.Message;
        }
        finally
        {
            _closingDocument = false;
        }
    }
    private Task<string> ShowCloseDocumentDialogAsync( DocumentLocation location )
    {
        var dialog = new Window
        {
            Name = "StudioCloseDocumentDialog",
            Title = "Close document",
            Width = 570,
            Height = 235,
            MinWidth = 470,
            MinHeight = 220,
            CanResize = true,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Classes =
            {
                "studio"
            }
        };
        var panel = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Margin = new Thickness( 18 ),
            RowSpacing = 16
        };
        panel.Children.Add( new TextBlock
        {
            Text = $"{location.Side} · {location.Path}\n\nThis document has an unapplied draft. Save project includes all open drafts. Discard affects this draft only. Closing never removes the resource from the EPUB.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        } );
        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 8
        };
        foreach ( var ( label, value ) in new[ ]
        {
            ( "Save project, then close", "save" ),
            ( "Discard this draft", "discard" ),
            ( "Cancel", "cancel" )
        } )
        {
            var button = new Button
            {
                Content = label
            };
            AutomationProperties.SetName( button, label );
            button.Click += ( _, _ )=>dialog.Close( value );
            buttons.Children.Add( button );
        }
        Grid.SetRow( buttons, 1 );
        panel.Children.Add( buttons );
        dialog.Content = panel;
        return dialog.ShowDialog<string>( this );
    }

    internal Task MoveDocumentTabAsync( DocumentLocation location, int direction )
    {
        if ( Session.BookFor( location.Side ) is not { } book )
            return Task.CompletedTask;
        var paths = State.OpenDocumentPathsFor( location.Side, book );
        return ReorderDocumentTabAsync( location, paths.ToList( ).IndexOf( location.Path ) + direction );
    }
    internal Task ReorderDocumentTabAsync( DocumentLocation location, int index )
    {
        if ( FileWriteInProgress || _closingDocument || Session.BookFor( location.Side ) is not { } book )
            return Task.CompletedTask;
        var paths = State.OpenDocumentPathsFor( location.Side, book ).ToList( );
        var old = paths.IndexOf( location.Path );
        if ( old < 0 || index < 0 || index >= paths.Count || old == index )
            return Task.CompletedTask;
        CaptureWorkspaceReading( );
        CancelSynchronization( );
        paths.RemoveAt( old );
        paths.Insert( index, location.Path );
        State.OpenDocuments[ location.Side ] = paths;
        UpdateActiveDocumentTabs( );
        GlobalStatus.Text = $"Moved {location.Path} to tab {index + 1} · drafts retained";
        return Task.CompletedTask;
    }
    internal async Task OpenDocumentTabAsync( DocumentLocation location )
    {
        if ( FileWriteInProgress || _closingDocument || Session.BookFor( location.Side ) is not { } book || ! WorkspaceState.IsTextResource( book, location.Path ) )
            return;
        CaptureWorkspaceReading( );
        CancelSynchronization( );
        ActivateBookSource( location.Side, location.Path );
        State.OpenDocumentPathsFor( location.Side, book );
        _focusRestoredDocument = true;
        await RefreshLiveAsync( false );
    }
    private void AttachDocumentTabOrdering( TabItem tab, DocumentLocation location )
    {
        var left = new MenuItem
        {
            Header = "Move tab left",
            InputGesture = new KeyGesture( Key.PageUp, KeyModifiers.Control | KeyModifiers.Shift )
        };
        var right = new MenuItem
        {
            Header = "Move tab right",
            InputGesture = new KeyGesture( Key.PageDown, KeyModifiers.Control | KeyModifiers.Shift )
        };
        left.Click += async ( _, _ )=>
        {
            DocumentTabActionTask = MoveDocumentTabAsync( location, - 1 );
            await DocumentTabActionTask;
        };
        right.Click += async ( _, _ )=>
        {
            DocumentTabActionTask = MoveDocumentTabAsync( location, 1 );
            await DocumentTabActionTask;
        };
        tab.ContextMenu !.Items.Add( new Separator( ) );
        tab.ContextMenu.Items.Add( left );
        tab.ContextMenu.Items.Add( right );
        tab.ContextMenu.Opening += ( _, _ )=>
        {
            var paths = Session.BookFor( location.Side ) is { } book ? State.OpenDocumentPathsFor( location.Side, book ):[ ];
            var index = paths.ToList( ).IndexOf( location.Path );
            left.IsEnabled = ! FileWriteInProgress && ! _closingDocument && index > 0;
            right.IsEnabled = ! FileWriteInProgress && ! _closingDocument && index >= 0 && index < paths.Count - 1;
        };
        if ( tab.Header is not Control handle )
            return;
        Point? start = null;
        var dragging = false;
        handle.PointerPressed += ( _, e )=>
        {
            if ( FileWriteInProgress || _closingDocument || ! e.GetCurrentPoint( handle ).Properties.IsLeftButtonPressed )
                return;
            start = e.GetPosition( DocumentTabs );
            dragging = false;
            e.Pointer.Capture( handle );
            e.Handled = true;
        };
        handle.PointerMoved += ( _, e )=>
        {
            if ( start is not { } origin )
                return;
            var point = e.GetPosition( DocumentTabs );
            dragging |= Math.Abs( point.X - origin.X ) + Math.Abs( point.Y - origin.Y ) > 8;
            tab.Classes.Set( "studio-tab-dragging", dragging );
        };
        handle.PointerReleased += async ( _, e )=>
        {
            if ( start == null )
                return;
            var moved = dragging;
            var point = e.GetPosition( DocumentTabs );
            start = null;
            dragging = false;
            tab.Classes.Remove( "studio-tab-dragging" );
            e.Pointer.Capture( null );
            e.Handled = true;
            if ( ! moved )
            {
                DocumentTabActionTask = OpenDocumentTabAsync( location );
                await DocumentTabActionTask;
                return;
            }
            if ( ! new Rect( DocumentTabs.Bounds.Size ).Contains( point ) )
                return;
            var tabs = DocumentTabs.Items.OfType<TabItem>( ).ToArray( );
            var old = Array.IndexOf( tabs, tab );
            var insertion = tabs.TakeWhile( item=>item.TranslatePoint( new( item.Bounds.Width / 2, 0 ), DocumentTabs ) is not { } center || point.X > center.X ).Count( );
            if ( insertion > old )
            {
                insertion --;
            }

            DocumentTabActionTask = ReorderDocumentTabAsync( location, Math.Clamp( insertion, 0, tabs.Length - 1 ) );
            await DocumentTabActionTask;
        };
        handle.PointerCaptureLost += ( _, _ )=>
        {
            start = null;
            dragging = false;
            tab.Classes.Remove( "studio-tab-dragging" );
        };
    }
}
