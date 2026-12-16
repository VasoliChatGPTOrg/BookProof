using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Core;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Shell;

/// <summary>Code and Design share the active session's history, including when a context menu outlives its draft.</summary>
public sealed class HistoryControls( Func<EditingSession> current, EventWork events, Action<BookSide, string, EditorView> activate,
    Func<string, Task> execute, Action<string> status )
{
    public void Attach( Control control, SourceBuffer buffer, EditorView renderer )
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
            activate( buffer.Side, buffer.Path, renderer );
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
