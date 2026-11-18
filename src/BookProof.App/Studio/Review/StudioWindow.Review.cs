using Avalonia.Automation;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void SetWorkMode( WorkMode mode )
    {
        State.Mode = mode;
        Ribbon.SelectedIndex = mode == WorkMode.Edit ? 1 : 3;
        if ( mode == WorkMode.Edit && Session.Project.After is { } revision )
        {
            State.ActiveSide = BookSide.Revision;
            State.PdfFocused = false;
            State.ActivePath = State.ActiveResources.GetValueOrDefault( BookSide.Revision );
            State.ActivePath = State.ResourceFor( BookSide.Revision, revision );
        }
        SelectNavigatorTool( mode == WorkMode.Edit ? 1 : 0 );
        SelectBottomTool( mode == WorkMode.Edit ? 1 : 0 );
        UpdateWorkModeControls();
    }

    private void UpdateWorkModeControls()
    {
        _correctionTabControl.IsVisible = State.Mode == WorkMode.Compare;
        var tools = _toolTabsControl;
        if ( State.Mode == WorkMode.Edit && ( ToolDock?.IsSelected( "correction" ) ?? tools.SelectedIndex == 0 ) )
        {
            SelectBottomTool( 1 );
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
        _liveComparison is not null && !_analysis.IsComparisonCurrent( Session.Project ) );

    private void UpdateLiveCorrection()
    {
        UpdateSelectedChangeDetails();
        _beforeChangeControl.Text = _liveChange?.BeforeText ?? "";
        _afterChangeControl.Text = _liveChange?.AfterText ?? "";
        _correctionCaptionControl.Text = _liveChange is null ? UiText.NoSelectedChange2 : UiText.Format( UiText.ChangeOf,
            _liveChange.Number,
            _liveComparison?.Changes.Count ?? 0,
            _liveChange.Kind,
            ( Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? "Reviewed" : "Pending" ),
            ContentScopeLabel( Session.Project.Options.Scope ) );
        foreach ( var button in ( Commands.GetValueOrDefault( "reviewed" ) ?? [] ).OfType<Button>() )
        {
            var label = _liveChange is not null && Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) ? "Mark pending" : "Mark reviewed";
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
                ToolTip.SetTip( control, id == "previous" ? UiText.PreviousVisibleChangeAltUp : UiText.NextVisibleChangeAltDown );
            }
        }
    }

    private void UpdateEditorContext()
    {
        foreach ( var item in ( Commands.GetValueOrDefault( "paper-theme" ) ?? [] ).OfType<MenuItem>() )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = State.DarkPaper;
            ToolTip.SetTip( item, UiText.DisplayDarkDocumentPaperWithoutChangingBookColorsOr );
        }
        foreach ( var id in new[]
        {
            "language",
            "element-language",
            "document-language",
            "format-source",
            "clean-html",
            "source-view-preferences",
            "document-view-preferences",
            "reset-document-view"
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = CommandUnavailable( id ) is null;
            }
        }

        var code = State.Editor == EditorView.Code;
        foreach ( var item in ( Commands.GetValueOrDefault( "ruler" ) ?? [] ).OfType<MenuItem>() )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.IsChecked = State.ShowRuler;
        }
        var content = Session.BookFor( State.ActiveSide )?.AllDocuments.Any( d => d.Path == State.ActivePath ) == true;
        foreach ( var control in Commands.GetValueOrDefault( "view-code" ) ?? [] )
        {
            control.IsEnabled = State.ActivePath is not null && !_pdfFocused;
        }

        foreach ( var id in new[] { "view-split", "view-design" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = content && !_pdfFocused;
            }
        }

        foreach ( var id in new[] { "pages", "ruler" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = content && !code && !_pdfFocused;
                ToolTip.SetTip( control, code ? UiText.AvailableInDesignOrSplitViewSourceCodeIs : id == "pages" ? UiText.ShowDocumentPages : UiText.ShowTheOptionalRuler );
            }
        }

        foreach ( var id in new[] { "current-html", "entire-epub", "continuous" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = !_pdfFocused;
            }
        }

        foreach ( var id in new[] { "view-code", "view-split", "view-design" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsVisible = !_pdfFocused;
            }
        }

        foreach ( var ( id, view ) in new[]
        {
            ( "view-code", EditorView.Code ),
            ( "view-split", EditorView.Split ),
            ( "view-design", EditorView.Design )
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                var active = !_pdfFocused && State.ActivePath is { } path && Session.BookFor( State.ActiveSide )?.Resources.ContainsKey( path ) == true && State.Editor == view;
                control.Classes.Set( "studio-editor-active", active );
                AutomationProperties.SetName( control, UiText.Format( UiText.View2, view, ( active ? " (active)" : "" ) ) );
                var description = view switch
                {
                    EditorView.Code => "Show the current resource as source code.",
                    EditorView.Split => "Show linked Code and Design for the current HTML.",
                    _ => "Show the current HTML in Design."
                };
                AutomationProperties.SetHelpText( control, UiText.Format( UiText.ViewChangesPreserveDrafts, ( active ? "Active view. " : "" ), description, ( control.IsEnabled ? "" : " Select an HTML resource first." ) ) );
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
        _commandRouter.Register( [ "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" ], async id =>
        {
            await ToggleComparisonOptionAsync( id );
        } );
        _commandRouter.Register( "compare-main", () => SetComparisonContentAsync( TextScope.MainText ) );
        _commandRouter.Register( "compare-notes", () => SetComparisonContentAsync( TextScope.Footnotes ) );
        _commandRouter.Register( "compare-all", () => SetComparisonContentAsync( TextScope.All ) );
        _commandRouter.Register( "previous", () => MoveLiveChangeAsync( - 1 ) );
        _commandRouter.Register( "next", () => MoveLiveChangeAsync( 1 ) );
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
        } );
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
        } );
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
    }
}
