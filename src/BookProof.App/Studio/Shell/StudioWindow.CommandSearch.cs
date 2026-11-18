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
            return "Wait for the current file write to finish.";
        if ( id is "source-toggle-fold" or "source-collapse-folds" or "source-expand-folds" )
            return SourceFoldingUnavailable();
        if ( id is "source-match-bracket" or "source-go-line" or "source-match-tag" or "source-open-reference" or "source-find" or "source-replace" )
            return SourceNavigationUnavailable( id );
        if ( id is "language" or "element-language" or "document-language" )
            return LanguageUnavailable( id != "element-language" );
        if ( id.StartsWith( "tool:", StringComparison.Ordinal ) )
            return ToolDock is null || _closingDocument ? "Wait for the current tool or document operation." : null;
        if ( id.StartsWith( "layout-", StringComparison.Ordinal ) )
            return WorkspaceLayoutUnavailable( id );
        if ( id == "show-blocking-error" )
            return BlockingFileIssue() is null ? "No blocking source or validation error is available." : null;
        if ( id is "move-tab-left" or "move-tab-right" )
            return _pdfFocused || State.ActivePath is null ? "Select an open book document to reorder." : null;
        if ( id == "close-document" )
            return _pdfFocused || State.ActivePath is null ? "Select an open book document to close." : null;
        if ( id == "report" )
            return ReportUnavailable();
        if ( id == "verify-pdf" )
            return PdfVerificationUnavailable();
        if ( id is "format-source" or "clean-html" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content ? "Select a writable revision XHTML resource first." : active?.Error is not null ? "Fix the invalid source draft before transforming it." : null;
        if ( id == "source-complete" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content || State.Editor == EditorView.Design || !Views[ BookSide.Revision ].Editors.ContainsKey( State.ActivePath! ) ? "Select writable revision XHTML in Code or Split first." : null;
        if ( id is "source-wrap" or "source-unwrap" or "source-rename" )
            return _pdfFocused || State.ActiveSide != BookSide.Revision || !content || State.Editor == EditorView.Design || !Views[ BookSide.Revision ].Editors.ContainsKey( State.ActivePath! ) ? "Select writable revision XHTML in Code or Split first." : active?.Error is not null ? "Fix the invalid source draft before changing structure." : null;
        if ( id == "sync-now" )
            return SyncUnavailable();
        if ( id is "balance-source-columns" or "focus-source-divider" )
            return ActiveSourceColumns is null ? "Show at least two source columns first." : null;
        if ( id == "split-scroll-link" )
            return SplitScrollingUnavailable();
        if ( id is "save" or "export" )
            return FileCommandUnavailable( id );
        if ( id.StartsWith( "select-style:", StringComparison.Ordinal ) )
            return CanApplyNamedStyle() ? null : "Select a writable revision paragraph first.";
        if ( id is "set-anchor" or "remove-anchor" or "reset-anchors" )
            return PdfAnchorUnavailable( id );
        if ( id is "pdf-reference-region" or "pdf-clear-region" )
            return PdfRegionUnavailable();
        if ( id.StartsWith( "pdf-", StringComparison.Ordinal ) )
            return Session.Project.PdfBytes is null ? "Open an original PDF first." : null;
        return id switch
        {
            "export" or "modify-style" or "new-style" or "mode-edit" => after is null ? "Open a revision EPUB first." : null,
            "stylesheet" => after?.Resources.Keys.Any( p => p.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) ) != true ? "This revision has no stylesheet resource." : null,
            "compare-main" or "compare-notes" or "compare-all" or "ignore-whitespace" or "ignore-soft-hyphens" or "include-hidden" => !both ? "Open an original and revision to compare content." : null,
            "previous" or "next" => this.FindControl<ListBox>( "StudioChanges" )!.ItemCount == 0 ? "No changes match the current filters." : null,
            "accept" or "restore" or "apply-next" or "reviewed" => _liveChange is null ? "Select a visible change first." : null,
            "view-code" or "continuous" or "current-html" or "entire-epub" => _pdfFocused || book is null ? "Select a book source first." : null,
            "source-view-preferences" => _pdfFocused || book is null || !WorkspaceState.IsTextResource( book, State.ActivePath ) ? "Select a textual book resource first." : null,
            "document-view-preferences" or "reset-document-view" => _pdfFocused || !content ? "Select an HTML/XHTML book source first." : null,
            "view-split" or "view-design" => _pdfFocused || !content ? "Select an HTML/XHTML book document first." : null,
            "pages" => _pdfFocused || !content ? "Use Design or Split in a book source." : State.Editor == EditorView.Code ? "Pages are available in Design or Split view. Code uses continuous source lines." : null,
            "ruler" => _pdfFocused || !content || State.Editor == EditorView.Code ? "The ruler is available in Design or Split." : null,
            "undo" => active?.CanUndo == true && !_pdfFocused ? null : !Session.CanUndo || Session.HasDrafts ? "No active draft edit to undo; apply/discard drafts before undoing a committed transaction." : null,
            "redo" => active?.CanRedo == true && !_pdfFocused ? null : !Session.CanRedo || Session.HasDrafts ? "No active draft edit to redo; apply/discard drafts before redoing a committed transaction." : null,
            "apply-drafts" => !Session.HasDrafts ? "There are no modified drafts." : null,
            "discard-draft" => active?.Modified != true ? "The active resource has no draft to discard." : null,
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

            GlobalStatus.Text = "Opened " + pane;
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

        GlobalStatus.Text = "Opened " + ( tabs.SelectedItem as TabItem )?.Header;
    }
}
