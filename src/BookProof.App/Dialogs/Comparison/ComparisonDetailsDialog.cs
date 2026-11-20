using Avalonia.Controls.Templates;

namespace BookProof.App.Dialogs.Comparison;

/// <summary>A read-only evidence list; navigation returns an exact source snapshot and never applies a correction.</summary>
internal sealed class ComparisonDetailsDialog : StudioDialog
{
    private readonly ComparisonDetails _report;
    private readonly ComboBox _filter;
    private readonly ListBox _rows;
    private readonly TextBlock _position;
    private readonly Button _original, _revision;

    internal ComparisonDetailsDialog( ComparisonDetails report )
    {
        _report = report;
        Classes.Add( "studio-comparison-details-dialog" );
        Title = UiText.ChangeTypes;
        _filter = ChoiceField<ChangeAspect?>( "ChangeAspectFilter",
            [ new( null, UiText.AllChangeTypes ), .. Enum.GetValues<ChangeAspect>().Select( aspect => new DialogOption<ChangeAspect?>( aspect, ChangeTypeText.Caption( aspect ) ) ) ],
            null,
            UiText.ChangeTypeFilter );
        _rows = Register( "ComparisonObservations", new ListBox
        {
            ItemTemplate = new FuncDataTemplate<ComparisonObservation>( ( observation, _ ) => WrappedText( observation is null ? "" : ChangeTypeText.Describe( observation ) ) )
        }, UiText.ChangeTypes );
        _position = Register( "ComparisonObservationPosition", WrappedText( "" ) );
        _original = ActionButton( "ComparisonObservationOriginal", UiText.OpenOriginalSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Original ) );
        _revision = ActionButton( "ComparisonObservationRevision", UiText.OpenRevisionSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Revision ) );
        var close = ActionButton( "ComparisonDetailsClose", UiText.Close, () => Close( null ) );
        close.IsCancel = true;
        var content = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "ComparisonDetails.Rows" ),
            Classes = { "studio-dialog-content" }
        };
        content.Children.Add( new StackPanel
        {
            Classes = { "studio-dialog-form" },
            Children =
            {
                DialogTitle( UiText.ChangeTypes ),
                WrappedText( UiText.ChangeTypesHelp ),
                WrappedText( UiText.Format( UiText.ChangeTypesSummary, report.Observations.Length, ChangeTypeText.Scope( report.Options.Scope ) ) )
            }
        } );
        Place( content, StudioControls.Labeled( UiText.ChangeTypeFilter, _filter ), 1 );
        Place( content, _rows, 2 );
        Place( content, _position, 3 );
        Place( content, StudioControls.Row( close, _original, _revision ), 4 );
        Content = content;
        _filter.SelectionChanged += ( _, _ ) => ShowRows();
        _rows.SelectionChanged += ( _, _ ) => ShowSelection();
        ShowRows();
    }

    private void ShowRows()
    {
        var aspect = ( _filter.SelectedItem as DialogOption<ChangeAspect?> )?.Value;
        _rows.ItemsSource = _report.Observations.Where( observation => aspect is null || observation.Aspect == aspect ).ToArray();
        _rows.SelectedIndex = _rows.ItemCount > 0 ? 0 : - 1;
        ShowSelection();
    }

    private void ShowSelection()
    {
        var observation = _rows.SelectedItem as ComparisonObservation;
        _original.IsEnabled = observation?.Original is not null;
        _revision.IsEnabled = observation?.Revision is not null;
        _position.Text = observation is null ? UiText.NoComparisonObservations : UiText.Format( UiText.ChangeObservationLocations,
            observation.Original?.Path ?? UiText.NoChangeTextAnchor, observation.Revision?.Path ?? UiText.NoChangeTextAnchor );
        Describe( _position, _position.Text );
    }
}
