using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Ribbon.Localization;
using Xunit;
using ErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.Ribbon.Contracts.Tests;

public sealed partial class CustomWorkspaceSuite
{
    // #647, #621. The legacy layout fixture needs the same default serializer options in the standalone suite.
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;
    /// <summary>A workspace with its own tab holding Paste, a style command and a command this application does not know.</summary>
    private static bool Known( string command ) => command is "paste" or "new-style";
    /// <summary>Runs ribbon edits on the validated desk workspace and checks that none of them changed the definition they started from.</summary>
    private static void RibbonEditTest( Action<CustomWorkspace> edits )
    {
        var start = CustomWorkspaces.Validate( DeskWorkspace(), Known ).Workspace;
        var json = CustomWorkspaceFile.Serialize( start );
        edits( start );
        Assert.True( CustomWorkspaceFile.Serialize( start ) == json, "An edit changed the definition it started from" );
    }

    /// <summary>As many copies of a workspace as a list can hold, each with its own ID and name.</summary>
    private static ImmutableArray<CustomWorkspace> GreatestList( CustomWorkspace workspace ) =>
        [ .. Enumerable.Range( 0, CustomWorkspaces.MaximumCount ).Select( index => workspace with
        {
            Id = "w" + index,
            Name = "Workspace " + index
        } ) ];

    private static CustomWorkspace DeskWorkspace() => new( "desk-1",
        " Proofing desk ",
        WorkspaceKind.Edit,
        [ StudioRibbonTab.View ],
        [ StudioRibbonTab.Epub ],
        "my-tools",
        [ new( "my-tools",
            "My tools",
            [ new( "clipboard", "Clipboard", [ new( "paste", RibbonCommandSize.Large ), new( "future-command", RibbonCommandSize.Icon ) ] ),
                new( "styles", "Styles", [ new( "new-style", RibbonCommandSize.Small ), new( "paste", RibbonCommandSize.Icon ) ] ) ] ) ],
        EditingArrangement.Proofreading,
        WorkspaceLayoutKind.Edit,
        new()
        {
            NavigatorPinned = true,
            InspectorHidden = true,
            Tools = new()
            {
                NavigatorWidth = 300,
                BottomVisible = false
            }
        } );
    // Issue #432 (versioned custom workspace import and export): a custom group over a hidden source tab round-trips
    // exactly, unknown commands stay unresolved and a saved layout migrates.
    [ Fact( DisplayName = "Workspace files round-trip a custom group over a hidden source tab exactly, keep unknown commands as unresolved and migrate a saved layout" ) ]
    public async Task RoundTripsWorkspace()
    {
        var folder = Directory.CreateTempSubdirectory( "bookproof-workspace" ).FullName;
        var path = Path.Combine( folder, "desk.bpworkspace" );
        await CustomWorkspaceFile.WriteAsync( DeskWorkspace(), path, [], ct: TestContext.Current.CancellationToken );
        var json = await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken );
        var read = CustomWorkspaceFile.Parse( json, Known );
        var workspace = read.Workspace;
        Assert.True( !read.Migrated && read.Unresolved.SequenceEqual( [ "future-command" ] ), "The unknown command was not reported: " + string.Join( ", ", read.Unresolved ) );
        Assert.True( workspace is { Id: "desk-1", Name: "Proofing desk", Base: WorkspaceKind.Edit, InitialTab: "my-tools", Arrangement: EditingArrangement.Proofreading, Layout: WorkspaceLayoutKind.Edit } && workspace.Tabs.SequenceEqual( [ StudioRibbonTab.View ] ) && workspace.Optional.SequenceEqual( [ StudioRibbonTab.Epub ] ) && workspace.Preset is { NavigatorPinned: true, InspectorHidden: true, Tools: { NavigatorWidth: 300, BottomVisible: false } },
            "The definition's tabs, initial surface, pins or sizes changed" );
        Assert.True( !workspace.Tabs.Contains( StudioRibbonTab.Home ) && CustomWorkspaces.PlacedCommands( workspace ).SequenceEqual( [ "paste", "future-command", "new-style", "paste" ] ) && workspace.Ribbons[ 0 ].Groups[ 0 ].Commands[ 0 ] == new CustomCommandPlacement( "paste", RibbonCommandSize.Large ) && workspace.Ribbons[ 0 ].Groups[ 1 ].Commands[ 1 ].Size == RibbonCommandSize.Icon,
            "The custom group's commands, order or sizes changed" );
        Assert.True( CustomWorkspaceFile.Serialize( workspace ) == json, "A second export of the imported workspace differs from the first" );
        var legacy = JsonSerializer.Serialize( new NamedWorkspaceLayout
        {
            Name = "Wide compare",
            Kind = WorkspaceLayoutKind.Compare,
            Preset = new()
            {
                InspectorPinned = true
            }
        }, FixtureJson.Default.NamedWorkspaceLayout );
        // #432 and #647: migrate against the historical layout even without Studio installed.
        var migrated = CustomWorkspaceFile.Parse( legacy, Known );
        Assert.True( migrated is { Migrated: true, Unresolved.Length: 0, Workspace: { Name: "Wide compare", Base: WorkspaceKind.Compare, Layout: WorkspaceLayoutKind.Compare, Preset.InspectorPinned: true } } && migrated.Workspace.Tabs.SequenceEqual( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ).Tabs ) && migrated.Workspace.InitialTab == nameof( StudioRibbonTab.Compare ),
            "A saved layout was not migrated into a workspace over its built-in one" );
    }

    // Issue #432 (versioned custom workspace import and export): a malformed, oversized, foreign, newer or
    // contradictory workspace file is refused as a whole and names the reason. Issue #503 (TD-56): xUnit checks the
    // exception type before checking its localized message.
    [ Fact( DisplayName = "Workspace files refuse malformed, oversized, foreign, newer and contradictory definitions as a whole and name the reason" ) ]
    public void RejectsInvalidWorkspace()
    {
        var json = CustomWorkspaceFile.Serialize( DeskWorkspace() );
        var desk = DeskWorkspace();
        var ribbon = desk.Ribbons[ 0 ];
        Assert.True( Read( "{ not json" ) == RibbonContractsErrors.TheWorkspaceFileCannotBeRead && Read( "[]" ) == RibbonContractsErrors.TheWorkspaceFileCannotBeRead && Read( json.Replace( CustomWorkspaceFile.FormatName, "another-format", StringComparison.Ordinal ) ) == RibbonContractsErrors.TheWorkspaceFileCannotBeRead && Read( json.Replace( "\"View\"", "\"NoSuchTab\"", StringComparison.Ordinal ) ) == RibbonContractsErrors.TheWorkspaceFileCannotBeRead,
            "A malformed or foreign file was not refused" );
        Assert.True( Read( json.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ) ) == ErrorText.Format( RibbonContractsErrors.UnsupportedWorkspaceVersion, 2 ), "A newer version was read" );
        Assert.True( Read( json + new string( ' ', CustomWorkspaceFile.MaximumCharacters ) ) == ErrorText.Format( RibbonContractsErrors.TheWorkspaceFileIsTooLarge, CustomWorkspaceFile.MaximumCharacters ), "An oversized file was parsed" );
        Assert.True( Checked( desk with
        {
            InitialTab = nameof( StudioRibbonTab.Epub )
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceInitialTabNotOffered, "Epub" ), "A workspace may open with a tab it only offers on request" );
        Assert.True( Checked( desk with
        {
            Ribbons = [ ribbon, ribbon with
        {
            Groups = []
        } ]
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, "my-tools" ) && Checked( desk with
        {
            Ribbons = [ ribbon with
        {
            Id = "home"
        } ],
            InitialTab = "home"
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, "Home" ) && Checked( desk with
        {
            Optional = [ StudioRibbonTab.View ]
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, "View" ) && Checked( desk with
        {
            Ribbons = [ ribbon with
        {
            Groups = [ ribbon.Groups[ 0 ] with
        {
            Commands = [ new( "paste", RibbonCommandSize.Large ), new( "paste", RibbonCommandSize.Icon ) ]
        } ]
        } ]
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, "paste" ),
            "A duplicate ribbon, tab or placement inside one group was accepted" );
        Assert.True( Checked( desk with
        {
            Layout = WorkspaceLayoutKind.Compare
        } ) == RibbonContractsErrors.WorkspaceLayoutDoesNotFit && Checked( desk with
        {
            Name = " "
        } ) == ErrorText.Format( RibbonContractsErrors.WorkspaceNameIsInvalid, CustomWorkspaces.MaximumNameLength ) && Checked( desk with
        {
            Tabs = [],
            Ribbons = [],
            InitialTab = ""
        } ) == RibbonContractsErrors.WorkspaceHasNoTabs,
            "A contradictory definition was accepted" );
        return;
        string Read( string text ) => Assert.Throws<InvalidDataException>( () => CustomWorkspaceFile.Parse( text, Known ) ).Message;
        string Checked( CustomWorkspace workspace ) => Assert.Throws<InvalidDataException>( () => CustomWorkspaces.Validate( workspace, Known ) ).Message;
    }

    [ Fact( DisplayName = "Ribbon edits add, place, resize, rename, move and remove entries of a workspace's own tabs without changing the definition they start from" ) ]
    public void EditsRibbon()
    {
        RibbonEditTest( start =>
        {
            var ( added, tab ) = CustomRibbonEditing.AddTab( start, "Second" )!.Value;
            var ( grouped, group ) = CustomRibbonEditing.AddGroup( added, tab, "Review" )!.Value;
            var ( placed, command ) = CustomRibbonEditing.AddCommand( grouped, group, "new-style", RibbonCommandSize.Small )!.Value;
            var ( after, second ) = CustomRibbonEditing.AddCommand( placed, command, "paste", RibbonCommandSize.Icon )!.Value;
            Assert.True( tab == new RibbonEntry( 1 ) && group == new RibbonEntry( 1, 0 ) && command == new RibbonEntry( 1, 0, 0 ) && second == new RibbonEntry( 1, 0, 1 ) && after.Ribbons[ 1 ] is { Id: "tab-1", Name: "Second" } && after.Ribbons[ 1 ].Groups[ 0 ] is { Id: "group-1", Name: "Review" } && after.Ribbons[ 1 ].Groups[ 0 ].Commands.Select( placement => placement.Command ).SequenceEqual( [ "new-style", "paste" ] ),
                "Adding did not build the tab, its group and its placements in order" );
            Assert.True( CustomRibbonEditing.AddCommand( after, second, "paste", RibbonCommandSize.Large ) is null && CustomRibbonEditing.AddCommand( after, tab, "paste", RibbonCommandSize.Large ) is null && CustomWorkspaces.PlacedCommands( after ).Count( id => id == "paste" ) == 3,
                "A duplicate inside one group, or a command without a group, was placed" );
            var resized = CustomRibbonEditing.Resize( after, second, RibbonCommandSize.Large )!;
            var renamed = CustomRibbonEditing.Rename( resized, group, "Checks" )!;
            Assert.True( resized.Ribbons[ 1 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Large && renamed.Ribbons[ 1 ].Groups[ 0 ].Name == "Checks" && CustomRibbonEditing.Rename( renamed, second, "x" ) is null && CustomRibbonEditing.Resize( renamed, group, RibbonCommandSize.Icon ) is null,
                "Resize or rename reached the wrong kind of entry" );
            var ( moved, at ) = CustomRibbonEditing.Move( renamed, second, - 1 )!.Value;
            var ( tabsMoved, tabAt ) = CustomRibbonEditing.Move( moved, new( 1 ), - 1 )!.Value;
            Assert.True( at == new RibbonEntry( 1, 0, 0 ) && moved.Ribbons[ 1 ].Groups[ 0 ].Commands[ 0 ].Command == "paste" && CustomRibbonEditing.Move( moved, at, - 1 ) is null && tabAt == new RibbonEntry( 0 ) && tabsMoved.Ribbons.Select( ribbon => ribbon.Id ).SequenceEqual( [ "tab-1", "my-tools" ] ),
                "Moving did not reorder among siblings or moved past the edge" );
            // Removing the tab the workspace opens with, and hiding a built-in tab, keep the definition valid. Since #412 an
            // edit names the place of a built-in tab instead of whether the header shows it.
            var ( removed, next ) = CustomRibbonEditing.Remove( tabsMoved, new( 1 ) )!.Value;
            Assert.True( next == new RibbonEntry( 0 ) && removed.Ribbons is [ { Id: "tab-1" } ] && removed.InitialTab == nameof( StudioRibbonTab.View ), "Removing the opening tab left a workspace that opens with nothing" );
            var hidden = CustomRibbonEditing.PlaceBuiltIn( removed, StudioRibbonTab.View, BuiltInTabPlace.Hidden );
            var shown = CustomRibbonEditing.PlaceBuiltIn( hidden, StudioRibbonTab.Epub, BuiltInTabPlace.Header );
            Assert.True( hidden.Tabs.IsEmpty && hidden.InitialTab == "tab-1" && shown.Tabs.SequenceEqual( [ StudioRibbonTab.Epub ] ) && shown.Optional.IsEmpty && CustomWorkspaces.Validate( shown, Known ).Unresolved.IsEmpty,
                "Hiding and showing built-in tabs did not keep a valid definition" );
        } );
    }

    // #412: "set primary/optional/hidden tabs", "reorder tabs" and "select initial tab". The header and More tabs follow
    // the order of the two lists, and an edit that changes nothing must not leave a step for Undo.
    [ Fact( DisplayName = "A built-in tab moves between the header, More tabs and hidden, trades places with its neighbours, and the workspace keeps a tab to open with" ) ]
    public void PlacesBuiltInTabs()
    {
        RibbonEditTest( start =>
        {
            Assert.Equal( [ BuiltInTabPlace.Header, BuiltInTabPlace.MoreTabs, BuiltInTabPlace.Hidden ],
                new[] { StudioRibbonTab.View, StudioRibbonTab.Epub, StudioRibbonTab.Home }.Select( tab => CustomRibbonEditing.PlaceOf( start, tab ) ) );
            var home = CustomRibbonEditing.PlaceBuiltIn( start, StudioRibbonTab.Home, BuiltInTabPlace.Header );
            var proofing = CustomRibbonEditing.PlaceBuiltIn( home, StudioRibbonTab.Proofing, BuiltInTabPlace.MoreTabs );
            Assert.Equal( [ StudioRibbonTab.View, StudioRibbonTab.Home ], proofing.Tabs );
            Assert.Equal( [ StudioRibbonTab.Epub, StudioRibbonTab.Proofing ], proofing.Optional );
            Assert.Same( proofing, CustomRibbonEditing.PlaceBuiltIn( proofing, StudioRibbonTab.Proofing, BuiltInTabPlace.MoreTabs ) );

            // Each list has its own order, and a tab stops at the ends of its list.
            var earlier = CustomRibbonEditing.MoveBuiltIn( proofing, StudioRibbonTab.Proofing, - 1 )!;
            var later = CustomRibbonEditing.MoveBuiltIn( earlier, StudioRibbonTab.View, 1 )!;
            Assert.Equal( [ StudioRibbonTab.Proofing, StudioRibbonTab.Epub ], later.Optional );
            Assert.Equal( [ StudioRibbonTab.Home, StudioRibbonTab.View ], later.Tabs );
            Assert.Null( CustomRibbonEditing.MoveBuiltIn( later, StudioRibbonTab.View, 1 ) );
            Assert.Null( CustomRibbonEditing.MoveBuiltIn( later, StudioRibbonTab.Proofing, - 1 ) );
            Assert.Null( CustomRibbonEditing.MoveBuiltIn( later, StudioRibbonTab.Insert, 1 ) );

            var opensWithView = later with
            {
                InitialTab = nameof( StudioRibbonTab.View )
            };
            Assert.Equal( nameof( StudioRibbonTab.Home ), CustomRibbonEditing.PlaceBuiltIn( opensWithView, StudioRibbonTab.View, BuiltInTabPlace.MoreTabs ).InitialTab );
            Assert.Equal( nameof( StudioRibbonTab.View ), CustomRibbonEditing.PlaceBuiltIn( opensWithView, StudioRibbonTab.Home, BuiltInTabPlace.Hidden ).InitialTab );
        } );
    }

    // #412: "start from an existing or blank definition" and "reset". The workspace itself stays: its ID, name and arrangement.
    [ Fact( DisplayName = "A workspace starts again without any tab or with the tabs of its built-in workspace and stays the same workspace" ) ]
    public void StartsAgain()
    {
        RibbonEditTest( start =>
        {
            var blank = CustomRibbonEditing.Blank( start );
            Assert.Equal( RibbonContractsErrors.WorkspaceHasNoTabs, Assert.Throws<InvalidDataException>( () => CustomWorkspaces.Validate( blank, Known ) ).Message );
            var built = CustomRibbonEditing.PlaceBuiltIn( blank, StudioRibbonTab.Insert, BuiltInTabPlace.Header );
            Assert.True( CustomWorkspaces.Validate( built, Known ).Workspace is { InitialTab: nameof( StudioRibbonTab.Insert ), Ribbons.Length: 0, Optional.Length: 0 } );

            var basis = WorkspaceCatalog.LegacyLayout( WorkMode.Edit ) with
            {
                Optional = [ StudioRibbonTab.Validation ]
            };
            var reset = CustomWorkspaces.Validate( CustomRibbonEditing.Reset( start, basis ), Known ).Workspace;
            Assert.Equal( basis.Tabs, reset.Tabs );
            Assert.Equal( basis.Optional, reset.Optional );
            Assert.Equal( nameof( StudioRibbonTab.Home ), reset.InitialTab );
            Assert.All( [ blank, reset ],
                again => Assert.True( again.Ribbons.IsEmpty && again.Preset is { InspectorHidden: true, Tools.NavigatorWidth: 300 }
                && ( again.Id, again.Name, again.Base, again.Arrangement, again.Layout ) == ( start.Id, start.Name, start.Base, start.Arrangement, start.Layout ) ) );
        } );
    }

    // #412: "name/duplicate/rename/delete". Names stay unique without regard to case and a copy gets an ID of its own, as when
    // an import keeps both workspaces (#432).
    [ Fact( DisplayName = "Kept workspaces are renamed to a free name, copied under a numbered name and a new ID, and deleted, and a full list takes no copy" ) ]
    public void ManagesKeptWorkspaces()
    {
        var desk = CustomWorkspaces.Validate( DeskWorkspace(), Known ).Workspace;
        var bench = desk with
        {
            Id = "bench",
            Name = "Bench"
        };
        ImmutableArray<CustomWorkspace> kept = [ desk, bench ];
        Assert.True( CustomWorkspaces.CanRename( kept, bench, " BENCH " ) && CustomWorkspaces.CanRename( kept, bench, "Evening" ), "A free name was refused" );
        Assert.All( [ "PROOFING desk", " ", "Two\nlines", new( 'x', CustomWorkspaces.MaximumNameLength + 1 ), null ],
            name => Assert.False( CustomWorkspaces.CanRename( kept, bench, name ) ) );
        Assert.True( CustomWorkspaces.Rename( kept, desk, " Evening " ) is [ { Id: "desk-1", Name: "Evening" }, { Name: "Bench" } ] );

        var copied = CustomWorkspaces.Duplicate( CustomWorkspaces.Duplicate( kept, desk ), desk );
        Assert.Equal( [ "Proofing desk", "Proofing desk (3)", "Proofing desk (2)", "Bench" ], copied.Select( workspace => workspace.Name ) );
        Assert.Equal( copied.Length, copied.Select( workspace => workspace.Id ).Distinct( StringComparer.Ordinal ).Count() );
        Assert.Equal( desk, copied[ 1 ] with
        {
            Id = desk.Id,
            Name = desk.Name
        } );
        Assert.Equal( [ desk, bench ], CustomWorkspaces.Delete( CustomWorkspaces.Delete( copied, copied[ 2 ] ), copied[ 1 ] ) );

        // A name of the greatest length leaves room for the number.
        var wide = desk with
        {
            Name = new( 'x', CustomWorkspaces.MaximumNameLength )
        };
        var narrowed = CustomWorkspaces.Duplicate( [ wide ], wide )[ 1 ];
        Assert.True( narrowed.Name.Length == CustomWorkspaces.MaximumNameLength && narrowed.Name.EndsWith( "x (2)", StringComparison.Ordinal ), narrowed.Name );
        Assert.Equal( narrowed.Name, CustomWorkspaces.Validate( narrowed, Known ).Workspace.Name );

        var full = GreatestList( desk );
        Assert.Equal( full, CustomWorkspaces.Duplicate( full, full[ 0 ] ) );
    }

    [ Fact( DisplayName = "Dragging a ribbon entry carries a placement to another group, a group to another tab and a tab to another place, and refuses a drop that would repeat a command" ) ]
    public void MovesEntries()
    {
        RibbonEditTest( start =>
        {
            // Within a group the dragged placement takes the place it is dropped on; on the group it goes to the end.
            var ( swapped, at ) = Dropped( start, new( 0, 0, 0 ), new( 0, 0, 1 ) );
            var ( ended, last ) = Dropped( start, new( 0, 1, 0 ), new( 0, 1 ) );
            Assert.True( at == new RibbonEntry( 0, 0, 1 ) && Placed( swapped, 0, 0 ).SequenceEqual( [ "future-command", "paste" ] ) && swapped.Ribbons[ 0 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Large && last == new RibbonEntry( 0, 1, 1 ) && Placed( ended, 0, 1 ).SequenceEqual( [ "paste", "new-style" ] ),
                "A placement dropped inside its group did not take that place with its size" );
            // Another group takes it at the dropped place, unless that group already shows the command.
            var ( carried, into ) = Dropped( start, new( 0, 0, 1 ), new( 0, 1, 0 ) );
            Assert.True( into == new RibbonEntry( 0, 1, 0 ) && Placed( carried, 0, 0 ).SequenceEqual( [ "paste" ] ) && Placed( carried, 0, 1 ).SequenceEqual( [ "future-command", "new-style", "paste" ] ) && DropsRefused( start,
                ( new( 0, 0, 0 ), new( 0, 1, 0 ) ),
                ( new( 0, 0, 0 ), new( 0 ) ),
                ( new( 0, 0, 0 ), new( 0, 0, 0 ) ),
                ( new( 0, 0, 5 ), new( 0, 1 ) ) ),
                "A placement crossed groups wrongly, repeated a command, or was dropped on a tab or on itself" );
            // A group moves among its tab's groups and into another tab; a tab takes another tab's place.
            var ( second, tab ) = CustomRibbonEditing.AddTab( start, "Second" )!.Value;
            var ( regrouped, groupAt ) = Dropped( second, new( 0, 1 ), new( 0, 0, 1 ) );
            var ( crossed, crossedAt ) = Dropped( second, new( 0, 0 ), tab );
            var ( retabbed, tabAt ) = Dropped( crossed, tab, new( 0, 0 ) );
            Assert.True( groupAt == new RibbonEntry( 0, 0 ) && regrouped.Ribbons[ 0 ].Groups.Select( group => group.Id ).SequenceEqual( [ "styles", "clipboard" ] ) && crossedAt == new RibbonEntry( 1, 0 ) && crossed.Ribbons[ 0 ].Groups is [ { Id: "styles" } ] && crossed.Ribbons[ 1 ].Groups is [ { Id: "clipboard", Commands.Length: 2 } ] && tabAt == new RibbonEntry( 0 ) && retabbed.Ribbons.Select( ribbon => ribbon.Id ).SequenceEqual( [ "tab-1", "my-tools" ] ) && DropsRefused( second,
                ( new( 0, 1 ), new( 0, 1, 0 ) ),
                ( new( 0 ), new( 0, 1 ) ),
                ( new( 0 ), new( 7 ) ) ),
                "A group or a tab was not carried to the dropped place, or a drop on itself changed something" );
            Assert.True( CustomWorkspaces.Validate( retabbed, Known ).Workspace.Ribbons.Length == 2, "Dragging left an invalid definition" );
            return;
            static ( CustomWorkspace Workspace, RibbonEntry Selected ) Dropped( CustomWorkspace workspace, RibbonEntry from, RibbonEntry onto ) => CustomRibbonEditing.Drop( workspace, from, onto )!.Value;
            static bool DropsRefused( CustomWorkspace workspace, params ( RibbonEntry From, RibbonEntry Onto )[] drops ) => drops.All( drop => CustomRibbonEditing.Drop( workspace, drop.From, drop.Onto ) is null );
            string[] Placed( CustomWorkspace workspace, int tabIndex, int group ) => [ .. workspace.Ribbons[ tabIndex ].Groups[ group ].Commands.Select( placement => placement.Command ) ];
        } );
    }

    // Issue #432 (versioned custom workspace import and export): an import replaces or keeps both workspaces on a
    // collision and a full list refuses it unchanged. Issue #503 (TD-56): assert the exception directly.
    [ Fact( DisplayName = "Importing a workspace is transactional: a collision replaces or keeps both under a numbered name, and a full list refuses without changing" ) ]
    public void ImportsAtomically()
    {
        var desk = CustomWorkspaces.Validate( DeskWorkspace(), Known ).Workspace;
        var kept = CustomWorkspaces.Import( [], desk, WorkspaceCollision.Replace );
        var renamed = desk with
        {
            Id = "desk-2",
            Name = "PROOFING DESK",
            Arrangement = EditingArrangement.Reading
        };
        Assert.True( CustomWorkspaces.Collisions( kept, renamed ).SequenceEqual( kept ) && CustomWorkspaces.Collisions( kept, renamed with
        {
            Name = "Other"
        } ).Length == 0, "A name collision ignores case, and a new name with a new ID is none" );
        var replaced = CustomWorkspaces.Import( kept, renamed, WorkspaceCollision.Replace );
        Assert.True( replaced is [ { Id: "desk-2", Arrangement: EditingArrangement.Reading } ] && kept is [ { Id: "desk-1" } ], "Replace did not swap the collided workspace or changed the previous list" );
        var both = CustomWorkspaces.Import( kept, renamed, WorkspaceCollision.KeepBoth );
        Assert.True( both.Length == 2 && both[ 0 ] == kept[ 0 ] && both[ 1 ].Name == "PROOFING DESK (2)" && both[ 1 ].Id is not ( "desk-1" or "desk-2" ), "Keep both did not add a numbered copy with a new ID" );
        var full = GreatestList( desk );
        Assert.True( Assert.Throws<InvalidDataException>( () => CustomWorkspaces.Import( full, renamed, WorkspaceCollision.KeepBoth ) ).Message == ErrorText.Format( RibbonContractsErrors.TooManyCustomWorkspaces, CustomWorkspaces.MaximumCount ) && full.Length == CustomWorkspaces.MaximumCount,
            "A full list accepted another workspace" );
        Assert.True( CustomWorkspaces.Normalize( [ desk, null, desk, desk with
        {
            Id = "bad id"
        }, renamed with
        {
            Name = "Second"
        } ] ) is [ { Id: "desk-1" }, { Id: "desk-2", Name: "Second" } ],
            "A stored list kept an invalid or duplicate workspace" );
    }
}
