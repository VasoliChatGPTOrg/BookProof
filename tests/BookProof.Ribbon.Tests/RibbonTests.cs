using AngleSharp.Html.Parser;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon.Pages;
using Vipl.BookProof.Ribbon.Workspaces;
using Xunit;

namespace Vipl.BookProof.Ribbon.Tests;

public sealed class RibbonTests
{
    // #709. Studio must expose both task pages even when the starting workspace hides them.
    [ Fact ]
    public async Task StudioRegistersStructureAndWorkspaceTools()
    {
        var services = new ServiceCollection();
        new RibbonCatalog( key => key, () => new HashSet<string>(), InvalidRegistration, id => id, id => id ).RegisterStudioPages( services );
        await using var provider = services.BuildServiceProvider();
        var pages = provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( key => key ) ).ToDictionary( ribbon => ribbon.Page.Tab );
        var structure = pages[ StudioRibbonTab.Structure ];
        var workspace = pages[ StudioRibbonTab.Workspace ];
        Assert.Equal( 65, structure.Page.Order );
        Assert.Equal( 105, workspace.Page.Order );
        Assert.Equal( [ "navigation", "chapters", "semantics" ], structure.Sections.Select( section => section.Id ) );
        Assert.Equal( [ "workspace", "configuration", "library" ], workspace.Sections.Select( section => section.Id ) );
        // #709. The two destinations share a pane, but the Contents label must never activate Resources.
        Assert.True( structure.Sections[ 0 ].Create().Items[ 0 ] is RibbonColumn
        {
            Items: [ RibbonButton { Id: "book-contents", Label: "Contents" }, RibbonButton { Id: "focus-book", Label: "RibbonResources" } ]
        } );
        Assert.True( structure.Sections[ 1 ].Create().Items is [
            RibbonButton { Id: "file-add-document" },
            RibbonColumn { Items: [ RibbonButton { Id: "file-move-up" }, RibbonButton { Id: "file-move-down" } ] },
            RibbonColumn { Items: [ RibbonButton { Id: "insert-section-break" }, RibbonButton { Id: "file-merge-next" } ] },
            RibbonColumn { Items: [ RibbonButton { Id: "file-rename" }, RibbonButton { Id: "file-remove" } ] }
        ] );
        Assert.True( structure.Sections.Last().Create().Items[ 0 ] is RibbonButton { Id: "structure-overview" } );
        Assert.True( workspace.Sections.First().Create().Items[ 0 ] is RibbonButton { Id: "workspace-customize" } );
    }

    // #647 and #617. At compact widths the active caption must fit beside the real actions and the overflow button.
    [ Fact ]
    public void CompactCaptionFitsAlongsideActions()
    {
        Assert.True( RibbonLayout.ActiveTabLimit( 340, 80, 160, null, 32 ) == 100, "No overflow button needs space when all tabs fit" );
        Assert.True( RibbonLayout.ActiveTabLimit( 340, 80, 160, 0, 32 ) == 68, "Unmeasured overflow reserves the caption width" );
        Assert.True( RibbonLayout.ActiveTabLimit( 340, 80, 160, 44, 32 ) == 56, "Measured overflow can exceed the caption width" );
        Assert.True( RibbonLayout.ActiveTabLimit( 250, 80, 160, 44, 32 ) == 0, "The selected caption limit cannot be negative" );
    }

    // #647 and #573 (3022b5cc): a wide strip must not probe compact controls or create a More groups button.
    [ Fact ]
    public void WideStripSkipsOverflowMeasurement()
    {
        var wide = RibbonLayout.Fit( [ new FullGroup(), new FullGroup() ], 204, 4, UnexpectedOverflow );
        Assert.True( wide.Width == 204
            && wide.Groups.All( item => item is { Size: RibbonGroupSize.Full, InOverflow: false } ), "Full groups fit exactly including the gap" );
    }

    // #647 and #573: preserve the two reduction passes and the rightmost-first tie break of the original strip.
    [ Fact ]
    public void GroupsShrinkInPriorityOrder()
    {
        IRibbonGroupMetrics[] groups = [ new Metrics( 1 ), new Metrics( 3 ), new Metrics( 3 ) ];
        var compact = RibbonLayout.Fit( groups, 288, 4, UnexpectedOverflow );
        Assert.True( compact.Width == 288
            && compact.Groups.Select( item => item.Size ).SequenceEqual( [ RibbonGroupSize.Full, RibbonGroupSize.Full, RibbonGroupSize.Compact ] ), "The rightmost low priority group compacts first" );
        var collapsed = RibbonLayout.Fit( groups, 247, 4, UnexpectedOverflow );
        Assert.True( collapsed.Width == 228
            && collapsed.Groups.Select( item => item.Size ).SequenceEqual( [ RibbonGroupSize.Compact, RibbonGroupSize.Compact, RibbonGroupSize.Collapsed ] ), "All useful compact sizes precede the first collapsed group" );
    }

    // #573 and #647: touch captions may be wider than the commands they replace. Never increase width to reduce a group.
    [ Fact ]
    public void LongCaptionsNeverIncreaseWidth()
    {
        var longCaption = RibbonLayout.Fit( [ new Metrics( 0 ), new Metrics( 1, 110, 105 ) ], 184, 4, UnexpectedOverflow );
        Assert.True( longCaption.Width == 184 && longCaption.Groups[ 1 ].Size == RibbonGroupSize.Full, "A larger compact measurement is skipped" );
    }

    // #573: a phone must reserve the More groups button, retain one group and list moved groups in original order.
    [ Fact ]
    public void PhoneOverflowRetainsOneGroup()
    {
        IRibbonGroupMetrics[] phone = [ new Metrics( 1 ), new Metrics( 3 ), new Metrics( 0 ), new Metrics( 2 ) ];
        var overflow = RibbonLayout.Fit( phone, 160, 4, () => 28 );
        Assert.True( overflow.Width == 156
            && overflow.Groups.Select( item => item.InOverflow ).SequenceEqual( [ false, true, false, true ] ), "The overflow button and gaps count toward the budget" );
        var narrow = RibbonLayout.Fit( phone, 35, 4, () => 28 );
        Assert.True( narrow.Width == 35
            && narrow.Groups.Count( item => !item.InOverflow ) == 1
            && !narrow.Groups[ 2 ].InOverflow, "Even at the minimum width the most important group stays visible" );
        var single = RibbonLayout.Fit( [ new Metrics( 0 ) ], 40, 4, UnexpectedOverflow );
        Assert.True( single.Groups.Single() is { Size: RibbonGroupSize.Collapsed, InOverflow: false }
            && single.Width == 40, "A single group never opens an empty overflow menu" );
    }

    // #239 (8891740c) and #647: a selection activates all matching ancestors, and changing panes clears stale matches.
    [ Fact ]
    public void SelectionActivatesMatchingAncestors()
    {
        var document = new HtmlParser().ParseDocument( "<table><tr><td><a role='doc-noteref' href='#note'><img id='target'></a></td></tr></table>" + "<aside role='doc-footnote'><p id='body'>Note</p></aside><a id='name'>Anchor</a><figure><span id='legend'>Figure</span></figure>" );
        var context = new RibbonContext();
        context.Update( document.GetElementById( "target" ), true );
        Assert.True( Matches( context, StudioRibbonTab.Table, StudioRibbonTab.Image, StudioRibbonTab.Footnote, StudioRibbonTab.Link, StudioRibbonTab.Source ), "A linked note image inside a table exposes every matching tab in Code" );
        context.Update( document.GetElementById( "body" ), false );
        Assert.True( Matches( context, StudioRibbonTab.Footnote ), "Design inside a note discards the previous source and link contexts" );
        context.Update( document.GetElementById( "name" ), false );
        Assert.True( Matches( context ), "An anchor without href has no link context" );
        context.Update( document.GetElementById( "legend" ), false );
        Assert.True( Matches( context, StudioRibbonTab.Image ), "A figure caption belongs to the image context" );
        context.Update( null, true );
        Assert.True( Matches( context, StudioRibbonTab.Source ), "A source caret with no element still offers the Source tab" );
        context.Update( null, false );
        Assert.True( Matches( context ), "Leaving the document clears every contextual tab" );
    }

    // #647 and #357 (1a50e28a, f579a83e). The same ordered choices drive picker previews,
    // saved name reservations and the active caption after reopening a project.
    [ Fact ]
    public void WorkspaceChoicesAndReset()
    {
        var choices = WorkspaceLayoutChoice.All;
        Assert.True( choices.Select( item => ( item.Id, item.TitleKey ) ).SequenceEqual( [ ( "layout-edit", "RibbonEditing" ),
            ( "layout-reading", "RibbonReading" ),
            ( "layout-source", "RibbonSourceEditing" ),
            ( "layout-proofreading", "RibbonProofreading" ),
            ( "layout-compare", "RibbonFullComparison" ),
            ( "layout-pdf", "RibbonThreeWayComparison" ),
            ( "layout-validation", "Validation" ) ] ),
            "The picker retains the seven commands and localized title keys in display order" );
        Assert.True( choices.Select( item => ( item.Navigator, item.Editors, item.Inspector, item.Bottom ) ).SequenceEqual( [ ( true, 1, true, false ),
            ( false, 1, false, false ),
            ( true, 2, false, false ),
            ( false, 1, true, false ),
            ( false, 2, false, true ),
            ( false, 3, false, true ),
            ( false, 1, false, true ) ] ),
            "Layout previews retain each editor, navigator, inspector and bottom panel" );
        foreach ( var arrangement in Enum.GetValues<EditingArrangement>() )
        {
            var selected = WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.Edit, arrangement );
            Assert.True( WorkspaceLayoutChoice.ArrangementFor( selected.Id ) == arrangement
                && WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.Compare, arrangement ).Id == "layout-compare"
                && WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.PdfCompare, arrangement ).Id == "layout-pdf",
                $"Only Edit restores the {arrangement} arrangement" );
        }

        Assert.True( WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.Edit, ( EditingArrangement ) int.MaxValue ).Id == "layout-edit"
            && WorkspaceLayoutChoice.ArrangementFor( "unknown" ) == EditingArrangement.Editing, "Unknown arrangements return to the editing layout" );
        // #647. Preserve the reset behavior extracted in 800324dd, including a removed scan.
        Assert.True( WorkspaceLayoutChoice.ResetTarget( WorkspaceLayoutKind.Edit, false, false ) == WorkspaceLayoutKind.Compare
            && WorkspaceLayoutChoice.ResetTarget( WorkspaceLayoutKind.PdfCompare, true, false ) == WorkspaceLayoutKind.Compare
            && WorkspaceLayoutChoice.ResetTarget( WorkspaceLayoutKind.PdfCompare, true, true ) == WorkspaceLayoutKind.PdfCompare
            && WorkspaceLayoutChoice.ResetTarget( WorkspaceLayoutKind.Edit, true, false ) == WorkspaceLayoutKind.Edit,
            "Reset falls back to Compare only when the current layout lost a required source" );
        Assert.True( choices.All( choice => WorkspaceLayoutChoice.Target( choice.Id, WorkspaceLayoutKind.Compare ) == choice.Kind )
            && WorkspaceLayoutChoice.Target( "layout-custom", WorkspaceLayoutKind.PdfCompare ) == WorkspaceLayoutKind.PdfCompare, "The layout command and the selected preview use one target" );
    }

    // #647: registration must work in a feature referencing only the ribbon package. Composition may
    // run before the language is chosen and must not eagerly render buttons or materialize their captions.
    [ Fact ]
    public void RegistrationDefersCaptionAndControlCreation()
    {
        var caption = "Before";
        ContextRibbonTab source = new( StudioRibbonTab.Source, 20, () => caption );
        ContextRibbonTab table = new( StudioRibbonTab.Table, 10, () => "Table" );
        RibbonSection editing = new( source.Tab,
            "editing",
            20,
            () => new( caption,
                1,
                new RibbonColumn( new RibbonRow( new RibbonButton( "source-find", caption, "search", RibbonCommandSize.Icon ) ), new RibbonButton( "source-word-wrap", caption, "align-left", RibbonCommandSize.Small, Checkable: true ) ) ) );
        var tools = editing with
        {
            Id = "tools",
            Order = 10
        };
        var layout = new RibbonContributions( [ source, table ], [ editing, tools, tools with
        {
            Id = "before"
        } ], InvalidRegistration );
        caption = "After";
        Assert.True( layout.ContextTabs is [ var active ]
            && active.Title() == caption, "Only populated contextual tabs are offered in the current language" );
        Assert.True( layout.Sections( source.Tab ).Select( section => section.Id ).SequenceEqual( [ "before", "tools", "editing" ] ), "Placement order takes precedence over group IDs and insertion order" );
        Assert.True( layout.Sections( source.Tab ).Last().Create() is { Caption: "After", Items: [ RibbonColumn { Items: [ RibbonRow { Items: [ RibbonButton { Size: RibbonCommandSize.Icon, Id: "source-find" } ] }, RibbonButton { Label: "After", Checkable: true, Id: "source-word-wrap" } ] } ] },
            "A feature can contribute nested commands without UI or handler dependencies" );
        Assert.False( layout.Sections( table.Tab ).Any(), "Missing contributions return no controls" );
    }

    // #647 and #709. The shared groups from bf8cd0d6 and 020c6c0d also serve
    // workspaces without a provider. The language may change after module registration.
    [ Fact ]
    public void SharedPageTracksLanguage()
    {
        var locale = "en";
        var sharedPage = ReferencesRibbon.Create( Translate );
        RibbonSection additional = new( StudioRibbonTab.References, "extra", 15, () => new( Translate( "Extra" ), 1 ) );
        var shared = new RibbonContributions( ContextRibbons.Tabs( Translate ).Reverse(),
            [ additional, .. ContextRibbons.Sections( Translate ).Reverse(), .. sharedPage.Sections.Reverse() ],
            InvalidRegistration,
            [ sharedPage.Page ] );
        locale = "sr";
        Assert.True( shared.Pages.Single() is { Tab: StudioRibbonTab.References, Order: 50 }
            && sharedPage.Page.Title() == "sr/RibbonReferences", "The shared References page uses the current language" );
        Assert.True( shared.Sections( StudioRibbonTab.References ).Select( group => ( group.Id, group.Create().Priority ) ).SequenceEqual( [ ( "notes", 0 ),
            ( "extra", 1 ),
            ( "citations", 1 ),
            ( "bibliography", 2 ),
            ( "zotero", 4 ),
            ( "navigation", 1 ),
            ( "captions-and-index", 3 ) ] ),
            "An extension fits between Notes and Citations without changing overflow priorities" );
        Assert.True( shared.ContextTabs.Select( tab => ( tab.Title(), shared.Sections( tab.Tab ).Count() ) ).SequenceEqual( [ ( "sr/Table", 3 ), ( "sr/Image", 2 ), ( "sr/Footnote", 1 ), ( "sr/Link", 1 ), ( "sr/Source", 3 ) ] ),
            "All five contextual tabs retain their order and tools independent of registration order" );
        Assert.True( shared.Sections( StudioRibbonTab.Source ).Last().Create() is { Caption: "sr/View", Items: [ RibbonColumn { Items: [ RibbonButton { Id: "source-word-wrap", Checkable: true, Label: "sr/SourceWordWrapCommand" }, RibbonButton { Id: "source-auto-complete", Checkable: true } ] }, RibbonButton { Id: "source-format-options" } ] },
            "Source retains both live toggles and its formatting command" );
        return;

        string Translate( string key ) => $"{locale}/{key}";
    }

    // #647 and #470 (e271000b, 9ee6e251). Both pages work without a specific workspace
    // package. Preserve the draft choices and the two presentations of the same Cancel action.
    [ Fact ]
    public async Task CheckingAndViewPagesRespectRegistrationAndLocale()
    {
        var locale = "en";
        var epub = ValidationRibbons.Epub( Translate );
        var validation = ValidationRibbons.Validation( Translate );
        // #647 and #239 (8891740c, 7aa8e154). Interleave Proofing and View with the two
        // checking pages. Order and language are independent of registration order.
        var proofing = ProofingRibbon.Create( Translate );
        var view = ViewRibbon.Create( Translate );
        // #671 and #653. The host leaves the Dictionary group of the Reading page to the installed dictionary module, which brings it since #440
        // (LexiconChecks.DictionaryRegistration), so an edition without the module has no empty group.
        var full = new ServiceCollection();
        new RibbonCatalog( Translate, () => new HashSet<string>(), InvalidRegistration, id => id, id => id ).RegisterStudioPages( full );
        await using ( var provider = full.BuildServiceProvider() )
        {
            Assert.DoesNotContain( provider.GetServices<RibbonSection>(), section => section is { Tab: StudioRibbonTab.Reading, Id: "dictionaries" } );
        }

        WorkspaceRibbon[] reversed = [ view, validation, proofing, epub ];
        var sharedTools = new RibbonContributions( [], reversed.SelectMany( ribbon => ribbon.Sections.Reverse() ), InvalidRegistration, reversed.Select( ribbon => ribbon.Page ) );
        locale = "sr";
        Assert.True( sharedTools.Pages.Select( page => ( page.Order, page.Title() ) ).SequenceEqual( [ ( 60, "sr/EPUB" ), ( 70, "sr/Review" ), ( 90, "sr/Validation" ), ( 110, "sr/View" ) ] ),
            "Shared checking and review pages resolve their headings in the current language and retain their header positions" );
        // #709. V18 moves Drafts, Issues and Panels. Check the overflow priority of each named group in display order.
        var sourceGroups = Groups( StudioRibbonTab.Epub, ( "package", 1 ), ( "structure", 1 ), ( "source", 1 ), ( "drafts", 0 ), ( "validation", 0 ) );
        var checkingGroups = Groups( StudioRibbonTab.Validation, ( "checks", 0 ), ( "findings", 0 ), ( "profiles", 1 ) );
        Assert.True( sourceGroups[ "drafts" ].Items[ 0 ] is RibbonSplitButton { Id: "apply-drafts", Label: "sr/ApplyDrafts", Choices: [ ( _, "apply-selected-drafts" ), ( _, "apply-drafts" ) ] }, "Applying drafts keeps the primary action and both ordered scope choices" );
        Assert.True( sourceGroups[ "validation" ].Items[ 2 ] is RibbonColumn { Items: [ RibbonRow { Items: [ _, RibbonButton { Id: "validation-cancel", Size: RibbonCommandSize.Icon, Label: "sr/CancelRunningValidation" } ] }, _ ] }
            && checkingGroups[ "checks" ].Items[ 1 ] is RibbonColumn { Items: [ RibbonButton { Id: "validation-cancel", Size: RibbonCommandSize.Small, Label: "sr/Cancel", Name: "sr/CancelRunningValidation" }, _ ] },
            // #746, "give each action one identity": the short caption of the second control is not its name.
            "Both Cancel controls address one validation job by one accessible name" );
        // #647 and #649: the shared check page describes preflight using the same portable button contract as other commands.
        Assert.True( checkingGroups[ "checks" ].Items.Last() is RibbonColumn { Items: [ RibbonButton { Id: "print-preflight", Label: "sr/PrintCommandPreflight", Icon: "print-preflight", Size: RibbonCommandSize.Small } ] }, "Validation presents print preflight as a localized small command" );
        var reviewTools = Groups( StudioRibbonTab.Proofing, ( "proofing", 0 ), ( "issues", 0 ), ( "language", 1 ), ( "dictionaries", 0 ), ( "checks", 1 ), ( "cleanup", 2 ) );
        var viewTools = Groups( StudioRibbonTab.View, ( "document", 0 ), ( "panels", 0 ), ( "display", 1 ), ( "appearance", 1 ), ( "window", 2 ) );
        // #709. Window reuses the studio's existing panel, layout and workspace commands.
        Assert.True( viewTools[ "window" ] is
        {
            Caption: "sr/RibbonWindow",
            Items: [
                RibbonColumn { Items: [ RibbonButton { Id: "tool-docking" }, RibbonButton { Id: "layout-manage" } ] },
                RibbonButton { Id: "workspace-customize" } ]
        } );
        // #653 (763ea6c1). The host projects installed dictionaries each time the group is built.
        Assert.True( reviewTools[ "dictionaries" ].Items.Single() is RibbonColumn { Items: [ _, RibbonRow { Items: [ RibbonControl<ProofingRibbonField> { Placement: ProofingRibbonField.Dictionaries }, _ ] } ] },
            "The proofing dictionary menu still accepts installed lookup commands" );
        // #647 (3e8a4855) and #239. The two panel rows and the More menu toggle the same
        // eight targets. Only the Search and Source captions differ in the menu.
        var panelItems = viewTools[ "panels" ].Items;
        var rows = ( ( RibbonColumn ) panelItems[ 0 ] ).Items.Cast<RibbonRow>().ToArray();
        var icons = rows.SelectMany( row => row.Items ).Cast<RibbonButton>().ToArray();
        var panelChoices = ( ( RibbonChoiceMenu ) panelItems[ 1 ] ).Choices;
        Assert.True( rows is [ { Items.Length: 4 }, { Items.Length: 4 } ]
            && icons.Select( button => button.Id ).SequenceEqual( [ "toggle-panel:book", "toggle-panel:styles", "toggle-panel:issues", "toggle-panel:bookmarks", "toggle-panel:find", "toggle-panel:source", "toggle-panel:dictionaries", "toggle-panel:history" ] ),
            "View keeps two rows of four panel shortcuts in their original order" );
        Assert.True( panelChoices.Take( icons.Length ).Select( choice => choice.Id ).SequenceEqual( icons.Select( button => button.Id ) )
            && panelChoices[ icons.Length ].Label == "sr/RibbonResources"
            && panelChoices.Skip( icons.Length ).Select( choice => choice.Id ).SequenceEqual( [ "focus-book", "tool-docking", "auto-panels", "focus-source-divider", "balance-source-columns" ] ),
            "The More menu follows the shortcuts with Resources and the four layout actions" );
        Assert.True( icons[ 4 ].Label == "sr/RibbonSearchPanel"
            && panelChoices[ 4 ].Label == "sr/RibbonSearch"
            && icons[ 5 ].Label == "sr/RibbonSourceEditor"
            && panelChoices[ 5 ].Label == "sr/Source", "Short menu captions preserve the longer accessible names of the Search and Source buttons" );
        return;

        Dictionary<string, RibbonGroupContent> Groups( StudioRibbonTab tab, params ( string Id, int Priority )[] expected )
        {
            var groups = sharedTools.Sections( tab ).Select( section => ( section.Id, Content: section.Create() ) ).ToArray();
            Assert.Equal( expected, groups.Select( group => ( group.Id, group.Content.Priority ) ) );
            return groups.ToDictionary( group => group.Id, group => group.Content, StringComparer.Ordinal );
        }

        string Translate( string key ) => $"{locale}/{key}";
    }

    // #647 and #432 (31bdaa88). A portable workspace may be opened by an edition missing
    // the initial page. The saved order takes precedence over the order of installed pages.
    [ Fact ]
    public void PortableWorkspaceRestoresInstalledPages()
    {
        var proofing = ProofingRibbon.Create( key => key );
        var view = ViewRibbon.Create( key => key );
        var epub = ValidationRibbons.Epub( key => key );
        var validation = ValidationRibbons.Validation( key => key );
        var basis = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
        CustomWorkspace desk = new( "desk",
            "Desk",
            WorkspaceKind.Edit,
            [ StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.Insert ],
            [ StudioRibbonTab.Validation ],
            nameof( StudioRibbonTab.Epub ),
            [],
            EditingArrangement.Editing,
            WorkspaceLayoutKind.Edit,
            null );
        RibbonPage insert = new( StudioRibbonTab.Insert, 40, () => "Insert" );
        var reduced = WorkspaceRibbonLayout.Restore( basis, desk, [ insert, proofing.Page, view.Page ] );
        Assert.True( reduced.Descriptor.First == StudioRibbonTab.Proofing
            && !reduced.Descriptor.Offers( StudioRibbonTab.View ), "A missing first page selects the first installed page in the custom layout" );
        Assert.True( WorkspaceRibbonLayout.Restore( basis, desk, [ insert, epub.Page, proofing.Page ] ).Descriptor.First == StudioRibbonTab.Epub, "The original opening page remains available on return to the full edition" );
        // #647 and #412 (9a429d0c). Keep View as the fallback when it is offered, including in More tabs.
        var withView = desk with
        {
            Optional = [ StudioRibbonTab.View ]
        };
        Assert.True( WorkspaceRibbonLayout.Restore( basis, withView, [ proofing.Page, view.Page ] ).Descriptor.First == StudioRibbonTab.View, "A layout offering View retains its standard fallback" );
        Assert.True( WorkspaceRibbonLayout.Restore( basis, withView, [ insert ] ).Descriptor.First == StudioRibbonTab.Insert, "The fallback must itself be installed" );
        Assert.True( WorkspaceRibbonLayout.Restore( basis, desk, [ validation.Page, view.Page ] ).Descriptor.First == StudioRibbonTab.Validation, "An available optional page can replace an entirely missing tab strip" );
        Assert.True( WorkspaceRibbonLayout.Restore( basis, desk, [ view.Page ] ).Descriptor == basis, "A layout without any usable pages falls back to its built-in workspace" );
        // #647 and #432. User-defined pages remain usable when no installed page can open the layout.
        var withTools = desk with
        {
            Ribbons = [ new( "tools", "Tools", [ new( "clipboard", "Clipboard", [ new( "paste", RibbonCommandSize.Icon ) ] ) ] ) ]
        };
        Assert.True( WorkspaceRibbonLayout.Restore( basis, withTools, [ view.Page ] ).CustomTabId == "tools", "A user page can open without its missing built-in neighbor" );
        Assert.True( WorkspaceRibbonLayout.Restore( basis, withTools with
        {
            InitialTab = "tools"
        }, [ epub.Page ] ).CustomTabId == "tools", "An explicit custom opening page keeps precedence over installed pages" );
    }

    // #412: "reorder tabs". The header follows the order that an open workspace names. The pages it hides keep the header's own
    // order (#470), so a tab opened from elsewhere still finds its place.
    [ Fact ]
    public void WorkspaceOrdersInstalledPages()
    {
        var basis = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
        StudioRibbonTab[] header = [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.Insert, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.View ];
        Assert.Equal( [ StudioRibbonTab.Insert, StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.Styles, StudioRibbonTab.View ],
            Arranged( [ StudioRibbonTab.Insert, StudioRibbonTab.Automation, StudioRibbonTab.Home ], [ StudioRibbonTab.Proofing, StudioRibbonTab.Epub ] ) );
        Assert.Equal( header, Arranged( [], [] ) );
        return;

        IEnumerable<StudioRibbonTab> Arranged( StudioRibbonTab[] tabs, StudioRibbonTab[] optional ) => new WorkspaceRibbonLayout( basis with
        {
            Tabs = [ .. tabs ],
            Optional = [ .. optional ]
        }, null ).Arranged( header, tab => tab );
    }

    // #667 moves the #647 registry cases from bf8cd0d6 and 94b02abd here. Only populated
    // contexts appear. The same group ID is valid on two tabs and no factory runs during registration.
    [ Fact ]
    public void ContextRegistrationValidatesTabIdentity()
    {
        ContextRibbonTab table = new( StudioRibbonTab.Table, 10, () => "Table" );
        ContextRibbonTab image = new( StudioRibbonTab.Image, 20, () => "Image" );
        RibbonSection tableEditing = new( table.Tab, "editing", 10, () => throw new InvalidOperationException() );
        var homeEditing = tableEditing with
        {
            Tab = StudioRibbonTab.Home
        };
        var perTab = new RibbonContributions( [ image, table ], [ tableEditing, homeEditing ], InvalidRegistration );
        Assert.True( perTab.ContextTabs.SequenceEqual( [ table ] ), "The empty Image context is omitted and Table remains" );
        Assert.True( perTab.Sections( table.Tab ).SequenceEqual( [ tableEditing ] )
            && perTab.Sections( homeEditing.Tab ).SequenceEqual( [ homeEditing ] ), "The same group identity belongs independently to Table and Home" );
        // #647 and #667. Identify the offending tab even when the section targets a different tab.
        Assert.True( RejectsRegistration( table.Tab, [ table, table ], [ tableEditing ] ), "Duplicate contextual tabs are rejected" );
        Assert.True( RejectsRegistration( table.Tab, [ table ], [ tableEditing, tableEditing with
        {
            Order = 20
        } ] ), "A different order cannot disambiguate two groups with the same identity" );
        Assert.True( RejectsRegistration( table.Tab, [ table ], [ tableEditing with
        {
            Id = " "
        } ] ), "A group must have a nonblank identity" );
        Assert.True( RejectsRegistration( StudioRibbonTab.File, [ table ], [ tableEditing with
        {
            Tab = StudioRibbonTab.File
        } ] ), "A section cannot target the retired File tab" );
        Assert.True( RejectsRegistration( StudioRibbonTab.Home, [ table with
        {
            Tab = StudioRibbonTab.Home
        } ], [] ), "An ordinary page cannot register as a context" );
    }

    // #647 and #412: a layout can request a tab supplied by an independent feature. Order is stable
    // across installation order. Missing contributions must not leave an empty tab behind.
    [ Fact ]
    public void OnlyPopulatedPagesAppearInStableOrder()
    {
        RibbonPage automation = new( StudioRibbonTab.Automation, 20, () => "Automation" );
        RibbonPage publishing = new( StudioRibbonTab.Publishing, 20, () => "Publishing" );
        RibbonPage references = new( StudioRibbonTab.References, 10, () => "References" );
        RibbonPage absent = new( StudioRibbonTab.Validation, 5, () => "Validation" );
        var pages = new[] { automation, publishing, references };
        RibbonSection editing = new( StudioRibbonTab.Source, "editing", 20, () => throw new InvalidOperationException() );
        var registrations = pages.Select( page => editing with
        {
            Tab = page.Tab
        } ).ToArray();
        var header = new RibbonContributions( [], registrations, InvalidRegistration, [ absent, .. pages ] );
        Assert.True( header.Pages.SequenceEqual( [ references, publishing, automation ] ), "Only nonempty tabs appear in order with stable ties" );
        Assert.True( Rejected( [ references, references ] )
            && Rejected( [ references with
            {
                Tab = StudioRibbonTab.Link
            } ] )
            && Rejected( [ references with
            {
                Tab = StudioRibbonTab.Review
            } ] ), "Reject duplicate, contextual and retired identities for ordinary tabs" );
    }

    // #647: feature menus use stable IDs across languages. Missing providers cannot leave an empty
    // section or Settings submenu, and the host refuses duplicate commands in one section.
    [ Fact ]
    public void MenuSectionsRejectDuplicatesAndOmitMissingProviders()
    {
        ApplicationMenuSection project = new( "project", 20, () => "Project" );
        ApplicationMenuSection application = new( "application", 10, () => "Application" );
        MenuPlacement save = new( project.Id, "save", 10, () => "Save" );
        MenuPlacement settings = new( application.Id, ApplicationMenuLayout.Settings, 20, () => "Settings" );
        MenuPlacement theme = new( ApplicationMenuLayout.Settings, "theme", 10, () => "Theme" );
        var minimal = Menu( save, settings, theme, save with
        {
            Section = "absent"
        } );
        Assert.True( minimal.Sections.SequenceEqual( [ project ] )
            && !minimal.Commands( application.Id ).Any()
            && !minimal.Commands( "absent" ).Any(), "An omitted settings provider and missing host leave no empty sections or actions" );
        Assert.True( RejectsDuplicateMenuItem( save ), "A section cannot register one command twice" );
        return;

        ApplicationMenuLayout Menu( params MenuPlacement[] entries ) => new( [ project, application ], entries, new HashSet<string>( StringComparer.Ordinal ) { "save" }, id => id );
        bool RejectsDuplicateMenuItem( MenuPlacement item )
        {
            try
            {
                _ = Menu( item, item with
                {
                    Order = 20
                } );
                return false;
            }
            catch ( InvalidOperationException error )
            {
                return error.Message == item.Section;
            }
        }
    }

    // #647 and #429: dock slots retain persisted order, independent of provider order or identical translated titles.
    [ Fact ]
    public void PanelSlotsAndViewFactoriesRemainIndependent()
    {
        PanelDefinition sourcePane = new( "source", () => "Editor" );
        PanelDefinition stylePane = new( "styles", () => "Editor" );
        PanelPlacement edit = new( sourcePane.Id, "view-code", 10 );
        PanelPlacement draftList = new( sourcePane.Id, "drafts", 10 );
        var panelLayout = ToolLayout( [ sourcePane, stylePane ], edit, draftList, new( "styles", "drafts", 0 ), new( "history", "drafts", 0 ), new( "source", "absent", 0 ) );
        Assert.True( panelLayout.Panes is [ ( "styles", ToolDockRegion.Right ), ( "source", ToolDockRegion.Bottom ) ], "Default slots follow project order even with matching captions" );
        Assert.True( panelLayout.Actions( "source" ).SequenceEqual( [ draftList, edit ] )
            && panelLayout.Actions( "styles" ).Single().Command == "drafts", "One action may appear on several panels, with ties resolved by command ID" );
        Assert.True( !panelLayout.Actions( "history" ).Any() && panelLayout.Title( "history" ) is null, "An omitted panel has no surface" );
        // #647: a second owner, a duplicate placement or an unknown persisted ID must fail during composition.
        Assert.True( InvalidPanel( [ sourcePane, sourcePane ] )
            && InvalidPanel( [ sourcePane ], edit, edit )
            && InvalidPanel( [ new( "unknown", () => "Unknown" ) ] ), "Reject panel conflicts before constructing the host" );
        // #647 and #650. An explicit module slot extends the persisted order without licensing arbitrary unknown IDs.
        PanelDefinition glossary = new( "module-glossary", () => "Glossary" )
        {
            DefaultRegion = ToolDockRegion.Bottom,
            MinimumHeight = "GlossaryPane.MinimumHeight"
        };
        PanelDefinition indexPane = new( "module-index", () => "Index" )
        {
            DefaultRegion = ToolDockRegion.Left
        };
        PanelPlacement glossaryAction = new( glossary.Id, "drafts", 0 );
        var extended = ToolLayout( [ indexPane, sourcePane, glossary ], glossaryAction );
        Assert.True( extended.Panes is [ ( "source", ToolDockRegion.Bottom ), ( "module-glossary", ToolDockRegion.Bottom ), ( "module-index", ToolDockRegion.Left ) ], "Module panels follow built-ins in stable ID order" );
        Assert.True( extended.Actions( glossary.Id ).Single() == glossaryAction
            && !ToolLayout( [ sourcePane ], glossaryAction ).Actions( glossary.Id ).Any(), "An absent module leaves no live actions" );
        Assert.True( InvalidPanel( [ glossary, glossary ] )
            && InvalidPanel( [ glossary with
            {
                DefaultRegion = null
            } ] )
            && InvalidPanel( [ glossary with
            {
                Id = "unknown"
            } ] ), "Only one owner may declare a module slot with a default region" );
        // #463. A module pane may need more height than the bottom region starts with. The host asks for it without knowing the pane.
        Assert.Equal( ( glossary.MinimumHeight, null, null ), ( extended.MinimumHeight( glossary.Id ), extended.MinimumHeight( indexPane.Id ), panelLayout.MinimumHeight( glossary.Id ) ) );
        // #647 and #648. Factories construct independent views and receive the replacement workspace at refresh time.
        PanelDefinition<string, List<string>> glossaryView = new( glossary.Id, glossary.Title, name =>
        {
            List<string> content = [ name ];
            return new( content, workspace => content.Add( workspace.ActivePath! ) );
        } )
        {
            DefaultRegion = glossary.DefaultRegion
        };
        var views = ToolLayout( [ glossaryView ] );
        // #647. A missing adapter must not silently turn an installed view into an empty pane.
        Assert.True( panelLayout.Views<List<string>>().Create( sourcePane.Id ) is null, "Actions alone need no view adapter" );
        Assert.True( InvalidPanelBinding( glossary.Id, () => views.Views<List<string>>().Create( glossary.Id ) ), "A view requires its declared context" );
        var firstWindow = views.Views<List<string>>();
        var secondWindow = views.Views<List<string>>();
        var contexts = 0;
        firstWindow.Bind( () =>
        {
            contexts ++;
            return "First";
        } );
        secondWindow.Bind( () => "Second" );
        Assert.True( InvalidPanelBinding( glossary.Id, () => secondWindow.Bind( () => "Duplicate" ) ), "One window provides each context once" );
        Assert.True( firstWindow.Create( indexPane.Id ) is null && contexts == 0, "An omitted panel never requests a window service" );
        var firstPanel = firstWindow.Create( glossary.Id )!;
        var secondPanel = secondWindow.Create( glossary.Id )!;
        firstPanel.Refresh( new()
        {
            ActivePath = "one.xhtml"
        } );
        firstPanel.Refresh( new()
        {
            ActivePath = "two.xhtml"
        } );
        Assert.True( firstPanel.Content.SequenceEqual( [ "First", "one.xhtml", "two.xhtml" ] )
            && secondPanel.Content.SequenceEqual( [ "Second" ] ), "A module panel follows its window's workspace without sharing controls" );
        Assert.True( contexts == 1, "Only the owning window supplies the requested context" );
    }

    // #647/#412: status providers can be supplied without the desktop assembly. Order ties use ordinal IDs.
    [ Fact ]
    public void StatusProviderIdentityAndOrder()
    {
        StatusContribution language = new( "language", StatusPosition.BeforePosition, 20, "language", state => state.Language );
        StatusContribution extra = new( "extra", StatusPosition.BeforePosition, 20, "muted", state => state.Progress is null ? null : "Review" );
        StatusContributions statusFields = new( [ language, extra ], id => id );
        Assert.True( statusFields.Entries.SequenceEqual( [ extra, language ] )
            && extra.Read( default ) is null, "Equal-order status providers sort by stable ID and can opt out of a context" );
        Assert.True( InvalidField( language )
            && InvalidField( extra with
            {
                Position = ( StatusPosition ) int.MaxValue
            } ), "Duplicate fields and unknown status positions fail during composition" );
        return;

        bool InvalidField( StatusContribution field )
        {
            try
            {
                _ = new StatusContributions( [ language, field ], id => id );
                return false;
            }
            catch ( InvalidOperationException error )
            {
                return error.Message == field.Id;
            }
        }
    }

    // #647 (0a615f82, c0bf84be). Older compiled contributors still resolve their search types from BookProof.Ribbon.
    [ Fact ]
    public void SearchTypeForwardsRemainCompatible()
    {
        Assert.True( Type.GetType( "Vipl.BookProof.Ribbon.SearchCategory, BookProof.Ribbon" ) == typeof( SearchCategory )
            && Type.GetType( "Vipl.BookProof.Ribbon.PlaceMatch, BookProof.Ribbon" ) == typeof( PlaceMatch )
            && Type.GetType( "Vipl.BookProof.Ribbon.FindScope, BookProof.Ribbon" ) == typeof( FindScope )
            && Type.GetType( "Vipl.BookProof.Ribbon.SearchRequest, BookProof.Ribbon" ) == typeof( SearchRequest )
            && Type.GetType( "Vipl.BookProof.Ribbon.FindPlaces, BookProof.Ribbon" ) == typeof( FindPlaces )
            && Type.GetType( "Vipl.BookProof.Ribbon.PlaceSearchProvider, BookProof.Ribbon" ) == typeof( PlaceSearchProvider ),
            "Search contracts resolve through their original assembly" );
    }

    // #647/#223: request only installed providers, limit each All group independently and stop a late provider.
    [ Fact ]
    public async Task PlaceSearchHonorsScopeLimitsAndCancellation()
    {
        SearchRequest query = new( BookSide.Revision, null, false, FindScope.LoadedBooks, true, new(), "term" );
        var searches = new List<SearchCategory>();
        PlaceSearchProviders placeProviders = new( [ Provider( SearchCategory.Files ), Provider( SearchCategory.Structure ) ], category => category.ToString() );
        var matches = new List<PlaceMatch>();
        await foreach ( var result in placeProviders.FindAsync( new(), query, SearchCategory.All, 1, CancellationToken.None ) )
        {
            matches.Add( result );
        }

        Assert.True( searches.SequenceEqual( [ SearchCategory.Structure, SearchCategory.Files ] )
            && matches.Select( match => match.Category ).SequenceEqual( searches ), "All orders installed providers and limits each provider separately" );
        // #223: choosing Files narrows the actual search to the installed Files provider.
        searches.Clear();
        var narrowed = new List<PlaceMatch>();
        await foreach ( var result in placeProviders.FindAsync( new(), query, SearchCategory.Files, 2, CancellationToken.None ) )
        {
            narrowed.Add( result );
        }

        Assert.True( narrowed.Count == 2 && searches.SequenceEqual( [ SearchCategory.Files ] ), "Files skips the structure provider" );
        searches.Clear();
        using var stop = new CancellationTokenSource();
        var interrupted = false;
        try
        {
            await foreach ( var result in placeProviders.FindAsync( new(), query, SearchCategory.All, 2, stop.Token ) )
            {
                matches.Add( result );
                await stop.CancelAsync();
            }
        }
        catch ( OperationCanceledException error ) when ( error.CancellationToken == stop.Token )
        {
            interrupted = true;
        }

        Assert.True( interrupted
            && matches.Count == 3
            && searches.SequenceEqual( [ SearchCategory.Structure ] ), "Cancelling a streamed group prevents both its remaining matches and the next provider" );
        return;

        PlaceSearchProvider Provider( SearchCategory category ) => new( category,
            ( _, request, _, _ ) =>
        {
            searches.Add( category );
            PlaceMatch match = new( category, request.Query, "", new DocumentLocation( request.Side, "chapter.xhtml" ) );
            return Task.FromResult<IReadOnlyList<PlaceMatch>>( [ match, match ] );
        } );
    }

    private static ToolPanelLayout ToolLayout( PanelDefinition[] panels, params PanelPlacement[] actions ) => new( panels, actions, new HashSet<string>( StringComparer.Ordinal ) { "view-code", "drafts" }, id => id );

    private static bool InvalidPanel( PanelDefinition[] panels, params PanelPlacement[] actions ) => InvalidPanelBinding( panels[ 0 ].Id, () => ToolLayout( panels, actions ) );

    private static bool InvalidPanelBinding( string id, Action bind )
    {
        try
        {
            bind();
            return false;
        }
        catch ( InvalidOperationException error )
        {
            return error.Message == id;
        }
    }

    // #647 (9a429d0c) and #667. Ordinary headers and contextual sections must report the exact invalid identity.
    private static bool Rejected( RibbonPage[] pages ) => RejectsRegistration( pages[ 0 ].Tab, [], [], pages );

    private static bool RejectsRegistration( StudioRibbonTab invalid, ContextRibbonTab[] tabs, RibbonSection[] sections, RibbonPage[]? pages = null )
    {
        try
        {
            _ = new RibbonContributions( tabs, sections, InvalidRegistration, pages );
            return false;
        }
        catch ( InvalidOperationException error )
        {
            return error.Message == InvalidRegistration( invalid );
        }
    }

    private static string InvalidRegistration( StudioRibbonTab tab ) => $"Invalid registration for {tab}";

    private static double UnexpectedOverflow() => throw new InvalidOperationException( "The strip measured overflow without needing it" );

    private static bool Matches( RibbonContext context, params StudioRibbonTab[] expected ) => Enum.GetValues<StudioRibbonTab>().Where( context.Contains ).ToHashSet().SetEquals( expected );
}

internal sealed record Metrics( int Priority, double Compact = 80, double Collapsed = 60 ) : IRibbonGroupMetrics
{
    public double WidthFor( RibbonGroupSize size ) => size switch
    {
        RibbonGroupSize.Compact => Compact,
        RibbonGroupSize.Collapsed => Collapsed,
        _ => 100
    };
}

internal sealed class FullGroup : IRibbonGroupMetrics
{
    public int Priority => 0;

    public double WidthFor( RibbonGroupSize size ) => size == RibbonGroupSize.Full ? 100 : throw new InvalidOperationException( "A full group was compacted" );
}
