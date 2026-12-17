using System.Globalization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // #392, #393 and #659. The settings commands share the preview and Undo policy of the package.
    // #392 and #659. Saving either choice changes only the project setting as a single Undo step.
    [ Fact( DisplayName = "Citation style and bibliography settings save independently as one Undo step each" ) ]
    public async Task ProjectSettings()
    {
        var ( session, original ) = await StyledCitationSession();
        var history = session.HistoryCount;
        var workflow = new CitationSettingsWorkflow( () => session );
        var choice = BundledStyle( IeeeStyleId, "sr-Latn-RS" );
        var message = await workflow.ChooseStyleAsync( options =>
        {
            Assert.True( options.CanChoose( choice ) && options.Search( "IEEE" ).Contains( choice.Option ) );
            return Task.FromResult<CitationStyleChoice?>( choice );
        },
            CancellationToken.None );
        Assert.True( message == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.CitationStyleChanged, choice.Option.Title ) );
        var styled = session.Project.Citations;
        Assert.True( styled.Style == IeeeStyleId && styled.StyleLocale == choice.Locale && session.HistoryCount == history + 1 );
        var changed = await workflow.EditBibliographyAsync( ( saved, style, items ) =>
        {
            Assert.True( saved == BibliographyPreview.Settings( styled ) && style.Option == choice.Option && items.SequenceEqual( original.Items ) );
            return Task.FromResult<BibliographySettings?>( saved with
            {
                Heading = "Izvori"
            } );
        },
            CancellationToken.None );
        Assert.True( changed == ReferenceUiText.BibliographySettingsChanged && session.HistoryCount == history + 2 );
        Assert.True( session.Project.Citations.Bibliography?.Heading == "Izvori" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.HasSameContent( styled ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.HasSameContent( original ) );
    }

    // #392, #648 and #659. Changing the revision can retain the exact citation library.
    // The preview must still belong to the original book, even for an empty library.
    [ Fact( DisplayName = "Citation settings cannot follow a replacement revision to its library" ) ]
    public async Task ReplacedSettingsTarget()
    {
        EditingSession session = new( new()
        {
            After = await LocatorBook()
        } );
        var original = session.Project.Citations;
        var workflow = new CitationSettingsWorkflow( () => session );
        var next = await LocatorBook();
        var styleMessage = await workflow.ChooseStyleAsync( _ =>
        {
            session.SetBook( BookSide.Revision, next );
            return Task.FromResult<CitationStyleChoice?>( BundledStyle( IeeeStyleId ) );
        }, CancellationToken.None );
        Assert.True( styleMessage is null && ReferenceEquals( original, session.Project.Citations ) && !session.CanUndo );
        var different = await LocatorBook();
        var bibliographyMessage = await workflow.EditBibliographyAsync( ( _, _, _ ) =>
        {
            session.SetBook( BookSide.Revision, different );
            return Task.FromResult<BibliographySettings?>( new( "Izvori" ) );
        }, CancellationToken.None );
        Assert.True( bibliographyMessage is null && ReferenceEquals( original, session.Project.Citations ) && !session.CanUndo );
        Assert.True( ReferenceEquals( different, session.Project.After ) );
    }

    // #648. Replacing the session, cancelling a preview or dismissing a dialog never saves a choice.
    [ Fact( DisplayName = "Closing, switching and cancelling citation settings leave the project unchanged" ) ]
    public async Task DismissedSettings()
    {
        var ( session, original ) = await StyledCitationSession();
        var version = session.ChangeVersion;
        var active = session;
        var workflow = new CitationSettingsWorkflow( () => active );
        Assert.True( await workflow.ChooseStyleAsync( _ => Task.FromResult<CitationStyleChoice?>( null ), CancellationToken.None ) is null );
        var switched = await workflow.EditBibliographyAsync( ( _, _, _ ) =>
        {
            active = new( session.Project );
            return Task.FromResult<BibliographySettings?>( new( "Izvori" ) );
        }, CancellationToken.None );
        Assert.True( switched is null );
        active = session;
        using var cancellation = new CancellationTokenSource();
        var pending = workflow.ChooseStyleAsync( async _ =>
        {
            await cancellation.CancelAsync();
            return BundledStyle( IeeeStyleId );
        }, cancellation.Token );
        try
        {
            await pending;
        }
        catch ( OperationCanceledException ) when ( cancellation.IsCancellationRequested )
        {
        }

        Assert.True( pending.IsCanceled );
        Assert.True( session.ChangeVersion == version && ReferenceEquals( original, session.Project.Citations ) );
    }
}
