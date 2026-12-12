using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    partial void ShowZoteroWebState();

    private sealed record ContentSelection( SourceSnapshot Source, SourceSelection Range, DocumentSelection? Design, DocumentLocation? Position );

    private sealed record ContentDialogContext( ContentSelection Selection, long Version, ValidationProfile Profile );

    private bool ContentUsesCode => State.Editor == EditorView.Code ||
        State is { Editor: EditorView.Split, ActivePath: { } path } && State.ViewFor( State.ActiveSide, path ).ActiveSubview == EditorView.Code;

    private StackPanel ContentCommandControls( IEnumerable<string> ids ) => Row( ids
        .Select( id =>
    {
        var definition = StudioCommandCatalog.Definitions.Single( definition => definition.Id == id );
        return IconCommand( id, definition.Title, definition.Icon! );
    } )
        .ToArray() );

    private string? ContentEditingUnavailable()
    {
        if ( PdfFocused || !WritableHtmlSelected || ActiveBuffer is not { ReadOnly: false } )
            return UiText.SelectAWritableRevisionXHTMLResourceFirst;
        return ContentSelectionUnavailable();
    }

    private string? ContentSelectionUnavailable()
    {
        if ( PdfFocused || !HtmlSourceSelected || ActiveBuffer is not { } buffer )
            return UiText.SelectXhtmlForFormatting;
        if ( buffer.Error is not null )
            return UiText.FixTheInvalidSourceDraftBeforeTransformingIt;
        if ( ContentUsesCode )
            return Views[ buffer.Side ].Editors.ContainsKey( buffer.Path ) ? null : UiText.SelectWritableRevisionXHTMLInCodeOrSplitFirst;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        return view.Selection is not null || view.Position is not null ? null : UiText.SelectARevisionParagraphInDesignOrCodeFirst;
    }

    private void UpdateContentCommands()
    {
        UpdateProofingFilterContext();
        if ( !_actionsAttached )
            return;
        if ( PanelVisible( PublicationPane ) )
        {
            ShowPublicationPanel();
        }

        if ( PanelVisible( AutomationPane ) )
        {
            ShowAutomationPanel();
        }
        else
        {
            UpdateAutomationCommands();
        }

        foreach ( var id in InlineCommandIds
            .Concat( CharacterFormattingCommandIds )
            .Concat( TypographyCommandIds )
            .Concat( ProofingNavigationCommands )
            .Concat( ProblemNavigationCommands )
            .Concat( ValidationRibbonCommands )
            .Concat( [ "cleanup-ligatures",
                "apply-selected-drafts",
                "detect-language",
                "proof-ocr",
                "proof-options",
                "proof-live",
                "proof-rules",
                "manage-languages",
                "proof-check",
                "proof-typography",
                "proof-grammar",
                "proof-spelling",
                "ignore-once",
                "ignore-all",
                "manage-ignore",
                "proof-no-language",
                "replace-proof-issue",
                "replace-all-proof",
                "replace-listed-proof",
                "manage-dictionaries",
                "add-project-word",
                "add-personal-word",
                "import-dictionary",
                "export-dictionary" ] )
            .Concat( ListCommandIds )
            .Concat( [ "insert-link",
                "insert-image",
                "image-align",
                "image-remove",
                "insert-caption",
                "table-delete",
                "insert-footnote",
                "insert-endnote",
                "insert-cross-reference",
                "insert-index-entry",
                "add-citation",
                "link-citation",
                "unlink-citations",
                "edit-citation",
                "insert-bibliography",
                "refresh-citations",
                "citation-library",
                "zotero-connect",
                "zotero-web-connect",
                "zotero-web-refresh",
                "zotero-web-disconnect",
                "footnote-remove",
                "table-from-clipboard",
                "insert-page",
                "insert-thematic-break",
                "insert-anchor",
                "page-auto-increment",
                "page-from-pdf",
                "insert-section-break",
                "paste",
                "bookmark-add",
                "annotate-highlight",
                "annotate-underline",
                "annotate-note",
                "annotation-edit",
                "annotation-remove",
                "annotation-go",
                "bookmark-remove",
                "bookmark-go",
                "bookmark-rename" ] )
            .Concat( TableEditingCommands.Ids )
            .Concat( _runtime.ContentCommands.Ids ) )
        {
            if ( !Commands.TryGetValue( id, out var controls ) )
                continue;

            var enabled = CommandUnavailable( id ) is null;
            foreach ( var control in controls )
            {
                control.IsEnabled = enabled;
            }
        }
        UpdateScriptFormattingState();
        UpdateListToggleState();
        ShowZoteroWebState();
        UpdateProofingCounter();
        _proofingDictionariesPanel?.Show( State.ProjectDictionary, _runtime.PersonalDictionary.Current );
        ShowBookmarks();
        ShowProjectPrintProfile();
    }

    private ContentSelection CaptureContentSelection() => ReadContentSelection( CaptureSourceContext );

    private ( string Path, string Text )[] CaptureRevisionTextSources( Book book, string? path = null )
    {
        var drafts = Session.Buffers.Where( buffer => buffer.Side == BookSide.Revision ).ToDictionary( buffer => buffer.Path, StringComparer.Ordinal );
        return
        [
            .. book.AllDocuments
                .Where( document => ( path is null || document.Path == path ) && drafts.GetValueOrDefault( document.Path )?.Error is null )
                .Select( document => ( document.Path, drafts.GetValueOrDefault( document.Path )?.Draft ?? book.GetDocumentSource( document.Path ) ) )
        ];
    }

    /// <summary>The content selection for presentation only: reading it leaves pending navigation running.</summary>
    private ContentSelection PeekContentSelection() => ReadContentSelection( ReadSourceContext );

    private ContentSelection ReadContentSelection( Func<SourceContext> code )
    {
        var buffer = ActiveBuffer!;
        if ( ContentUsesCode )
        {
            var context = code();
            return new( context, new( context.Anchor, context.Caret ), null, null );
        }
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var selection = view.Selection ?? new( view.Position!, view.Position! );
        return new( CaptureSource( buffer ), DesignSourceRange( buffer, selection ), view.Selection, view.Position );
    }

    private bool CurrentContentSelection( ContentSelection input )
        => ContentEditingUnavailable() is null && CurrentContentSourceSelection( input );

    private bool CurrentContentSourceSelection( ContentSelection input )
    {
        if ( !OwnsSource( input.Source ) || !input.Source.DraftUnchanged )
            return false;
        if ( input.Source is SourceContext code )
            return ContentUsesCode && CurrentSourceContext( code );
        return CurrentDesignSourceRange( input );
    }

    private SourceSelection DesignSourceRange( SourceBuffer buffer, DocumentSelection selection ) =>
        new( ResolveSourceOffset( buffer, selection.Anchor, 0 ), ResolveSourceOffset( buffer, selection.Active, 0 ) );

    private bool CurrentDesignSourceRange( ContentSelection input )
    {
        if ( ContentUsesCode )
            return false;
        var buffer = input.Source.Buffer;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        // The viewport can publish a new position while a dialog owns focus. An explicit selection still owns the edit.
        var selection = DesignSelection( view.Selection, view.Position );
        var captured = DesignSelection( input.Design, input.Position );
        return selection is not null && captured is not null && SameDesignPoint( buffer, captured.Anchor, selection.Anchor ) &&
            SameDesignPoint( buffer, captured.Active, selection.Active );
    }

    private static DocumentSelection? DesignSelection( DocumentSelection? selection, DocumentLocation? position ) =>
        selection ?? ( position is not null ? new( position, position ) : null );

    private bool SameDesignPoint( SourceBuffer buffer, DocumentLocation captured, DocumentLocation current )
    {
        if ( captured.SourceOffset is not null && current.SourceOffset is not null )
            return ResolveSourceOffset( buffer, captured, 0 ) == ResolveSourceOffset( buffer, current, 0 );

        // A rendered paragraph can report its text position without the raw offset restored from Code.
        return ResolveSourceOffset( buffer, captured with
        {
            SourceOffset = null
        }, 0 ) ==
            ResolveSourceOffset( buffer, current with
            {
                SourceOffset = null
            }, 0 );
    }

    internal ImmutableArray<IStudioContentCommand> ContentCommands => _runtime.ContentCommands.Handlers;

    private void RegisterContentCommands()
    {
        var commands = _runtime.ContentCommands;
        _commandRouter.Register( [ .. commands.Ids ],
            id => RunContentDialogAsync( id,
                ( context, work ) =>
        {
            var input = context.Selection;
            if ( commands.Resolve( id, ContentScope( input.Source.Buffer ) ) is not { } command )
            {
                GlobalStatus.Text = UiText.ContentCommandUnavailableForSource;
                return Task.CompletedTask;
            }

            return command.ExecuteAsync( new( this,
                input.Source.Text,
                input.Range.Anchor,
                input.Range.Active,
                work,
                () => OwnsSource( input.Source ) && input.Source.DraftUnchanged,
                () => StorageProvider,
                status => GlobalStatus.Text = status ) );
        } ),
            id => ContentSelectionUnavailable() ??
            ( commands.Resolve( id, ContentScope( ActiveBuffer! ) ) is null ? UiText.ContentCommandUnavailableForSource : null ) );
    }

    private static ContentCommandScope ContentScope( SourceBuffer buffer ) =>
        buffer.ReadOnly ? ContentCommandScope.ReadOnly : ContentCommandScope.Writable;

    private Task RunContentDialogAsync( string command, Func<ContentDialogContext, LatestOperation.Ticket, Task> edit ) => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( command ) )
            return;
        var context = new ContentDialogContext( CaptureContentSelection(), Session.ChangeVersion, Session.Project.Profile );
        await edit( context, work );
    } );

    /// <summary>Confirms and commits a removal at the content selection; <paramref name="describe"/> may replace the message with a preview of the target.</summary>
    private Task RemoveContentAsync( string command,
        string name,
        string title,
        string message,
        string stale,
        string status,
        Func<SourceBuffer, int, int, CancellationToken, Task<SourceStructureResult>> remove,
        Func<ContentSelection, LatestOperation.Ticket, Task<string>>? describe = null ) => RunContentDialogAsync( command,
            async ( context, work ) =>
    {
        var detail = describe is null ? message : await describe( context.Selection, work );
        if ( !work.IsCurrent )
            return;
        var dialog = new ConfirmationDialog( name, StudioClasses.ConfirmChangesDialog, title, detail, ( title, ConfirmationChoice.Discard ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = stale;
            return;
        }
        var input = context.Selection;
        var change = await remove( input.Source.Buffer, input.Range.Anchor, input.Range.Active, work.Token );
        await ShowContentTransactionAsync( input, change, status );
    } );

    private bool CurrentContentDialog( ContentDialogContext context ) => CurrentContentSelection( context.Selection ) && context.Version == Session.ChangeVersion;

    private static Task<T> DescribeContentAsync<T>( ContentSelection input, LatestOperation.Ticket work, Func<string, int, int, CancellationToken, T> describe )
        => Task.Run( () => describe( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ), work.Token );

    private Task<bool> TransformContentAsync( Func<string, int, int, CancellationToken, SourceStructureResult> transform, string status )
        => TransformContentAsync( CaptureContentSelection(), transform, status );

    private async Task<bool> TransformContentAsync( ContentSelection input, Func<string, int, int, CancellationToken, SourceStructureResult> transform, string status, Func<bool>? stillCurrent = null )
    {
        using var work = _sourceWork.Begin();
        SourceStructureResult result;
        try
        {
            result = await Task.Run( () => transform( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ), work.Token );
        }
        catch ( OperationCanceledException ) when ( work.Token.IsCancellationRequested )
        {
            return false;
        }
        if ( !work.IsCurrent || !CurrentContentSelection( input ) || stillCurrent?.Invoke() == false )
            return false;
        if ( result.Text == input.Source.Text )
        {
            RestoreContentResultSelection( input, result );
            GlobalStatus.Text = UiText.ContentSelectionUnchanged;
            return true;
        }
        if ( !await ApplyContentResultAsync( input, result ) )
            return false;
        GlobalStatus.Text = status;
        UpdateDocumentStatus();
        return true;
    }

    private async Task<bool> ApplyContentResultAsync( ContentSelection input, SourceStructureResult result )
    {
        var buffer = input.Source.Buffer;
        if ( input.Source is SourceContext code )
        {
            if ( !ContentUsesCode || !CurrentSourceContext( code ) )
                return false;
            code.Editor.Document.Replace( 0, code.Editor.Document.TextLength, result.Text );
            RestoreContentResultSelection( input, result );
        }
        else
        {
            if ( !CurrentDesignSourceRange( input ) )
                return false;
            Session.UpdateDraft( buffer, result.Text );
            RestoreContentResultSelection( input, result );
            await RefreshAfterDraftEditAsync();
        }
        return true;
    }

    private void RestoreContentResultSelection( ContentSelection input, SourceStructureResult result )
    {
        if ( input.Source is SourceContext code )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( code.Editor, true );
        }
        else
        {
            SetContentSelection( input.Source.Buffer, result );
        }
    }

    private void SetContentSelection( SourceBuffer buffer, SourceStructureResult result )
    {
        var view = State.ViewFor( buffer.Side, buffer.Path );
        view.Selection = new( SourceLocation( buffer, result.Anchor ), SourceLocation( buffer, result.Active ) );
        view.Position = view.Selection.Active;
        view.SelectionStart = Math.Min( result.Anchor, result.Active );
        view.SelectionEnd = Math.Max( result.Anchor, result.Active );
        StyleSelection = view.Position.BlockIndex is { } index ? new( buffer.Side, buffer.Path, index, buffer.Revision ) : null;
    }

    private async Task ShowContentTransactionAsync( ContentSelection input, SourceStructureResult result, string status )
    {
        var buffer = input.Source.Buffer;
        if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            SetContentSelection( buffer, result );
        }
        await RefreshAfterDraftEditAsync();
        if ( ContentUsesCode && Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( code, true );
        }
        GlobalStatus.Text = status;
    }

    private static SourceSelection ContentTextRange( ContentSelection input )
    {
        if ( input.Source is SourceContext || input.Range.Anchor != input.Range.Active || ( input.Design?.Active ?? input.Position ) is not { } location )
            return input.Range;
        using var model = new DesignDocument( input.Source.Text );
        var offset = model.SourceOffsetAtLocation( location with
        {
            SourceOffset = null
        }, preferPrevious: true );
        return offset is { } caret ? new( caret, caret ) : input.Range;
    }

    private void ResumeContentParagraph( SourceBuffer buffer )
    {
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        if ( selection?.Active.BlockIndex is not { } index || selection.Anchor.BlockIndex != index ||
            !Views[ buffer.Side ].TryGetDesignBlock( ( buffer.Path, index ), out var control ) || control is not EditableDesignParagraph paragraph )
            return;
        paragraph.OpenEditor( selection.Anchor.TextOffset, selection.Active.TextOffset, selection.Anchor.SourceOffset, selection.Active.SourceOffset );
    }
}
