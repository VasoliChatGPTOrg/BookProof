using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Coordinates manual requests, typing delay, popup lifetime and insertion against the original source snapshot.</summary>
public sealed class SourceCompletionPresenter( ISourceCommandHost host, LatestOperation requests )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private SourceSelectionState Selections => host.Selections;

    public CompletionWindow? ActiveSourceCompletion { get; private set; }

    private sealed class SourceCompletionData( SourceCompletionEntry entry, Action<ISegment, SourceCompletionEntry> insert ) : ICompletionData
    {
        public IImage? Image => null;

        public string Text => entry.Text;

        public object Content => new TextBlock
        {
            Text = entry.Text
        };

        public object Description => entry.Description;

        public double Priority => 0;

        public void Complete( TextArea textArea, ISegment completionSegment, EventArgs args ) => insert( completionSegment, entry );
    }

    /// <summary>How long typing must pause before completion is offered, so a burst of keys starts one computation.</summary>
    private static readonly TimeSpan TypingCompletionDelay = TimeSpan.FromMilliseconds( 120 );

    /// <summary>The completion that typing last asked for; it ends when the popup is shown, nothing is offered or newer work replaced it.</summary>
    public Task TypingCompletionTask { get; private set; } = Task.CompletedTask;

    public Task CompleteSourceAsync() => requests.RunAsync( work => CompleteSourceAsync( work, false ) );

    /// <summary>
    /// Offers completion after a typed character that opens a tag, a closing tag or an attribute name or value. Typing
    /// in prose, comments or a read-only source, composed input and an open popup (which filters itself) start nothing.
    /// </summary>
    private void OfferCompletionWhileTyping( NativeEditor editor, SourceBuffer buffer, string? typed )
    {
        if ( host.SourceSession is not { } view || State.ManualCompletionOnly ||
            typed is not { Length: 1 } || ActiveSourceCompletion is not null || editor.IsReadOnly )
            return;
        var caret = editor.CaretOffset;
        var start = Math.Max( 0, caret - SourceCompletion.TypingLookback );
        var stylesheet = Session.BookFor( buffer.Side ) is { } book && SourceCompletionCatalog.IsStylesheet( book, buffer.Path );
        if ( !SourceCompletion.TypingOffersCompletion( editor.Document.GetText( start, caret - start ), stylesheet ) || host.CommandUnavailable( SourceCompletionCommands.Complete ) is not null )
            return;
        TypingCompletionTask = requests.RunAsync( async work =>
        {
            view.TrackTyping( work );
            await Task.Delay( TypingCompletionDelay, host.TypingClock, work.Token );
            if ( work.IsCurrent && editor.CaretOffset == caret && ActiveSourceCompletion is null && host.CommandUnavailable( SourceCompletionCommands.Complete ) is null )
            {
                await CompleteSourceAsync( work, true );
            }
        } );
    }

    /// <summary>Shows the completion popup at the caret. When typing asked for it, it stays silent unless there is something to offer.</summary>
    private async Task CompleteSourceAsync( LatestOperation.Ticket work, bool whileTyping )
    {
        if ( !whileTyping && host.CommandRefused( SourceCompletionCommands.Complete ) )
            return;
        ActiveSourceCompletion?.Close();
        var context = Selections.CaptureCode();
        var buffer = context.Buffer;
        var path = buffer.Path;
        var editor = context.Editor;
        var source = context.Text;
        var caret = context.Caret;
        var book = context.Book;
        var profile = host.ValidationProfileKey();
        var catalog = SourceCompletionCatalog.Capture( book, Session.Project.Profile, path );
        if ( !whileTyping )
        {
            host.ShowStatus( SourceEditingText.CollectingLocalXHTMLSuggestions );
        }

        var result = await Task.Run( () => SourceCompletion.Suggest( catalog, source, path, caret, work.Token ), work.Token );
        if ( !work.IsCurrent || !Selections.OwnsEditor( context ) || !context.DraftUnchanged || profile != host.ValidationProfileKey() || editor.CaretOffset != caret || host.CommandUnavailable( SourceCompletionCommands.Complete ) is not null )
            return;
        if ( result is null || result.Entries.Count == 0 )
        {
            if ( !whileTyping )
            {
                host.ShowStatus( SourceEditingText.NoLocalXHTMLCompletionsInThisSourceContext );
            }

            return;
        }
        var before = source[ .. result.Start ];
        var after = source[ result.End .. ];
        var window = new CompletionWindow( editor.TextArea )
        {
            StartOffset = result.Start,
            EndOffset = result.End
        };
        ActiveSourceCompletion = window;
        foreach ( var entry in result.Entries )
        {
            window.CompletionList.CompletionData.Add( new SourceCompletionData( entry, Insert ) );
        }

        window.Closed += ( _, _ ) =>
        {
            if ( ReferenceEquals( ActiveSourceCompletion, window ) )
            {
                ActiveSourceCompletion = null;
            }
        };
        editor.TextArea.Focus();
        window.Show();
        host.ShowStatus( ControlsText.Format( SourceEditingText.LocalSuggestionsEnterTabInsertsEscapeCancels, result.Context, result.Entries.Count, result.Total > result.Entries.Count ? ControlsText.Format( SourceEditingText.SourceCompletionTruncated, result.Total ) : "" ) );
        return;

        void Insert( ISegment segment, SourceCompletionEntry entry )
        {
            if ( !Selections.OwnsEditor( context ) || profile != host.ValidationProfileKey() || host.CommandUnavailable( SourceCompletionCommands.Complete ) is not null || segment.Offset < 0 || segment.EndOffset > buffer.Draft.Length || buffer.Draft[ .. segment.Offset ] != before || buffer.Draft[ segment.EndOffset .. ] != after )
            {
                host.ShowStatus( SourceEditingText.SourceContextChangedRequestCompletionAgain );
                return;
            }
            editor.Document.Replace( segment.Offset, segment.Length, entry.Text );
            editor.CaretOffset = segment.Offset + entry.Text.Length;
        }
    }

    public void AttachSourceCompletion( NativeEditor editor, SourceBuffer buffer )
    {
        editor.TextArea.TextEntered += ( _, e ) => OfferCompletionWhileTyping( editor, buffer, e.Text );
        editor.AddHandler( InputElement.KeyDownEvent,
            ( _, e ) => host.Events.Start( async () =>
        {
            if ( e.Key != Key.Space || !ShortcutConvention.Current.IsCommand( e.KeyModifiers ) )
                return;
            e.Handled = true;
            host.ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            await host.ExecuteAsync( SourceCompletionCommands.Complete );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }
}
