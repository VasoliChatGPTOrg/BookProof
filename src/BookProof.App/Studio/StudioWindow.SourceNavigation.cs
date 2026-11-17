using Avalonia.Input;
using Avalonia.Interactivity;
using BookProof.Core;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _sourceWork = new( );
    internal Task SourceNavigationTask
    {
        get; private set;
    } = Task.CompletedTask;
    internal Func<SourceLineChoice, Task<SourceLineChoice?>>? SourceLineDialogOverride;
    private sealed record SourceContext( EditingSession Session, Book Book, SourceBuffer Buffer, NativeCodeEditor Editor, string Text, int Revision, int Caret, int Start, int Length )
    {
        internal int Anchor=>Length == 0 ? Caret:Caret <= Start ? Start + Length:Start;
    }
    private string? SourceNavigationUnavailable( string command )
    {
        var book = Session.BookFor( State.ActiveSide );
        var key = State.ActiveSide + ":" + State.ActivePath;
        if ( _pdfFocused || book == null || State.ActivePath == null || State.Editor == EditorView.Design || ! CodeEditors.ContainsKey( key ) )
            return "Use Code or Split in a textual book resource first.";
        var resource = book.GetResourceCatalog( ).First( item=>item.Path == State.ActivePath );
        if ( ( command == "source-match-tag" || command == "source-match-bracket" && resource.Group != ResourceGroup.Styles ) && ( resource.Group == ResourceGroup.Styles || ! resource.IsContent && ! resource.MediaType.EndsWith( "xml", StringComparison.OrdinalIgnoreCase ) ) )
            return "Matching tags requires XML or XHTML source.";
        if ( command == "source-replace" && Session.Open( State.ActiveSide, State.ActivePath ).ReadOnly )
            return "This source is read-only. Use Find to inspect it; replacement requires writable revision XHTML.";
        return null;
    }
    private SourceContext CaptureSourceContext( )
    {
        CancelSynchronization( );
        CancelChangeNavigation( );
        var book = Session.BookFor( State.ActiveSide ) !;
        var buffer = Session.Open( State.ActiveSide, State.ActivePath ! );
        var editor = CodeEditors[ buffer.Side + ":" + buffer.Path ];
        return new( Session, book, buffer, editor, buffer.Draft, buffer.Revision, editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );
    }
    private bool CurrentSourceOwner( SourceContext context )=>! _closed && ! FileWriteInProgress && ! _pdfFocused && ReferenceEquals( Session, context.Session ) && ReferenceEquals( Session.BookFor( context.Buffer.Side ), context.Book ) &&
        State.ActiveSide == context.Buffer.Side && State.ActivePath == context.Buffer.Path && CodeEditors.TryGetValue( context.Buffer.Side + ":" + context.Buffer.Path, out var editor ) && ReferenceEquals( editor, context.Editor );
    private bool CurrentSourceContext( SourceContext context )=>CurrentSourceOwner( context ) && context.Buffer.Revision == context.Revision && context.Buffer.Draft == context.Text &&
        context.Editor.CaretOffset == context.Caret && context.Editor.SelectionStart == context.Start && context.Editor.SelectionLength == context.Length;
    private void CancelSourceNavigation( )=>_sourceWork.Cancel( );
    private async Task NavigateSourceAsync( string command )
    {
        if ( SourceNavigationUnavailable( command ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var context = CaptureSourceContext( );
        using var operation = _sourceWork.Begin( );
        var token = operation.Token;
        try
        {
            if ( command == "source-go-line" )
            {
                var current = new SourceLineChoice( context.Editor.TextArea.Caret.Line, context.Editor.TextArea.Caret.Column );
                var lengths = context.Editor.Document.Lines.Select( line=>line.Length ).ToArray( );
                var choice = SourceLineDialogOverride != null ? await SourceLineDialogOverride( current ):await new SourceLineDialog( context.Buffer.Path, lengths, current ).ShowDialog<SourceLineChoice?>( this );
                if ( choice == null )
                    return;
                if ( ! CurrentSourceContext( context ) )
                {
                    GlobalStatus.Text = "Source or caret changed; retry Go to line from the current editor.";
                    return;
                }
                var target = BookProof.Core.SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
                SelectSourceRange( context.Editor, context.Buffer, new( target.Offset, 0 ) );
                GlobalStatus.Text = $"{context.Buffer.Side} · {context.Buffer.Path} · source {target.Line}:{target.Column}";
                return;
            }
            GlobalStatus.Text = command is "source-match-tag" or "source-match-bracket" ? "Finding the paired source tag or bracket…":"Resolving a local source reference…";
            if ( command is "source-match-tag" or "source-match-bracket" )
            {
                var css = context.Book.GetResourceCatalog( ).First( item=>item.Path == context.Buffer.Path ).Group == ResourceGroup.Styles;
                var caret = context.Length > 0 ? context.Start:context.Caret;
                var target = await Task.Run( ( )=>
                {
                    if ( ! css )
                        return BookProof.Core.SourceNavigation.MatchingTag( context.Text, caret, token );
                    var layout = SourceLayout.Analyze( context.Text, true, token );
                    return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? "CSS bracket indexing reached its region limit. Use explicit source coordinates.":"Place the caret on a paired CSS delimiter." ), "CSS bracket", false );
                },
token );
                if ( ! CurrentSourceContext( context ) )
                {
                    GlobalStatus.Text = "Source or caret changed; paired source navigation was not applied.";
                    return;
                }
                SelectSourceRange( context.Editor, context.Buffer, target.Range );
                GlobalStatus.Text = target.Empty ? "Self-closing tag · no separate closing tag":css ? "Paired CSS bracket":$"Paired XML tag · {target.Name}";
                return;
            }
            var resource = context.Book.GetResourceCatalog( ).First( item=>item.Path == context.Buffer.Path );
            var html = ! context.Book.IsEpub && resource.IsContent;
            var reference = await Task.Run( ( )=>BookProof.Core.SourceNavigation.ReferenceAt( context.Text, context.Caret, resource.Group == ResourceGroup.Styles, html, token ), token );
            var destination = BookProof.Core.SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
            if ( ! CurrentSourceContext( context ) )
            {
                GlobalStatus.Text = "Source or caret changed; reference navigation was not applied.";
                return;
            }
            var targetResource = context.Book.GetResourceCatalog( ).First( item=>item.Path == destination.Path );
            if ( ! targetResource.IsText )
            {
                ShowResourceInspection( new( context.Buffer.Side, destination.Path ) );
                GlobalStatus.Text = $"{context.Buffer.Side} · {destination.Path} · read-only resource metadata";
                return;
            }
            var targetBuffer = Session.Open( context.Buffer.Side, destination.Path );
            var targetText = targetBuffer.Draft;
            var targetRevision = targetBuffer.Revision;
            SourceSpan range = new( 0, 0 );
            if ( destination.Fragment is { } id )
            {
                if ( targetBuffer.Error != null )
                {
                    throw new InvalidDataException( "The target source has an invalid draft. Fix it before navigating to a fragment." );
                }

                range = await Task.Run( ( )=>BookProof.Core.SourceNavigation.FindId( targetText, id, ! context.Book.IsEpub && targetResource.IsContent, token ), token );
            }
            if ( ! CurrentSourceContext( context ) || targetBuffer.Revision != targetRevision || targetBuffer.Draft != targetText )
            {
                GlobalStatus.Text = "Source or target changed; reference navigation was not applied.";
                return;
            }
            State.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( context.Buffer.Side, destination.Path )
            {
                SourceOffset = range.Offset
            } );
            if ( _closed || ! ReferenceEquals( Session, context.Session ) || ! ReferenceEquals( Session.BookFor( context.Buffer.Side ), context.Book ) || targetBuffer.Revision != targetRevision || targetBuffer.Draft != targetText || State.ActiveSide != context.Buffer.Side || State.ActivePath != destination.Path || ! CodeEditors.TryGetValue( context.Buffer.Side + ":" + destination.Path, out var targetEditor ) )
                return;
            SelectSourceRange( targetEditor, targetBuffer, range );
            GlobalStatus.Text = $"{context.Buffer.Side} · {destination.Path}" + ( destination.Fragment == null ? "":" #" + destination.Fragment ) + " · local reference opened";
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( ! _closed && operation.IsCurrent )
            {
                GlobalStatus.Text = "Source navigation unavailable: " + ex.Message;
            }
        }
    }
    private void SelectSourceRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range )
    {
        SourceFeatures.GetValueOrDefault( editor )?.Reveal( range.Offset, range.Length );
        editor.Select( range.Offset, range.Length );
        editor.CaretOffset = range.Offset;
        editor.TextArea.Focus( );
        RevealCodeCaret( buffer.Side, editor );
    }
    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = async ( _, e )=>
        {
            var id = CommandRouter.Shortcut( e, true );
            if ( id == null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SourceNavigationTask = ExecuteAsync( id );
            await SourceNavigationTask;
        };
        editor.AddHandler( KeyDownEvent, handler, RoutingStrategies.Tunnel );
        RegisterViewCleanup( ( )=>editor.RemoveHandler( KeyDownEvent, handler ) );
    }
    private async Task FindSourceAsync( bool replace )
    {
        if ( SourceNavigationUnavailable( replace ? "source-replace":"source-find" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        await FocusToolAsync( "focus-find" );
        _findPanel.FocusSource( replace );
    }
}
