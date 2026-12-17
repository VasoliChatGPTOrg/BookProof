using Vipl.BookProof.References.Localization;
using System.Globalization;
using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #659 and #394: command preview and confirmation are bound to the starting editor and library.
    // #659 and #394: the command must recheck editability after the preview, even if the two sessions share a project.
    [ Fact( DisplayName = "Citation refresh refuses a switched session a read-only target and cancellation during preview" ) ]
    public async Task RefreshContext()
    {
        var ( session, buffer ) = await RefreshSession();
        var active = session;
        var before = buffer.Draft;
        var history = session.HistoryCount;
        var library = session.Project.Citations;
        string? reason = null;
        Action change = () => active = new( session.Project );
        var previews = 0;
        var workflow = new CitationRefreshWorkflow( () => active, () => reason, Preview );
        Assert.True( await workflow.RunAsync( ct: TestContext.Current.CancellationToken ) == default );
        Assert.True( active != session && active.HistoryCount == 0 && active.Project.Citations == library );
        active = session;
        change = () => reason = ReferenceUiText.RefreshCitationsRevisionOnly;
        var blocked = await workflow.RunAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !blocked.Applied && blocked.Message == ReferenceUiText.RefreshCitationsRevisionOnly );
        Assert.True( await workflow.RunAsync( ct: TestContext.Current.CancellationToken ) == blocked && previews == 2 );
        reason = null;
        using var stop = new CancellationTokenSource();
        change = stop.Cancel;
        var cancelled = workflow.RunAsync( stop.Token );
        try
        {
            await cancelled;
        }
        catch ( OperationCanceledException ) when ( stop.IsCancellationRequested )
        {
        }

        Assert.True( cancelled.IsCanceled && previews == 3 );
        Assert.True( session.HistoryCount == history && session.Project.Citations == library && buffer.Draft == before && !buffer.Modified );
        return;
        Task<bool?> Preview( CitationRefreshPlan plan )
        {
            Assert.Equal( "[1]", plan.Changes.Single().After );
            previews ++;
            change();
            return Task.FromResult<bool?>( true );
        }
    }

    // #659 moves #394's offline preview, stale library refusal and atomic Apply into References. Core still owns Undo.
    [ Fact( DisplayName = "Offline citation refresh rechecks the library applies once and undoes generated text" ) ]
    public async Task RefreshApplication()
    {
        var ( session, buffer ) = await RefreshSession();
        var before = buffer.Draft;
        var library = session.Project.Citations;
        var history = session.HistoryCount;
        var apply = false;
        var refresh = new CitationRefreshWorkflow( () => session, () => null, _ => Task.FromResult<bool?>( apply ) );
        Assert.True( await refresh.RunAsync( ct: TestContext.Current.CancellationToken ) == default
            && session.HistoryCount == history
            && buffer.Draft == before );
        apply = true;
        var result = await refresh.RunAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( result.Applied && result.Message == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.RefreshCitationsApplied, 1, 1 ) );
        Assert.True( buffer.Draft.Contains( "[1]", StringComparison.Ordinal ) && session.HistoryCount == history + 1 );
        var unchanged = await refresh.RunAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !unchanged.Applied && unchanged.Message == ReferenceUiText.RefreshCitationsUpToDate && session.HistoryCount == history + 1 );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == before && session.Project.Citations.HasSameContent( library ) );
        var stale = new CitationRefreshWorkflow( () => session,
            () => null,
            _ =>
        {
            var current = session.Project.Citations;
            session.ChangeCitations( current, current with
            {
                StyleLocale = "sr-Latn-RS"
            } );
            return Task.FromResult<bool?>( true );
        } );
        var refused = await stale.RunAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( !refused.Applied && refused.Message == ReferencesErrors.CitationLibraryChanged && buffer.Draft == before );
    }

    private static async Task<( EditingSession Session, SourceBuffer Buffer )> RefreshSession()
    {
        const string chapter = "cited.xhtml";
        var book = await ChapterBook( ( chapter, "<p>See <span id='bookproof-citation-1'>(Žić, 2024)</span>.</p>" ) );
        var ( session, buffer, _ ) = CitationLinkSession( chapter, book );
        var library = session.Project.Citations;
        CitationOccurrence occurrence = new( Guid.NewGuid(), CitationOwnership.Generated, new( chapter, "bookproof-citation-1", "(Žić, 2024)" ), [ new( library.Items[ 0 ].Key ) ] );
        session.ChangeCitations( library, CitationStyleCatalog.Choose( library with
        {
            Occurrences = [ occurrence ]
        }, BundledStyle( IeeeStyleId ) ) );
        session.MarkSaved();
        return ( session, buffer );
    }
}
