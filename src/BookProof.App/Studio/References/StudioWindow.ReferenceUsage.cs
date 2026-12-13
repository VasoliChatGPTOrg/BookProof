namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Shows the library's records with the places of the committed revision that cite them (#467) and opens the chosen
    /// place in Code with the cited text selected. A place is opened only while the book and library it was read from are current.
    /// </summary>
    private async Task ShowReferenceUsageAsync()
    {
        ReferenceUsageNavigation navigation = new( () => _closed ? null : Session );
        var message = await navigation.ShowAsync( usage => _runtime.ReferenceDialogs.ReferenceUsageAsync( this, usage ),
            RevealReferenceRangeAsync,
            ( anchor, current ) => OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, anchor.Path, anchor.ElementId ), current ) );
        if ( message is not null )
        {
            GlobalStatus.Text = message;
        }
    }
}
