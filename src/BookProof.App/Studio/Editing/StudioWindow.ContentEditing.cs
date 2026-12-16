using Vipl.BookProof.Modules;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow : IContentCommandHost
{
    Task<T> IContentCommandHost.ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( this, view );

    Task<string?> IContentCommandHost.PickAsync( string title, string[] patterns ) => _runtime.Storage.PickAsync( StorageProvider, title, patterns );

    Task<bool> IContentCommandHost.OpenAsync( Uri address ) => _runtime.ExternalLinks.OpenAsync( this, address );

    // Subscribers belong to this window and attach once, alongside their commands.
    private event Action? ContentControlsChanged;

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
        if ( Selections.UsesCode )
            return Views[ buffer.Side ].Editors.ContainsKey( buffer.Path ) ? null : UiText.SelectWritableRevisionXHTMLInCodeOrSplitFirst;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        return view.Selection is not null || view.Position is not null ? null : UiText.SelectARevisionParagraphInDesignOrCodeFirst;
    }

    private void RegisterEditingCommands()
    {
        RegisterInlineFormattingCommands();
        RegisterFontCommands();
        RegisterParagraphCommands();
        RegisterFormatCommands();
        RegisterClipboardCommands();
        RegisterTypographyCommands();
        RegisterContentCommands();
        RegisterInkCommands();
        RegisterListCommands();
        RegisterLinkCommands();
        RegisterImageCommands();
        RegisterAttributeCommands();
        RegisterTableCommands();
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
            PlanPanel.Refresh();
        }
        else
        {
            UpdateAutomationCommands();
        }

        UpdateCommandAvailability( _commandRouter.ContentChangeCommands );
        UpdateScriptFormattingState();
        UpdateListToggleState();
        ContentControlsChanged?.Invoke();
        UpdateProofingCounter();
        _proofingDictionariesPanel?.Show( State.ProjectDictionary, _runtime.PersonalDictionary.Current );
        ShowBookmarks();
        ShowProjectPrintProfile();
    }

    internal ImmutableArray<IStudioContentCommand> ContentCommands => _runtime.ContentCommands.Handlers;

    private void RegisterContentCommands()
    {
        var commands = _runtime.ContentCommands;
        _commandRouter.Register( [ .. commands.Ids ],
            id => ContentEdits.RunDialogAsync( id,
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
                () => Selections.OwnsSource( input.Source ) && input.Source.DraftUnchanged,
                status => GlobalStatus.Text = status ) );
        } ),
            id => ContentSelectionUnavailable() ??
            ( commands.Resolve( id, ContentScope( ActiveBuffer! ) ) is null ? UiText.ContentCommandUnavailableForSource : null ) );
    }

    private static ContentCommandScope ContentScope( SourceBuffer buffer ) =>
        buffer.ReadOnly ? ContentCommandScope.ReadOnly : ContentCommandScope.Writable;

    /// <summary>Confirms and commits a removal at the content selection; <paramref name="describe"/> may replace the message with a preview of the target.</summary>
    private Task RemoveContentAsync( string command,
        string name,
        string title,
        string message,
        string stale,
        string status,
        Func<SourceBuffer, int, int, CancellationToken, Task<SourceStructureResult>> remove,
        Func<ContentSelection, LatestOperation.Ticket, Task<string>>? describe = null ) => ContentEdits.RunDialogAsync( command,
            async ( context, work ) =>
    {
        var detail = describe is null ? message : await describe( context.Selection, work );
        if ( !work.IsCurrent )
            return;
        var dialog = new DialogViewWindow( new ConfirmationDialog( name, StudioClasses.ConfirmChangesDialog, title, detail, ( title, ConfirmationChoice.Discard ) ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard )
            return;
        if ( !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
        {
            GlobalStatus.Text = stale;
            return;
        }
        var input = context.Selection;
        var change = await remove( input.Source.Buffer, input.Range.Anchor, input.Range.Active, work.Token );
        await ShowContentTransactionAsync( input, change, status );
    } );

    private void SetContentSelection( SourceBuffer buffer, SourceStructureResult result )
    {
        var view = State.ViewFor( buffer.Side, buffer.Path );
        view.Selection = new( Linked.SourceLocation( buffer, result.Anchor ), Linked.SourceLocation( buffer, result.Active ) );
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
        if ( Selections.UsesCode && Views[ buffer.Side ].Editors.TryGetValue( buffer.Path, out var code ) && State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
        {
            new SourceSelection( result.Anchor, result.Active ).Restore( code, true );
        }
        GlobalStatus.Text = status;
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
