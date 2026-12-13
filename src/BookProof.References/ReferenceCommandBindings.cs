namespace Vipl.BookProof.References;

/// <summary>Only the host knows the command registry and the native selection. Offline references have no provider dependency.</summary>
public delegate void RegisterReferenceCommand( string id, Func<Task> action, Func<string?> unavailable );

public sealed record ReferenceNavigationActions( Func<Task> Usage, Func<Task> Coordinates, Func<Task> Locators, Func<Task> Compare );

public sealed record CitationEditingActions( Func<Task> Unlink, Func<Task> Edit, Func<Task> Style, Func<Task> Bibliography,
    Func<Task> Settings, Func<Task> Refresh );

public sealed class ReferenceCommandBindings( Func<EditingSession?> current, Func<string?> editingUnavailable,
    Func<string?> pdfUnavailable, Func<bool> pdfFocused, bool browser, Func<string, string> text )
{
    private const string Import = "import-references";
    public const string Add = "add-citation";
    public const string Link = "link-citation";
    public const string Unlink = "unlink-citations";
    public const string Edit = "edit-citation";
    private const string Style = "citation-style";
    public const string Bibliography = "insert-bibliography";
    private const string Settings = "bibliography-settings";
    public const string Refresh = "refresh-citations";
    private const string Usage = "reference-usage";
    private const string Coordinates = "source-coordinates";
    private const string Locators = "reference-locators";
    private const string Compare = "compare-editions";

    public void RegisterLibrary( RegisterReferenceCommand register, Func<Task> import, Func<Task> add, Func<Task> link )
    {
        register( Import, import, ImportUnavailable );
        register( Add, add, CitationUnavailable );
        register( Link, link, CitationUnavailable );
    }

    public void RegisterTools( RegisterReferenceCommand register, ReferenceNavigationActions navigation, CitationEditingActions citations )
    {
        register( Usage, navigation.Usage, () => RevisionUnavailable() ?? LibraryUnavailable() );
        register( Coordinates, navigation.Coordinates, () => RevisionUnavailable() ?? pdfUnavailable() );
        register( Locators, navigation.Locators, SchemeUnavailable );
        register( Compare, navigation.Compare, SchemeUnavailable );
        register( Unlink, citations.Unlink, () => RevisionUnavailable() ?? LinksUnavailable() );
        register( Edit, citations.Edit, () => EditorUnavailable() ?? LinksUnavailable() );
        register( Style, citations.Style, RevisionUnavailable );
        register( Bibliography, citations.Bibliography, BibliographyUnavailable );
        register( Settings, citations.Settings, RevisionUnavailable );
        register( Refresh, citations.Refresh, RefreshUnavailable );
    }

    private string? ImportUnavailable() => current() is null ? text( "WorkspaceNotIncluded" )
        : browser ? ReferenceUiText.ReferenceImportDesktopOnly : null;

    private string? EditorUnavailable() => current() is null ? text( "WorkspaceNotIncluded" ) : editingUnavailable();

    private string? RevisionUnavailable() => current() is not { } session ? text( "WorkspaceNotIncluded" )
        : session.Project.After is null ? text( "OpenARevisionEPUBFirst" ) : null;

    private string? LibraryUnavailable() => current()?.Project.Citations.Items.IsEmpty == false ? null : ReferenceUiText.ImportABibliographicLibraryFirst;

    private string? LinksUnavailable() => current()?.Project.Citations.Occurrences.IsEmpty == false ? null : ReferenceUiText.NoLinkedCitations;

    private string? CitationUnavailable() => EditorUnavailable() ?? LibraryUnavailable();

    private string? SchemeUnavailable() => RevisionUnavailable() ??
        ( current()?.Project.References.Schemes.IsEmpty == false ? null : ReferenceUiText.ReferenceLocatorsNoSchemes );

    private string? BibliographyUnavailable()
    {
        if ( current() is not { } session )
            return text( "WorkspaceNotIncluded" );
        var library = session.Project.Citations;
        var settings = BibliographyPreview.Settings( library );
        if ( settings.Placement == BibliographyPlacement.Caret )
        {
            if ( editingUnavailable() is { } reason )
                return reason;
            if ( session.Project.After?.Documents.Any( document => document.Path == session.Workspace.ActivePath ) != true )
                return ReferenceUiText.BibliographyNeedsReadingOrder;
        }
        else if ( session.Project.After is null )
            return text( "OpenARevisionEPUBFirst" );
        return library.Occurrences.IsEmpty && settings.AdditionalItems.IsEmpty ? ReferenceUiText.BibliographyNeedsRecords : null;
    }

    /// <summary>An Original remains read-only before the first editor opens its buffer. A generated bibliography can refresh without linked citations.</summary>
    public string? RefreshUnavailable()
    {
        if ( current() is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( session.Project.After is null )
            return text( "OpenARevisionEPUBFirst" );
        var state = session.Workspace;
        return pdfFocused() || state.ActiveSide != BookSide.Revision || session.FindBuffer( state.ActiveSide, state.ActivePath ) is { ReadOnly: true }
            ? ReferenceUiText.RefreshCitationsRevisionOnly : null;
    }
}
