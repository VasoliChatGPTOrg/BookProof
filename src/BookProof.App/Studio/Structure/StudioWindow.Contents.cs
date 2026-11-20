using System.Xml;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterContentsCommands() => _commandRouter.Register( "toc", EditTableOfContentsAsync, ContentsUnavailable );

    private string? ContentsUnavailable()
    {
        if ( Session.Project.After is not { } revision || TableOfContents.NavigationPath( revision ) is not { } path )
            return UiText.OpenAnEPUBRevisionWithANavigationDocument;
        return Session.FindBuffer( BookSide.Revision, path ) is { Modified: true } ? UiText.ApplyOrDiscardTheNavigationDraftFirst : null;
    }

    /// <summary>
    /// Edits the table of contents of the revision's navigation document. The dialog describes every entry against
    /// the revision as it changes, and the applied table is one undoable transaction.
    /// </summary>
    private async Task EditTableOfContentsAsync()
    {
        if ( ContentsUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var revision = session.Project.After!;
        TocForm current;
        try
        {
            current = TableOfContents.Read( revision );
        }
        catch ( Exception error ) when ( error is InvalidDataException or XmlException )
        {
            GlobalStatus.Text = UiText.Format( UiText.TableOfContentsCouldNotBeChanged, error.Message );
            return;
        }

        var request = new TocDialogRequest( current, entries => TableOfContents.Rows( revision, current, entries ), TableOfContents.Targets( revision, current.NavigationPath ) );
        var changed = await Dialogs.TableOfContentsAsync( this, request );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.Entries.SequenceEqual( current.Entries ) )
        {
            GlobalStatus.Text = UiText.TableOfContentsUnchanged;
            return;
        }

        try
        {
            await session.EditTableOfContentsAsync( changed );
        }
        catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
        {
            GlobalStatus.Text = UiText.Format( UiText.TableOfContentsCouldNotBeChanged, error.Message );
            return;
        }

        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.TableOfContentsChanged;
    }
}
