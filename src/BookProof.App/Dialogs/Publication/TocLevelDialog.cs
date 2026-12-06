namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>Chooses the deepest heading level a generated table of contents includes.</summary>
internal sealed class TocLevelDialog : StudioDialog
{
    private const int DefaultDeepestLevel = 2;

    internal TocLevelDialog()
    {
        Title = UiText.RibbonGenerateToc;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        DialogOption<int>[] levels = [ .. Enumerable.Range( 1, HtmlGrammar.Headings.Length ).Select( level => new DialogOption<int>( level, UiText.Format( UiText.TocHeadingLevels, level ) ) ) ];
        var level = ChoiceField( "TocDeepestLevel", levels, DefaultDeepestLevel, UiText.TocDeepestLevel );
        var preview = PrimaryButton( UiText.Preview, () => ( ( DialogOption<int> ) level.SelectedItem! ).Value );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.TocGenerationHelp ) ],
            preview,
            new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { StudioControls.Text( UiText.TocDeepestLevel ), level }
            } );
    }
}
