namespace Vipl.BookProof.App.Dialogs.Source;

/// <summary>Confirms the index term for the selected occurrence and names the index document and the entry's existing locators.</summary>
internal sealed class IndexEntryDialog : StudioDialog
{
    internal IndexEntryDialog( SourceIndexTarget target )
    {
        Title = UiText.RibbonIndexEntry;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var term = TextField( "IndexEntryTerm", target.Term, UiText.IndexTerm );
        var add = Register( "IndexEntryAdd", PrimaryButton( UiText.AddIndexEntry, () => term.Text?.Trim() ) );
        term.TextChanged += ( _, _ ) => add.IsEnabled = !string.IsNullOrWhiteSpace( term.Text );
        var detail = target.ExistingEntry
            ? UiText.Format( UiText.IndexEntryExisting, target.IndexPath, target.Locators )
            : UiText.Format( UiText.IndexEntryNew, target.IndexPath );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( detail ) ], add, term );
    }
}
