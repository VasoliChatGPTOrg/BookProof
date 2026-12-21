namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // TD-85 and #659. Keep provider registration optional and preserve the original order of the offline commands.
    partial void RegisterReferenceCommands()
    {
        SessionViews.Add( ForgetReferenceMarks, RedrawShownReferenceMarks );
        ReferenceCommandBindings references = new( () => _closed ? null : Session, ContentEditingUnavailable,
            PdfUnavailable, () => PdfFocused, OperatingSystem.IsBrowser(), UiText.Lookup );
        references.RegisterLibrary( _commandRouter.Register, ImportReferencesAsync, AddCitationAsync, LinkExistingCitationAsync );
        RegisterZoteroCommands();
        references.RegisterTools( _commandRouter.Register,
            new( ShowReferenceUsageAsync, ShowSourceCoordinatesAsync, ShowReferenceLocatorsAsync, ShowEditionComparisonAsync ),
            new( UnlinkCitationsAsync, EditCitationAsync, ChooseCitationStyleAsync, InsertBibliographyAsync, EditBibliographySettingsAsync,
                () => RefreshCitationsAsync( references.RefreshUnavailable ) ) );
    }

    partial void RegisterZoteroCommands();
}
