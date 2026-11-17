using Avalonia.Controls;
using Avalonia.Input;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private SourceBuffer? ActiveDraftBuffer=>_pdfFocused || State.ActivePath == null ? null:Session.Buffers.FirstOrDefault( buffer=>buffer.Side == State.ActiveSide && buffer.Path == State.ActivePath && ! buffer.ReadOnly );
    private void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer )
    {
        control.AddHandler( KeyDownEvent,
async ( _, e )=>
        {
            if ( ! ( e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta ) ) || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || e.Key is not ( Key.Z or Key.Y ) )
                return;
            e.Handled = true;
            if ( buffer.ReadOnly )
            {
                GlobalStatus.Text = "The original is read only; it has no editable draft history.";
                return;
            }
            ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
            await ExecuteAsync( e.Key == Key.Y || e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? "redo":"undo" );
        },
Avalonia.Interactivity.RoutingStrategies.Tunnel,
true );
    }
    private void AddDraftHistoryMenu( ContextMenu menu, SourceBuffer buffer, EditorView renderer )
    {
        foreach ( var id in new[ ]
        {
            "undo",
            "redo"
        } )
        {
            var item = new MenuItem
            {
                Header = id == "undo" ? "Undo document draft edit":"Redo document draft edit"
            };
            bool Available( )=>Session.Buffers.Contains( buffer ) && ( id == "undo" ? buffer.CanUndo:buffer.CanRedo );
            menu.Opening += ( _, _ )=>item.IsEnabled = Available( );
            item.Click += async ( _, _ )=>
            {
                if ( ! Available( ) )
                    return;
                ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
                await ExecuteAsync( id );
            };
            menu.Items.Add( item );
        }
        menu.Items.Add( new Separator( ) );
    }
    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer )
    {
        var menu = new ContextMenu( );
        AddDraftHistoryMenu( menu, buffer, EditorView.Design );
        var cut = new MenuItem
        {
            Header = "Cut"
        };
        var copy = new MenuItem
        {
            Header = "Copy"
        };
        var paste = new MenuItem
        {
            Header = "Paste text"
        };
        var all = new MenuItem
        {
            Header = "Select all"
        };
        cut.Click += ( _, _ )=>edit.Cut( );
        copy.Click += ( _, _ )=>edit.Copy( );
        paste.Click += ( _, _ )=>edit.Paste( );
        all.Click += ( _, _ )=>edit.SelectAll( );
        menu.Opening += ( _, _ )=>
        {
            cut.IsEnabled = ! edit.IsReadOnly && edit.SelectionStart != edit.SelectionEnd;
            copy.IsEnabled = edit.SelectionStart != edit.SelectionEnd;
            paste.IsEnabled = ! edit.IsReadOnly;
        };
        foreach ( var item in new[ ]
        {
            cut,
            copy,
            paste,
            all
        } )
        {
            menu.Items.Add( item );
        }

        edit.ContextMenu = menu;
    }
    private async Task UndoOrRedoAsync( bool redo )
    {
        if ( CommandUnavailable( redo ? "redo":"undo" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var buffer = ActiveDraftBuffer;
        if ( buffer != null && ( redo ? buffer.CanRedo:buffer.CanUndo ) )
        {
            ActiveSourceCompletion?.Close( );
            CaptureWorkspaceReading( );
            var designFocused = _activeText?.IsKeyboardFocusWithin == true;
            if ( redo )
            {
                Session.RedoDraft( buffer );
            }
            else
            {
                Session.UndoDraft( buffer );
            }

            if ( ! designFocused && State.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code && CodeEditors.TryGetValue( buffer.Side + ":" + buffer.Path, out var code ) )
            {
                CaptureCodeSelection( buffer, code, State.ViewFor( buffer.Side, buffer.Path ) );
            }

            if ( State.Editor == EditorView.Design || designFocused )
            {
                _focusRestoredDocument = designFocused;
                await RefreshLiveAsync( false );
            }
            else
            {
                UpdateDocumentStatus( );
                UpdateFileCommands( );
            }
            GlobalStatus.Text = $"{( redo ? "Redid":"Undid" )} {buffer.Path} draft edit · shared Code/Design history · committed book unchanged";
            return;
        }
        if ( redo )
        {
            await Session.RedoAsync( );
        }
        else
        {
            await Session.UndoAsync( );
        }

        await RefreshLiveAsync( );
    }
    private void UpdateHistoryCommands( )
    {
        if ( Mockup || Session == null )
            return;
        foreach ( var id in new[ ]
        {
            "undo",
            "redo"
        } )
        {
            var reason = CommandUnavailable( id );
            var draft = ActiveDraftBuffer is { } buffer && ( id == "undo" ? buffer.CanUndo:buffer.CanRedo );
            var help = reason ?? ( draft ? $"{id} the active resource draft edit · one history shared by Code and Design.":$"{id} the latest committed book transaction." );
            if ( ! draft )
            {
                help += $" Retained committed history: {Session.HistoryCount} snapshots, {Session.HistoryBytes / 1024 / 1024} MiB; {Session.TrimmedHistoryCount} older snapshots trimmed. At least one snapshot is retained, including an oversize snapshot.";
            }

            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [ ] )
            {
                control.IsEnabled = reason == null;
                Explain( control, help );
            }
        }
    }
}
