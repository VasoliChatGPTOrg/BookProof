using Avalonia.Input;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private SourceBuffer? ActiveDraftBuffer => !_pdfFocused && ActiveBuffer is { ReadOnly: false } buffer ? buffer : null;

    private void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer )
    {
        control.AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( !( e.KeyModifiers.HasFlag( KeyModifiers.Control ) || e.KeyModifiers.HasFlag( KeyModifiers.Meta ) ) || e.KeyModifiers.HasFlag( KeyModifiers.Alt ) || e.Key is not ( Key.Z or Key.Y ) )
                return;
            e.Handled = true;
            if ( buffer.ReadOnly )
            {
                GlobalStatus.Text = UiText.TheOriginalIsReadOnlyItHasNoEditable;
                return;
            }
            ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
            await ExecuteAsync( e.Key == Key.Y || e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? "redo" : "undo" );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    private void AddDraftHistoryMenu( ContextMenu menu, SourceBuffer buffer, EditorView renderer )
    {
        foreach ( var id in new[] { "undo", "redo" } )
        {
            var item = new MenuItem
            {
                Header = id == "undo" ? UiText.UndoDocumentDraftEdit : UiText.RedoDocumentDraftEdit
            };
            bool Available() => Session.Buffers.Contains( buffer ) && ( id == "undo" ? buffer.CanUndo : buffer.CanRedo );
            menu.Opening += ( _, _ ) => item.IsEnabled = Available();
            item.Click += async ( _, _ ) =>
            {
                if ( !Available() )
                    return;
                ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
                await ExecuteAsync( id );
            };
            menu.Items.Add( item );
        }
        menu.Items.Add( new Separator() );
    }

    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer )
    {
        var menu = new ContextMenu();
        AddDraftHistoryMenu( menu, buffer, EditorView.Design );
        var cut = new MenuItem
        {
            Header = UiText.Cut
        };
        var copy = new MenuItem
        {
            Header = UiText.Copy
        };
        var paste = new MenuItem
        {
            Header = UiText.PasteText
        };
        var all = new MenuItem
        {
            Header = UiText.SelectAll
        };
        cut.Click += ( _, _ ) => edit.Cut();
        copy.Click += ( _, _ ) => edit.Copy();
        paste.Click += ( _, _ ) => edit.Paste();
        all.Click += ( _, _ ) => edit.SelectAll();
        menu.Opening += ( _, _ ) =>
        {
            cut.IsEnabled = !edit.IsReadOnly && edit.SelectionStart != edit.SelectionEnd;
            copy.IsEnabled = edit.SelectionStart != edit.SelectionEnd;
            paste.IsEnabled = !edit.IsReadOnly;
        };
        foreach ( var item in new[] { cut, copy, paste, all } )
        {
            menu.Items.Add( item );
        }

        edit.ContextMenu = menu;
    }

    private async Task UndoOrRedoAsync( bool redo )
    {
        if ( CommandUnavailable( redo ? "redo" : "undo" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var buffer = ActiveDraftBuffer;
        if ( buffer is not null && ( redo ? buffer.CanRedo : buffer.CanUndo ) )
        {
            ActiveSourceCompletion?.Close();
            CaptureWorkspaceReading();
            var designFocused = _activeText?.IsKeyboardFocusWithin == true;
            if ( redo )
            {
                Session.RedoDraft( buffer );
            }
            else
            {
                Session.UndoDraft( buffer );
            }

            if ( !designFocused && State.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code && Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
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
                UpdateDocumentStatus();
                UpdateFileCommands();
            }
            GlobalStatus.Text = UiText.Format( UiText.DraftEditSharedCodeDesignHistoryCommittedBookUnchanged, redo ? UiText.Redid : UiText.Undid, buffer.Path );
            return;
        }
        if ( redo )
        {
            await Session.RedoAsync();
        }
        else
        {
            await Session.UndoAsync();
        }

        await RefreshLiveAsync();
    }

    private void UpdateHistoryCommands()
    {
        if ( Mockup || Session is null )
            return;
        const int BytesPerMebibyte = 1 << 20;
        var buffer = ActiveDraftBuffer;
        foreach ( var ( id, draft, draftHelp, committedHelp ) in new[]
        {
            ( "undo", buffer?.CanUndo == true, UiText.UndoDraftHistoryHelp, UiText.UndoCommittedHistoryHelp ),
            ( "redo", buffer?.CanRedo == true, UiText.RedoDraftHistoryHelp, UiText.RedoCommittedHistoryHelp )
        } )
        {
            var reason = CommandUnavailable( id );
            var help = reason ?? ( draft ? draftHelp : committedHelp );
            if ( !draft )
            {
                help += UiText.Format( UiText.CommittedHistoryRetentionHelp, Session.HistoryCount, Session.HistoryBytes / BytesPerMebibyte, Session.TrimmedHistoryCount );
            }

            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                Explain( control, help );
            }
        }
    }

    private string? HistoryUnavailable( bool redo )
    {
        var buffer = _pdfFocused ? null : ActiveBuffer;
        if ( ( redo ? buffer?.CanRedo : buffer?.CanUndo ) == true || !Session.HasDrafts && ( redo ? Session.CanRedo : Session.CanUndo ) )
            return null;

        return redo ? UiText.NoActiveDraftEditToRedoApplyDiscardDrafts : UiText.NoActiveDraftEditToUndoApplyDiscardDrafts;
    }
}
