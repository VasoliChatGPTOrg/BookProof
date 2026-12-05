namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>The wording of the used sources, shared by the dialog and its checks.</summary>
internal static class ReferenceUsageText
{
    internal static string Summary( ReferenceUsage usage ) => UiText.Format( UiText.ReferenceUsageSummary, usage.References.Length, usage.Used, usage.Unused, usage.Citations, usage.NotFound );

    internal static string Row( UsedReference reference )
    {
        var record = CitationRecordText.Describe( reference.Item );
        return reference.Locations.IsEmpty ? UiText.Format( UiText.ReferenceUsageUnusedRow, record ) : UiText.Format( UiText.ReferenceUsageSourceRow, record, reference.Locations.Length );
    }

    /// <summary>A found place with its position in reading order and its own locator, or a lost place with what happened to its text.</summary>
    internal static string Row( ReferenceLocation location )
    {
        var anchor = location.Occurrence.Anchor;
        if ( !location.Found )
            return UiText.Format( UiText.ReferenceUsageLostRow, anchor.Path, anchor.Text, Problem( location.Status ) );
        var place = UiText.Format( UiText.ReferenceUsageLocationRow, location.Order, anchor.Path, anchor.Text );
        return location.Item is { LocatorType: { } type, LocatorValue: { } value }
            ? UiText.Format( UiText.ReferenceUsageLocatorRow, place, CitationRecordText.Locators().FirstOrDefault( locator => locator.Type == type ).Label ?? type, value )
            : place;
    }

    private static string Problem( CitationAnchorStatus status ) => status switch
    {
        CitationAnchorStatus.Ambiguous => UiText.ReferenceUsageAmbiguous,
        CitationAnchorStatus.TextChanged => UiText.ReferenceUsageTextChanged,
        _ => UiText.ReferenceUsageMissing
    };
}

/// <summary>
/// Shows the records of the project's own library with the places of the revision that cite each (#467). Choosing a
/// source lists its places in reading order with their locators; a place whose text is no longer found says so and
/// cannot be opened. The dialog changes nothing: it closes with the place to open, or with nothing.
/// </summary>
internal sealed class ReferenceUsageDialog : StudioDialog
{
    private readonly ListBox _sources, _locations;
    private readonly TextBlock _note;
    private readonly Button _goTo;

    internal ReferenceUsageDialog( ReferenceUsage usage )
    {
        Title = UiText.ReferenceUsageCommandTitle;
        Classes.Add( "studio-reference-usage-dialog" );
        _sources = WrappedList( "ReferenceUsageSources", UiText.ReferenceUsageSources );
        _locations = WrappedList( "ReferenceUsageLocations", UiText.ReferenceUsageLocations );
        _sources.ItemsSource = usage.References
            .Select( reference => new DialogOption<UsedReference>( reference, ReferenceUsageText.Row( reference ) ) )
            .ToArray();
        var body = HeadedPanes( "ReferenceUsage.Columns", "studio-reference-usage", ( UiText.ReferenceUsageSources, _sources ), ( UiText.ReferenceUsageLocations, _locations ) );
        _note = Register( "ReferenceUsageNote", WrappedText( "" ) );
        _goTo = ActionButton( "ReferenceUsageGoTo", UiText.ReferenceUsageGoTo, () => Close( Chosen ) );
        var close = ActionButton( "ReferenceUsageClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        Content = ChoiceForm(
            [
                DialogTitle( UiText.ReferenceUsageCommandTitle ),
                WrappedText( UiText.ReferenceUsageHelp ),
                Register( "ReferenceUsageSummary", WrappedText( ReferenceUsageText.Summary( usage ) ) ),
                _note
            ],
            body,
            close,
            _goTo );
        _sources.SelectionChanged += ( _, _ ) => ShowLocations();
        _locations.SelectionChanged += ( _, _ ) => _goTo.IsEnabled = Chosen is { Found: true };

        // The dialog opens on the first cited source, so its places are in view at once.
        var cited = usage.References.FirstOrDefault( reference => !reference.Locations.IsEmpty );
        _sources.SelectedIndex = cited is null ? Math.Min( 0, usage.References.Length - 1 ) : usage.References.IndexOf( cited );
        ShowLocations();
    }

    private ReferenceLocation? Chosen => ( _locations.SelectedItem as DialogOption<ReferenceLocation> )?.Value;

    private void ShowLocations()
    {
        var locations = ( _sources.SelectedItem as DialogOption<UsedReference> )?.Value.Locations ?? [];
        _locations.ItemsSource = locations
            .Select( location => new DialogOption<ReferenceLocation>( location, ReferenceUsageText.Row( location ) ) )
            .ToArray();
        var found = locations.FirstOrDefault( location => location.Found );
        _locations.SelectedIndex = found is null ? - 1 : locations.IndexOf( found );
        _note.Text = locations.IsEmpty && _sources.SelectedItem is not null ? UiText.ReferenceUsageNoPlaces : "";
        Describe( _note, _note.Text );
        _goTo.IsEnabled = Chosen is { Found: true };
    }
}
