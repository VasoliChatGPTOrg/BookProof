using System.Text.Json;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Modules.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #471, #667. Export the Full host after startup, including module projections and optional providers.
    internal int ExportCommandCatalog( string path )
    {
        var studio = OpenStudio( "edit" );
        try
        {
            Directory.CreateDirectory( Path.GetDirectoryName( Path.GetFullPath( path ) )! );
            using var file = File.Create( path );
            using var writer = new Utf8JsonWriter( file );
            writer.WriteStartArray();
            var definitions = StudioCommandCatalog.Definitions;
            foreach ( var definition in definitions )
            {
                writer.WriteStartObject();
                writer.WriteString( "Id", definition.Id );
                writer.WriteString( "Category", definition.Category );
                writer.WriteBoolean( "Registered", studio.HandlesCommand( definition.Id ) );
                writer.WriteBoolean( "Placed", studio.Commands.ContainsKey( definition.Id ) );
                writer.WriteBoolean( "RefreshOnContentChange", definition.RefreshOnContentChange );
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            return definitions.Length > 0 && definitions.All( definition => studio.HandlesCommand( definition.Id ) ) ? 0 : 1;
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    private void CheckCatalogRows( StudioWindow studio )
    {
        var ids = StudioCommandCatalog.Definitions.Select( definition => definition.Id ).ToArray();
        var path = Path.Combine( _repositoryRoot, "docs/design/workspaces-v17/command-matrix.md" );
        var rows = File.ReadLines( path )
            .Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) )
            .Select( line => line.Split( '`' )[ 1 ] )
            .ToArray();
        var missing = ids.Where( id => !studio.HandlesCommand( id ) ).ToArray();
        Check( missing.Length == 0, $"Commands without a handler in Full: {string.Join( ", ", missing )}" );
        Check( ids.SequenceEqual( rows ),
            $"The command matrix does not match Full. Missing [{string.Join( ", ", ids.Except( rows ) )}], extra [{string.Join( ", ", rows.Except( ids ) )}]. Check the order as well." );
    }

    // #646 and #471: the empty workspace used to offer unavailable actions on several pages.
    // Walk every installed tab, including those reachable from the overflow menu.
    private void EmptyProjectCommandAvailability() => Test( "An empty project never offers a refused command on any installed ribbon page",
        () =>
    {
        var studio = OpenStudio( "edit" );
        var checkedIds = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var kind in studio.Ribbon.Items.OfType<TabItem>().Select( tab => tab.Tag ).OfType<StudioRibbonTab>().ToArray() )
        {
            SelectRibbonPage( studio, kind );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var shown = studio.GetVisualDescendants().OfType<Control>()
                .Where( control => control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.Bounds is { Width: > 0, Height: > 0 } )
                .ToHashSet();
            foreach ( var ( id, controls ) in studio.Commands )
            {
                if ( !controls.Any( shown.Contains ) )
                    continue;
                checkedIds.Add( id );
                Check( studio.CommandUnavailable( id ) is null, $"The {kind} page offers the unavailable command {id}" );
            }
        }
        Check( checkedIds.Count > 0 );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        string[] available = [ "metadata", "project-properties", "workspace-print", "read-first", "source-page-next", "accessibility-audit" ];
        foreach ( var id in available )
        {
            Check( studio.CommandUnavailable( id ) is null && studio.Commands[ id ].All( control => control.IsEnabled ),
                $"Opening a revision did not enable {id}" );
        }
        studio.CloseTestSession();
    } );

    // #646. Preserve the Full editor refresh set from 3908edf9 independently of module registration order.
    private void EditorRefreshContributions() => Test( "Installed features supply each editor refresh command exactly once",
        () =>
    {
        string[] expected = [
            .. InlineFormattingCommands.ToggleIds,
            .. InlineFormattingCommands.CharacterIds,
            .. TypographyCommands.Corrections.Select( entry => entry.Id ),
            .. TypographyCommands.Tools.Select( entry => entry.Id ),
            .. TypographyCommands.Characters.Select( entry => entry.Id ),
            "show-blocks",
            "show-formatting",
            "show-ocr-diffs",
            ComparisonTools.Uniform,
            ComparisonTools.Settings,
            "formatting-marks",
            "whitespace",
            .. ListCommands.Definitions.Select( command => command.Id ),
            "insert-link",
            "insert-image",
            "insert-footnote",
            "insert-page",
            .. TableCommands.Actions.Select( action => action.Id ),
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
            .. DocumentFlowCommands.Breaks.Select( command => command.Id )
        ];
        var actual = StudioCommandCatalog.EditorContextCommands;
        Check( actual.Order( StringComparer.Ordinal ).SequenceEqual( expected.Order( StringComparer.Ordinal ) ) );
        Check( actual.Distinct( StringComparer.Ordinal ).Count() == actual.Length );
    } );

    // #646 and TD-82 (#635, fc7acf2f). Every subscribed placement follows the router immediately
    // across book and PDF focus changes, including actions outside the searchable catalog. The return to editing is the
    // Edit mode command ("Return to editor"); the original "edit" was never a registered identifier and did nothing.
    private void ContentPlacementAvailability() => Test( "Content commands follow both books, PDF focus and the return to editing",
        () =>
    {
        var books = OpenBooks( NavigationBook(), NavigationBook() );
        CheckContentPlacements( books );
        books.CloseTestSession();

        var demo = PdfFocusedDemo();
        Check( demo.State.PdfFocused );
        CheckContentPlacements( demo );
        Execute( demo, "mode-edit" );
        Check( !demo.State.PdfFocused && demo.State.ActiveSide == BookSide.Revision );
        CheckContentPlacements( demo );
        demo.CloseTestSession();
    } );

    private static void CheckContentPlacements( StudioWindow studio )
    {
        var checkedControls = 0;
        foreach ( var id in studio.ContentChangeCommands )
        {
            if ( !studio.Commands.TryGetValue( id, out var controls ) )
                continue;

            var available = studio.CommandUnavailable( id ) is null;
            Check( controls.All( control => control.IsEnabled == available ), $"Stale content command placement for {id}" );
            checkedControls += controls.Count;
        }

        Check( checkedControls > 0 );
    }

    // #646: the initially empty Studio showed enabled style, design and history buttons despite router refusals.
    // Include both searchable and ribbon-only actions. A built-in design must stay protected after opening a book.
    private void StyleCommandAvailability() => Test( "Style and design placements follow the book and protect built-in designs",
        () =>
    {
        var studio = OpenStudio( "edit" );
        VerifyActions( false );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        VerifyActions( true );
        studio.CloseTestSession();
        return;

        void VerifyActions( bool loaded )
        {
            SelectRibbonPage( studio, StudioRibbonTab.Styles );
            Verify( "modify-style", loaded );
            Verify( "style-usage", loaded );
            Verify( "export-styles", loaded );
            Verify( "remove-unused-styles", loaded );
            SelectRibbonPage( studio, StudioRibbonTab.Design );
            Verify( "new-book-design", loaded );
            Verify( "preview-book-design", loaded );
            Verify( "edit-book-palette", loaded );
            Verify( "delete-book-design", false );
            Verify( "rename-book-design", false );
            Verify( "contents-back", false );
            Verify( "contents-forward", false );
        }

        void Verify( string id, bool enabled )
        {
            Check( ( studio.CommandUnavailable( id ) is null ) == enabled );
            var controls = studio.Commands[ id ];
            Check( controls.Count > 0 && controls.All( control => control.IsEnabled == enabled ),
                $"Placements for {id} did not follow the command router" );
        }
    } );

    // #646: all three navigation actions must see both manifest replacements and draft-only changes.
    private void NavigationCommandAvailability() => Test( "Navigation commands follow manifest and draft changes independently",
        () =>
    {
        var studio = OpenNavigationRevision();
        var book = studio.Session.Project.After!;
        var original = book.Resources[ book.PackagePath! ];
        VerifyReason( null );
        EditPackage( book,
            ( package, ns ) => package.Descendants( ns + "item" ).Single( item => ( string? ) item.Attribute( "properties" ) == "nav" ).Attribute( "properties" )!.Remove() );
        VerifyReason( EpubStructureText.OpenAnEPUBRevisionWithANavigationDocument );
        book.Resources[ book.PackagePath! ] = original;
        VerifyReason( null );

        var buffer = studio.Session.Open( BookSide.Revision, "nav.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- pending -->" );
        VerifyReason( EpubStructureText.ApplyOrDiscardTheNavigationDraftFirst );
        buffer.Discard();
        VerifyReason( null );
        studio.CloseTestSession();
        return;

        void VerifyReason( string? expected )
        {
            Check( studio.CommandUnavailable( "toc" ) == expected );
            Check( studio.CommandUnavailable( "generate-toc" ) == expected );
            Check( studio.CommandUnavailable( "page-list" ) == expected );
        }
    } );

    // #646 and #659: these References actions were enabled on an empty project because
    // the editor's manual refresh list missed both. Placements must follow the shared router.
    private void ReferenceCommandAvailability() => Test( "References buttons and search follow the active revision when the book changes",
        () =>
    {
        var studio = OpenStudio( "edit" );
        SelectRibbonPage( studio, StudioRibbonTab.References );
        VerifyActions( ControlsText.OpenARevisionEPUBFirst );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        SelectRibbonPage( studio, StudioRibbonTab.References );
        VerifyActions( null );
        studio.CloseTestSession();
        return;

        void VerifyActions( string? expected )
        {
            string[] commands = [ "citation-style", "bibliography-settings", "next-note", "previous-note", "toc", "generate-toc", "insert-index", "list-of-figures" ];
            foreach ( var id in commands )
            {
                var controls = studio.Commands[ id ];
                var offered = studio.SearchCommandsFor( id ).Single( match => match.Id == id );
                var reason = studio.CommandUnavailable( id );
                if ( id is "citation-style" or "bibliography-settings" )
                {
                    Check( reason == expected );
                }
                Check( offered.DisabledReason == reason && ( expected is null || reason is not null ) );
                Check( controls.Count > 0 && controls.All( control => control.IsEnabled == ( reason is null ) ),
                    $"References controls did not follow availability for {id}" );
            }
        }
    } );

    private sealed record ScopedContentCommand( string Id, ContentCommandScope Scope ) : IStudioContentCommand
    {
        public Task ExecuteAsync( ContentCommandInvocation invocation ) => Task.CompletedTask;
    }

    // Issue #471 ("Build auditable coverage matrix ..., all command IDs ... and tests"; "verify no overlap and no
    // hidden-target mutations"): every command of the catalog is offered by the command search under its own title,
    // and a command that states why it cannot run changes neither the session, the book nor a draft when it is
    // invoked anyway, with and without a revision. The matrix itself is docs/design/workspaces-v17/command-matrix.md.
    private void CommandMatrixChecks() => Test( "Every catalog command is found by the command search under its title, and a command that is unavailable changes nothing when it is invoked",
        () =>
    {
        var studio = OpenStudio( "edit" );
        var definitions = StudioCommandCatalog.Definitions;
        CheckCatalogRows( studio );
        Check( definitions.Select( definition => definition.Id ).Distinct().Count() == definitions.Length && definitions.All( definition => definition.Title.Trim().Length > 0 && definition.Category.Trim().Length > 0 ),
            "A catalog command repeats an identifier or has no title or category" );
        var unsearchable = definitions
            .Where( definition => studio.SearchCommandsFor( definition.Title ).All( match => match.Id != definition.Id ) )
            .Select( definition => definition.Id )
            .ToArray();
        Check( unsearchable.Length == 0, "Commands that the command search does not offer under their title: " + string.Join( ", ", unsearchable ) );

        var version = studio.Session.ChangeVersion;
        var refusedEmpty = Refused();
        foreach ( var command in refusedEmpty )
        {
            Execute( studio, command );
            Check( studio.Session.Project is { Before: null, After: null } && studio.Session.ChangeVersion == version && !string.IsNullOrWhiteSpace( studio.GlobalStatus.Text ),
                $"The unavailable command {command} changed the empty session or gave no reason" );
        }

        Check( refusedEmpty.Length > definitions.Length / 3, "Too few commands state a reason without a book for this check to mean anything: " + refusedEmpty.Length );

        // With a revision and a draft: every refused command leaves the book, the draft and the history as they are.
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the refused commands." );
        var history = studio.Session.HistoryCount;
        version = studio.Session.ChangeVersion;
        var refusedRevision = Refused();
        foreach ( var command in refusedRevision )
        {
            Execute( studio, command );
            Check( buffer.Draft == draft && buffer.Modified && studio.Session.HistoryCount == history && studio.Session.ChangeVersion == version && Preserved( studio.Session.Project.After!, baseline ),
                $"The unavailable command {command} changed the book, the draft or the history" );
        }

        Check( refusedRevision.Length > 0 && refusedRevision.Length < refusedEmpty.Length, $"A revision did not make commands available: {refusedEmpty.Length} refused without a book, {refusedRevision.Length} with one" );
        studio.CloseTestSession();
        return;

        // Without any book: every refused command leaves the empty session as it is and says why.
        string[] Refused() => [ .. definitions.Where( definition => studio.CommandUnavailable( definition.Id ) is not null ).Select( definition => definition.Id ) ];
    } );

    // TD-79 (proposed in #527), "an unknown suffix has no handler and VerifyCatalog rejects it; the matrix lists a handler
    // for every focus-* ID": an open "focus-" prefix answered for every identifier that starts with it, so startup
    // verification accepted a misspelled or removed focus command and an unknown panel was routed and silently ignored.
    // Startup verification now requires each catalog command's own handler, and every catalog focus command shows and
    // selects the panel it names.
    private void FocusCommandRoutingChecks()
    {
        Test( "Command verification rejects a catalog command answered only by a prefix, such as an open focus prefix",
            () =>
        {
            var router = new CommandRouter( () => null, () => StudioCommandCatalog.Definitions );
            router.Register( [ .. StudioCommandCatalog.Definitions.Select( definition => definition.Id ).Where( id => id != "focus-book" ) ], _ => Task.CompletedTask );
            router.RegisterPrefix( "focus-", _ => Task.CompletedTask );
            Check( router.HasHandler( "focus-nonexistent" ), "The prefix binding no longer answers for its own identifiers" );
            string? rejection = null;
            try
            {
                router.VerifyCatalog( StudioCommandCatalog.PendingPlacements );
            }
            catch ( InvalidOperationException error )
            {
                rejection = error.Message;
            }

            Check( rejection is not null && rejection.Contains( "focus-book", StringComparison.Ordinal ) && !rejection.Contains( "focus-find", StringComparison.Ordinal ),
                "Startup verification accepted a catalog focus command that only a prefix handles: " + rejection );
        } );

        // #646 and #632: a catalog command without its feature may be disabled only when explicitly declared optional.
        // An unrelated prefix cannot supply that feature or satisfy verification for another required command.
        Test( "An optional command reports its absent feature and only its exact handler makes it available",
            () =>
        {
            var required = new CommandDefinition( "feature-required", "Required", "Fixture" );
            var optional = new CommandDefinition( "feature-optional", "Optional", "Fixture", MissingHandlerReason: "Feature is absent" );
            var router = new CommandRouter( () => null, () => [ required, optional ] );
            var prefixCalls = 0;
            router.RegisterPrefix( "feature-", _ =>
            {
                prefixCalls ++;
                return Task.CompletedTask;
            } );
            Check( !router.HasHandler( required.Id ) && router.HasHandler( "feature-dynamic" ),
                "A prefix supplied a missing catalog handler or stopped resolving a dynamic command" );
            Pump( router.ExecuteAsync( required.Id ) );
            Check( prefixCalls == 0, "A missing required command executed a dynamic handler" );
            string? rejection = null;
            try
            {
                router.VerifyCatalog( [ optional.Id ] );
            }
            catch ( InvalidOperationException error )
            {
                rejection = error.Message;
            }

            Check( rejection?.Contains( required.Id, StringComparison.Ordinal ) == true &&
                !rejection.Contains( optional.Id, StringComparison.Ordinal ), "Verification did not distinguish required and optional commands" );
            router.Register( required.Id, () => Task.CompletedTask );
            router.VerifyCatalog( [ optional.Id ] );
            var attempt = router.ExecuteAsync( optional.Id );
            Pump( attempt );
            Check( !router.HasHandler( optional.Id ) && router.Unavailable( optional.Id ) == optional.MissingHandlerReason &&
                router.Search( optional.Id, [] ).Single().DisabledReason == optional.MissingHandlerReason &&
                attempt.Result == optional.MissingHandlerReason && prefixCalls == 0,
                "The missing feature was routed or did not explain its absence" );

            var exactCalls = 0;
            router.Register( optional.Id, () =>
            {
                exactCalls ++;
            } );
            router.VerifyCatalog( [ optional.Id ] );
            Pump( router.ExecuteAsync( optional.Id ) );
            Check( router.HasHandler( optional.Id ) && router.Unavailable( optional.Id ) is null &&
                router.Search( optional.Id, [] ).Single().DisabledReason is null && exactCalls == 1 && prefixCalls == 0,
                "The exact handler did not enable and receive the optional command" );
        } );

        // #646 and #652: use the desktop adapters to verify exact selection and no fallback.
        // The refusal cases from this check run in ModuleChecks.Commands (#667).
        Test( "Module commands share an ID across source capabilities and select the matching Studio handler",
            () =>
        {
            const string id = "test-content";
            const string limitedId = "test-limited-content";
            var readable = new ScopedContentCommand( id, ContentCommandScope.ReadOnly );
            var writable = new ScopedContentCommand( id, ContentCommandScope.Writable );
            var limited = new ScopedContentCommand( limitedId, ContentCommandScope.Writable );
            CommandDefinition[] definitions = [ new( id, "Content", "Fixture" ), new( limitedId, "Limited content", "Fixture" ) ];
            ContentCommandRegistry<IStudioContentCommand> registry = new( [ readable, writable, limited ], definitions );
            Check( registry.Ids.SequenceEqual( [ id, limitedId ] ) &&
                   ReferenceEquals( registry.Resolve( id, ContentCommandScope.ReadOnly ), readable ) &&
                   ReferenceEquals( registry.Resolve( id, ContentCommandScope.Writable ), writable ) &&
                   registry.Resolve( limitedId, ContentCommandScope.ReadOnly ) is null,
                "Content dispatch did not select the exact scope for the shared command" );
        } );

        // Issues #646 and #652: installed commands cover all declared source capabilities before Studio creates a window.
        Test( "Module command startup accepts complete Studio providers and absent optional providers",
            () =>
        {
            const string id = "test-required-content";
            CommandDefinition required = new( id, "Content", "Fixture", RequiredContentScope: ContentCommandScope.All );
            var optional = required with
            {
                MissingHandlerReason = UiText.ContentCommandUnavailableForSource
            };
            var readable = new ScopedContentCommand( id, ContentCommandScope.ReadOnly );
            var writable = new ScopedContentCommand( id, ContentCommandScope.Writable );
            ContentCommandRegistry<IStudioContentCommand> complete = new( [ readable, writable ], [ required ] );
            ContentCommandRegistry<IStudioContentCommand> absent = new( [], [ optional ] );
            Check( complete.Ids.SequenceEqual( [ id ] ) && absent.Ids.IsEmpty,
                "A complete provider must be registered and an absent optional provider must remain unbound" );
        } );

        // Issues #646 and #652: identities, shortcuts and placements are checked before any command surface is rendered.
        // The same diagnostics now come from Composition. Keep the host's actual shortcut scopes and rendered messages under test.
        Test( "The module command catalog accepts shared placements and refuses conflicting definitions or invalid placements",
            () =>
        {
            const string id = "feature-lookup";
            const string unknownId = "feature-Lookup";
            const StudioCommandSurface unknownSurface = ( StudioCommandSurface ) int.MaxValue;
            var reading = ( Surface: StudioCommandSurface.ReadingDictionaries, Id: id );
            var design = ( Surface: StudioCommandSurface.DesignText, Id: id );
            var shortcut = new CommandShortcut( Key.F8, Scope: ShortcutScope.Source );
            CommandDefinition lookup = new( id, "Lookup", "Fixture", shortcut );
            CommandDefinition[] definitions = [ lookup ];
            var other = new CommandDefinition( "feature-search", "Search", "Fixture", shortcut );
            StudioCommandCatalog.VerifyModuleCatalog( [ lookup, other with
            {
                Shortcut = new( Key.F8, Scope: ShortcutScope.Explorer )
            } ], [ reading, design ] );

            ( CommandDefinition[] Definitions, ( StudioCommandSurface Surface, string Id ) Placement, string Expected )[] invalid =
            [
                ( definitions, reading, UiText.Format( ModuleText.ModuleCommandPlacementDuplicate, id, reading.Surface ) ),
                ( definitions, ( design.Surface, unknownId ), UiText.Format( ModuleText.ModuleCommandPlacementInvalid, unknownId, design.Surface ) ),
                ( definitions, ( unknownSurface, id ), UiText.Format( ModuleText.ModuleCommandPlacementInvalid, id, unknownSurface ) ),
                ( [ .. definitions, new( id, "A different label", "Fixture" ) ], design, UiText.Format( ModuleText.CommandDefinitionsRepeatAnIdOrShortcut, id ) ),
                ( [ lookup, other ], design, UiText.Format( ModuleText.CommandDefinitionsRepeatAnIdOrShortcut, shortcut.ToString() ) )
            ];
            foreach ( var ( catalog, placement, expected ) in invalid )
            {
                try
                {
                    StudioCommandCatalog.VerifyModuleCatalog( catalog, [ reading, placement ] );
                }
                catch ( InvalidOperationException error )
                {
                    Check( error.Message == expected, "The catalog failed with an unexpected diagnostic" );
                    continue;
                }
                throw new CheckFailedException( "An invalid module command catalog passed startup validation" );
            }
        } );

        Test( "Every catalog focus command has its own handler and shows and selects the panel it names, and an unknown focus identifier has none",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            var dock = studio.ToolDock!;
            var focusCommands = StudioCommandCatalog.Definitions
                .Select( definition => definition.Id )
                .Where( id => id.StartsWith( "focus-", StringComparison.Ordinal ) && id != "focus-source-divider" )
                .ToArray();
            Check( focusCommands.Length == WorkspaceDockingState.Defaults.Length - WorkspaceDockingState.AdditionalPanes.Length,
                "The catalog no longer offers one focus command per default panel: " + string.Join( ", ", focusCommands ) );
            Check( !studio.HandlesCommand( "focus-nonexistent" ) && !studio.HandlesCommand( "focus-styles" ), "An identifier that names no catalog focus command has a handler" );
            foreach ( var id in focusCommands )
            {
                var pane = id[ "focus-".Length .. ];
                Check( studio.HandlesCommand( id ) && WorkspaceDockingState.KnownPane( pane ), $"{id} has no handler or names no panel" );
                Pump( studio.ChangeToolDockAsync( "hide", pane ) );
                Check( dock.IsHidden( pane ), $"{pane} did not hide" );
                Execute( studio, id );
                Check( !dock.IsHidden( pane ) && dock.IsSelected( pane ), $"{id} did not show and select its panel: " + studio.GlobalStatus.Text );
            }

            studio.CloseTestSession();
        } );
    }

    // #646 and TD-84. A click on the PDF leaves the last EPUB path in workspace state. Its unsaved draft is no longer the active target.
    private void DiscardWithPdfFocus() => Test( "Discard cannot erase the last EPUB draft after focus moves to the PDF",
        () =>
    {
        var ( studio, buffer, _ ) = StartupThreeWayRevision( "view-code" );
        var baseline = buffer.Draft;
        var pending = ReplaceDemoError( studio, buffer, "Uncommitted correction" );
        const string discard = "discard-draft";
        Check( buffer.Modified && studio.CommandUnavailable( discard ) is null );
        studio.UpdateLayout();
        var zoom = CommandControls<Button>( studio, "pdf-zoom-in" ).Single();
        ClickAt( studio, zoom.TranslatePoint( new Point( zoom.Bounds.Width / 2, zoom.Bounds.Height / 2 ), studio )!.Value );
        Check( studio.State.PdfFocused && studio.State.ActivePath == buffer.Path );
        Execute( studio, discard );
        Check( buffer.Modified && buffer.Draft == pending && studio.State.PdfFocused );
        Check( studio.CommandUnavailable( discard ) == ShellText.TheActiveResourceHasNoDraftToDiscard );
        studio.ActivateBookSource( BookSide.Revision, buffer.Path );
        Check( studio.CommandUnavailable( discard ) is null );
        Execute( studio, discard );
        Check( !buffer.Modified && buffer.Draft == baseline );
        studio.CloseTestSession();
    } );

    // TD-84 (proposed in #527), "with the PDF pane focused, each of the eight commands reports the same reason through
    // CommandUnavailable and through execution": the dispatcher refused these commands with its own message while their
    // availability gave another, so the palette and the disabled state disagreed with execution. One availability owner now
    // gives one localized reason everywhere, and the refused command leaves the presentation as it was.
    private void PdfPresentationRefusalChecks() => Test( "With the PDF focused the EPUB editor and presentation commands give one reason in the command search, availability and execution",
        () =>
    {
        var studio = PdfFocusedDemo();
        Check( studio.State.PdfFocused, "The PDF did not take focus" );
        var ( editor, flow, scope, ruler ) = ( studio.State.Editor, studio.State.Flow, studio.State.Scope, studio.State.ShowRuler );
        string[] presentationCommands = [ "view-code", "view-split", "view-design", "pages", "continuous", "current-html", "entire-epub", "ruler" ];
        foreach ( var id in presentationCommands )
        {
            var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == id ).Title;
            Check( studio.CommandUnavailable( id ) == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr
                && studio.SearchCommandsFor( title ).Single( match => match.Id == id ).DisabledReason == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr,
                $"{id} gave another reason while the PDF had focus: " + studio.CommandUnavailable( id ) );
            studio.GlobalStatus.Text = "";
            Execute( studio, id );
            Check( studio.GlobalStatus.Text == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr && studio.State.PdfFocused
                && studio.State.Editor == editor && studio.State.Flow == flow && studio.State.Scope == scope && studio.State.ShowRuler == ruler,
                $"{id} ran or reported another reason while the PDF had focus: " + studio.GlobalStatus.Text );
        }

        studio.CloseTestSession();
    } );
}
