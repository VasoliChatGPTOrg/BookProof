namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>The wording of the used sources, shared by the dialog and its checks.</summary>
internal static class ReferenceUsageText
{
    internal static string Summary( ReferenceUsage usage ) => UiText.Format( ReferenceUiText.ReferenceUsageSummary, usage.References.Length, usage.Used, usage.Unused, usage.Citations, usage.NotFound );

    internal static string Row( UsedReference reference )
    {
        var record = CitationRecordText.Describe( reference.Item );
        return reference.Locations.IsEmpty ? UiText.Format( ReferenceUiText.ReferenceUsageUnusedRow, record ) : UiText.Format( ReferenceUiText.ReferenceUsageSourceRow, record, reference.Locations.Length );
    }

    /// <summary>A found place with its position in reading order and its own locator, or a lost place with what happened to its text.</summary>
    internal static string Row( ReferenceLocation location )
    {
        var anchor = location.Occurrence.Anchor;
        if ( !location.Found )
            return UiText.Format( ReferenceUiText.ReferenceUsageLostRow, anchor.Path, anchor.Text, Problem( location.Status ) );
        var place = UiText.Format( ReferenceUiText.ReferenceUsageLocationRow, location.Order, anchor.Path, anchor.Text );
        return location.Item is { LocatorType: { } type, LocatorValue: { } value }
            ? UiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, place, CitationRecordText.Locators().FirstOrDefault( locator => locator.Type == type ).Label ?? type, value )
            : place;
    }

    /// <summary>What the record itself states beyond its row: kind, container, identifiers, language and where it was imported from.</summary>
    internal static string Details( BibliographicItem item )
    {
        var metadata = item.Metadata;
        string?[] parts = [ metadata.Type,
            metadata.Container,
            Labelled( "DOI", metadata.Doi ),
            Labelled( "ISBN", metadata.Isbn ),
            Labelled( "ISSN", metadata.Issn ),
            metadata.Language,
            UiText.Format( ReferenceUiText.ReferenceUsageOrigin, item.Key.Provider, item.Key.Library ) ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
        string? Labelled( string label, string? value ) => string.IsNullOrWhiteSpace( value ) ? null : label + " " + value;
    }

    private static string Problem( CitationAnchorStatus status ) => status switch
    {
        CitationAnchorStatus.Ambiguous => ReferenceUiText.ReferenceUsageAmbiguous,
        CitationAnchorStatus.TextChanged => ReferenceUiText.ReferenceUsageTextChanged,
        _ => ReferenceUiText.ReferenceUsageMissing
    };
}

/// <summary>
/// Shows the records of the project's own library with the places of the revision that cite each (#467). Choosing a
/// source lists its places in reading order with their locators and states the record's details; a place whose text
/// is no longer found says so and cannot be opened. The search narrows the records by their own fields. The dialog
/// changes nothing: it closes with the place to open, or with nothing.
/// </summary>
internal sealed class ReferenceUsageDialog : StudioDialog
{
    private readonly ReferenceUsage _usage;
    private readonly ListBox _sources, _locations;
    private readonly TextBox _filter;
    private readonly TextBlock _note, _details;
    private readonly Button _goTo;

    internal ReferenceUsageDialog( ReferenceUsage usage )
    {
        Title = UiText.ReferenceUsageCommandTitle;
        Classes.Add( StudioClasses.ReferenceUsageDialog );
        _sources = WrappedList( "ReferenceUsageSources", ReferenceUiText.ReferenceUsageSources );
        _locations = WrappedList( "ReferenceUsageLocations", ReferenceUiText.ReferenceUsageLocations );
        _usage = usage;
        _filter = TextField( "ReferenceUsageFilter", "", ReferenceUiText.ReferenceUsageFilter );
        _filter.PlaceholderText = ReferenceUiText.ReferenceUsageFilter;
        var body = HeadedPanes( "ReferenceUsage.Columns", StudioClasses.ReferenceUsage, ( ReferenceUiText.ReferenceUsageSources, _sources ), ( ReferenceUiText.ReferenceUsageLocations, _locations ) );
        _note = Register( "ReferenceUsageNote", WrappedText( "" ) );
        _details = Register( "ReferenceUsageDetails", WrappedText( "" ) );
        _goTo = ActionButton( "ReferenceUsageGoTo", ReferenceUiText.ReferenceUsageGoTo, () => Close( Chosen ) );
        var close = ActionButton( "ReferenceUsageClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        Content = ChoiceForm(
            [
                DialogTitle( UiText.ReferenceUsageCommandTitle ),
                WrappedText( ReferenceUiText.ReferenceUsageHelp ),
                Register( "ReferenceUsageSummary", WrappedText( ReferenceUsageText.Summary( usage ) ) ),
                _filter,
                _details,
                _note
            ],
            body,
            close,
            _goTo );
        _sources.SelectionChanged += ( _, _ ) => ShowLocations();
        _locations.SelectionChanged += ( _, _ ) => _goTo.IsEnabled = Chosen is { Found: true };

        // The text property is followed directly: the text-changed event is raised later, after the list was read.
        _filter.WhenTextChanges( ShowSources );
        ShowSources();
    }

    /// <summary>Lists the records the search matches and chooses the first cited one, so its places are in view at once.</summary>
    private void ShowSources()
    {
        var matching = _usage.Matching( _filter.Text );
        _sources.ItemsSource = matching
            .Select( reference => new DialogOption<UsedReference>( reference, ReferenceUsageText.Row( reference ) ) )
            .ToArray();
        var cited = matching.FirstOrDefault( reference => !reference.Locations.IsEmpty );
        _sources.SelectedIndex = cited is null ? Math.Min( 0, matching.Length - 1 ) : matching.IndexOf( cited );
        ShowLocations();
    }

    private ReferenceLocation? Chosen => ( _locations.SelectedItem as DialogOption<ReferenceLocation> )?.Value;

    private void ShowLocations()
    {
        var chosen = ( _sources.SelectedItem as DialogOption<UsedReference> )?.Value;
        var locations = chosen?.Locations ?? [];
        _details.Text = chosen is null ? "" : ReferenceUsageText.Details( chosen.Item );
        Describe( _details, _details.Text );
        _locations.ItemsSource = locations
            .Select( location => new DialogOption<ReferenceLocation>( location, ReferenceUsageText.Row( location ) ) )
            .ToArray();
        var found = locations.FirstOrDefault( location => location.Found );
        _locations.SelectedIndex = found is null ? - 1 : locations.IndexOf( found );
        _note.Text = locations.IsEmpty && _sources.SelectedItem is not null ? ReferenceUiText.ReferenceUsageNoPlaces : "";
        Describe( _note, _note.Text );
        _goTo.IsEnabled = Chosen is { Found: true };
    }
}
