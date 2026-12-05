using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Dialogs.Comparison;

/// <summary>A read-only evidence list; navigation returns an exact source snapshot and never applies a correction.</summary>
internal sealed class ComparisonDetailsDialog : StudioDialog
{
    private readonly ComparisonDetails _report;
    private readonly ComboBox _filter;
    private readonly ListBox _rows;
    private readonly TextBlock _position;
    private readonly Button _original, _revision, _originalReference, _revisionReference;

    internal ComparisonDetailsDialog( ComparisonDetails report )
    {
        _report = report;
        Classes.Add( "studio-comparison-details-dialog" );
        Title = UiText.ChangeTypes;
        _filter = ChoiceField<ChangeAspect?>( "ChangeAspectFilter",
            [ new( null, UiText.AllChangeTypes ), .. Enum.GetValues<ChangeAspect>().Select( aspect => new DialogOption<ChangeAspect?>( aspect, ChangeTypeText.Caption( aspect ) ) ) ],
            null,
            UiText.ChangeTypeFilter );
        _rows = Register( "ComparisonObservations",
            new ListBox
            {
                ItemTemplate = new FuncDataTemplate<ComparisonObservation?>( ( observation, _ ) => WrappedText( observation is null ? "" : ChangeTypeText.Describe( observation ) ) )
            },
            UiText.ChangeTypes );
        _position = Register( "ComparisonObservationPosition", WrappedText( "" ) );
        _original = ActionButton( "ComparisonObservationOriginal", UiText.OpenOriginalSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Original ) );
        _revision = ActionButton( "ComparisonObservationRevision", UiText.OpenRevisionSource, () => Close( ( _rows.SelectedItem as ComparisonObservation )?.Revision ) );
        _originalReference = ActionButton( "ComparisonObservationOriginalReference", UiText.OpenOriginalReference,
            () => Close( ( _rows.SelectedItem as ComparisonObservation )?.OriginalReference ) );
        _revisionReference = ActionButton( "ComparisonObservationRevisionReference", UiText.OpenRevisionReference,
            () => Close( ( _rows.SelectedItem as ComparisonObservation )?.RevisionReference ) );
        var close = ActionButton( "ComparisonDetailsClose", UiText.CloseDialog, () => Close( null ) );
        close.IsCancel = true;
        Content = ChoiceForm(
            [
                DialogTitle( UiText.ChangeTypes ),
                WrappedText( UiText.ChangeTypesHelp ),
                WrappedText( UiText.Format( UiText.ChangeTypesSummary, report.Observations.Length, ChangeTypeText.Scope( report.Options.Scope ) ) ),
                StudioControls.Labeled( UiText.ChangeTypeFilter, _filter )
            ],
            new DockPanel
            {
                Classes = { "studio-dialog-detail-list" },
                Children = { Docked( _position, Avalonia.Controls.Dock.Bottom ), _rows }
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
        _position.Text = observation is null ? UiText.NoComparisonObservations : UiText.Format( UiText.ChangeObservationLocations,
            observation.Original?.Path ?? UiText.NoChangeTextAnchor, observation.Revision?.Path ?? UiText.NoChangeTextAnchor );
        Describe( _position, _position.Text );
    }
}
