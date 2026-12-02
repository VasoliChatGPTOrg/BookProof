namespace BookProof.App.Commands;

internal enum RibbonEligibility
{
    Always, Book, Revision, Editable, Selection, Comparison, Table, Image, Footnote
}

internal sealed record RibbonGap( string Id, string Title, string Category, RibbonEligibility Eligibility, int Issue );

/// <summary>
/// Commands that the V8.2 ribbon places before their behavior exists. Each opens the shared notice with its tracked issue;
/// an entry leaves this list in the commit that implements the command.
/// </summary>
internal static class RibbonGaps
{
    internal static RibbonGap[] Create() =>
    [
        new( "pin-document-tab", UiText.PinTab, UiText.Workspace, RibbonEligibility.Book, 422 ),
        new( "split-document-right", UiText.SplitRight, UiText.Workspace, RibbonEligibility.Book, 423 ),
        new( "split-document-down", UiText.SplitDown, UiText.Workspace, RibbonEligibility.Book, 423 ),
        new( "float-document", UiText.FloatDocument, UiText.Workspace, RibbonEligibility.Book, 424 ),
        new( "show-notes", UiText.RibbonShowNotes, UiText.RibbonReferences, RibbonEligibility.Book, 382 ),
        new( "add-citation", UiText.RibbonAddCitation, UiText.RibbonReferences, RibbonEligibility.Editable, 388 ),
        new( "citation-library", UiText.RibbonZoteroLibrary, UiText.RibbonReferences, RibbonEligibility.Book, 387 ),
        new( "edit-citation", UiText.RibbonEditCitation, UiText.RibbonReferences, RibbonEligibility.Editable, 389 ),
        new( "link-citation", UiText.RibbonLinkExistingCitation, UiText.RibbonReferences, RibbonEligibility.Editable, 390 ),
        new( "insert-bibliography", UiText.RibbonBibliography, UiText.RibbonReferences, RibbonEligibility.Editable, 393 ),
        new( "citation-style", UiText.RibbonCitationStyle, UiText.RibbonReferences, RibbonEligibility.Book, 392 ),
        new( "bibliography-settings", UiText.RibbonBibliographySettings, UiText.RibbonReferences, RibbonEligibility.Book, 392 ),
        new( "refresh-citations", UiText.RibbonRefreshCitations, UiText.RibbonReferences, RibbonEligibility.Editable, 394 ),
        new( "zotero-connect", UiText.RibbonConnectZotero, UiText.RibbonReferences, RibbonEligibility.Always, 384 ),
        new( "unlink-citations", UiText.RibbonUnlinkCitations, UiText.RibbonReferences, RibbonEligibility.Editable, 395 )
    ];
}
