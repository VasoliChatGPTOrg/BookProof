namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ReferenceHost ReferenceWork => field ??= new( this );

    private ReferenceMarks ReferenceMarks => field ??= new( ReferenceWork );

    private CitationCommands<Window> Citations => field ??= new( ReferenceWork, _runtime.ReferenceDialogs, _runtime.LocalReferences );

    private ReferenceNavigationCommands<Window> ReferencePlaces => field ??= new( ReferenceWork, _runtime.ReferenceDialogs, ReferenceMarks );

    private SourcesPanel ReferenceSources => field ??= _owned.Add( new SourcesPanel( ReferenceWork, _names ) );

    // TD-85 and #659. Keep provider registration optional and preserve the original order of the offline commands.
    partial void RegisterReferenceCommands()
    {
        SessionViews.Add( ForgetReferenceMarks, RedrawReferenceMarks );
        SessionViews.Add( ResetReferenceSources );
        ReferenceCommandBindings references = new( () => _closed ? null : Session, ContentEditingUnavailable,
            PdfUnavailable, () => PdfFocused, OperatingSystem.IsBrowser(), UiText.Lookup );
        references.RegisterLibrary( _commandRouter.Register, Citations.ImportAsync, Citations.AddAsync, Citations.LinkAsync );
        RegisterZoteroCommands();
        references.RegisterTools( _commandRouter.Register,
            new( ShowReferenceSourcesAsync, ReferencePlaces.ShowSourceCoordinatesAsync, ReferencePlaces.ShowLocatorsAsync, ReferencePlaces.CompareEditionsAsync ),
            new( Citations.UnlinkAsync, Citations.EditAsync, Citations.ChooseStyleAsync, Citations.InsertBibliographyAsync, Citations.EditBibliographySettingsAsync,
                () => Citations.RefreshAsync( references.RefreshUnavailable ) ) );
        references.RegisterPlaces( _commandRouter.RegisterPrefix, new( ReferencePlaces.OpenPlaceAsync, Citations.AddAsync, Citations.EditAsync, Citations.UnlinkAsync ) );
    }

    partial void RegisterZoteroCommands();

    private void ForgetReferenceMarks() => ReferenceMarks.Forget();

    private void RedrawReferenceMarks() => ReferenceMarks.RedrawShown();

    private async Task ShowReferenceSourcesAsync()
    {
        await FocusToolAsync( ReferencesModule.SourcesPane );
        ReferenceSources.FocusSearch();
    }

    private void ResetReferenceSources() => ReferenceSources.Reset();
}
