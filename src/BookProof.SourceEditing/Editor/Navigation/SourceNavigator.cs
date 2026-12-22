using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>The pane owns dialogs and opening resources. Navigation validates the captured editor across awaits.</summary>
public interface ISourceNavigationHost
{
    EditingSession Session { get; }
    SourceSelectionState Selections { get; }

    /// <summary>Whether the workspace is open and writes no file, so that it may show another place.</summary>
    bool CanApply { get; }

    Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column );

    /// <summary>Shows a place in Code and returns its editor, or null when the request stopped being current first.</summary>
    Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location, Func<bool> current );

    /// <summary>Scrolls to the caret and unfolds the selected range.</summary>
    void RevealCodeCaret( BookSide side, NativeCodeEditor editor );

    void Inspect( BookSide side, string path );

    /// <summary>The findings of the draft as its editor shows it now.</summary>
    ImmutableArray<SourceDiagnostic> Findings( SourceBuffer buffer );

    void Report( string message );

    /// <summary>The message for a failed navigation, or null when it was only cancelled.</summary>
    string? NavigationFailure( Exception failure, string message );

    Task<T> ShowAsync<T>( DialogView view );
}

/// <summary>Opens places in Code: from the caret, from a listed finding and for the other tools of the workspace.</summary>
public sealed class SourceNavigator( ISourceNavigationHost host, LatestOperation work )
{
    private const string Validate = "validate-active-source";

    private SourceBuffer? ActiveBuffer => host.Session.FindBuffer( host.Session.Workspace.ActiveSide, host.Session.Workspace.ActivePath );

    /// <summary>The command follows the caret and the drafts, so it is offered again after each of their changes.</summary>
    public void Register<T>( CommandRegistry<T> router, Func<string, string> text ) where T : ICommandDeclaration => router.RegisterContentGroup( () =>
        router.Register( Validate, () => ValidateAsync( ActiveBuffer!, text( "RibbonValidateSource" ) ), () => ActiveBuffer is null ? text( "NoDocumentSelected" ) : null ) );

    /// <summary>Opens the place where the active source does not parse, or says that it does.</summary>
    private Task ValidateAsync( SourceBuffer buffer, string title ) => buffer.Diagnostic is { } diagnostic
        ? OpenAsync( new SourceDiagnosticRow( buffer, buffer.Draft, diagnostic, buffer.Modified ) )
        : host.ShowAsync<object?>( new RibbonNoticeDialog( title, ControlsText.Format( SourceEditingText.SourceHasNoDiagnostics, buffer.Path ) ) );

    /// <summary>Runs a navigation command from the caret. The next source command replaces it.</summary>
    public async Task NavigateAsync( SourceAction action )
    {
        var context = host.Selections.CaptureCode();
        using var operation = work.Begin();
        try
        {
            await NavigateAsync( context, action, operation.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception failure )
        {
            // The failure is recorded even when a newer command already owns the status.
            var message = host.NavigationFailure( failure, SourceEditingText.SourceNavigationUnavailableMessage );
            if ( operation.IsCurrent && message is not null )
            {
                host.Report( message );
            }
        }
    }

    /// <summary>Selects the exact range of a listed finding while the draft it describes is unchanged.</summary>
    public async Task OpenAsync( SourceDiagnosticRow row )
    {
        if ( !host.CanApply )
            return;
        var session = host.Session;
        try
        {
            if ( !row.IsCurrent( session, host.Findings ) )
            {
                host.Report( SourceEditingText.SourceDiagnosticIsStaleSelectTheCurrentError );
                return;
            }
            session.Workspace.ViewFor( row.Side, row.Path ).Editor = EditorView.Code;
            var editor = await OpenAsync( new( row.Side, row.Path )
            {
                SourceOffset = row.Diagnostic.Offset
            }, () => true );
            if ( editor is null || !row.TrySelect( session, editor ) )
                return;
            host.RevealCodeCaret( row.Side, editor );
            host.Report( ControlsText.Format( SourceEditingText.SourceError, row.Side, row.Path, row.Diagnostic.Line, row.Diagnostic.Column ) );
        }
        catch ( Exception failure )
        {
            if ( host.NavigationFailure( failure, SourceEditingText.CouldNotOpenSourceDiagnosticMessage ) is { } message )
            {
                host.Report( message );
            }
        }
    }

    /// <summary>Selects a source range in Code and reports whether its unchanged target was still active for it.</summary>
    public async Task<bool> RevealAsync( DocumentLocation location, int length, Func<bool> current )
    {
        if ( await OpenAsync( location, current ) is not { } editor || location.SourceOffset is not { } offset )
            return false;
        new SourceSelection( offset, Math.Min( offset + length, editor.Text.Length ) ).Restore( editor, true );
        return true;
    }

    /// <summary>Opens a place in Code and returns its editor while the source, its draft and the request are unchanged.</summary>
    private async Task<NativeCodeEditor?> OpenAsync( DocumentLocation location, Func<bool> current )
    {
        var target = host.Selections.CaptureSource( host.Session.Open( location.Side, location.Path ) );
        var editor = await host.OpenCodeAsync( location, OwnsTarget );
        return OwnsTarget() ? editor : null;

        bool OwnsTarget() => host.Selections.OwnsSource( target ) && target.DraftUnchanged && current();
    }

    /// <summary>Selects a range with the caret at its start, where the reader continues.</summary>
    private void Select( NativeCodeEditor editor, BookSide side, SourceSpan range )
    {
        new SourceSelection( range.Offset + range.Length, range.Offset ).Restore( editor, true );
        host.RevealCodeCaret( side, editor );
    }

    private async Task NavigateAsync( SourceContext context, SourceAction action, CancellationToken token )
    {
        if ( action == SourceAction.GoToLine )
        {
            await GoToSourceLineAsync( context, token );
            return;
        }
        var resource = context.Book.GetResource( context.Buffer.Path );
        var css = SourceEditingSession.GrammarFor( resource ) == SourceGrammar.Css;
        if ( action is SourceAction.MatchTag or SourceAction.MatchBracket )
        {
            host.Report( SourceEditingText.FindingThePairedSourceTagOrBracket );
            await MatchSourcePairAsync( context, css, token );
            return;
        }
        host.Report( SourceEditingText.ResolvingALocalSourceReference );
        await FollowSourceReferenceAsync( context, resource, css, token );
    }

    /// <summary>Moves the caret to a chosen line and column when the source and caret did not change while the dialog was open.</summary>
    private async Task GoToSourceLineAsync( SourceContext context, CancellationToken token )
    {
        var caret = context.Editor.TextArea.Caret;
        var lengths = context.Editor.Document.Lines.Select( line => line.Length ).ToArray();
        var result = await host.ChooseLineAsync( context.Buffer.Path, lengths, caret.Line, caret.Column );
        if ( result is not { } choice || token.IsCancellationRequested )
            return;
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedRetryGoToLineFrom );
            return;
        }
        var target = SourceNavigation.AtLine( context.Text, choice.Line, choice.Column );
        Select( context.Editor, context.Buffer.Side, new( target.Offset, 0 ) );
        host.Report( ControlsText.Format( SourceEditingText.SourcePositionStatus, context.Buffer.Side, context.Buffer.Path, target.Line, target.Column ) );
    }

    /// <summary>Selects the paired XML tag or CSS delimiter at the caret, found on a worker.</summary>
    private async Task MatchSourcePairAsync( SourceContext context, bool css, CancellationToken token )
    {
        var caret = context.Length > 0 ? context.Start : context.Caret;
        var target = await Task.Run( () =>
            {
                if ( !css )
                    return SourceCaretNavigation.MatchingTag( context.Text, caret, token );
                var layout = SourceLayout.Analyze( context.Text, true, token );
                return new SourceTagTarget( layout.MatchAt( caret ) ?? throw new InvalidDataException( layout.Truncated ? SourceEditingText.CSSBracketIndexingReachedItsRegionLimitUseExplicit : SourceEditingText.PlaceTheCaretOnAPairedCSSDelimiter ), SourceEditingText.PairedCSSBracket, false );
            },
            token );
        token.ThrowIfCancellationRequested();
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedPairedSourceNavigationWasNot );
            return;
        }
        Select( context.Editor, context.Buffer.Side, target.Range );
        host.Report( target.Empty ? SourceEditingText.SelfClosingTagNoSeparateClosingTag : css ? SourceEditingText.PairedCSSBracket : ControlsText.Format( SourceEditingText.PairedXMLTag, target.Name ) );
    }

    /// <summary>Opens the local resource or fragment that the reference at the caret names; binary targets show their metadata.</summary>
    private async Task FollowSourceReferenceAsync( SourceContext context, BookResource resource, bool css, CancellationToken token )
    {
        var html = !context.Book.IsEpub && resource.IsContent;
        var reference = await Task.Run( () => SourceCaretNavigation.ReferenceAt( context.Text, context.Caret, css, html, token ), token );
        token.ThrowIfCancellationRequested();
        var destination = SourceNavigation.Resolve( context.Book, context.Buffer.Path, reference.Value );
        if ( !host.Selections.IsCurrentCode( context ) )
        {
            host.Report( SourceEditingText.SourceOrCaretChangedReferenceNavigationWasNotApplied );
            return;
        }
        var targetResource = context.Book.GetResource( destination.Path );
        if ( !targetResource.IsText )
        {
            host.Inspect( context.Buffer.Side, destination.Path );
            host.Report( ControlsText.Format( SourceEditingText.ReadOnlyResourceMetadata, context.Buffer.Side, destination.Path ) );
            return;
        }
        var target = host.Selections.CaptureSource( context.Session.Open( context.Buffer.Side, destination.Path ) );
        SourceSpan range = new( 0, 0 );
        if ( destination.Fragment is { } id )
        {
            if ( target.Buffer.Error is not null )
            {
                throw new InvalidDataException( SourceEditingText.TheTargetSourceHasAnInvalidDraftFixIt );
            }

            range = await Task.Run( () => SourceNavigation.FindId( target.Text, id, !context.Book.IsEpub && targetResource.IsContent, token ), token );
        }
        token.ThrowIfCancellationRequested();
        if ( !host.Selections.IsCurrentCode( context ) || !target.DraftUnchanged )
        {
            host.Report( SourceEditingText.SourceOrTargetChangedReferenceNavigationWasNotApplied );
            return;
        }
        context.Session.Workspace.ViewFor( context.Buffer.Side, destination.Path ).Editor = EditorView.Code;
        var targetEditor = await OpenAsync( new( context.Buffer.Side, destination.Path )
        {
            SourceOffset = range.Offset
        }, () => !token.IsCancellationRequested );
        if ( targetEditor is null )
            return;
        Select( targetEditor, context.Buffer.Side, range );
        host.Report( ControlsText.Format( SourceEditingText.LocalReferenceOpened, context.Buffer.Side, destination.Path, destination.Fragment is null ? "" : " #" + destination.Fragment ) );
    }
}
