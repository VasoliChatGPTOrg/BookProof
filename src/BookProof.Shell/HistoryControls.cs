using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Shell;

/// <summary>Code and Design share the active session's history, including when a context menu outlives its draft.</summary>
public sealed class HistoryControls( Func<EditingSession> current, EventWork events, Action<BookSide, string, EditorView> activate,
    Func<string, Task> execute, Action<string> status )
{
    /// <param name="control">The editor whose keys step the history.</param>
    /// <param name="buffer">The draft that the editor shows.</param>
    /// <param name="renderer">Which view of the pane the editor is. None for a view beside the pane, which stays as it is (#623).</param>
    public void Attach( Control control, SourceBuffer buffer, EditorView? renderer )
    {
        control.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) => events.Start( async () =>
        {
            if ( !ShortcutConvention.Current.IsHistoryKey( e.KeyModifiers, e.Key, out var redo ) )
                return;
            e.Handled = true;
            if ( !current().Buffers.Contains( buffer ) )
                return;
            if ( buffer.ReadOnly )
            {
                status( ShellText.TheOriginalIsReadOnlyItHasNoEditable );
                return;
            }
            if ( renderer is { } shown )
            {
                activate( buffer.Side, buffer.Path, shown );
            }

            await execute( redo ? "redo" : "undo" );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    public static HistoryStep MenuStep( EditingSession session, SourceBuffer buffer, bool redo ) =>
        !buffer.ReadOnly && session.Buffers.Contains( buffer ) ? session.DescribeHistory( buffer, redo ) : new( HistoryScope.None );

    public void AddMenu( ContextMenu menu, SourceBuffer buffer, EditorView renderer )
    {
        foreach ( var id in new[] { "undo", "redo" } )
        {
            var redo = id == "redo";
            var draft = redo ? ShellText.RedoDocumentDraftEdit : ShellText.UndoDocumentDraftEdit;
            var item = new MenuItem
            {
                Header = draft
            };
            menu.Opening += ( _, _ ) =>
            {
                var step = MenuStep( current(), buffer, redo );
                item.IsEnabled = step.CanStep;
                item.Header = step.Scope == HistoryScope.Revision
                    ? redo ? ShellText.RedoRevisionTransaction : ShellText.UndoRevisionTransaction
                    : draft;
            };
            item.Click += ( _, _ ) => events.Start( async () =>
            {
                if ( !MenuStep( current(), buffer, redo ).CanStep )
                    return;
                activate( buffer.Side, buffer.Path, renderer );
                await execute( id );
            } );
            menu.Items.Add( item );
        }
        menu.Items.Add( new Separator() );
    }

    public void AttachDesignMenu( TextBox edit, SourceBuffer buffer, Func<string, string> text, Func<ContextMenu, Action, Action> contribute )
    {
        var menu = new ContextMenu();
        AddMenu( menu, buffer, EditorView.Design );
        var cut = new MenuItem
        {
            Header = text( "Cut" )
        };
        var copy = new MenuItem
        {
            Header = text( "Copy" )
        };
        var paste = new MenuItem
        {
            Header = ControlsText.PasteWithOptions
        };
        var all = new MenuItem
        {
            Header = text( "SelectAll" )
        };
        cut.Click += ( _, _ ) => edit.Cut();
        copy.Click += ( _, _ ) => edit.Copy();
        paste.Click += ( _, _ ) => events.Start( () => execute( "paste" ) );
        all.Click += ( _, _ ) => edit.SelectAll();
        foreach ( var item in new[] { cut, copy, paste, all } )
        {
            menu.Items.Add( item );
        }

        var showCommands = contribute( menu, () => activate( buffer.Side, buffer.Path, EditorView.Design ) );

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

    /// <summary>Draft history belongs to the active document. Committed history rebuilds the entire workspace.</summary>
    public async Task StepAsync( SourceBuffer? buffer,
        bool redo,
        Func<string, bool> refused,
        Func<bool> prepare,
        Action<SourceBuffer> captureCode,
        Func<bool, Task> refreshDesign,
        Action refreshCommands,
        Func<Task> refreshStructure )
    {
        if ( refused( redo ? "redo" : "undo" ) )
            return;
        var session = current();
        if ( buffer is null || session.DescribeHistory( buffer, redo ).Scope != HistoryScope.Draft )
        {
            await session.StepHistoryAsync( buffer, redo );
            if ( ReferenceEquals( session, current() ) )
            {
                await refreshStructure();
            }
            return;
        }

        var designFocused = prepare();
        await session.StepHistoryAsync( buffer, redo );
        if ( !StillOpen() )
            return;
        var state = session.Workspace;
        if ( !designFocused && state.ViewFor( buffer.Side, buffer.Path ).ActiveSubview == EditorView.Code )
        {
            captureCode( buffer );
        }

        if ( state.Editor == EditorView.Design || designFocused )
        {
            await refreshDesign( designFocused );
        }
        else
        {
            refreshCommands();
        }
        if ( StillOpen() )
        {
            status( ControlsText.Format( ShellText.DraftEditSharedCodeDesignHistoryCommittedBookUnchanged, redo ? ShellText.Redid : ShellText.Undid, buffer.Path ) );
        }
        return;

        bool StillOpen() => ReferenceEquals( current(), session ) && session.Buffers.Contains( buffer );
    }

    public void Update( SourceBuffer? buffer, IReadOnlyDictionary<string, List<Control>> commands, Func<string, string?> unavailable )
    {
        const int bytesPerMebibyte = 1 << 20;
        foreach ( var control in commands.GetValueOrDefault( "history" ) ?? [] )
        {
            control.IsEnabled = unavailable( "history" ) is null;
        }
        var session = current();
        foreach ( var ( id, draft, draftHelp, committedHelp ) in new[]
        {
            ( "undo", session.DescribeHistory( buffer, false ).Scope == HistoryScope.Draft, ShellText.UndoDraftHistoryHelp, ShellText.UndoCommittedHistoryHelp ),
            ( "redo", session.DescribeHistory( buffer, true ).Scope == HistoryScope.Draft, ShellText.RedoDraftHistoryHelp, ShellText.RedoCommittedHistoryHelp )
        } )
        {
            var reason = unavailable( id );
            var help = reason ?? ( draft ? draftHelp : committedHelp );
            if ( !draft )
            {
                help += ControlsText.Format( ShellText.CommittedHistoryRetentionHelp, session.HistoryCount, session.HistoryBytes / bytesPerMebibyte, session.TrimmedHistoryCount );
            }

            foreach ( var control in commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                Explain( control, help );
            }
        }
    }
}
