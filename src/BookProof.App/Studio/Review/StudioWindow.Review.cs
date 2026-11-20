using Avalonia.Automation;
using Avalonia.Layout;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Grid BuildCorrection()
    {
        var correction = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Correction.Rows" ),
            ColumnDefinitions = StudioLayout.Columns( "Correction.Columns" ),
            Classes = { "studio-correction" }
        };
        var caption = _correctionCaptionControl = Named( "StudioCorrectionCaption", Text( Mockup ? UiText.Change1Of24OCRCorrection : UiText.NoSelectedChange, "muted" ) );
        Grid.SetColumnSpan( caption, 3 );
        correction.Children.Add( caption );
        Place( correction, Labeled( UiText.Original, _beforeChangeControl = Named( "StudioBeforeChange", new TextBox
        {
            Text = Mockup ? Preview.OriginalSnippet : "",
            IsReadOnly = true
        } ) ), 1 );
        Place( correction, Labeled( UiText.Revision, _afterChangeControl = Named( "StudioAfterChange", new TextBox
        {
            Text = Mockup ? Preview.RevisionSnippet : ""
        } ) ), 1, 1 );
        var actions = Row( Cmd( "restore", UiText.RestoreFromOriginal, "restore" ),
            Cmd( "apply-next", UiText.ApplyNext, "apply-next", true ),
            Cmd( "reviewed", UiText.MarkReviewed, "reviewed" ) );
        actions.VerticalAlignment = VerticalAlignment.Bottom;
        Place( correction, actions, 1, 2 );
        return correction;
    }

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
        SelectRibbonTab( WorkspaceTabs.DefaultRibbon( mode ) );
        if ( mode == WorkMode.Edit && Session.Project.After is { } revision )
        {
            State.ActiveSide = BookSide.Revision;
            State.PdfFocused = false;
            State.ActivePath = State.ActiveResources.GetValueOrDefault( BookSide.Revision );
            State.ActivePath = State.ResourceFor( BookSide.Revision, revision );
        }
        SelectNavigatorTool( WorkspaceTabs.DefaultNavigator( mode ) );
        SelectBottomTool( WorkspaceTabs.DefaultBottom( mode ) );
        UpdateWorkModeControls();
    }

    private void UpdateWorkModeControls()
    {
        _correctionTabControl.IsVisible = State.Mode == WorkMode.Compare;
        var tools = _toolTabsControl;
        if ( State.Mode == WorkMode.Edit && ( ToolDock?.IsSelected( WorkspaceDockingState.CorrectionPane ) ?? SelectedPane( tools ) == WorkspaceDockingState.CorrectionPane ) )
        {
            SelectBottomTool( WorkspaceTabs.Available( BottomTool.Correction, State.Mode ) );
        }
    }

    private ChangesPanel _changesPanel = null!;

    private void FilterLiveChanges( bool selectFirst = true )
    {
        foreach ( var menu in ( Commands.GetValueOrDefault( "group-changes-file" ) ?? [] ).OfType<MenuItem>() )
        {
            menu.IsChecked = State.GroupChangesByFile;
        }

        var wasRendering = _rendering;
        _rendering = true;
        try
        {
            _liveChange = _changesPanel.Refresh( _liveComparison, Session.Project.Reviewed, State.GroupChangesByFile, _liveChange, selectFirst );
        }
        finally
        {
            _rendering = wasRendering;
        }
        UpdateComparisonFreshness();
        if ( !wasRendering )
        {
            UpdateLiveCorrection();
        }
    }

    private void UpdateComparisonFreshness() => _changesPanel.ShowCurrency( _liveComparison?.Changes.Count ?? 0,
        Session.Buffers.Any( buffer => buffer.Side == BookSide.Revision && buffer.Modified ),
        _liveComparison is not null && !_analysis.IsComparisonCurrent( Session.Project ),
        CurrentDraftReview );

    private void UpdateLiveCorrection()
    {
        UpdateSelectedChangeDetails();
        _beforeChangeControl.Text = _liveChange?.BeforeText ?? "";
        _afterChangeControl.Text = _liveChange?.AfterText ?? "";
        _correctionCaptionControl.Text = _liveChange is null ? UiText.NoSelectedChange2 : UiText.Format( UiText.ChangeOf,
            _liveChange.Number,
            _liveComparison?.Changes.Count ?? 0,
            _liveChange.Category,
            ReviewStateLabel( Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ),
            ContentScopeLabel( Session.Project.Options.Scope ) );
        if ( _liveChange is not null )
        {
            Announcer.Announce( AnnouncementTopic.Selection, _correctionCaptionControl.Text );
        }
        foreach ( var button in ( Commands.GetValueOrDefault( "reviewed" ) ?? [] ).OfType<Button>() )
        {
            var label = _liveChange is not null && Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? UiText.MarkPending : UiText.MarkReviewed;
            button.Content = Row( Glyph( "reviewed" ), Text( label ) );
            Describe( button, label );
        }
        foreach ( var id in new[] { "accept", "reviewed", "restore", "apply-next" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = _liveChange is not null;
            }
        }

        var list = _changesPanel.Results;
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
        foreach ( var id in EditorContextCommands )
        {
            var enabled = CommandUnavailable( id ) is null;
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = enabled;
            }
        }

        ShowCommandToggle( "ruler", State.ShowRuler );
        ShowCommandToggle( "formatting-marks", State.ShowFormattingMarks, UiText.EditingGuidesHelp );
        ShowCommandToggle( "whitespace", State.ShowWhitespace, UiText.EditingGuidesHelp );
        UpdateRenderedLayoutCommands();
        UpdateEditorViewCommands();
    }

    /// <summary>Language, formatting, cleanup, view preference and content scope commands that follow the active editor.</summary>
    private static string[] EditorContextCommands =>
    [
        .. InlineCommandIds,
        .. CharacterFormattingCommandIds,
        .. TypographyCommandIds,
        "formatting-marks",
        "whitespace",
        .. ListCommandIds,
        "insert-link",
        "insert-image",
        "insert-footnote",
        "insert-page",
        .. TableEditingCommands.Ids,
        "language",
        "element-language",
        "document-language",
        "format-source",
        "clean-html",
        "source-view-preferences",
        "document-view-preferences",
        "reset-document-view",
        "current-html",
        "entire-epub",
        "continuous"
    ];

    private void ShowCommandToggle( string id, bool isChecked, string? tip = null )
    {
        foreach ( var item in ( Commands.GetValueOrDefault( id ) ?? [] ).OfType<MenuItem>() )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = isChecked;
            if ( tip is not null )
            {
                ToolTip.SetTip( item, tip );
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
    private void UpdateEditorViewCommands()
    {
        var hasDocument = !_pdfFocused && State.ActivePath is { } path && Session.BookFor( State.ActiveSide )?.Resources.ContainsKey( path ) == true;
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
                control.IsVisible = !_pdfFocused;
                control.Classes.Set( "studio-editor-active", active );
                AutomationProperties.SetName( control, UiText.Format( UiText.View2, view, active ? UiText.ActiveViewSuffix : "" ) );
                var description = view switch
                {
                    EditorView.Code => UiText.CodeViewHelp,
                    EditorView.Split => UiText.SplitViewHelp,
                    _ => UiText.DesignViewHelp
                };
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
        var list = _changesPanel.Results;
        if ( list.ItemCount == 0 )
        {
            GlobalStatus.Text = UiText.NoChangesMatchTheCurrentFilters;
            return;
        }
        var next = list.SelectedIndex < 0 ? ( delta < 0 ? list.ItemCount - 1 : 0 ) : Math.Clamp( list.SelectedIndex + delta, 0, list.ItemCount - 1 );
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

    private void RegisterComparisonCommands()
    {
        _commandRouter.Register( "group-changes-file", () =>
        {
            State.GroupChangesByFile = !State.GroupChangesByFile;
            FilterLiveChanges();
        } );
        RegisterComparisonOptionCommands();
        DescribeMergeDirections();
        _commandRouter.Register( "previous", () => MoveLiveChangeAsync( - 1 ), ChangeQueueUnavailable );
        _commandRouter.Register( "next", () => MoveLiveChangeAsync( 1 ), ChangeQueueUnavailable );
        _commandRouter.Register( [ "accept", "reviewed" ],
            id =>
        {
            if ( _liveChange is not null )
            {
                Session.MarkReviewed( _liveChange, id == "accept" || !Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) );
                FilterLiveChanges();
                UpdateLiveCorrection();
                SaveLabel.Text = UiText.Unsaved;
            }
        },
            _ => VisibleChangeUnavailable() );
        _commandRouter.Register( [ "restore", "apply-next" ],
            async id =>
        {
            if ( _liveChange is null || _liveComparison is null )
                return;
            var replacement = id == "restore" ? _liveChange.BeforeText : _afterChangeControl.Text ?? "";
            var originalAnchor = _liveChange.BeforeStart;
            await Session.ReplaceChangeAsync( _liveComparison, _liveChange, replacement );
            await RefreshLiveAsync();
            if ( _liveChange is null )
            {
                var queue = _changesPanel.Results;
                var items = queue.Items.OfType<TextChange>().ToArray();
                queue.SelectedItem = items.Where( c => c.BeforeStart >= originalAnchor ).OrderBy( c => c.BeforeStart ).FirstOrDefault() ?? items.LastOrDefault();
                await SelectedChangeTask;
            }
        },
            _ => VisibleChangeUnavailable() );
        _commandRouter.Register( "validation",
            async () =>
        {
            await _reviewRefresh.RunAsync( async work =>
            {
                if ( !await _analysis.PrepareAsync( Session.Project, Session.ChangeVersion, true, work.Token ) || !work.IsCurrent )
                    return;
                RenderValidationState();
                UpdateFileCommands();
                await FocusToolAsync( WorkspaceDockingState.ValidationPane );
            } );
        } );
        _commandRouter.Register( "validation-profile", EditValidationProfileAsync, () => Session.Project.After is null ? UiText.OpenARevisionToValidateIt : null );
    }

    /// <summary>
    /// Replaces the active validation profile only when the user applies a changed one. The change is versioned and
    /// unsaved until the project is saved, and validation and Export then check the revision against it.
    /// </summary>
    private async Task EditValidationProfileAsync()
    {
        var session = Session;
        var current = session.Project.Profile;
        var changed = await Dialogs.ValidationProfileAsync( this, current );
        if ( changed is null || !ReferenceEquals( session, Session ) || changed.ToJson() == current.ToJson() )
            return;
        session.ChangeValidationProfile( changed );
        await RefreshLiveAsync();
        RenderValidationState();
        UpdateFileCommands();
        GlobalStatus.Text = UiText.ValidationProfileChanged;
    }

    private string? ComparisonContentUnavailable() =>
        Session.Project.After is null || Session.Project.Before is null ? UiText.OpenAnOriginalAndRevisionToCompareContent : null;

    private string? ChangeQueueUnavailable() => _changesPanel.Results.ItemCount == 0 ? UiText.NoChangesMatchTheCurrentFilters : null;

    private string? VisibleChangeUnavailable() => _liveChange is null ? UiText.SelectAVisibleChangeFirst : null;

    private static string ReviewStateLabel( bool reviewed ) => reviewed ? UiText.Reviewed : UiText.Pending;
}
