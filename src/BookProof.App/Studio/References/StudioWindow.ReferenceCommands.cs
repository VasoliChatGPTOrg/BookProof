namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Registers the References, citation, bibliography and Zotero commands with their availability (TD-85, #638): the family
    /// registers from its own partial, as every other family does, instead of inline in the shell's command list.
    /// </summary>
    private void RegisterReferenceCommands()
    {
        _commandRouter.Register( "import-references", ImportReferencesAsync, () => OperatingSystem.IsBrowser() ? UiText.ReferenceImportDesktopOnly : null );
        _commandRouter.Register( "add-citation", AddCitationAsync, CitationRecordsUnavailable );
        _commandRouter.Register( "link-citation", LinkExistingCitationAsync, CitationRecordsUnavailable );
        RegisterZoteroCommands();
        RegisterReferenceUsageCommand();
        RegisterSourceCoordinatesCommand();
        RegisterReferenceLocatorsCommand();
        RegisterEditionComparisonCommand();
        _commandRouter.Register( "unlink-citations", UnlinkCitationsAsync, UnlinkCitationsUnavailable );
        _commandRouter.Register( "edit-citation", EditCitationAsync, EditCitationUnavailable );
        _commandRouter.Register( "citation-style", ChooseCitationStyleAsync, RevisionUnavailable );
        _commandRouter.Register( InsertBibliographyCommand, InsertBibliographyAsync, InsertBibliographyUnavailable );
        _commandRouter.Register( BibliographySettingsCommand, EditBibliographySettingsAsync, RevisionUnavailable );
        _commandRouter.Register( RefreshCitationsCommand, RefreshCitationsAsync, RefreshCitationsUnavailable );
    }

    partial void RegisterZoteroCommands();

    partial void ShowZoteroWebState();
}
