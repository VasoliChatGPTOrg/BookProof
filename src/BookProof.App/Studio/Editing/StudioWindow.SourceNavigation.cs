using Avalonia.Input;
using Avalonia.Interactivity;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _sourceWork = new();

    internal Task SourceNavigationTask { get; private set; } = Task.CompletedTask;

    internal Func<SourceLineChoice, Task<SourceLineChoice?>>? SourceLineDialogOverride;

    private sealed record SourceContext( EditingSession Session, Book Book, SourceBuffer Buffer, NativeCodeEditor Editor, string Text, int Revision, int Caret, int Start, int Length )
    {
        internal int Anchor => Length == 0 ? Caret : Caret <= Start ? Start + Length : Start;
    }

    private string? SourceNavigationUnavailable( string command )
    {
        var book = Session.BookFor( State.ActiveSide );
        if ( _pdfFocused || book is null || State.ActivePath is null || State.Editor == EditorView.Design || !Views[ State.ActiveSide ].Editors.ContainsKey( State.ActivePath! ) )
            return UiText.UseCodeOrSplitInATextualBookResource;
        var resource = book.FindResource( State.ActivePath );
        if ( resource is null )
            return UiText.UseCodeOrSplitInATextualBookResource;
        var grammar = SourceSyntax.GrammarFor( resource );
        if ( command == "source-match-tag" && grammar != SourceGrammar.Xml || command == "source-match-bracket" && grammar == SourceGrammar.PlainText )
            return UiText.MatchingTagsRequiresXMLOrXHTMLSource;
        if ( command == "source-replace" && Session.Open( State.ActiveSide, State.ActivePath ).ReadOnly )
            return UiText.ThisSourceIsReadOnlyUseFindToInspect;
        return null;
    }

    private SourceContext CaptureSourceContext()
    {
        CancelSynchronization();
        CancelChangeNavigation();
        var book = Session.BookFor( State.ActiveSide )!;
        var buffer = Session.Open( State.ActiveSide, State.ActivePath! );
        var editor = Views[ buffer.Side ].Editors[ buffer.Path ];
        return new( Session, book, buffer, editor, buffer.Draft, buffer.Revision, editor.CaretOffset, editor.SelectionStart, editor.SelectionLength );
    }

    private bool CurrentSourceOwner( SourceContext context ) => !_closed && !FileWriteInProgress && !_pdfFocused && ReferenceEquals( Session, context.Session ) && ReferenceEquals( Session.BookFor( context.Buffer.Side ), context.Book ) &&
        State.ActiveSide == context.Buffer.Side && State.ActivePath == context.Buffer.Path && Views.IsCurrent( context.Buffer, context.Editor );

    private bool CurrentSourceContext( SourceContext context ) => CurrentSourceOwner( context ) && context.Buffer.Revision == context.Revision && context.Buffer.Draft == context.Text &&
        context.Editor.CaretOffset == context.Caret && context.Editor.SelectionStart == context.Start && context.Editor.SelectionLength == context.Length;

    private void CancelSourceNavigation() => _sourceWork.Cancel();

    private async Task NavigateSourceAsync( string command )
    {
        if ( SourceNavigationUnavailable( command ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var context = CaptureSourceContext();
        using var operation = _sourceWork.Begin();
        try
        {
            if ( command == "source-go-line" )
            {
                await GoToSourceLineAsync( context );
                return;
            }
            var resource = context.Book.GetResource( context.Buffer.Path );
            var css = SourceSyntax.GrammarFor( resource ) == SourceGrammar.Css;
            if ( command is "source-match-tag" or "source-match-bracket" )
            {
                GlobalStatus.Text = UiText.FindingThePairedSourceTagOrBracket;
                await MatchSourcePairAsync( context, css, operation.Token );
                return;
            }
            GlobalStatus.Text = UiText.ResolvingALocalSourceReference;
            await FollowSourceReferenceAsync( context, resource, css, operation.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( !_closed && operation.IsCurrent )
            {
                GlobalStatus.Text = UiText.Format( UiText.SourceNavigationUnavailableMessage, ex.Message );
            }
        }
    }

    /// <summary>Moves the caret to a chosen line and column when the source and caret did not change while the dialog was open.</summary>
    private async Task GoToSourceLineAsync( SourceContext context )
    {
        var current = new SourceLineChoice( context.Editor.TextArea.Caret.Line, context.Editor.TextArea.Caret.Column );
        var lengths = context.Editor.Document.Lines.Select( line => line.Length ).ToArray();
        var choice = SourceLineDialogOverride is not null ? await SourceLineDialogOverride( current ) : await new SourceLineDialog( context.Buffer.Path, lengths, current ).ShowDialog<SourceLineChoice?>( this );
        if ( choice is null )
            return;
        if ( !CurrentSourceContext( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedRetryGoToLineFrom;
            return;
        }
        var target = BookProof.Core.SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
        SelectSourceRange( context.Editor, context.Buffer, new( target.Offset, 0 ) );
        GlobalStatus.Text = UiText.Format( UiText.Source2, context.Buffer.Side, context.Buffer.Path, target.Line, target.Column );
    }

    /// <summary>Selects the paired XML tag or CSS delimiter at the caret, found on a worker.</summary>
    private async Task MatchSourcePairAsync( SourceContext context, bool css, CancellationToken token )
    {
        var caret = context.Length > 0 ? context.Start : context.Caret;
        var target = await Task.Run( () =>
        {
            if ( !css )
                return BookProof.Core.SourceNavigation.MatchingTag( context.Text, caret, token );
            var layout = SourceLayout.Analyze( context.Text, true, token );
            return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? UiText.CSSBracketIndexingReachedItsRegionLimitUseExplicit : UiText.PlaceTheCaretOnAPairedCSSDelimiter ), UiText.PairedCSSBracket, false );
        },
            token );
        if ( !CurrentSourceContext( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedPairedSourceNavigationWasNot;
            return;
        }
        SelectSourceRange( context.Editor, context.Buffer, target.Range );
        GlobalStatus.Text = target.Empty ? UiText.SelfClosingTagNoSeparateClosingTag : css ? UiText.PairedCSSBracket : UiText.Format( UiText.PairedXMLTag, target.Name );
    }

    /// <summary>Opens the local resource or fragment that the reference at the caret names; binary targets show their metadata.</summary>
    private async Task FollowSourceReferenceAsync( SourceContext context, BookResource resource, bool css, CancellationToken token )
    {
        var html = !context.Book.IsEpub && resource.IsContent;
        var reference = await Task.Run( () => BookProof.Core.SourceNavigation.ReferenceAt( context.Text, context.Caret, css, html, token ), token );
        var destination = BookProof.Core.SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
        if ( !CurrentSourceContext( context ) )
        {
            GlobalStatus.Text = UiText.SourceOrCaretChangedReferenceNavigationWasNotApplied;
            return;
        }
        var targetResource = context.Book.GetResource( destination.Path );
        if ( !targetResource.IsText )
        {
            ShowResourceInspection( new( context.Buffer.Side, destination.Path ) );
            GlobalStatus.Text = UiText.Format( UiText.ReadOnlyResourceMetadata, context.Buffer.Side, destination.Path );
            return;
        }
        var targetBuffer = Session.Open( context.Buffer.Side, destination.Path );
        var targetText = targetBuffer.Draft;
        var targetRevision = targetBuffer.Revision;
        SourceSpan range = new( 0, 0 );
        if ( destination.Fragment is { } id )
        {
            if ( targetBuffer.Error is not null )
            {
                throw new InvalidDataException( UiText.TheTargetSourceHasAnInvalidDraftFixIt );
            }

            range = await Task.Run( () => BookProof.Core.SourceNavigation.FindId( targetText, id, !context.Book.IsEpub && targetResource.IsContent, token ), token );
        }
        if ( !CurrentSourceContext( context ) || targetBuffer.Revision != targetRevision || targetBuffer.Draft != targetText )
        {
            GlobalStatus.Text = UiText.SourceOrTargetChangedReferenceNavigationWasNotApplied;
            return;
        }
        State.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
        await OpenExplorerLocationAsync( new DocumentLocation( context.Buffer.Side, destination.Path )
        {
            SourceOffset = range.Offset
        } );
        if ( _closed || !ReferenceEquals( Session, context.Session ) || !ReferenceEquals( Session.BookFor( context.Buffer.Side ), context.Book ) || targetBuffer.Revision != targetRevision || targetBuffer.Draft != targetText || State.ActiveSide != context.Buffer.Side || State.ActivePath != destination.Path || !Views[ context.Buffer.Side ].Editors.TryGetValue( destination.Path, out var targetEditor ) )
            return;
        SelectSourceRange( targetEditor, targetBuffer, range );
        GlobalStatus.Text = UiText.Format( UiText.LocalReferenceOpened, context.Buffer.Side, destination.Path, ( destination.Fragment is null ? "" : " #" + destination.Fragment ) );
    }

    private void SelectSourceRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range )
    {
        SourceFeatures.GetValueOrDefault( editor )?.Reveal( range.Offset, range.Length );
        editor.Select( range.Offset, range.Length );
        editor.CaretOffset = range.Offset;
        editor.TextArea.Focus();
        RevealCodeCaret( buffer.Side, editor );
    }

    private void AttachSourceNavigation( NativeCodeEditor editor, SourceBuffer buffer )
    {
        EventHandler<KeyEventArgs> handler = async ( _, e ) =>
        {
            var id = CommandRouter.Shortcut( e, true );
            if ( id is null )
                return;
            e.Handled = true;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SourceNavigationTask = ExecuteAsync( id );
            await SourceNavigationTask;
        };
        editor.AddHandler( KeyDownEvent, handler, RoutingStrategies.Tunnel );
        Views.Register( () => editor.RemoveHandler( KeyDownEvent, handler ) );
    }

    private async Task FindSourceAsync( bool replace )
    {
        if ( SourceNavigationUnavailable( replace ? "source-replace" : "source-find" ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        await FocusToolAsync( WorkspaceDockingState.FindPane );
        _findPanel.FocusSource( replace );
    }
}
