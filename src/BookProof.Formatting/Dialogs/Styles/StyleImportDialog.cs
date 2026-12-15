namespace Vipl.BookProof.Formatting;

/// <summary>
/// Shows each library definition with its collision and lets the user choose its action. Colliding definitions start as
/// copies, so the existing definitions stay unless the user chooses to replace or skip.
/// </summary>
public sealed class StyleImportDialog : DialogView
{
    public StyleImportDialog( ImmutableArray<StyleImportEntry> entries )
    {
        Title = FormattingText.RibbonImportStyleLibrary;
        Classes.Add( StudioClasses.StyleMergeDialog );
        var choices = entries.Select( ( entry, index ) => Forms.ChoiceField( "StyleImport-" + index,
            [ .. entry.Actions.Select( action => new DialogOption<StyleImportAction>( action, ActionName( action ) ) ) ],
            entry.DefaultAction,
            BookStyles.DisplayName( entry.Style ) ) ).ToArray();
        var import = Forms.PrimaryButton( FormattingText.StyleImportAction, () => choices.Select( choice => ( ( DialogOption<StyleImportAction> ) choice.SelectedItem! ).Value ).ToImmutableArray() );
        Forms.Register( "StyleImportConfirm", import );
        var rows = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        foreach ( var ( entry, choice ) in entries.Zip( choices ) )
        {
            rows.Children.Add( WrappedText( Describe( entry ) ) );
            rows.Children.Add( choice );
        }

        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.StyleImportHelp ) ], import, rows );
    }

    private static string ActionName( StyleImportAction action ) => action switch
    {
        StyleImportAction.Add => FormattingText.StyleImportAdd,
        StyleImportAction.Replace => FormattingText.StyleImportReplace,
        StyleImportAction.Copy => FormattingText.StyleImportCopy,
        _ => FormattingText.StyleImportSkip
    };

    private static string Describe( StyleImportEntry entry )
    {
        var name = FormattingText.Format( FormattingText.UnusedStyleRow, BookStyles.DisplayName( entry.Style ), entry.Style.Selector );
        var collision = entry.SameIdentity ?? entry.SameName ?? entry.SameClass;
        return collision is null ? name : FormattingText.Format( FormattingText.StyleImportCollision, name, BookStyles.DisplayName( collision ) );
    }
}
