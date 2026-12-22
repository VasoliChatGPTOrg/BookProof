namespace Vipl.BookProof.References;

/// <summary>Only the host knows the command registry and the native selection. Offline references have no provider dependency.</summary>
public delegate void RegisterReferenceCommand( string id, Func<Task> action, Func<string?> unavailable );

/// <summary>Registers a command for every ID with a prefix. The action receives the whole ID.</summary>
public delegate void RegisterReferencePrefix( string prefix, Func<string, Task> action, Func<string?> unavailable );

/// <summary>What the Sources pane asks for one record or one citation, each named by its ID (#467).</summary>
public sealed record ReferencePlaceActions( Func<string, Task> Open, Func<string, Task> Cite, Func<Guid, Task> Edit, Func<Guid, Task> Unlink );

public sealed record ReferenceNavigationActions( Func<Task> Usage, Func<Task> Coordinates, Func<Task> Locators, Func<Task> Compare );

public sealed record CitationEditingActions( Func<Task> Unlink, Func<Task> Edit, Func<Task> Style, Func<Task> Bibliography,
    Func<Task> Settings, Func<Task> Refresh );

public sealed class ReferenceCommandBindings( Func<EditingSession?> current, Func<string?> editingUnavailable,
    Func<string?> pdfUnavailable, Func<bool> pdfFocused, bool browser, Func<string, string> text )
{
    public const string Import = "import-references";
    public const string Add = "add-citation";
    public const string Link = "link-citation";
    public const string Unlink = "unlink-citations";
    public const string Edit = "edit-citation";
    private const string Style = "citation-style";
    public const string Bibliography = "insert-bibliography";
    private const string Settings = "bibliography-settings";
    public const string Refresh = "refresh-citations";
    private const string Usage = "reference-usage";
    public const string AddPrefix = Add + ":";
    public const string EditPrefix = Edit + ":";
    public const string UnlinkPrefix = Unlink + ":";
    public const string UsagePrefix = Usage + ":";

    /// <summary>Stands for the generated bibliography after <see cref="UsagePrefix"/>, where a citation has its ID.</summary>
    public const string BibliographyPlace = "bibliography";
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
        register( Usage, navigation.Usage, LibraryPlaceUnavailable );
        register( Coordinates, navigation.Coordinates, () => RevisionUnavailable() ?? pdfUnavailable() );
        register( Locators, navigation.Locators, SchemeUnavailable );
        register( Compare, navigation.Compare, SchemeUnavailable );
        register( Unlink, citations.Unlink, LinkedPlaceUnavailable );
        register( Edit, citations.Edit, () => EditorUnavailable() ?? LinksUnavailable() );
        register( Style, citations.Style, RevisionUnavailable );
        register( Bibliography, citations.Bibliography, BibliographyUnavailable );
        register( Settings, citations.Settings, RevisionUnavailable );
        register( Refresh, citations.Refresh, RefreshUnavailable );
    }

    /// <summary>
    /// The commands of the Sources pane (#467). They need no caret at a citation, so one is edited and unlinked while the original or
    /// another document is active.
    /// </summary>
    public void RegisterPlaces( RegisterReferencePrefix register, ReferencePlaceActions places )
    {
        Place( UsagePrefix, places.Open, LibraryPlaceUnavailable );
        Place( AddPrefix, places.Cite, CitationUnavailable );
        Place( EditPrefix, citation => places.Edit( Guid.Parse( citation ) ), LinkedPlaceUnavailable );
        Place( UnlinkPrefix, citation => places.Unlink( Guid.Parse( citation ) ), LinkedPlaceUnavailable );
        return;

        void Place( string prefix, Func<string, Task> action, Func<string?> unavailable ) => register( prefix, id => action( id[ prefix.Length .. ] ), unavailable );
    }

    private string? LibraryPlaceUnavailable() => RevisionUnavailable() ?? LibraryUnavailable();

    private string? LinkedPlaceUnavailable() => RevisionUnavailable() ?? LinksUnavailable();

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
        return pdfFocused() || session.Workspace.ActiveSide != BookSide.Revision || session.ActiveBuffer is { ReadOnly: true }
            ? ReferenceUiText.RefreshCitationsRevisionOnly : null;
    }
}
