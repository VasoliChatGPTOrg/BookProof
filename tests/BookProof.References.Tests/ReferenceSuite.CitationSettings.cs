using System.Globalization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite
{
    // #392 and #659. Saving either choice changes only the project setting as a single Undo step.
    private static async Task ProjectSettings()
    {
        var ( session, original ) = await StyledCitationSession();
        var history = session.HistoryCount;
        var workflow = new CitationSettingsWorkflow( () => session );
        var choice = BundledStyle( IeeeStyleId, "sr-Latn-RS" );
        var message = await workflow.ChooseStyleAsync( options =>
        {
            Check( options.CanChoose( choice ) && options.Search( "IEEE" ).Contains( choice.Option ) );
            return Task.FromResult<CitationStyleChoice?>( choice );
        },
            CancellationToken.None );
        Check( message == string.Format( CultureInfo.CurrentCulture, ReferenceUiText.CitationStyleChanged, choice.Option.Title ) );
        var styled = session.Project.Citations;
        Check( styled.Style == IeeeStyleId && styled.StyleLocale == choice.Locale && session.HistoryCount == history + 1 );

        var changed = await workflow.EditBibliographyAsync( ( saved, style, items ) =>
        {
            Check( saved == BibliographyPreview.Settings( styled ) && style.Option == choice.Option && items.SequenceEqual( original.Items ) );
            return Task.FromResult<BibliographySettings?>( saved with
            {
                Heading = "Izvori"
            } );
        },
            CancellationToken.None );
        Check( changed == ReferenceUiText.BibliographySettingsChanged && session.HistoryCount == history + 2 );
        Check( session.Project.Citations.Bibliography?.Heading == "Izvori" );
        await session.UndoAsync();
        Check( session.Project.Citations.HasSameContent( styled ) );
        await session.UndoAsync();
        Check( session.Project.Citations.HasSameContent( original ) );
    }

    // #392, #648 and #659. Changing the revision can retain the exact citation library.
    // The preview must still belong to the original book, even for an empty library.
    private static async Task ReplacedSettingsTarget()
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
        },
            CancellationToken.None );
        Check( styleMessage is null && ReferenceEquals( original, session.Project.Citations ) && !session.CanUndo );

        var different = await LocatorBook();
        var bibliographyMessage = await workflow.EditBibliographyAsync( ( _, _, _ ) =>
        {
            session.SetBook( BookSide.Revision, different );
            return Task.FromResult<BibliographySettings?>( new( "Izvori" ) );
        },
            CancellationToken.None );
        Check( bibliographyMessage is null && ReferenceEquals( original, session.Project.Citations ) && !session.CanUndo );
        Check( ReferenceEquals( different, session.Project.After ) );
    }

    // #648. Replacing the session, cancelling a preview or dismissing a dialog never saves a choice.
    private static async Task DismissedSettings()
    {
        var ( session, original ) = await StyledCitationSession();
        var version = session.ChangeVersion;
        var active = session;
        var workflow = new CitationSettingsWorkflow( () => active );
        Check( await workflow.ChooseStyleAsync( _ => Task.FromResult<CitationStyleChoice?>( null ), CancellationToken.None ) is null );
        var switched = await workflow.EditBibliographyAsync( ( _, _, _ ) =>
        {
            active = new( session.Project );
            return Task.FromResult<BibliographySettings?>( new( "Izvori" ) );
        },
            CancellationToken.None );
        Check( switched is null );

        active = session;
        using var cancellation = new CancellationTokenSource();
        var pending = workflow.ChooseStyleAsync( async _ =>
        {
            await cancellation.CancelAsync();
            return BundledStyle( IeeeStyleId );
        },
            cancellation.Token );
        try
        {
            await pending;
        }
        catch ( OperationCanceledException ) when ( cancellation.IsCancellationRequested )
        {
        }
        Check( pending.IsCanceled );
        Check( session.ChangeVersion == version && ReferenceEquals( original, session.Project.Citations ) );
    }
}
