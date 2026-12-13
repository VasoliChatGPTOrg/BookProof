using AngleSharp.Dom;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<string, RibbonGap> _ribbonGaps = RibbonGaps.Create().ToDictionary( gap => gap.Id, StringComparer.Ordinal );

    private readonly TextBlock _changePosition = Text( string.Empty, StudioClasses.Muted );

    private void RegisterRibbonChoices()
    {
        _commandRouter.Register( [ "proof-scope-book", "proof-scope-section", "proof-scope-selection" ],
            id =>
            {
                _proofingScopeOverride = ( State, ProofingScopeForCommand( id )!.Value );
                UpdateContentCommands();
            },
            id => id == "proof-scope-selection" ? InlineFormattingUnavailable() : RevisionUnavailable() );
        _commandRouter.Register( [ "review-filter-all", "review-filter-pending", "review-filter-reviewed", "review-filter-skipped", "review-filter-restored" ],
            id =>
        {
            var value = ReviewFilterFor( id );
            _navigation.Changes.Filter.SelectedItem = _navigation.Changes.Filter.Items.OfType<ViewChoice<ChangeFilter>>().Single( item => item.Value == value );
        },
            _ => ComparisonContentUnavailable() );
        // The status filter's own command opens the same choice the menu entries set.
        _commandRouter.Register( "change-status-filter", () => _navigation.Changes.Filter.IsDropDownOpen = true, ComparisonContentUnavailable );
    }

    private static ChangeFilter ReviewFilterFor( string id ) => id switch
    {
        "review-filter-pending" => ChangeFilter.Pending,
        "review-filter-reviewed" => ChangeFilter.Reviewed,
        "review-filter-skipped" => ChangeFilter.Skipped,
        "review-filter-restored" => ChangeFilter.Restored,
        _ => ChangeFilter.All
    };

    private bool? RibbonChoiceState( string id )
    {
        if ( ProofingScopeForCommand( id ) is { } scope )
            return scope == CurrentProofingScopeKind;
        if ( id.StartsWith( "review-filter-", StringComparison.Ordinal ) && _navigation.Changes.Filter.SelectedItem is ViewChoice<ChangeFilter> selected )
            return ReviewFilterFor( id ) == selected.Value;
        if ( id == DiffGranularityCommand )
            return Session.Project.Options.Granularity == DiffGranularity.Character;
        if ( PrintCommandState( id ) is { } printed )
            return printed;
        if ( ProblemFilterState( id ) is { } listed )
            return listed;
        return id switch
        {
            "proof-live" => State.Proofing.Live,
            "small-caps" => SmallCapsShown,
            "maximize-editor" => EditorMaximized,
            "swap-text-panes" => State.TextPanesSwapped,
            OriginalReferenceCommand => State is { Mode: WorkMode.Compare, OriginalPaneShown: true } && Session.Project.Before is not null,
            PdfReferenceCommand => State is { Mode: WorkMode.Compare, ThreeWay: true },
            "validation-epub2" => Session.Project.Profile.Ruleset == EpubRuleset.Epub2,
            "validation-epub3" => Session.Project.Profile.Ruleset == EpubRuleset.Epub3,
            "validation-profile" => Session.Project.Profile.Ruleset == EpubRuleset.Custom,
            CurrentSourceScope or WholeBookSourceScope or SelectionSourceScope => id == ( _sourceScope ?? CurrentSourceScope ),
            _ => null
        };
    }

    private void RegisterRibbonCommands()
    {
        foreach ( var gap in _ribbonGaps.Values )
        {
            _commandRouter.Register( gap.Id, () => ShowRibbonGapAsync( gap ), () => RibbonGapUnavailable( gap ) );
        }
        _commandRouter.Register( "first-change", () => MoveLiveChangeAsync( - _navigation.Changes.Results.ItemCount ), ChangeQueueUnavailable );
        _commandRouter.Register( "last-change", () => MoveLiveChangeAsync( _navigation.Changes.Results.ItemCount ), ChangeQueueUnavailable );
        _commandRouter.Register( "reading-fit-width",
            async () =>
        {
            State.PresentationFor( State.ActiveSide ).FitToPane = true;
            await RefreshAfterStructureChangeAsync();
        },
            () => State.ActivePath is null || PdfFocused ? UiText.NoDocumentSelected : null );
        _commandRouter.Register( "toggle-page-markers", async () =>
        {
            State.PageBreaks = State.PageBreaks == PageBreakDisplay.Hidden ? PageBreakDisplay.Zigzag : PageBreakDisplay.Hidden;
            await RefreshAfterStructureChangeAsync();
        } );
        _commandRouter.Register( "open-link-target", () => FollowRibbonLinkAsync( false ), () => ContextUnavailable( StudioRibbonTab.Link ) );
        _commandRouter.Register( "footnote-go-reference", () => FollowRibbonLinkAsync( true ), () => ContextUnavailable( StudioRibbonTab.Footnote ) );
        _commandRouter.Register( "validate-active-source",
            async () =>
        {
            var buffer = ActiveBuffer!;
            if ( buffer.Diagnostic is { } diagnostic )
            {
                await NavigateSourceDiagnosticAsync( new( buffer, buffer.Draft, diagnostic, buffer.Modified ) );
            }
            else
            {
                await new RibbonNoticeDialog( UiText.RibbonValidateSource, UiText.Format( UiText.SourceHasNoDiagnostics, buffer.Path ) ).ShowDialog( this );
            }
        },
            () => ActiveBuffer is null ? UiText.NoDocumentSelected : null );
        RegisterNoteNavigation();
        _commandRouter.Register( "maximize-editor", ToggleEditorMaximized );
        _commandRouter.Register( "swap-text-panes",
            async () =>
        {
            CaptureWorkspaceReading();
            State.TextPanesSwapped = !State.TextPanesSwapped;
            await RefreshAfterDraftEditAsync();
        },
            ComparisonContentUnavailable );
        RegisterRibbonChoices();
        RegisterPrintCommands();
        RegisterRibbonAppearance();
        _bookDesignCommands = _commandRouter.RegisterGroup( RegisterBookDesignCommands );
        AttachSourcePanel();
        RegisterBookmarkCommands();
        RegisterRibbonLayouts();
        RegisterColorCommands();
    }

    private Task ShowRibbonGapAsync( RibbonGap gap ) => new RibbonNoticeDialog( UiText.FeatureNotImplemented,
        UiText.Format( UiText.FeatureNotImplementedDetail, gap.Title, gap.Issue ) ).ShowDialog( this );

    private string? ContextUnavailable( StudioRibbonTab tab ) => _availableContexts.Contains( tab ) ? null : UiText.SelectMatchingDocumentObject;

    private string? RibbonGapUnavailable( RibbonGap gap )
    {
        return gap.Eligibility switch
        {
            RibbonEligibility.Book => PdfFocused || Session.BookFor( State.ActiveSide ) is null ? UiText.NoBookSelected : null,
            RibbonEligibility.Revision => RevisionUnavailable(),
            RibbonEligibility.Comparison => gap.Id is "skip-change" or "mark-unresolved" ? VisibleChangeUnavailable() : ComparisonContentUnavailable(),
            RibbonEligibility.Editable => ContentEditingUnavailable(),
            RibbonEligibility.Selection => InlineFormattingUnavailable(),
            RibbonEligibility.Table => ContextUnavailable( StudioRibbonTab.Table ) ?? ContentEditingUnavailable(),
            RibbonEligibility.Image => ContextUnavailable( StudioRibbonTab.Image ) ?? ContentEditingUnavailable(),
            RibbonEligibility.Footnote => ContextUnavailable( StudioRibbonTab.Footnote ) ?? ContentEditingUnavailable(),
            _ => null
        };
    }

    private void UpdateRibbonAvailability()
    {
        if ( !_actionsAttached )
            return;
        ShowActiveLayoutName();
        foreach ( var gap in _ribbonGaps.Values )
        {
            if ( !Commands.TryGetValue( gap.Id, out var controls ) )
                continue;
            var enabled = CommandUnavailable( gap.Id ) is null;
            foreach ( var control in controls )
            {
                control.IsEnabled = enabled;
            }
        }
        ShowCommandToggle( "proof-live", State.Proofing.Live );
        ShowCommandToggle( "small-caps", SmallCapsShown );
        ShowInspectorTableActions();
        ShowChoiceValues();
        ShowReadingToggles();
        var count = Session.Buffers.Count( b => b.Modified );
        _status.ShowDrafts( count );
        foreach ( var button in ( Commands.GetValueOrDefault( "drafts" ) ?? [] ).OfType<Button>() )
        {
            if ( button.Content is StackPanel row && row.Children.OfType<TextBlock>().LastOrDefault() is { } caption )
            {
                caption.Text = UiText.Format( UiText.RibbonDraftCount, count );
            }
        }
    }

    private async Task FollowRibbonLinkAsync( bool backlink )
    {
        if ( ActiveBuffer is not { } buffer || Session.BookFor( buffer.Side ) is not { } book )
            return;
        var element = RibbonElement();
        IElement? anchor = null;
        for ( var current = element; current is not null && anchor is null; current = current.ParentElement )
        {
            if ( current.LocalName == HtmlTags.Anchor )
            {
                anchor = current;
            }
            else if ( backlink && NoteSemantics.IsNote( current.GetAttribute( MarkupAttributes.EpubType ), current.GetAttribute( MarkupAttributes.Role ) ) )
            {
                anchor = current.QuerySelectorAll( HtmlTags.Anchor ).FirstOrDefault( a =>
                    NoteSemantics.IsBacklink( a.GetAttribute( MarkupAttributes.EpubType ), a.GetAttribute( MarkupAttributes.Role ) ) );
            }
        }
        if ( anchor?.GetAttribute( MarkupAttributes.Href ) is not { } href )
        {
            GlobalStatus.Text = UiText.SelectMatchingDocumentObject;
            return;
        }
        var target = SourceNavigation.Resolve( book, buffer.Path, href );
        await OpenExplorerLocationAsync( new DocumentLocation( buffer.Side, target.Path )
        {
            ElementId = target.Fragment
        } );
    }

    private void RegisterRibbonLayouts() =>
        _commandRouter.Register( [ "layout-reading", "layout-source", "layout-proofreading", "layout-validation", "layout-custom" ], OpenEditingArrangementAsync,
            id => RevisionUnavailable() ?? ( id == "layout-proofreading" ? PanelUnavailable( "issues" ) : null ) );

    /// <summary>Opens one arrangement of the editing workspace: its panels, its editor view and the tools the task uses.</summary>
    private async Task OpenEditingArrangementAsync( string id )
    {
        if ( id == "layout-custom" )
        {
            await ChangeWorkspaceLayoutAsync( WorkspaceLayouts.Current( State ) switch
            {
                WorkspaceLayoutKind.PdfCompare => "layout-pdf",
                WorkspaceLayoutKind.Compare => "layout-compare",
                _ => "layout-edit"
            } );
            return;
        }

        await ChangeWorkspaceLayoutAsync( EditingLayout );
        RememberEditingArrangement( id );
        await SetActiveEditorAsync( id == "layout-source" ? EditorView.Code : EditorView.Design );
        if ( id is "layout-proofreading" or "layout-validation" )
        {
            SelectRibbonTab( id == "layout-proofreading" ? StudioRibbonTab.Proofing : StudioRibbonTab.Epub );
            await FocusToolAsync( id == "layout-proofreading" ? "issues" : WorkspaceDockingState.ValidationPane );
        }
        ShowActiveLayoutName();
    }
}
