using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Formatting;

/// <summary>
/// The style library's workflows. Each one asks its dialog, checks that the answer still belongs to the book it was
/// asked for, changes the session in one undoable step and reports the result. A cancelled or outdated answer changes nothing.
/// </summary>
public sealed class StyleLibraryWorkflows( IStyleLibraryHost host, IStyleLibraryDialogs dialogs )
{
    /// <summary>The book and the selection an operation started with.</summary>
    public sealed record Target( EditingSession Session, Book Book, long Version, ParagraphSelection? Selection );

    public Target Capture() => new( host.Session,
        host.Session.Project.After ?? throw new BookOperationRefusedException( host.RevisionRequired ),
        host.Session.ChangeVersion, host.StyleSelection );

    public bool IsCurrent( Target target ) => !host.Closed && ReferenceEquals( host.Session, target.Session )
        && ReferenceEquals( target.Book, host.Session.Project.After ) && target.Version == host.Session.ChangeVersion;

    /// <summary>Shows the result of an operation on <paramref name="target"/>, keeping its selection on the new revision of its document.</summary>
    public async Task CompleteAsync( Target target, string message, bool structureChanged = true )
    {
        if ( host.Closed || !ReferenceEquals( host.Session, target.Session ) )
            return;
        if ( target.Selection is { } selection && host.StyleSelection == selection )
        {
            host.StyleSelection = selection with
            {
                Revision = host.Session.Open( selection.Side, selection.Path ).Revision
            };
        }

        await host.RefreshAsync( structureChanged );
        host.Report( message );
    }

    public Task EditAsync( string command, string id ) => host.RunAsync( async work =>
    {
        var target = Capture();
        var template = BookStyles.Catalog( target.Book ).FirstOrDefault( style => style.Id == id )
            ?? ( command == StyleCommands.New ? BookStyles.Defaults[ 0 ] : throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists ) );
        var create = command != StyleCommands.Modify;
        var name = command == StyleCommands.Duplicate ? FormattingText.Format( FormattingText.NamedStyleCopy, BookStyles.DisplayName( template ) ) : FormattingText.NewStyle;
        var style = create ? BookStyles.CreateUserStyle( template, name ) : BookStyles.Copy( template );
        // A new style has no uses yet; an existing one says how many elements its definition changes.
        int? uses = create ? null : StyleUsage.Locate( target.Book, [ template ], path => host.LiveRevisionSource( target.Book, path ) ).Sum( entry => entry.Uses.Length );
        var selected = await dialogs.EditAsync( style, create, new( target.Book, uses ) );
        if ( selected is null || !StillCurrent( work, target ) )
            return;

        await host.Session.ModifyStyleAsync( selected, work.Token );
        host.SelectedStyleId = selected.Id;
        await CompleteAsync( target, FormattingText.Format( FormattingText.SavedStyleReusableCSS, BookStyles.DisplayName( selected ), selected.Selector ) );
    } );

    public Task DeleteAsync( string id ) => host.RunAsync( async work =>
    {
        var target = Capture();
        await host.Session.DeleteStyleAsync( id, work.Token );
        if ( host.SelectedStyleId == id )
        {
            host.SelectedStyleId = BookStyles.BodyId;
        }

        await CompleteAsync( target, FormattingText.NamedStyleDeleted );
    } );

    /// <summary>Renames a style after the user confirms its new name; its selector and the book's references stay unchanged.</summary>
    public Task RenameAsync( string id ) => host.RunAsync( async work =>
    {
        var target = Capture();
        var style = BookStyles.Catalog( target.Book ).FirstOrDefault( entry => entry.Id == id ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        var name = await dialogs.RenameAsync( style );
        if ( string.IsNullOrWhiteSpace( name ) || !StillCurrent( work, target ) )
            return;

        await host.Session.RenameStyleAsync( id, name, work.Token );
        await CompleteAsync( target, FormattingText.Format( FormattingText.StyleRenamed, name.Trim(), style.Selector ) );
    } );

    /// <summary>
    /// Replaces one style's class with another's on the elements of the book or the active document that the user previewed.
    /// The preview is computed again on confirmation, and pending drafts in the scope block the replacement.
    /// </summary>
    public Task ReplaceAsync() => host.RunAsync( async work =>
    {
        var target = Capture();
        var activePath = host.ActiveRevisionPath is { } path && target.Book.FindDocument( path ) is not null ? path : null;
        var choice = await dialogs.ReplaceAsync( Catalog( target ), activePath, host.Session.PreviewStyleReplacement );
        if ( choice is null || !StillCurrent( work, target ) )
            return;

        var preview = host.Session.PreviewStyleReplacement( choice.SourceId, choice.TargetId, choice.Path );
        await host.Session.ReplaceStyleAsync( preview, work.Token );
        await CompleteAsync( target, FormattingText.Format( FormattingText.StyleReplaced, preview.Replaced, BookStyles.DisplayName( preview.Source ), BookStyles.DisplayName( preview.Target ) ) );
    } );

    /// <summary>
    /// Merges the chosen styles into a survivor across the book: their references move to the survivor and the merged user
    /// definitions that nothing references any more leave the catalog, in one undoable step.
    /// </summary>
    public Task MergeAsync() => host.RunAsync( async work =>
    {
        var target = Capture();
        var choice = await dialogs.MergeAsync( Catalog( target ), host.Session.StyleMergeCandidates(), host.Session.PreviewStyleMerge );
        if ( choice is null || !StillCurrent( work, target ) )
            return;

        var preview = host.Session.PreviewStyleMerge( choice.SurvivorId, choice.MergedIds );
        await host.Session.MergeStylesAsync( preview, work.Token );
        if ( choice.MergedIds.Contains( host.SelectedStyleId ) )
        {
            host.SelectedStyleId = choice.SurvivorId;
        }

        await CompleteAsync( target, FormattingText.Format( FormattingText.StylesMerged, choice.MergedIds.Length, BookStyles.DisplayName( preview.Survivor ), preview.Replaced ) );
    } );

    /// <summary>
    /// Writes the chosen definitions to a versioned style library at a picked path. Cancelling either step writes nothing,
    /// and the book is rechecked before the write so the library holds the definitions the user chose.
    /// </summary>
    public async Task ExportAsync()
    {
        var target = Capture();
        var catalog = BookStyles.Catalog( target.Book );
        var ids = await dialogs.ExportAsync( catalog );
        if ( ids is not { IsEmpty: false } chosen )
            return;
        var path = await host.SaveLibraryPathAsync();
        if ( path is null )
            return;
        if ( !IsCurrent( target ) )
        {
            host.Report( FormattingText.BookStyleTargetChanged );
            return;
        }

        NamedStyle[] styles = [ .. catalog.Where( style => chosen.Contains( style.Id ) ) ];
        await host.WriteLibraryAsync( styles, path, FormattingText.Format( FormattingText.StyleLibraryExported, styles.Length, Path.GetFileName( path ) ) );
    }

    /// <summary>
    /// Reads a picked style library, previews each definition's collision with the book and imports the chosen mapping in one
    /// undoable step. An unreadable library or a cancelled choice leaves every definition as it was.
    /// </summary>
    public Task ImportAsync() => host.RunAsync( async work =>
    {
        var target = Capture();
        var path = await host.PickLibraryAsync( FormattingText.RibbonImportStyleLibrary );
        if ( path is null || !work.IsCurrent )
            return;
        var library = StyleLibrary.Parse( await host.ReadLibraryAsync( path, work.Token ) );
        var entries = host.Session.PreviewStyleImport( library );
        var actions = await dialogs.ImportAsync( entries );
        if ( actions is not { } chosen || !StillCurrent( work, target ) )
            return;

        var saved = await host.Session.ImportStylesAsync( [ .. entries.Zip( chosen ) ], work.Token );
        await CompleteAsync( target, FormattingText.Format( FormattingText.StylesImported, saved, Path.GetFileName( path ) ) );
    } );

    /// <summary>Removes the unused styles the user approves; uncertain references keep every style unless approved one by one.</summary>
    public Task RemoveUnusedAsync() => host.RunAsync( async work =>
    {
        var target = Capture();
        var unused = BookStyles.FindUnused( target.Book );
        if ( unused.Styles.IsEmpty )
        {
            host.Report( FormattingText.NoUnusedStyles );
            return;
        }

        var removal = await dialogs.RemoveUnusedAsync( unused );
        if ( removal is null || removal.Ids.IsEmpty || !StillCurrent( work, target ) )
            return;

        await host.Session.RemoveUnusedStylesAsync( removal.Ids, removal.AcceptUncertain, work.Token );
        if ( removal.Ids.Contains( host.SelectedStyleId ) )
        {
            host.SelectedStyleId = BookStyles.BodyId;
        }

        await CompleteAsync( target, FormattingText.Format( FormattingText.UnusedStylesRemoved, removal.Ids.Length ) );
    } );

    public Task ThemesAsync() => host.RunAsync( async work =>
    {
        var target = Capture();
        var change = await dialogs.ThemesAsync( new( BookThemes.Catalog( target.Book ), BookThemes.Capture( target.Book, FormattingText.NewBookTheme ) ) );
        if ( change is null || !StillCurrent( work, target ) )
            return;

        await host.Session.ChangeBookThemeAsync( change, work.Token );
        var message = change.Operation switch
        {
            BookThemeOperation.Apply => FormattingText.BookThemeApplied,
            BookThemeOperation.Save => FormattingText.BookThemeSaved,
            _ => FormattingText.BookThemeDeleted
        };
        await CompleteAsync( target, message );
    } );

    private StyleCatalogRequest Catalog( Target target ) => new( BookStyles.Catalog( target.Book ), host.SelectedStyleId );

    /// <summary>Whether a confirmed answer still belongs to the latest operation and the book it was given for; otherwise says so.</summary>
    private bool StillCurrent( LatestOperation.Ticket work, Target target )
    {
        if ( !work.IsCurrent )
            return false;
        if ( IsCurrent( target ) )
            return true;
        host.Report( FormattingText.BookStyleTargetChanged );
        return false;
    }
}
