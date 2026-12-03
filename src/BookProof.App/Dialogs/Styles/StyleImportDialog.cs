namespace Vipl.BookProof.App.Dialogs;

/// <summary>
/// Shows each library definition with its collision and lets the user choose its action. Colliding definitions start as
/// copies, so the existing definitions stay unless the user chooses to replace or skip.
/// </summary>
internal sealed class StyleImportDialog : StudioDialog
{
    internal StyleImportDialog( ImmutableArray<StyleImportEntry> entries )
    {
        Title = UiText.RibbonImportStyleLibrary;
        Classes.Add( "studio-style-merge-dialog" );
        var choices = entries.Select( ( entry, index ) => ChoiceField( "StyleImport-" + index,
            [ .. entry.Actions.Select( action => new DialogOption<StyleImportAction>( action, ActionName( action ) ) ) ],
            entry.DefaultAction,
            BookStyles.DisplayName( entry.Style ) ) ).ToArray();
        var import = PrimaryButton( UiText.StyleImportAction, () => choices.Select( choice => ( ( DialogOption<StyleImportAction> ) choice.SelectedItem! ).Value ).ToImmutableArray() );
        Register( "StyleImportConfirm", import );
        var rows = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        foreach ( var ( entry, choice ) in entries.Zip( choices ) )
        {
            rows.Children.Add( StudioControls.WrappedText( Describe( entry ) ) );
            rows.Children.Add( choice );
        }

        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.StyleImportHelp ) ], import, rows );
    }

    private static string ActionName( StyleImportAction action ) => action switch
    {
        StyleImportAction.Add => UiText.StyleImportAdd,
        StyleImportAction.Replace => UiText.StyleImportReplace,
        StyleImportAction.Copy => UiText.StyleImportCopy,
        _ => UiText.StyleImportSkip
    };

    private static string Describe( StyleImportEntry entry )
    {
        var name = UiText.Format( UiText.UnusedStyleRow, BookStyles.DisplayName( entry.Style ), entry.Style.Selector );
        var collision = entry.SameIdentity ?? entry.SameName ?? entry.SameClass;
        return collision is null ? name : UiText.Format( UiText.StyleImportCollision, name, BookStyles.DisplayName( collision ) );
    }
}
