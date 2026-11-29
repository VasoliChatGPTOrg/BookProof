using BookProof.Core.Localization;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string BookThemesCommand = "book-themes";

    private sealed record StyleManagementContext( EditingSession Session, Book Book, long Version, ParagraphSelection? Selection );

    private StyleManagementContext CaptureStyleManagement() => new( Session,
        Session.Project.After ?? throw new BookOperationRefusedException( UiText.OpenARevisionEPUBFirst ),
        Session.ChangeVersion, StyleSelection );

    private bool StyleManagementCurrent( StyleManagementContext context ) => !_closed && ReferenceEquals( Session, context.Session )
        && ReferenceEquals( context.Book, Session.Project.After ) && context.Version == Session.ChangeVersion;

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
        var selected = await Dialogs.StyleAsync( this, style, create );
        if ( selected is null || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }
        await Session.ModifyStyleAsync( selected, work.Token );
        _selectedStyleId = selected.Id;
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.SavedStyleReusableCSS, BookStyles.DisplayName( selected ), selected.Selector ) );
    } );

    private Task DeleteNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        await Session.DeleteStyleAsync( id, work.Token );
        if ( _selectedStyleId == id )
        {
            _selectedStyleId = BookStyles.BodyId;
        }
        await CompleteStyleManagementAsync( context, UiText.NamedStyleDeleted );
    } );

    /// <summary>Renames a style after the user confirms its new name; its selector and the book's references stay unchanged.</summary>
    private Task RenameNamedStyleAsync( string id ) => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var style = BookStyles.Catalog( context.Book ).FirstOrDefault( entry => entry.Id == id ) ?? throw new BookOperationRefusedException( ErrorText.TheNamedStyleNoLongerExists );
        var name = await Dialogs.RenameStyleAsync( this, style );
        if ( string.IsNullOrWhiteSpace( name ) || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        await Session.RenameStyleAsync( id, name, work.Token );
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StyleRenamed, name.Trim(), style.Selector ) );
    } );

    /// <summary>
    /// Replaces one style's class with another's on the elements of the book or the active document that the user previewed.
    /// The preview is computed again on confirmation, and pending drafts in the scope block the replacement.
    /// </summary>
    private Task ReplaceStyleAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var activePath = State.ActiveSide == BookSide.Revision && State.ActivePath is { } path && context.Book.FindDocument( path ) is not null ? path : null;
        var choice = await Dialogs.StyleReplacementAsync( this, BookStyles.Catalog( context.Book ), _selectedStyleId, activePath, Session.PreviewStyleReplacement );
        if ( choice is null || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        var preview = Session.PreviewStyleReplacement( choice.SourceId, choice.TargetId, choice.Path );
        await Session.ReplaceStyleAsync( preview, work.Token );
        await CompleteStyleManagementAsync( context, UiText.Format( UiText.StyleReplaced, preview.Replaced, BookStyles.DisplayName( preview.Source ), BookStyles.DisplayName( preview.Target ) ) );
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

        var removal = await Dialogs.UnusedStylesAsync( this, unused );
        if ( removal is null || removal.Ids.IsEmpty || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }

        await Session.RemoveUnusedStylesAsync( removal.Ids, removal.AcceptUncertain, work.Token );
        if ( removal.Ids.Contains( _selectedStyleId ) )
        {
            _selectedStyleId = BookStyles.BodyId;
        }

        await CompleteStyleManagementAsync( context, UiText.Format( UiText.UnusedStylesRemoved, removal.Ids.Length ) );
    } );

    private Task ManageBookThemesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var context = CaptureStyleManagement();
        var book = Session.Project.After!;
        var request = new BookThemeRequest( BookThemes.Catalog( book ), BookThemes.Capture( book, UiText.NewBookTheme ) );
        var change = await Dialogs.BookThemesAsync( this, request );
        if ( change is null || !work.IsCurrent )
            return;
        if ( !StyleManagementCurrent( context ) )
        {
            GlobalStatus.Text = UiText.BookStyleTargetChanged;
            return;
        }
        await Session.ChangeBookThemeAsync( change, work.Token );
        var message = change.Operation switch
        {
            BookThemeOperation.Apply => UiText.BookThemeApplied,
            BookThemeOperation.Save => UiText.BookThemeSaved,
            _ => UiText.BookThemeDeleted
        };
        await CompleteStyleManagementAsync( context, message );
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
        await RefreshLiveAsync( captureLocations );
        GlobalStatus.Text = message;
    }
}
