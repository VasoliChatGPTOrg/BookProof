using Avalonia.Controls;

namespace Vipl.BookProof.References;

/// <summary>
/// Shows the records of the project's own library with the places of the revision that cite each (#467). Choosing a
/// source lists its places in reading order with their locators and states the record's details; a place whose text
/// is no longer found says so and cannot be opened. The search narrows the records by their own fields. The dialog
/// changes nothing: it closes with the place to open, or with nothing.
/// </summary>
public sealed class ReferenceUsageDialog : DialogView
{
    private readonly ReferenceUsage _usage;
    private readonly ListBox _sources, _locations;
    private readonly TextBox _filter;
    private readonly TextBlock _note, _details;
    private readonly Button _goTo;

    public ReferenceUsageDialog( string title, ReferenceUsage usage )
    {
        Title = title;
        Classes.Add( StudioClasses.ReferenceUsageDialog );
        _sources = Forms.WrappedList( "ReferenceUsageSources", ReferenceUiText.ReferenceUsageSources );
        _locations = Forms.WrappedList( "ReferenceUsageLocations", ReferenceUiText.ReferenceUsageLocations );
        _usage = usage;
        _filter = Forms.TextField( "ReferenceUsageFilter", "", ReferenceUiText.ReferenceUsageFilter );
        _filter.PlaceholderText = ReferenceUiText.ReferenceUsageFilter;
        var body = HeadedPanes( "ReferenceUsage.Columns", StudioClasses.ReferenceUsage, ( ReferenceUiText.ReferenceUsageSources, _sources ), ( ReferenceUiText.ReferenceUsageLocations, _locations ) );
        _note = Forms.Register( "ReferenceUsageNote", WrappedText( "" ) );
        _details = Forms.Register( "ReferenceUsageDetails", WrappedText( "" ) );
        _goTo = Forms.ActionButton( "ReferenceUsageGoTo", ReferenceUiText.ReferenceUsageGoTo, () => Close( Chosen ) );
        var close = Forms.ActionButton( "ReferenceUsageClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        Content = ChoiceForm(
            [
                DialogTitle( title ),
                WrappedText( ReferenceUiText.ReferenceUsageHelp ),
                Forms.Register( "ReferenceUsageSummary", WrappedText( ReferenceUsageText.Summary( usage ) ) ),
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
