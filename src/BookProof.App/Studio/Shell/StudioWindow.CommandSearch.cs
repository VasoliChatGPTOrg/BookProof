namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal CommandPaletteWindow? ActiveCommandPalette { get; private set; }

    internal IReadOnlyList<CommandMatch> SearchCommandsFor( string query )
    {
        var extra = ToolDockCommandDefinitions();
        if ( Session.Project.After is { } book )
        {
            extra = extra.Concat( BookStyles.Catalog( book ).Select( style => new CommandDefinition( "select-style:" + style.Id, "Apply style: " + style.Name, "Styles" ) ) );
        }

        return _commandRouter.Search( query, extra );
    }

    private string? CommandUnavailable( string id ) => _commandRouter.Unavailable( id );

    private string? GetCommandUnavailable( string id )
    {
        var after = Session.Project.After;
        var both = after is not null && Session.Project.Before is not null;
        var book = Session.BookFor( State.ActiveSide );
        var content = book?.AllDocuments.Any( d => d.Path == State.ActivePath ) == true;
        var active = Session.Buffers.FirstOrDefault( b => b.Side == State.ActiveSide && b.Path == State.ActivePath );
        if ( FileWriteInProgress )
            return UiText.WaitForTheCurrentFileWriteToFinish;
        if ( id is "source-toggle-fold" or "source-collapse-folds" or "source-expand-folds" )
            return SourceFoldingUnavailable();
        if ( id is "source-match-bracket" or "source-go-line" or "source-match-tag" or "source-open-reference" or "source-find" or "source-replace" )
            return SourceNavigationUnavailable( id );
        if ( id is "language" or "element-language" or "document-language" )
            return LanguageUnavailable( id != "element-language" );
        if ( id.StartsWith( "tool:", StringComparison.Ordinal ) )
            return ToolDock is null || _closingDocument ? UiText.WaitForTheCurrentToolOrDocumentOperation : null;
        if ( id.StartsWith( "layout-", StringComparison.Ordinal ) )
            return WorkspaceLayoutUnavailable( id );
        if ( id == "show-blocking-error" )
            return BlockingFileIssue() is null ? UiText.NoBlockingSourceOrValidationErrorIsAvailable : null;
        if ( id is "move-tab-left" or "move-tab-right" )
            return _pdfFocused || State.ActivePath is null ? UiText.SelectAnOpenBookDocumentToReorder : null;
        if ( id == "close-document" )
            return _pdfFocused || State.ActivePath is null ? UiText.SelectAnOpenBookDocumentToClose : null;
        if ( id == "report" )
            return ReportUnavailable();
        if ( id == "verify-pdf" )
            return PdfVerificationUnavailable();
        if ( id is "format-source" or "clean-html" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content ? UiText.SelectAWritableRevisionXHTMLResourceFirst : active?.Error is not null ? UiText.FixTheInvalidSourceDraftBeforeTransformingIt : null;
        if ( id == "source-complete" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content || State.Editor == EditorView.Design || !Views[ BookSide.Revision ].Editors.ContainsKey( State.ActivePath! ) ? UiText.SelectWritableRevisionXHTMLInCodeOrSplitFirst : null;
        if ( id is "source-wrap" or "source-unwrap" or "source-rename" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content || State.Editor == EditorView.Design || !Views[ BookSide.Revision ].Editors.ContainsKey( State.ActivePath! ) ? UiText.SelectWritableRevisionXHTMLInCodeOrSplitFirst : active?.Error is not null ? UiText.FixTheInvalidSourceDraftBeforeChangingStructure : null;
        if ( id == "sync-now" )
            return SyncUnavailable();
        if ( id is "balance-source-columns" or "focus-source-divider" )
            return ActiveSourceColumns is null ? UiText.ShowAtLeastTwoSourceColumnsFirst : null;
        if ( id == "split-scroll-link" )
            return SplitScrollingUnavailable();
        if ( id is "save" or "export" )
            return FileCommandUnavailable( id );
        if ( id.StartsWith( "select-style:", StringComparison.Ordinal ) )
            return CanApplyNamedStyle() ? null : UiText.SelectAWritableRevisionParagraphFirst;
        if ( id is "set-anchor" or "remove-anchor" or "reset-anchors" )
            return PdfAnchorUnavailable( id );
        if ( id is "pdf-reference-region" or "pdf-clear-region" )
            return PdfRegionUnavailable();
        if ( id.StartsWith( "pdf-", StringComparison.Ordinal ) )
            return Session.Project.PdfContent.IsDefault ? UiText.OpenAnOriginalPDFFirst : null;
        return id switch
        {
            "export" or "modify-style" or "new-style" or "mode-edit" => after is null ? UiText.OpenARevisionEPUBFirst : null,
            "stylesheet" => after?.Resources.Keys.Any( p => p.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) ) != true ? UiText.ThisRevisionHasNoStylesheetResource : null,
            "compare-main" or "compare-notes" or "compare-all" or "ignore-whitespace" or "ignore-soft-hyphens" or "include-hidden" => !both ? UiText.OpenAnOriginalAndRevisionToCompareContent : null,
            "previous" or "next" => this.FindControl<ListBox>( "StudioChanges" )!.ItemCount == 0 ? UiText.NoChangesMatchTheCurrentFilters : null,
            "accept" or "restore" or "apply-next" or "reviewed" => _liveChange is null ? UiText.SelectAVisibleChangeFirst : null,
            "view-code" or "continuous" or "current-html" or "entire-epub" => _pdfFocused || book is null ? UiText.SelectABookSourceFirst : null,
            "source-view-preferences" => _pdfFocused || book is null || !WorkspaceState.IsTextResource( book, State.ActivePath ) ? UiText.SelectATextualBookResourceFirst : null,
            "document-view-preferences" or "reset-document-view" => _pdfFocused || !content ? UiText.SelectAnHTMLXHTMLBookSourceFirst : null,
            "view-split" or "view-design" => _pdfFocused || !content ? UiText.SelectAnHTMLXHTMLBookDocumentFirst : null,
            "pages" => _pdfFocused || !content ? UiText.UseDesignOrSplitInABookSource : State.Editor == EditorView.Code ? UiText.PagesAreAvailableInDesignOrSplitViewCode : null,
            "ruler" => _pdfFocused || !content || State.Editor == EditorView.Code ? UiText.TheRulerIsAvailableInDesignOrSplit : null,
            "undo" => active?.CanUndo == true && !_pdfFocused ? null : !Session.CanUndo || Session.HasDrafts ? UiText.NoActiveDraftEditToUndoApplyDiscardDrafts : null,
            "redo" => active?.CanRedo == true && !_pdfFocused ? null : !Session.CanRedo || Session.HasDrafts ? UiText.NoActiveDraftEditToRedoApplyDiscardDrafts : null,
            "apply-drafts" => !Session.HasDrafts ? UiText.ThereAreNoModifiedDrafts : null,
            "discard-draft" => active?.Modified != true ? UiText.TheActiveResourceHasNoDraftToDiscard : null,
            _ => null
        };
    }

    private void AttachCommandSearch()
    {
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( CommandRouter.Shortcut( e ) != "command-search" )
                return;
            e.Handled = true;
            await ExecuteAsync( "command-search" );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    private async Task ShowCommandSearchAsync()
    {
        if ( _executing || ActiveCommandPalette is not null )
            return;
        string? command;
        try
        {
            ActiveCommandPalette = new CommandPaletteWindow( SearchCommandsFor );
            command = await ActiveCommandPalette.ShowDialog<string?>( this );
        }
        finally
        {
            ActiveCommandPalette = null;
        }
        if ( command is null || _closed )
            return;
        var reason = CommandUnavailable( command );
        if ( reason is not null )
        {
            GlobalStatus.Text = reason;
            return;
        }
        await ExecuteAsync( command );
        if ( ( command is "view-code" or "view-split" ) && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
        {
            editor.TextArea.Focus();
        }
    }

    private async Task FocusToolAsync( string id )
    {
        if ( ToolDock is not null )
        {
            if ( id == "focus-correction" && State.Mode != WorkMode.Compare )
            {
                SetWorkMode( WorkMode.Compare );
                await RefreshLiveAsync();
            }
            var pane = id[ "focus-".Length .. ];
            SelectToolPane( pane );
            if ( pane == "find" )
            {
                EnsureFindPaneSpace();
                _findPanel.FocusQuery();
            }
            if ( pane == "pdf-alignment" )
            {
                EnsurePdfAlignmentSpace();
            }

            GlobalStatus.Text = UiText.Format( UiText.Opened, pane );
            return;
        }
        TabControl tabs;
        if ( id is "focus-changes" or "focus-book" )
        {
            State.NavigatorPinned = true;
            ApplyResponsiveWorkspace();
            tabs = this.FindControl<TabControl>( "StudioNavigator" )!;
            tabs.SelectedIndex = id == "focus-book" ? 1 : 0;
        }
        else if ( id == "focus-inspector" )
        {
            State.InspectorHidden = false;
            State.InspectorPinned = true;
            ApplyResponsiveWorkspace();
            tabs = this.FindControl<TabControl>( "StudioInspectorTabs" )!;
        }
        else
        {
            if ( id == "focus-correction" && State.Mode != WorkMode.Compare )
            {
                SetWorkMode( WorkMode.Compare );
                await RefreshLiveAsync();
            }
            ShowBottomTools();
            tabs = this.FindControl<TabControl>( "StudioToolTabs" )!;
            tabs.SelectedIndex = id switch
            {
                "focus-correction" => 0,
                "focus-validation" => 1,
                "focus-find" => 2,
                _ => 3
            };
        }
        ( tabs.SelectedItem as Control )?.Focus();
        if ( id == "focus-find" )
        {
            EnsureFindPaneSpace();
            _findPanel.FocusQuery();
        }
        if ( id == "focus-pdf-alignment" )
        {
            EnsurePdfAlignmentSpace();
        }

        GlobalStatus.Text = UiText.Format( UiText.Opened, ( tabs.SelectedItem as TabItem )?.Header );
    }
}
