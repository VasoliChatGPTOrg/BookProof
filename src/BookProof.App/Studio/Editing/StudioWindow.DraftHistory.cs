using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SourceBuffer? ActiveDraftBuffer => !PdfFocused && ActiveBuffer is { ReadOnly: false } buffer ? buffer : null;

    private void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer )
    {
        control.AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( !ShortcutConvention.Current.IsHistoryKey( e.KeyModifiers, e.Key, out var redo ) )
                return;
            e.Handled = true;
            if ( buffer.ReadOnly )
            {
                GlobalStatus.Text = UiText.TheOriginalIsReadOnlyItHasNoEditable;
                return;
            }
            ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
            await ExecuteAsync( redo ? "redo" : "undo" ).ConfigureAwait(false);
        } ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    private void AddDocumentHistoryMenu( ContextMenu menu, SourceBuffer buffer, EditorView renderer )
    {
        foreach ( var id in new[] { "undo", "redo" } )
        {
            var item = new MenuItem
            {
                Header = id == "undo" ? UiText.UndoDocumentDraftEdit : UiText.RedoDocumentDraftEdit
            };
            menu.Opening += ( _, _ ) =>
            {
                item.IsEnabled = Available();
                var committed = item.IsEnabled && Session.DescribeHistory( buffer, id == "redo" ).Scope == HistoryScope.Revision;
                item.Header = committed
                    ? id == "undo" ? UiText.UndoRevisionTransaction : UiText.RedoRevisionTransaction
                    : id == "undo" ? UiText.UndoDocumentDraftEdit : UiText.RedoDocumentDraftEdit;
            };
            item.Click += ( _, _ ) => Events.Start( async () =>
            {
                if ( !Available() )
                    return;
                ActivateRenderedSubview( buffer.Side, buffer.Path, renderer );
                await ExecuteAsync( id ).ConfigureAwait(false);
            } );
            menu.Items.Add( item );
            continue;
            bool Available() => !buffer.ReadOnly && Session.Buffers.Contains( buffer ) && Session.DescribeHistory( buffer, id == "redo" ).CanStep;
        }
        menu.Items.Add( new Separator() );
    }

    private void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer )
    {
        var menu = new ContextMenu();
        AddDocumentHistoryMenu( menu, buffer, EditorView.Design );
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
            Header = UiText.PasteWithOptions
        };
        var all = new MenuItem
        {
            Header = UiText.SelectAll
        };
        cut.Click += ( _, _ ) => edit.Cut();
        copy.Click += ( _, _ ) => edit.Copy();
        paste.Click += ( _, _ ) => StartCommand( "paste" );
        all.Click += ( _, _ ) => edit.SelectAll();
        foreach ( var item in new[] { cut, copy, paste, all } )
        {
            menu.Items.Add( item );
        }

        var showCommands = AddDesignContextCommands( menu, () => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design ) );

        // The menu carries the action that shows its state, so the state can also be shown without a pointer.
        menu.Tag = ( Action ) ShowState;
        menu.Opening += ( _, _ ) => ShowState();

        edit.ContextMenu = menu;
        return;

        void ShowState()
        {
            cut.IsEnabled = !edit.IsReadOnly && edit.SelectionStart != edit.SelectionEnd;
            copy.IsEnabled = edit.SelectionStart != edit.SelectionEnd;
            paste.IsEnabled = !edit.IsReadOnly;
            showCommands();
        }
    }

    private async Task UndoOrRedoAsync( bool redo )
    {
        if ( CommandRefused( redo ? "redo" : "undo" ) )
            return;
        var buffer = ActiveDraftBuffer;
        if ( buffer is not null && Session.DescribeHistory( buffer, redo ).Scope == HistoryScope.Draft )
        {
            ActiveSourceCompletion?.Close();
            CaptureWorkspaceReading();
            var designFocused = _activeText?.IsKeyboardFocusWithin == true;
            await Session.StepHistoryAsync( buffer, redo ).ConfigureAwait(false);

            if ( !designFocused && State.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code && Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) )
            {
                CaptureCodeSelection( buffer, code, State.ViewFor( buffer.Side, buffer.Path ) );
            }

            if ( State.Editor == EditorView.Design || designFocused )
            {
                _focusRestoredDocument = designFocused;
                await RefreshLiveAsync( false ).ConfigureAwait(false);
            }
            else
            {
                UpdateDocumentStatus();
                UpdateFileCommands();
            }
            GlobalStatus.Text = UiText.Format( UiText.DraftEditSharedCodeDesignHistoryCommittedBookUnchanged, redo ? UiText.Redid : UiText.Undid, buffer.Path );
            return;
        }
        await Session.StepHistoryAsync( buffer, redo ).ConfigureAwait(false);

        await RefreshLiveAsync().ConfigureAwait(false);
    }

    private void UpdateHistoryCommands()
    {
        const int bytesPerMebibyte = 1 << 20;
        foreach ( var control in Commands.GetValueOrDefault( "history" ) ?? [] )
        {
            control.IsEnabled = CommandUnavailable( "history" ) is null;
        }
        UpdateHistoryPanel();
        var buffer = ActiveDraftBuffer;
        foreach ( var ( id, draft, draftHelp, committedHelp ) in new[]
        {
            ( "undo", Session.DescribeHistory( buffer, false ).Scope == HistoryScope.Draft, UiText.UndoDraftHistoryHelp, UiText.UndoCommittedHistoryHelp ),
            ( "redo", Session.DescribeHistory( buffer, true ).Scope == HistoryScope.Draft, UiText.RedoDraftHistoryHelp, UiText.RedoCommittedHistoryHelp )
        } )
        {
            var reason = CommandUnavailable( id );
            var help = reason ?? ( draft ? draftHelp : committedHelp );
            if ( !draft )
            {
                help += UiText.Format( UiText.CommittedHistoryRetentionHelp, Session.HistoryCount, Session.HistoryBytes / bytesPerMebibyte, Session.TrimmedHistoryCount );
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
        var step = Session.DescribeHistory( ActiveDraftBuffer, redo );
        if ( step.CanStep )
            return null;
        if ( step.Scope == HistoryScope.PendingDrafts )
            return DraftPolicy.HistoryBlocked( Session.Buffers );

        return redo ? UiText.NoActiveDraftEditToRedoApplyDiscardDrafts : UiText.NoActiveDraftEditToUndoApplyDiscardDrafts;
    }
}
