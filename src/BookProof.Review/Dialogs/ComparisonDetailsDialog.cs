using Avalonia.Controls.Templates;

namespace Vipl.BookProof.Review;

/// <summary>A read-only evidence list; navigation returns an exact source snapshot and never applies a correction.</summary>
public sealed class ComparisonDetailsDialog : DialogView
{
    private readonly ComparisonDetails _report;
    private readonly ComboBox _filter;
    private readonly ListBox _rows;
    private readonly TextBlock _position;
    private readonly Button _original, _revision, _originalReference, _revisionReference;

    public ComparisonDetailsDialog( ComparisonDetails report )
    {
        _report = report;
        Classes.Add( StudioClasses.ComparisonDetailsDialog );
        Title = ReviewText.ChangeTypes;
        _filter = Forms.ChoiceField( "ChangeAspectFilter",
            [ new( null, ReviewText.AllChangeTypes ), .. Enum.GetValues<ChangeAspect>().Select( aspect => new DialogOption<ChangeAspect?>( aspect, ChangeTypeText.Caption( aspect ) ) ) ],
            null,
            ReviewText.ChangeTypeFilter );
        _rows = Forms.Register( "ComparisonObservations",
            new ListBox
            {
                ItemTemplate = new FuncDataTemplate<ComparisonObservation?>( ( observation, _ ) => WrappedText( observation is null ? "" : ChangeTypeText.Describe( observation ) ) )
            },
            ReviewText.ChangeTypes );
        _position = Forms.Register( "ComparisonObservationPosition", WrappedText( "" ) );
        _original = Forms.ActionButton( "ComparisonObservationOriginal", ReviewText.OpenOriginalSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Original ) );
        _revision = Forms.ActionButton( "ComparisonObservationRevision", ReviewText.OpenRevisionSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Revision ) );
        _originalReference = Forms.ActionButton( "ComparisonObservationOriginalReference", ReviewText.OpenOriginalReference,
            () => Close( ( _rows.SelectedItem as ComparisonObservation )?.OriginalReference ) );
        _revisionReference = Forms.ActionButton( "ComparisonObservationRevisionReference", ReviewText.OpenRevisionReference,
            () => Close( ( _rows.SelectedItem as ComparisonObservation )?.RevisionReference ) );
        var close = Forms.ActionButton( "ComparisonDetailsClose", ControlsText.CloseDialog, () => Close() );
        close.IsCancel = true;
        Content = ChoiceForm(
            [
                DialogTitle( ReviewText.ChangeTypes ),
                WrappedText( ReviewText.ChangeTypesHelp ),
                WrappedText( ControlsText.Format( ReviewText.ChangeTypesSummary, report.Observations.Length, ChangeTypeText.Scope( report.Options.Scope ) ) ),
                Labeled( ReviewText.ChangeTypeFilter, _filter )
            ],
            new DockPanel
            {
                Classes = { StudioClasses.DialogDetailList },
                Children = { Docked( _position, Dock.Bottom ), _rows }
            },
            close,
            _original,
            _revision,
            _originalReference,
            _revisionReference );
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
        // A footnote observation also reaches the reference in each book; other observations have none to show.
        _originalReference.IsVisible = _revisionReference.IsVisible = observation?.Aspect == ChangeAspect.Footnote;
        _originalReference.IsEnabled = observation?.OriginalReference is not null;
        _revisionReference.IsEnabled = observation?.RevisionReference is not null;
        _position.Text = observation is null ? ReviewText.NoComparisonObservations : ControlsText.Format( ReviewText.ChangeObservationLocations,
            observation.Original?.Path ?? ReviewText.NoChangeTextAnchor, observation.Revision?.Path ?? ReviewText.NoChangeTextAnchor );
        Describe( _position, _position.Text );
    }
}
