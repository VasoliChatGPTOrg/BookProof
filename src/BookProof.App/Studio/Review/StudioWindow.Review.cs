using Avalonia.Input;
using Vipl.BookProof.Findings.Navigation;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void SetWorkMode( WorkMode mode )
    {
        State.Mode = mode;
        // A mode command leaves a workspace that runs in the other mode for that mode's own workspace.
        State.Workspace = State.ActiveWorkspace;
        SelectRibbonTab( ActiveWorkspace.First );
        ShowPrintInspectorTab();
        if ( mode == WorkMode.Edit && Session.Project.After is { } revision )
        {
            State.PdfFocused = false;
            ActiveDocument.ResumeRevision( revision );
        }
        SelectNavigatorTool( WorkspaceTabs.DefaultNavigator( mode ) );
        SelectBottomTool( WorkspaceTabs.DefaultBottom( mode ) );
        UpdateWorkModeControls();
    }

    private void UpdateWorkModeControls()
    {
        _problems.SetContext( State, CustomTabs.Workspace?.Id );
        TabHeader.Fit();
        ReviewActions.Correction.Tab.IsVisible = State.Mode == WorkMode.Compare;
        var tools = _document.Tools;
        if ( State.Mode == WorkMode.Edit && ( ToolDock?.IsSelected( WorkspaceDockingState.CorrectionPane ) ?? SelectedPane( tools ) == WorkspaceDockingState.CorrectionPane ) )
        {
            SelectBottomTool( WorkspaceTabs.Available( BottomTool.Correction, State.Mode ) );
        }
    }

    private void ShowReviewOfChangedDocument()
    {
        ReviewActions.ShowDetails();
        ReviewActions.ShowCurrency();
    }

    private void UpdateEditorContext()
    {
        ShowCommandToggle( AppearanceCommands.Paper, State.DarkPaper, UiText.DisplayDarkDocumentPaperWithoutChangingBookColorsOr );
        UpdateCommandAvailability( StudioCommandCatalog.EditorContextCommands );
        ShowCommandToggle( "show-blocks", State.ShowBlockBoundaries );
        ShowCommandToggle( "toggle-page-markers", State.PageBreaks != PageBreakDisplay.Hidden );
        ShowCommandToggle( "show-formatting", State.ShowDirectFormatting, UiText.DirectFormattingHelp );
        ShowCommandToggle( "show-ocr-diffs", State.ShowOcrDifferences, UiText.OcrDifferencesHelp );
        ShowCommandToggle( UniformTypographyCommand, ActiveUniformComparison is not null, DocumentSurfacesText.UniformTypographyHelp );
        AlignmentMenu.RefreshTypography();
        ShowCommandToggle( SelectionToolbar.Command, !State.HideSelectionToolbar );
        ShowCommandToggle( "ruler", State.ShowRuler );
        ShowCommandToggle( "formatting-marks", State.ShowFormattingMarks, UiText.EditingGuidesHelp );
        ShowCommandToggle( "whitespace", State.ShowWhitespace, UiText.EditingGuidesHelp );
        ShowCommandToggle( SourceViewCommands.AutomaticCompletionCommand, !State.ManualCompletionOnly, UiText.Format( UiText.CompleteWhileTypingHelp, ShortcutConvention.Current.Describe( Key.Space, ShortcutKeys.Command ) ) );
        ShowCommandToggle( SourceViewCommands.SourceWordWrapCommand, State.ActivePath is { } source && State.ViewFor( State.ActiveSide, source ).SourceWordWrap );
        foreach ( var ( id, display ) in DocumentFlowCommands.Breaks )
        {
            ShowCommandToggle( id, State.PageBreaks == display, UiText.PageBreaksHelp );
        }

        UpdateRenderedLayoutCommands();
        Panes.UpdateEditorViewCommands( Commands );
    }

    /// <summary>Pages and the ruler apply to Design and Split, and the ruler to the pages of a print; in Code their tips say so.</summary>
    private void UpdateRenderedLayoutCommands()
    {
        var code = State.Editor == EditorView.Code;
        foreach ( var id in new[] { "pages", "ruler" } )
        {
            var reason = CommandUnavailable( id );
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                ToolTip.SetTip( control, code && reason is not null ? UiText.AvailableInDesignOrSplitViewSourceCodeIs : id == "pages" ? UiText.ShowDocumentPages : UiText.ShowTheOptionalRuler );
            }
        }
    }

    private void RegisterComparisonCommands()
    {
        SessionViews.Add( ObserveDraftReview, ShowReviewOfChangedDocument );
        Activity.WaitWhenSettled( () => DraftReviewTask );
        SessionViews.OnChange( UpdateValidationStatus );
        ReviewActions.Register( _commandRouter );
        RegisterComparisonTools();
        CorrectionPanel.DescribeMergeDirections( Commands );
        ValidationCommands validation = new( () => Session, profile => Dialogs.ValidationProfileAsync( this, profile ), RefreshValidationProfileAsync );
        validation.Register( _commandRouter, ValidateRevisionAsync, RevisionUnavailable );
        _commandRouter.RegisterContentGroup( RegisterProblemNavigation );
    }

    private Task ValidateRevisionAsync()
    {
        var side = State.ActiveSide;
        var path = State.ActivePath;
        var focus = FocusedIn( this );
        var pdf = PdfFocused;
        var owner = ControlsText.Format( ShellText.SettingsChoice, ControlsText.Revision, Session.Project.After?.Name );
        var label = ControlsText.Format( ControlsText.TwoPartDetail, owner, UiText.WorkValidating );
        var canceled = ControlsText.Format( ControlsText.TwoPartDetail, owner, UiText.ValidationCanceled );
        return ValidationChecks.ValidateAsync(
            cancel => Work.Begin( WorkKind.Validating, label, () =>
            {
                cancel();
                UpdateValidationStatus();
                GlobalStatus.Text = canceled;
            }, canceled ),
            RenderValidationCommands,
            PresentAsync );

        Task PresentAsync()
        {
            if ( State.ActiveSide == side && State.ActivePath == path && PdfFocused == pdf && ReferenceEquals( focus, FocusedIn( this ) ) )
                return FocusToolAsync( WorkspaceDockingState.ValidationPane );
            // A check started elsewhere may report its result, but must not move the reader back.
            GlobalStatus.Text = ControlsText.Format( ControlsText.TwoPartDetail, owner,
                ControlsText.Format( ShellText.SettingsChoice, ShellText.ValidationPanel, _status.ValidationText.Text ) );
            return Task.CompletedTask;
        }
    }

    private void RenderValidationCommands()
    {
        RenderValidationState();
        UpdateFileCommands();
    }

    private async Task RefreshValidationProfileAsync()
    {
        var session = Session;
        var profile = session.Project.Profile;
        await RefreshAfterStructureChangeAsync();
        if ( _closed || !ReferenceEquals( session, Session ) || !ReferenceEquals( profile, session.Project.Profile ) )
            return;
        RenderValidationCommands();
        GlobalStatus.Text = UiText.ValidationProfileChanged;
    }

    private string? ComparisonContentUnavailable() =>
        Session.Project.After is null || Session.Project.Before is null ? ReviewText.OpenAnOriginalAndRevisionToCompareContent : null;
}
