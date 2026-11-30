using BookProof.App.Dialogs.Proofing;

internal sealed partial class GuiSuite
{
    private void CheckAutocorrectList()
    {
        var studio = OpenRevision( LinkBook() );
        var book = studio.Session.Project.After!;
        var baseline = Snapshot( book );
        var path = Path.Combine( temp, "replacement-list.tsv" );
        File.WriteAllText( path, "sr-Latn\tknjgia\tknjiga" );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult<string?>( patterns.Contains( "*.tsv" ) ? path : null );
        var ( dialog, command ) = OpenTextDialog<AutocorrectListDialog>( studio, "autocorrect-list" );
        var input = Find<TextBox>( dialog, "AutocorrectRules" );
        var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, UiText.Apply ) );
        input.Text = "en\tteh\tthe\nen\tTEH\tten";
        Check( !apply.IsEnabled && studio.State.AutocorrectRules.Count == 0 );
        input.Text = "en\tteh\tthe";
        Find<Button>( dialog, "AutocorrectImport" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.OwnedWindows.OfType<AutocorrectListDialog>().Any( window => !ReferenceEquals( dialog, window ) ) );
        var preview = studio.OwnedWindows.OfType<AutocorrectListDialog>().Single();
        Check( AutocorrectRule.Parse( Find<TextBox>( preview, "AutocorrectRules" ).Text! ).Count == 2 );
        InvokeTextDialogButton( preview, UiText.Apply, command );
        Check( studio.State.AutocorrectRules.Count == 2 && Preserved( book, baseline ) && studio.Session.HistoryCount == 0 );
        ReopenProject( studio, "autocorrect-list.bookproof" );
        Check( studio.State.AutocorrectRules.Any( rule => rule is { Language: "sr-Latn", Source: "knjgia", Replacement: "knjiga" } ) );
        studio.CloseTestSession();
    }
}
