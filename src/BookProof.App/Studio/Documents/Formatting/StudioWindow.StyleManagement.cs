using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string BookThemesCommand = "book-themes";

    private sealed record StyleManagementContext( EditingSession Session, Book Book, long Version, ParagraphSelection? Selection );

    private StyleManagementContext CaptureStyleManagement() => new( Session,
        Session.Project.After ?? throw new BookOperationRefusedException( UiText.OpenARevisionEPUBFirst ),
        Session.ChangeVersion, StyleSelection );

    private bool StyleManagementCurrent( StyleManagementContext context ) => !_closed && ReferenceEquals( Session, context.Session )
        && ReferenceEquals( context.Book, Session.Project.After ) && context.Version == Session.ChangeVersion;

    private StyleCatalogRequest StyleCatalog( StyleManagementContext context ) => new( BookStyles.Catalog( context.Book ), _selectedStyleId );

    /// <summary>The dialog's choice when it is still the latest operation and the book it was made for is still current.</summary>
    private async Task<T?> CurrentStyleChoiceAsync<T>( LatestOperation.Ticket work, StyleManagementContext context, Task<T?> dialog ) where T : class
    {
        var choice = await dialog.ConfigureAwait(false);
        return choice is not null && StyleChoiceCurrent( work, context ) ? choice : null;
    }

    /// <summary>Whether a confirmed dialog still belongs to the latest operation and the current book; otherwise says so.</summary>
    private bool StyleChoiceCurrent( LatestOperation.Ticket work, StyleManagementContext context )
    {
        if ( !work.IsCurrent )
            return false;
        if ( StyleManagementCurrent( context ) )
            return true;
        GlobalStatus.Text = UiText.BookStyleTargetChanged;
        return false;
    }

    private static IEnumerable<CommandDefinition> NamedStyleCommands( NamedStyle style )
    {
        var name = BookStyles.DisplayName( style );
        yield return new( SelectStylePrefix + style.Id, UiText.Format( UiText.ApplyNamedStyleCommand, name ), UiText.Styles );
        yield return new( ModifyStylePrefix + style.Id, UiText.Format( UiText.ModifyNamedStyleAction, name ), UiText.Styles );
        yield return new( DuplicateStylePrefix + style.Id, UiText.Format( UiText.DuplicateNamedStyleAction, name ), UiText.Styles );
        yield return new( RenameStylePrefix + style.Id, UiText.Format( UiText.RenameNamedStyleAction, name ), UiText.Styles );
        yield return new( DeleteStylePrefix + style.Id, UiText.Format( UiText.DeleteNamedStyleAction, name ), UiText.Styles );
        yield return new( UpdateStylePrefix + style.Id, UiText.Format( UiText.UpdateStyleToMatchSelection, name ), UiText.Styles );
    }

    private Task EditNamedStyleAsync( string command, string id ) => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var template = BookStyles.Catalog( Session.Project.After! ).FirstOrDefault( style => style.Id == id )
            ?? ( command == NewStyleCommand ? BookStyles.Defaults[ 0 ] : throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists ) );
        var create = command != ModifyStyleCommand;
        var name = command == DuplicateStyleCommand ? UiText.Format( UiText.NamedStyleCopy, BookStyles.DisplayName( template ) ) : UiText.NewStyle;
        var style = create ? BookStyles.CreateUserStyle( template, name ) : BookStyles.Copy( template );
        var book = Session.Project.After!;
        // A new style has no uses yet; an existing one says how many elements its definition changes.
        int? uses = create ? null : StyleUsage.Locate( book, [ template ], path => LiveRevisionSource( book, path ) ).Sum( entry => entry.Uses.Length );
        var selected = await Dialogs.StyleAsync( this, style, create, new( book, uses ) ).ConfigureAwait(false);
        if ( selected is null || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }
        await Session.ModifyStyleAsync( selected, work.Token ).ConfigureAwait(false);
        _selectedStyleId = selected.Id;
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.SavedStyleReusableCSS, BookStyles.DisplayName( selected ), selected.Selector ) ).ConfigureAwait(false);
    } );

    private Task DeleteNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        await Session.DeleteStyleAsync( id, work.Token ).ConfigureAwait(false);
        if ( _selectedStyleId == id )
        {
            _selectedStyleId = BookStyles.BodyId;
        }
        await CompleteStyleManagementAsync( context, UiText.NamedStyleDeleted ).ConfigureAwait(false);
    } );

    /// <summary>Renames a style after the user confirms its new name; its selector and the book's references stay unchanged.</summary>
    private Task RenameNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var style = BookStyles.Catalog( context.Book ).FirstOrDefault( entry => entry.Id == id ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        var name = await Dialogs.RenameStyleAsync( this, style ).ConfigureAwait(false);
        if ( string.IsNullOrWhiteSpace( name ) || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        await Session.RenameStyleAsync( id, name, work.Token ).ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StyleRenamed, name.Trim(), style.Selector ) ).ConfigureAwait(false);
    } );

    /// <summary>
    /// Replaces one style's class with another's on the elements of the book or the active document that the user previewed.
    /// The preview is computed again on confirmation, and pending drafts in the scope block the replacement.
    /// </summary>
    private Task ReplaceStyleAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var activePath = State is { ActiveSide: BookSide.Revision, ActivePath: { } path } && context.Book.FindDocument( path ) is not null ? path : null;
        var choice = await CurrentStyleChoiceAsync( work, context, Dialogs.StyleReplacementAsync( this, StyleCatalog( context ), activePath, Session.PreviewStyleReplacement ) ).ConfigureAwait(false);
        if ( choice is null )
            return;

        var preview = Session.PreviewStyleReplacement( choice.SourceId, choice.TargetId, choice.Path );
        await Session.ReplaceStyleAsync( preview, work.Token ).ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StyleReplaced, preview.Replaced, BookStyles.DisplayName( preview.Source ), BookStyles.DisplayName( preview.Target ) ) ).ConfigureAwait(false);
    } );

    /// <summary>
    /// Merges the chosen styles into a survivor across the book: their references move to the survivor and the merged user
    /// definitions that nothing references any more leave the catalog, in one undoable step.
    /// </summary>
    private Task MergeStylesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var choice = await CurrentStyleChoiceAsync( work, context, Dialogs.StyleMergeAsync( this, StyleCatalog( context ), Session.StyleMergeCandidates(), Session.PreviewStyleMerge ) ).ConfigureAwait(false);
        if ( choice is null )
            return;

        var preview = Session.PreviewStyleMerge( choice.SurvivorId, choice.MergedIds );
        await Session.MergeStylesAsync( preview, work.Token ).ConfigureAwait(false);
        if ( choice.MergedIds.Contains( _selectedStyleId ) )
        {
            _selectedStyleId = choice.SurvivorId;
        }

        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StylesMerged, choice.MergedIds.Length, BookStyles.DisplayName( preview.Survivor ), preview.Replaced ) ).ConfigureAwait(false);
    } );

    /// <summary>
    /// Writes the chosen definitions to a versioned style library at a picked path. Cancelling either step writes nothing,
    /// and the book is rechecked before the write so the library holds the definitions the user chose.
    /// </summary>
    private async Task ExportStylesAsync()
    {
        var context = CaptureStyleManagement();
        var catalog = BookStyles.Catalog( context.Book );
        var ids = await Dialogs.StyleExportAsync( this, catalog ).ConfigureAwait(false);
        if ( ids is not { IsEmpty: false } chosen )
            return;
        var path = await SaveLivePathAsync( FilePatterns.StyleLibraryFileName, FilePatterns.StyleLibraryPattern ).ConfigureAwait(false);
        if ( path is null )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        NamedStyle[] styles = [ .. catalog.Where( style => chosen.Contains( style.Id ) ) ];
        await WriteFileAsync( FileWrite.StyleLibrary,
            async () =>
            {
                await Storage.WriteStyleLibraryAsync( styles, path, ProtectedFileInputs() ).ConfigureAwait(false);
                GlobalStatus.Text = UiText.Format( UiText.StyleLibraryExported, styles.Length, Path.GetFileName( path ) );
            } ).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads a picked style library, previews each definition's collision with the book and imports the chosen mapping in one
    /// undoable step. An unreadable library or a cancelled choice leaves every definition as it was.
    /// </summary>
    private Task ImportStylesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var path = await PickLiveAsync( UiText.RibbonImportStyleLibrary, [ FilePatterns.StyleLibraryPattern ] ).ConfigureAwait(false);
        if ( path is null || !work.IsCurrent )
            return;
        var bytes = await Storage.ReadResourceAsync( path, work.Token ).ConfigureAwait(false);
        var library = StyleLibrary.Parse( System.Text.Encoding.UTF8.GetString( bytes.AsSpan() ) );
        var entries = Session.PreviewStyleImport( library );
        var actions = await Dialogs.StyleImportAsync( this, entries ).ConfigureAwait(false);
        if ( actions is not { } chosen || !StyleChoiceCurrent( work, context ) )
            return;
        var saved = await Session.ImportStylesAsync( [ .. entries.Zip( chosen ) ], work.Token ).ConfigureAwait(false);
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StylesImported, saved, Path.GetFileName( path ) ) ).ConfigureAwait(false);
    } );

    /// <summary>Removes the unused styles the user approves; uncertain references keep every style unless approved one by one.</summary>
    private Task RemoveUnusedStylesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var unused = BookStyles.FindUnused( context.Book );
        if ( unused.Styles.IsEmpty )
        {
            GlobalStatus.Text = UiText.NoUnusedStyles;
            return;
        }

        var removal = await Dialogs.UnusedStylesAsync( this, unused ).ConfigureAwait(false);
        if ( removal is null || removal.Ids.IsEmpty || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        await Session.RemoveUnusedStylesAsync( removal.Ids, removal.AcceptUncertain, work.Token ).ConfigureAwait(false);
        if ( removal.Ids.Contains( _selectedStyleId ) )
        {
            _selectedStyleId = BookStyles.BodyId;
        }

        await CompleteStyleManagementAsync( context, UiText.Format( UiText.UnusedStylesRemoved, removal.Ids.Length ) ).ConfigureAwait(false);
    } );

    private Task ManageBookThemesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var book = Session.Project.After!;
        var request = new BookThemeRequest( BookThemes.Catalog( book ), BookThemes.Capture( book, UiText.NewBookTheme ) );
        var change = await Dialogs.BookThemesAsync( this, request ).ConfigureAwait(false);
        if ( change is null || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }
        await Session.ChangeBookThemeAsync( change, work.Token ).ConfigureAwait(false);
        var message = change.Operation switch
        {
            BookThemeOperation.Apply => UiText.BookThemeApplied,
            BookThemeOperation.Save => UiText.BookThemeSaved,
            _ => UiText.BookThemeDeleted
        };
        await CompleteStyleManagementAsync( context, message ).ConfigureAwait(false);
    } );

    private async Task CompleteStyleManagementAsync( StyleManagementContext context, string message, bool captureLocations = true )
    {
        if ( _closed || !ReferenceEquals( Session, context.Session ) )
            return;
        if ( context.Selection is { } selection && StyleSelection == selection )
        {
            StyleSelection = selection with
            {
                Revision = Session.Open( selection.Side, selection.Path ).Revision
            };
        }
        await RefreshLiveAsync( captureLocations ).ConfigureAwait(false);
        GlobalStatus.Text = message;
    }
}
