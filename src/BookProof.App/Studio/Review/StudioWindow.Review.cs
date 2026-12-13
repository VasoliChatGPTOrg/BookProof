using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Vipl.BookProof.RichContent;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CorrectionPanel BuildCorrection() => new( _names,
        UiText.NoSelectedChange,
        "",
        "",
        State.Mode == WorkMode.Compare,
        Row( Cmd( "restore", UiText.RestoreOriginal, "restore" ), Cmd( "apply-next", UiText.ApplyNext, "apply-next", true ),
            Cmd( "reviewed", UiText.MarkReviewed, "reviewed" ) ) );

    /// <summary>
    /// States on every Accept, Restore and Apply control which way text moves: Accept keeps the revision and copies
    /// nothing, Restore copies the Original into the revision, and Apply writes the correction into the revision. No
    /// merge command ever writes to the Original.
    /// </summary>
    private void DescribeMergeDirections()
    {
        foreach ( var ( id, direction ) in new[]
        {
            ( "accept", UiText.AcceptKeepsTheRevision ),
            ( "restore", UiText.RestoreCopiesTheOriginalIntoTheRevision ),
            ( "apply-next", UiText.ApplyWritesTheCorrectionIntoTheRevision )
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                var label = AutomationProperties.GetName( control );
                AutomationProperties.SetName( control, UiText.Format( UiText.MergeCommandWithDirection, label, direction ) );
                AutomationProperties.SetHelpText( control, direction );
                ToolTip.SetTip( control, direction );
            }
        }
    }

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
            ResumeRevisionDocument( revision );
        }
        SelectNavigatorTool( WorkspaceTabs.DefaultNavigator( mode ) );
        SelectBottomTool( WorkspaceTabs.DefaultBottom( mode ) );
        UpdateWorkModeControls();
    }

    private void UpdateWorkModeControls()
    {
        _problems.SetContext( State, _customWorkspace?.Id );
        FitRibbonHeader();
        _correction.Tab.IsVisible = State.Mode == WorkMode.Compare;
        var tools = _document.Tools;
        if ( State.Mode == WorkMode.Edit && ( ToolDock?.IsSelected( WorkspaceDockingState.CorrectionPane ) ?? SelectedPane( tools ) == WorkspaceDockingState.CorrectionPane ) )
        {
            SelectBottomTool( WorkspaceTabs.Available( BottomTool.Correction, State.Mode ) );
        }
    }

    private void FilterLiveChanges( bool selectFirst = true )
    {
        foreach ( var menu in ( Commands.GetValueOrDefault( "group-changes-file" ) ?? [] ).OfType<MenuItem>() )
        {
            menu.IsChecked = State.GroupChangesByFile;
        }

        var wasRendering = _rendering.Suppressed;
        using ( _rendering.Enter() )
        {
            _liveChange = _navigation.Changes.Refresh( LiveComparison, Session.Project.Reviewed, State.SkippedChanges.ToHashSet( StringComparer.Ordinal ), State.GroupChangesByFile, _liveChange, selectFirst,
                State.RestoredChanges.Count );
        }
        UpdateComparisonFreshness();
        if ( !wasRendering )
        {
            UpdateLiveCorrection();
        }
    }

    private void UpdateComparisonFreshness()
    {
        _navigation.Changes.ShowCurrency( LiveComparison?.Changes.Count ?? 0,
            Session.Buffers.Any( buffer => buffer is { Side: BookSide.Revision, Modified: true } ),
            LiveComparison is not null && !_analysis.IsComparisonCurrent( Session.Project ),
            CurrentDraftReview );
        UpdateReviewCommandAvailability();
    }

    private void UpdateLiveCorrection()
    {
        UpdateSelectedChangeDetails();
        _correction.Before.Text = _liveChange?.BeforeText ?? "";
        _correction.After.Text = _liveChange?.AfterText ?? "";
        _correction.Caption.Text = _liveChange is null ? UiText.NoSelectedChange2 : UiText.Format( UiText.ChangeOf,
            _liveChange.Number,
            LiveComparison?.Changes.Count ?? 0,
            _liveChange.Category,
            ReviewStateLabel( Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ),
            ContentScopeLabel( Session.Project.Options.Scope ) );
        if ( _liveChange is not null )
        {
            Announcer.Announce( AnnouncementTopic.Selection, _correction.Caption.Text );
        }
        foreach ( var button in ( Commands.GetValueOrDefault( "reviewed" ) ?? [] ).OfType<Button>() )
        {
            var label = _liveChange is not null && Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? UiText.MarkPending : UiText.MarkReviewed;
            button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            Describe( button, label );
        }
        UpdateReviewCommandAvailability();

        var list = _navigation.Changes.Results;
        _changePosition.Text = UiText.Format( UiText.ChangeIndexTotal, list.SelectedIndex + 1, list.ItemCount );
        foreach ( var id in new[] { "previous", "next" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = list.ItemCount > 0;
                ToolTip.SetTip( control, UiText.Format( id == "previous" ? UiText.PreviousVisibleChange : UiText.NextVisibleChange, StudioCommandCatalog.Definitions.Single( definition => definition.Id == id ).Shortcut ) );
            }
        }
    }

    private void UpdateEditorContext()
    {
        ShowCommandToggle( "paper-theme", State.DarkPaper, UiText.DisplayDarkDocumentPaperWithoutChangingBookColorsOr );
        UpdateCommandAvailability( EditorContextCommands );
        ShowCommandToggle( "show-blocks", State.ShowBlockBoundaries );
        ShowCommandToggle( "toggle-page-markers", State.PageBreaks != PageBreakDisplay.Hidden );
        ShowCommandToggle( "show-formatting", State.ShowDirectFormatting, UiText.DirectFormattingHelp );
        ShowCommandToggle( "show-ocr-diffs", State.ShowOcrDifferences, UiText.OcrDifferencesHelp );
        ShowCommandToggle( UniformTypographyCommand, ActiveUniformComparison is not null, UiText.UniformTypographyHelp );
        ShowDividerUniformTypography();
        ShowCommandToggle( "ruler", State.ShowRuler );
        ShowCommandToggle( "formatting-marks", State.ShowFormattingMarks, UiText.EditingGuidesHelp );
        ShowCommandToggle( "whitespace", State.ShowWhitespace, UiText.EditingGuidesHelp );
        ShowCommandToggle( SourceViewCommands.AutomaticCompletionCommand, !State.ManualCompletionOnly, UiText.Format( UiText.CompleteWhileTypingHelp, ShortcutConvention.Current.Describe( Key.Space, ShortcutKeys.Command ) ) );
        ShowCommandToggle( SourceViewCommands.SourceWordWrapCommand, State.ActivePath is { } source && State.ViewFor( State.ActiveSide, source ).SourceWordWrap );
        foreach ( var ( id, display ) in PageBreakCommands )
        {
            ShowCommandToggle( id, State.PageBreaks == display, UiText.PageBreaksHelp );
        }

        UpdateRenderedLayoutCommands();
        UpdateEditorViewCommands();
    }

    /// <summary>Language, formatting, cleanup, view preference and content scope commands that follow the active editor.</summary>
    private static string[] EditorContextCommands =>
    [
        .. InlineCommandIds,
        .. CharacterFormattingCommandIds,
        .. TypographyCommandIds,
        "show-blocks",
        "show-formatting",
        "show-ocr-diffs",
        UniformTypographyCommand,
        UniformTypographySettingsCommand,
        "formatting-marks",
        "whitespace",
        .. ListCommands.Definitions.Select( command => command.Id ),
        "insert-link",
        "insert-image",
        "insert-footnote",
        "insert-page",
        .. TableEditingCommands.Ids,
        "language",
        "element-language",
        "document-language",
        "format-source",
        "source-format-options",
        "clean-html",
        "source-view-preferences",
        SourceViewCommands.SourceWordWrapCommand,
        "document-view-preferences",
        "reset-document-view",
        "current-html",
        "entire-epub",
        "continuous",
        .. PageBreakCommands.Select( command => command.Id )
    ];

    private void ShowCommandToggle( string id, bool? isChecked, string? tip = null )
    {
        foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
        {
            switch ( control )
            {
                case MenuItem item:
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    item.IsChecked = isChecked == true;
                    break;
                case ToggleButton toggle:
                    toggle.IsChecked = isChecked;
                    break;
            }
            if ( tip is not null )
            {
                ToolTip.SetTip( control, tip );
            }
            else if ( control is ToggleButton && AutomationProperties.GetName( control ) is { Length: > 0 } name )
            {
                // A toggle without its own help says what it is, how to reach it and whether it is on.
                ToolTip.SetTip( control, UiText.Format( UiText.TwoPartDetail, CommandTip( id, name ), isChecked == true ? UiText.CommandStateOn : UiText.CommandStateOff ) );
            }
        }
    }

    /// <summary>Pages and the ruler apply to Design and Split; in Code their tips say so.</summary>
    private void UpdateRenderedLayoutCommands()
    {
        var code = State.Editor == EditorView.Code;
        foreach ( var id in new[] { "pages", "ruler" } )
        {
            var reason = CommandUnavailable( id );
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                ToolTip.SetTip( control, code ? UiText.AvailableInDesignOrSplitViewSourceCodeIs : id == "pages" ? UiText.ShowDocumentPages : UiText.ShowTheOptionalRuler );
            }
        }
    }

    /// <summary>Marks the active Code, Split or Design command and describes each for assistive technology.</summary>
    private static string EditorViewHelp( EditorView view ) => view switch
    {
        EditorView.Code => UiText.CodeViewHelp,
        EditorView.Split => UiText.SplitViewHelp,
        _ => UiText.DesignViewHelp
    };

    private void UpdateEditorViewCommands()
    {
        var hasDocument = !PdfFocused && State.ActivePath is { } path && Session.BookFor( State.ActiveSide )?.Resources.ContainsKey( path ) == true;
        foreach ( var ( id, view ) in new[]
        {
            ( "view-code", EditorView.Code ),
            ( "view-split", EditorView.Split ),
            ( "view-design", EditorView.Design )
        } )
        {
            var enabled = CommandUnavailable( id ) is null;
            var active = hasDocument && State.Editor == view;
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = enabled;
                control.IsVisible = !PdfFocused;
                control.Classes.Set( StudioClasses.EditorActive, active );
                AutomationProperties.SetName( control, UiText.Format( UiText.View2, view, active ? UiText.ActiveViewSuffix : "" ) );
                var description = EditorViewHelp( view );
                if ( view == EditorView.Design )
                {
                    ToolTip.SetTip( control, description );
                }
                AutomationProperties.SetHelpText( control, UiText.Format( UiText.ViewChangesPreserveDrafts, active ? UiText.ActiveViewPrefix : "", description, control.IsEnabled ? "" : UiText.SelectHtmlResourceFirstSuffix ) );
            }
        }
    }

    private async Task MoveLiveChangeAsync( int delta )
    {
        var list = _navigation.Changes.Results;
        if ( list.ItemCount == 0 )
        {
            GlobalStatus.Text = UiText.NoChangesMatchTheCurrentFilters;
            return;
        }
        var next = list.SelectedIndex < 0 ? delta < 0 ? list.ItemCount - 1 : 0 : Math.Clamp( list.SelectedIndex + delta, 0, list.ItemCount - 1 );
        if ( next == list.SelectedIndex )
        {
            GlobalStatus.Text = delta < 0 ? UiText.FirstVisibleChange : UiText.LastVisibleChange;
            return;
        }
        list.SelectedIndex = next;
        if ( list.SelectedItem is not null )
        {
            list.ScrollIntoView( list.SelectedItem );
        }

        await SelectedChangeTask;
    }

    private ImmutableArray<string> _changeNavigationCommands = [];

    private void RegisterChangeNavigation()
    {
        _commandRouter.Register( "first-change", () => MoveLiveChangeAsync( - _navigation.Changes.Results.ItemCount ), ChangeQueueUnavailable );
        _commandRouter.Register( "last-change", () => MoveLiveChangeAsync( _navigation.Changes.Results.ItemCount ), ChangeQueueUnavailable );
        _commandRouter.Register( SkipChangeCommand, SkipLiveChangeAsync, VisibleChangeUnavailable );
        _commandRouter.Register( MarkUnresolvedCommand, MarkLiveChangeUnresolved, MarkUnresolvedUnavailable );
    }

    private void RegisterComparisonCommands()
    {
        _commandRouter.Register( "group-changes-file", () =>
        {
            State.GroupChangesByFile = !State.GroupChangesByFile;
            FilterLiveChanges();
        } );
        RegisterComparisonOptionCommands();
        RegisterUniformComparisonCommands();
        DescribeMergeDirections();
        _commandRouter.Register( "previous", () => MoveLiveChangeAsync( - 1 ), ChangeQueueUnavailable );
        _commandRouter.Register( "next", () => MoveLiveChangeAsync( 1 ), ChangeQueueUnavailable );
        _changeNavigationCommands = _commandRouter.RegisterGroup( RegisterChangeNavigation );
        RegisterReviewActionCommands();
        RegisterReviewBatchCommands();
        RegisterReviewReportCommand();
        _commandRouter.Register( "reviewed",
            () =>
        {
            if ( _liveChange is null )
                return;
            Session.MarkReviewed( _liveChange, !Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) );
            State.SkippedChanges.Remove( _liveChange.Fingerprint );
            FilterLiveChanges();
            UpdateLiveCorrection();
            UpdateFileCommands();
        },
            VisibleChangeUnavailable );
        _commandRouter.Register( "validation",
            async () =>
        {
            await _reviewRefresh.RunAsync( async work =>
            {
                using var report = Work.Begin( WorkKind.Validating, UiText.WorkValidating, _reviewRefresh.Cancel );
                if ( !await Findings.PrepareValidationAsync( _analysis, Session, true, work.Token ) || !work.IsCurrent )
                    return;
                RenderValidationState();
                UpdateFileCommands();
                await FocusToolAsync( WorkspaceDockingState.ValidationPane );
            } );
        } );
        _commandRouter.Register( [ "validation-epub2", "validation-epub3" ],
            id => ChangeValidationProfileAsync( Session.Project.Profile with
            {
                Ruleset = id == "validation-epub2" ? EpubRuleset.Epub2 : EpubRuleset.Epub3
            } ),
            _ => RevisionUnavailable() );
        _commandRouter.Register( "validation-profile", EditValidationProfileAsync, () => Session.Project.After is null ? UiText.OpenARevisionToValidateIt : null );
        _commandRouter.RegisterContentGroup( RegisterProblemNavigation );
    }

    /// <summary>
    /// Replaces the active validation profile only when the user applies a changed one. The change is versioned and
    /// unsaved until the project is saved, and validation and Export then check the revision against it.
    /// </summary>
    private async Task EditValidationProfileAsync()
    {
        var session = Session;
        var current = session.Project.Profile;
        var changed = await Dialogs.ValidationProfileAsync( this, current with
        {
            Ruleset = EpubRuleset.Custom
        } );
        if ( changed is null || !ReferenceEquals( session, Session ) || changed.ToJson() == current.ToJson() )
            return;
        await ChangeValidationProfileAsync( changed );
    }

    private async Task ChangeValidationProfileAsync( ValidationProfile changed )
    {
        if ( changed.ToJson() == Session.Project.Profile.ToJson() )
            return;
        Session.ChangeValidationProfile( changed );
        await RefreshAfterStructureChangeAsync();
        RenderValidationState();
        UpdateFileCommands();
        GlobalStatus.Text = UiText.ValidationProfileChanged;
    }

    private string? ComparisonContentUnavailable() =>
        Session.Project.After is null || Session.Project.Before is null ? UiText.OpenAnOriginalAndRevisionToCompareContent : null;

    private string? ChangeQueueUnavailable() => _navigation.Changes.Results.ItemCount == 0 ? UiText.NoChangesMatchTheCurrentFilters : null;

    private string? VisibleChangeUnavailable() => _liveChange is null ? UiText.SelectAVisibleChangeFirst : null;

    private static string ReviewStateLabel( bool reviewed ) => reviewed ? UiText.Reviewed : UiText.Pending;

    private const string SkipChangeCommand = "skip-change";
    private const string MarkUnresolvedCommand = "mark-unresolved";

    private string? MarkUnresolvedUnavailable() => VisibleChangeUnavailable() ?? ( _liveChange is { } change
        && ( Session.Project.Reviewed.Contains( change.Fingerprint ) || State.SkippedChanges.Contains( change.Fingerprint ) ) ? null : UiText.ChangeAlreadyUnresolved );

    /// <summary>
    /// Clears the reviewed or skipped decision of the selected difference so it counts as unresolved again. Accepted text
    /// and every other edit stay in the books; only the decision is removed.
    /// </summary>
    private void MarkLiveChangeUnresolved()
    {
        if ( _liveChange is not { } change )
            return;
        Session.MarkReviewed( change, false );
        State.SkippedChanges.Remove( change.Fingerprint );
        FilterLiveChanges();
        UpdateLiveCorrection();
        UpdateFileCommands();
        GlobalStatus.Text = UiText.Format( UiText.ChangeMarkedUnresolved, change.Number );
    }

    /// <summary>
    /// Marks the selected difference as skipped, which is neither reviewed nor pending, and moves to the next visible
    /// difference. Skipping never changes either book, and the state is saved with the project's workspace.
    /// </summary>
    private async Task SkipLiveChangeAsync()
    {
        if ( _liveChange is not { } change )
            return;
        if ( Session.Project.Reviewed.Contains( change.Fingerprint ) )
        {
            Session.MarkReviewed( change, false );
        }

        if ( !State.SkippedChanges.Contains( change.Fingerprint ) )
        {
            State.SkippedChanges.Add( change.Fingerprint );
        }

        FilterLiveChanges();
        UpdateLiveCorrection();
        UpdateFileCommands();
        await MoveLiveChangeAsync( 1 );
        GlobalStatus.Text = UiText.Format( UiText.ChangeSkipped, change.Number );
    }
}
