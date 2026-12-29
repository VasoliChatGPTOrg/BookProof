using System.Text.Json;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Modules.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Synchronization.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #471, #667. Export the Full host after startup, including module projections and optional providers.
    internal int ExportCommandCatalog( string path )
    {
        var states = OfferedByState();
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
                writer.WriteStartArray( "WorksWith" );
                foreach ( var state in states.Where( state => state.Offered.Contains( definition.Id ) ) )
                {
                    writer.WriteStringValue( state.State );
                }
                writer.WriteEndArray();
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

    /// <summary>
    /// The commands that Full offers in each document state: no book, a marked word of an EPUB in Design and in Code, and a scan in focus beside both books. #471
    /// asks for the document capabilities of every command, and a command states them through its own refusal.
    /// </summary>
    private ( string State, HashSet<string> Offered )[] OfferedByState()
    {
        var studio = OpenStudio( "edit" );
        var empty = Offered( studio );
        const string path = "book.xhtml";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Text</title></head><body><p id='p'>Marked words in a paragraph.</p></body></html>";
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( path, source ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Execute( studio, "view-design" );
        SelectDesignText( studio, "p", 0, "Marked".Length );
        var design = Offered( studio );
        var editor = OpenInCode( studio, BookSide.Revision, path );
        editor.Select( editor.Text.IndexOf( "Marked", StringComparison.Ordinal ), "Marked".Length );
        editor.TextArea.Focus();
        Settle( studio );
        var code = Offered( studio );
        studio.CloseTestSession();
        var scan = PdfFocusedDemo();
        var pdf = Offered( scan );
        scan.CloseTestSession();
        return [ ( "none", empty ), ( "design", design ), ( "code", code ), ( "pdf", pdf ) ];

        static HashSet<string> Offered( StudioWindow host ) =>
        [
            .. StudioCommandCatalog.Definitions.Select( definition => definition.Id ).Where( id => host.CommandUnavailable( id ) is null )
        ];
    }

    // #471 (9 December: "EPUB/PDF/code adapter behavior is consistent across ribbon, menu, palette and shortcut"). The states of the matrix must
    // tell the documents apart, and every surface asks the same router (ContentPlacementAvailability, CommandRouting).
    [ AvaloniaFact( DisplayName = "The states of the command matrix tell an empty project, Design, Code and a scan apart" ) ]
    public void CommandStatesDiffer()
    {
        var states = OfferedByState().ToDictionary( state => state.State, state => state.Offered );
        Assert.All( states.Values, offered => Assert.Contains( "open-project", offered ) );
        Assert.DoesNotContain( "none", WhereOffered( "metadata" ) );
        Assert.Equal( [ "code", "design" ], WhereOffered( "bold" ) );
        Assert.Equal( [ "code" ], WhereOffered( "source-find" ) );
        Assert.Equal( [ "pdf" ], WhereOffered( "pdf-night-colors" ) );
        return;

        IEnumerable<string> WhereOffered( string id ) => states.Where( state => state.Value.Contains( id ) ).Select( state => state.Key ).Order( StringComparer.Ordinal );
    }

    private static void CheckCatalogRows( StudioWindow studio )
    {
        var ids = StudioCommandCatalog.Definitions.Select( definition => definition.Id ).ToArray();
        var path = Path.Combine( RepositoryRoot, "docs/design/workspaces-v17/command-matrix.md" );
        var rows = File.ReadLines( path )
            .Where( line => line.StartsWith( "| `", StringComparison.Ordinal ) )
            .Select( line => line.Split( '`' )[ 1 ] )
            .ToArray();
        var missing = ids.Where( id => !studio.HandlesCommand( id ) ).ToArray();
        Assert.True( missing.Length == 0, $"Commands without a handler in Full: {string.Join( ", ", missing )}" );
        Assert.True( ids.SequenceEqual( rows ),
            $"The command matrix does not match Full. Missing [{string.Join( ", ", ids.Except( rows ) )}], extra [{string.Join( ", ", rows.Except( ids ) )}]. Check the order as well." );
    }

    // #646 and #471: the empty workspace used to offer unavailable actions on several pages.
    // Walk every installed tab, including those reachable from the overflow menu.
    // #709: the walk is repeated with a book, because the Home page kept offering the saved searches of a book that has none.
    [ AvaloniaFact( DisplayName = "An empty project never offers a refused command on any installed ribbon page" ) ]
    public void EmptyProjectCommandAvailability()
    {
        var studio = OpenStudio( "edit" );
        CheckOfferedCommands( studio );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        CheckOfferedCommands( studio );
        string[] available = [ "metadata", "project-properties", "workspace-print", "read-first", "source-page-next", "accessibility-audit" ];
        foreach ( var id in available )
        {
            Assert.True( studio.CommandUnavailable( id ) is null && studio.Commands[ id ].All( control => control.IsEnabled ),
                $"Opening a revision did not enable {id}" );
        }
    }

    private static void CheckOfferedCommands( StudioWindow studio )
    {
        var checkedIds = new HashSet<string>( StringComparer.Ordinal );
        foreach ( var kind in studio.Ribbon.Items.OfType<TabItem>().Select( tab => tab.Tag ).OfType<StudioRibbonTab>().ToArray() )
        {
            SelectRibbonPage( studio, kind );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var shown = studio.GetVisualDescendants().OfType<Control>()
                .Where( control => control is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, Bounds: { Width: > 0, Height: > 0 } } )
                .ToHashSet();
            foreach ( var ( id, controls ) in studio.Commands )
            {
                if ( !controls.Any( shown.Contains ) )
                    continue;
                checkedIds.Add( id );
                Assert.True( studio.CommandUnavailable( id ) is null, $"The {kind} page offers the unavailable command {id}" );
            }
        }
        Assert.True( checkedIds.Count > 0 );
    }

    // #646. Preserve the Full editor refresh set from 3908edf9 independently of module registration order.
    [ AvaloniaFact( DisplayName = "Installed features supply each editor refresh command exactly once" ) ]
    public void EditorRefreshContributions()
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
        Assert.True( actual.Order( StringComparer.Ordinal ).SequenceEqual( expected.Order( StringComparer.Ordinal ) ) );
        Assert.True( actual.Distinct( StringComparer.Ordinal ).Count() == actual.Length );
    }

    // #646 and TD-82 (#635, fc7acf2f). Every subscribed placement follows the router immediately
    // across book and PDF focus changes, including actions outside the searchable catalog. The return to editing is the
    // Edit mode command ("Return to editor"); the original "edit" was never a registered identifier and did nothing.
    [ AvaloniaFact( DisplayName = "Content commands follow both books, PDF focus and the return to editing" ) ]
    public void ContentPlacementAvailability()
    {
        var books = OpenBooks( NavigationBook(), NavigationBook() );
        CheckContentPlacements( books );
        books.CloseTestSession();

        var demo = PdfFocusedDemo();
        Assert.True( demo.State.PdfFocused );
        CheckContentPlacements( demo );
        Execute( demo, "mode-edit" );
        Assert.True( demo.State is { PdfFocused: false, ActiveSide: BookSide.Revision } );
        CheckContentPlacements( demo );
    }

    private static void CheckContentPlacements( StudioWindow studio )
    {
        var checkedControls = 0;
        foreach ( var id in studio.ContentChangeCommands )
        {
            if ( !studio.Commands.TryGetValue( id, out var controls ) )
                continue;

            var available = studio.CommandUnavailable( id ) is null;
            Assert.True( controls.All( control => control.IsEnabled == available ), $"Stale content command placement for {id}" );
            checkedControls += controls.Count;
        }

        Assert.True( checkedControls > 0 );
    }

    // #646: the initially empty Studio showed enabled style, design and history buttons despite router refusals.
    // Include both searchable and ribbon-only actions. A built-in design must stay protected after opening a book.
    [ AvaloniaFact( DisplayName = "Style and design placements follow the book and protect built-in designs" ) ]
    public void StyleCommandAvailability()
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
            Assert.True( studio.CommandUnavailable( id ) is null == enabled );
            var controls = studio.Commands[ id ];
            Assert.True( controls.Count > 0 && controls.All( control => control.IsEnabled == enabled ),
                $"Placements for {id} did not follow the command router" );
        }
    }

    // #646: all three navigation actions must see both manifest replacements and draft-only changes.
    [ AvaloniaFact( DisplayName = "Navigation commands follow manifest and draft changes independently" ) ]
    public void NavigationCommandAvailability()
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
            Assert.True( studio.CommandUnavailable( "toc" ) == expected );
            Assert.True( studio.CommandUnavailable( "generate-toc" ) == expected );
            Assert.True( studio.CommandUnavailable( "page-list" ) == expected );
        }
    }

    // #646 and #659: these References actions were enabled on an empty project because
    // the editor's manual refresh list missed both. Placements must follow the shared router.
    [ AvaloniaFact( DisplayName = "References buttons and search follow the active revision when the book changes" ) ]
    public void ReferenceCommandAvailability()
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
                    Assert.True( reason == expected );
                }
                Assert.True( offered.DisabledReason == reason && ( expected is null || reason is not null ) );
                Assert.True( controls.Count > 0 && controls.All( control => control.IsEnabled == reason is null ),
                    $"References controls did not follow availability for {id}" );
            }
        }
    }

    private sealed record ScopedContentCommand( string Id, ContentCommandScope Scope ) : IStudioContentCommand
    {
        public Task ExecuteAsync( ContentCommandInvocation invocation ) => Task.CompletedTask;
    }

    // Issue #471 ("Build auditable coverage matrix ..., all command IDs ... and tests"; "verify no overlap and no
    // hidden-target mutations"): every command of the catalog is offered by the command search under its own title,
    // and a command that states why it cannot run changes neither the session, the book nor a draft when it is
    // invoked anyway, with and without a revision. The matrix itself is docs/design/workspaces-v17/command-matrix.md.
    [ AvaloniaFact( DisplayName = "Every catalog command is found by the command search under its title, and a command that is unavailable changes nothing when it is invoked" ) ]
    public void CommandMatrixChecks()
    {
        var studio = OpenStudio( "edit" );
        var definitions = StudioCommandCatalog.Definitions;
        CheckCatalogRows( studio );
        Assert.True( definitions.Select( definition => definition.Id ).Distinct().Count() == definitions.Length && definitions.All( definition => definition.Title.Trim().Length > 0 && definition.Category.Trim().Length > 0 ),
            "A catalog command repeats an identifier or has no title or category" );
        var unsearchable = definitions
            .Where( definition => studio.SearchCommandsFor( definition.Title ).All( match => match.Id != definition.Id ) )
            .Select( definition => definition.Id )
            .ToArray();
        Assert.True( unsearchable.Length == 0, "Commands that the command search does not offer under their title: " + string.Join( ", ", unsearchable ) );

        var version = studio.Session.ChangeVersion;
        var refusedEmpty = Refused();
        foreach ( var command in refusedEmpty )
        {
            Execute( studio, command );
            Assert.True( studio.Session.Project is { Before: null, After: null } && studio.Session.ChangeVersion == version && !string.IsNullOrWhiteSpace( studio.GlobalStatus.Text ),
                $"The unavailable command {command} changed the empty session or gave no reason" );
        }

        Assert.True( refusedEmpty.Length > definitions.Length / 3, "Too few commands state a reason without a book for this check to mean anything: " + refusedEmpty.Length );

        // With a revision and a draft: every refused command leaves the book, the draft and the history as they are.
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the refused commands." );
        var history = studio.Session.HistoryCount;
        version = studio.Session.ChangeVersion;
        var refusedRevision = Refused();
        foreach ( var command in refusedRevision )
        {
            Execute( studio, command );
            Assert.True( buffer.Draft == draft && buffer.Modified && studio.Session.HistoryCount == history && studio.Session.ChangeVersion == version && Preserved( studio.Session.Project.After!, baseline ),
                $"The unavailable command {command} changed the book, the draft or the history" );
        }

        Assert.True( refusedRevision.Length > 0 && refusedRevision.Length < refusedEmpty.Length, $"A revision did not make commands available: {refusedEmpty.Length} refused without a book, {refusedRevision.Length} with one" );
        studio.CloseTestSession();
        return;

        // Without any book: every refused command leaves the empty session as it is and says why.
        string[] Refused() => [ .. definitions.Where( definition => studio.CommandUnavailable( definition.Id ) is not null ).Select( definition => definition.Id ) ];
    }

    // #471 and #704. The shared palette projection keeps the original display and shortcut metadata for each family.
    [ AvaloniaFact( DisplayName = "The Full catalog keeps localized titles, icons, tones and shortcut scopes across command families" ) ]
    public void ProjectsTheSameCommandMetadata()
    {
        Check( "proof-check", "RibbonCheck", ControlsText.Review, "spelling", tone: CommandTone.Success );
        Check( "move-tab-right", "MoveCurrentDocumentTabRight", UiText.Documents, "next", new( Key.PageDown, ShortcutKeys.Command | ShortcutKeys.Shift ) );
        Check( "source-complete", "CompleteXHTMLNamesClassesIDsLinksAndResources", ShellText.EPUB, "code", new( Key.Space, ShortcutKeys.Command, ShortcutScope.Source ) );
        Check( "sync-now", "SyncNowFromTheActiveSource", SynchronizationText.Synchronization, "sync", new( Key.J, ShortcutKeys.Command | ShortcutKeys.Shift ) );
        Check( "automation-dry-run", "AutomationDryRun", UiText.WorkspaceAutomationTitle, "skip" );
        Check( "previous", "PreviousChange", ShellText.Compare, "previous", new( Key.Up, ShortcutKeys.Alt ), CommandTone.Accent );
        Check( "accept", "AcceptSelectedRevision", ShellText.Compare, "accept", tone: CommandTone.Success );
        Check( "problem-previous", "PreviousValidationProblem", ShellText.EPUB, "previous", new( Key.F8, ShortcutKeys.Shift ) );
        Check( "validation-epubcheck", "RunEpubCheck", ControlsText.Validation, "reviewed" );
        return;

        static void Check( string id, string titleKey, string category, string icon, CommandShortcut? shortcut = null, CommandTone tone = CommandTone.Neutral ) =>
            Assert.Equal( new CommandDefinition( id, UiText.Lookup( titleKey ), category, shortcut, tone, icon ), StudioCommandCatalog.Find( id ) );
    }

    // TD-79 (proposed in #527), "an unknown suffix has no handler and VerifyCatalog rejects it; the matrix lists a handler
    // for every focus-* ID": an open "focus-" prefix answered for every identifier that starts with it, so startup
    // verification accepted a misspelled or removed focus command and an unknown panel was routed and silently ignored.
    // Startup verification now requires each catalog command's own handler, and every catalog focus command shows and
    // selects the panel it names.
    [ AvaloniaFact( DisplayName = "Command verification rejects a catalog command answered only by a prefix, such as an open focus prefix" ) ]
    public void CommandVerificationRejectsPrefixAnswer()
    {
        var router = new CommandRouter( () => null, () => StudioCommandCatalog.Definitions );
        router.Register( [ .. StudioCommandCatalog.Definitions.Select( definition => definition.Id ).Where( id => id != "focus-book" ) ], _ => Task.CompletedTask );
        router.RegisterPrefix( "focus-", _ => Task.CompletedTask );
        Assert.True( router.HasHandler( "focus-nonexistent" ), "The prefix binding no longer answers for its own identifiers" );
        string? rejection = null;
        try
        {
            router.VerifyCatalog( [] );
        }
        catch ( InvalidOperationException error )
        {
            rejection = error.Message;
        }

        Assert.True( rejection is not null && rejection.Contains( "focus-book", StringComparison.Ordinal ) && !rejection.Contains( "focus-find", StringComparison.Ordinal ),
            "Startup verification accepted a catalog focus command that only a prefix handles: " + rejection );
    }

    // #646 and #652: use the desktop adapters to verify exact selection and no fallback.
    // The refusal cases from this check run in ModuleChecks.Commands (#667).
    [ AvaloniaFact( DisplayName = "Module commands share an ID across source capabilities and select the matching Studio handler" ) ]
    public void ModuleCommandsShareIdAcrossSources()
    {
        const string id = "test-content";
        const string limitedId = "test-limited-content";
        var readable = new ScopedContentCommand( id, ContentCommandScope.ReadOnly );
        var writable = new ScopedContentCommand( id, ContentCommandScope.Writable );
        var limited = new ScopedContentCommand( limitedId, ContentCommandScope.Writable );
        CommandDefinition[] definitions = [ new( id, "Content", "Fixture" ), new( limitedId, "Limited content", "Fixture" ) ];
        ContentCommandRegistry<IStudioContentCommand> registry = new( [ readable, writable, limited ], definitions );
        Assert.True( registry.Ids.SequenceEqual( [ id, limitedId ] ) &&
               ReferenceEquals( registry.Resolve( id, ContentCommandScope.ReadOnly ), readable ) &&
               ReferenceEquals( registry.Resolve( id, ContentCommandScope.Writable ), writable ) &&
               registry.Resolve( limitedId, ContentCommandScope.ReadOnly ) is null,
            "Content dispatch did not select the exact scope for the shared command" );
    }

    // Issues #646 and #652: installed commands cover all declared source capabilities before Studio creates a window.
    [ AvaloniaFact( DisplayName = "Module command startup accepts complete Studio providers and absent optional providers" ) ]
    public void ModuleCommandStartupAcceptsCompleteStudioProviders()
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
        Assert.True( complete.Ids.SequenceEqual( [ id ] ) && absent.Ids.IsEmpty,
            "A complete provider must be registered and an absent optional provider must remain unbound" );
    }

    // Issues #646 and #652: identities, shortcuts and placements are checked before any command surface is rendered.
    // The same diagnostics now come from Composition. Keep the host's actual shortcut scopes and rendered messages under test.
    [ AvaloniaFact( DisplayName = "The module command catalog accepts shared placements and refuses conflicting definitions or invalid placements" ) ]
    public void ModuleCommandCatalogAcceptsSharedPlacements()
    {
        const string id = "feature-lookup";
        const string unknownId = "feature-Lookup";
        const StudioCommandSurface unknownSurface = ( StudioCommandSurface ) int.MaxValue;
        // Any two surfaces do. The one of the Reading page went with #440, whose module brings its whole group.
        var proofing = ( Surface: StudioCommandSurface.ProofingDictionaries, Id: id );
        var design = ( Surface: StudioCommandSurface.DesignText, Id: id );
        var shortcut = new CommandShortcut( Key.F8, Scope: ShortcutScope.Source );
        CommandDefinition lookup = new( id, "Lookup", "Fixture", shortcut );
        CommandDefinition[] definitions = [ lookup ];
        var other = new CommandDefinition( "feature-search", "Search", "Fixture", shortcut );
        StudioCommandCatalog.VerifyModuleCatalog( [ lookup, other with
        {
            Shortcut = new( Key.F8, Scope: ShortcutScope.Explorer )
        } ], [ proofing, design ] );

        ( CommandDefinition[] Definitions, ( StudioCommandSurface Surface, string Id ) Placement, string Expected )[] invalid =
        [
            ( definitions, proofing, UiText.Format( ModuleText.ModuleCommandPlacementDuplicate, id, proofing.Surface ) ),
            ( definitions, ( design.Surface, unknownId ), UiText.Format( ModuleText.ModuleCommandPlacementInvalid, unknownId, design.Surface ) ),
            ( definitions, ( unknownSurface, id ), UiText.Format( ModuleText.ModuleCommandPlacementInvalid, id, unknownSurface ) ),
            ( [ .. definitions, new( id, "A different label", "Fixture" ) ], design, UiText.Format( ModuleText.CommandDefinitionsRepeatAnIdOrShortcut, id ) ),
            ( [ lookup, other ], design, UiText.Format( ModuleText.CommandDefinitionsRepeatAnIdOrShortcut, shortcut.ToString() ) )
        ];
        foreach ( var ( catalog, placement, expected ) in invalid )
        {
            try
            {
                StudioCommandCatalog.VerifyModuleCatalog( catalog, [ proofing, placement ] );
            }
            catch ( InvalidOperationException error )
            {
                Assert.True( error.Message == expected, "The catalog failed with an unexpected diagnostic" );
                continue;
            }
            throw new CheckFailedException( "An invalid module command catalog passed startup validation" );
        }
    }

    [ AvaloniaFact( DisplayName = "Every catalog focus command has its own handler and shows and selects the panel it names, and an unknown focus identifier has none" ) ]
    public void EveryCatalogFocusCommandHasOwnHandler()
    {
        var studio = OpenRevision( NavigationBook() );
        var dock = studio.ToolDock!;
        var focusCommands = StudioCommandCatalog.Definitions
            .Select( definition => definition.Id )
            .Where( id => id.StartsWith( "focus-", StringComparison.Ordinal ) && id != "focus-source-divider" )
            .ToArray();
        Assert.True( focusCommands.Length == WorkspaceDockingState.Defaults.Length - WorkspaceDockingState.AdditionalPanes.Length,
            "The catalog no longer offers one focus command per default panel: " + string.Join( ", ", focusCommands ) );
        Assert.True( !studio.HandlesCommand( "focus-nonexistent" ) && !studio.HandlesCommand( "focus-styles" ), "An identifier that names no catalog focus command has a handler" );
        foreach ( var id in focusCommands )
        {
            var pane = id[ "focus-".Length .. ];
            Assert.True( studio.HandlesCommand( id ) && WorkspaceDockingState.KnownPane( pane ), $"{id} has no handler or names no panel" );
            Pump( studio.ChangeToolDockAsync( "hide", pane ) );
            Assert.True( dock.IsHidden( pane ), $"{pane} did not hide" );
            Execute( studio, id );
            Assert.True( !dock.IsHidden( pane ) && dock.IsSelected( pane ), $"{id} did not show and select its panel: " + studio.GlobalStatus.Text );
        }
    }

    // #646 and TD-84. A click on the PDF leaves the last EPUB path in workspace state. Its unsaved draft is no longer the active target.
    [ AvaloniaFact( DisplayName = "Discard cannot erase the last EPUB draft after focus moves to the PDF" ) ]
    public void DiscardWithPdfFocus()
    {
        var ( studio, buffer, _ ) = StartupThreeWayRevision( "view-code" );
        var baseline = buffer.Draft;
        var pending = ReplaceDemoError( studio, buffer, "Uncommitted correction" );
        const string discard = "discard-draft";
        Assert.True( buffer.Modified && studio.CommandUnavailable( discard ) is null );
        studio.UpdateLayout();
        var zoom = CommandControls<Button>( studio, "pdf-zoom-in" ).Single();
        ClickAt( studio, zoom.TranslatePoint( new Point( zoom.Bounds.Width / 2, zoom.Bounds.Height / 2 ), studio )!.Value );
        Assert.True( studio.State.PdfFocused && studio.State.ActivePath == buffer.Path );
        Execute( studio, discard );
        Assert.True( buffer.Modified && buffer.Draft == pending && studio.State.PdfFocused );
        Assert.True( studio.CommandUnavailable( discard ) == ShellText.TheActiveResourceHasNoDraftToDiscard );
        studio.ActivateBookSource( BookSide.Revision, buffer.Path );
        Assert.True( studio.CommandUnavailable( discard ) is null );
        Execute( studio, discard );
        Assert.True( !buffer.Modified && buffer.Draft == baseline );
    }

    // TD-84 (proposed in #527), "with the PDF pane focused, each of the eight commands reports the same reason through
    // CommandUnavailable and through execution": the dispatcher refused these commands with its own message while their
    // availability gave another, so the palette and the disabled state disagreed with execution. One availability owner now
    // gives one localized reason everywhere, and the refused command leaves the presentation as it was.
    [ AvaloniaFact( DisplayName = "With the PDF focused the EPUB editor and presentation commands give one reason in the command search, availability and execution" ) ]
    public void PdfPresentationRefusalChecks()
    {
        var studio = PdfFocusedDemo();
        Assert.True( studio.State.PdfFocused, "The PDF did not take focus" );
        var ( editor, flow, scope, ruler ) = ( studio.State.Editor, studio.State.Flow, studio.State.Scope, studio.State.ShowRuler );
        string[] presentationCommands = [ "view-code", "view-split", "view-design", "pages", "continuous", "current-html", "entire-epub", "ruler" ];
        foreach ( var id in presentationCommands )
        {
            var title = StudioCommandCatalog.Definitions.Single( definition => definition.Id == id ).Title;
            Assert.True( studio.CommandUnavailable( id ) == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr
                && studio.SearchCommandsFor( title ).Single( match => match.Id == id ).DisabledReason == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr,
                $"{id} gave another reason while the PDF had focus: " + studio.CommandUnavailable( id ) );
            studio.GlobalStatus.Text = "";
            Execute( studio, id );
            Assert.True( studio.GlobalStatus.Text == DocumentSurfacesText.SelectAnEPUBSourceToChangeItsEditorOr && studio.State.PdfFocused
                && studio.State.Editor == editor && studio.State.Flow == flow && studio.State.Scope == scope && studio.State.ShowRuler == ruler,
                $"{id} ran or reported another reason while the PDF had focus: " + studio.GlobalStatus.Text );
        }
    }
}
