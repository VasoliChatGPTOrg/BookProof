namespace Vipl.BookProof.RichContent;

/// <summary>Confirms the index term for the selected occurrence and names the index document and the entry's existing locators.</summary>
public sealed class IndexEntryDialog : DialogView
{
    public IndexEntryDialog( SourceIndexTarget target )
    {
        Title = RichContentText.RibbonIndexEntry;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var term = Forms.TextField( "IndexEntryTerm", target.Term, RichContentText.IndexTerm );
        var add = Forms.Register( "IndexEntryAdd", Forms.PrimaryButton( RichContentText.AddIndexEntry, () => term.Text?.Trim() ) );
        term.TextChanged += ( _, _ ) => add.IsEnabled = !string.IsNullOrWhiteSpace( term.Text );
        var detail = target.ExistingEntry
            ? ControlsText.Format( RichContentText.IndexEntryExisting, target.IndexPath, target.Locators )
            : ControlsText.Format( RichContentText.IndexEntryNew, target.IndexPath );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( detail ) ], add, term );
    }
}
