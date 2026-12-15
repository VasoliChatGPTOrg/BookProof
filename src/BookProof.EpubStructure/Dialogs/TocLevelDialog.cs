namespace Vipl.BookProof.EpubStructure;

/// <summary>Chooses the deepest heading level a generated table of contents includes.</summary>
public sealed class TocLevelDialog : DialogView
{
    private const int DefaultDeepestLevel = 2;

    public TocLevelDialog()
    {
        Title = EpubStructureText.RibbonGenerateToc;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        DialogOption<int>[] levels = [ .. Enumerable.Range( 1, HtmlGrammar.Headings.Length ).Select( level => new DialogOption<int>( level, ControlsText.Format( EpubStructureText.TocHeadingLevels, level ) ) ) ];
        var level = Forms.ChoiceField( "TocDeepestLevel", levels, DefaultDeepestLevel, EpubStructureText.TocDeepestLevel );
        var preview = Forms.PrimaryButton( ControlsText.Preview, () => ( ( DialogOption<int> ) level.SelectedItem! ).Value );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( EpubStructureText.TocGenerationHelp ) ],
            preview,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { Text( EpubStructureText.TocDeepestLevel ), level }
            } );
    }
}
