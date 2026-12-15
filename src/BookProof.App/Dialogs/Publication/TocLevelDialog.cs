namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>Chooses the deepest heading level a generated table of contents includes.</summary>
internal sealed class TocLevelDialog : StudioDialog
{
    private const int DefaultDeepestLevel = 2;

    internal TocLevelDialog()
    {
        Title = UiText.RibbonGenerateToc;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        DialogOption<int>[] levels = [ .. Enumerable.Range( 1, HtmlGrammar.Headings.Length ).Select( level => new DialogOption<int>( level, UiText.Format( UiText.TocHeadingLevels, level ) ) ) ];
        var level = ChoiceField( "TocDeepestLevel", levels, DefaultDeepestLevel, UiText.TocDeepestLevel );
        var preview = PrimaryButton( ControlsText.Preview, () => ( ( DialogOption<int> ) level.SelectedItem! ).Value );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.TocGenerationHelp ) ],
            preview,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( UiText.TocDeepestLevel ), level }
            } );
    }
}
