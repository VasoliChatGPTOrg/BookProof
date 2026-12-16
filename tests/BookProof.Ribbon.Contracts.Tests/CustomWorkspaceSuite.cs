using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.TestFixtures;
using ErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.Tests;

internal sealed partial class CustomWorkspaceSuite : BookFixtureSuite
{
    // #647, #621. The legacy layout fixture needs the same default serializer options in the standalone suite.
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    private sealed partial class FixtureJson : JsonSerializerContext;

    internal async Task<int> Run()
    {
        await CustomWorkspaceChecks();
        return Complete();
    }

    /// <summary>A workspace with its own tab holding Paste, a style command and a command this application does not know.</summary>
    private static bool Known( string command ) => command is "paste" or "new-style";

    /// <summary>Runs ribbon edits on the validated desk workspace and checks that none of them changed the definition they started from.</summary>
    private Task RibbonEditTest( string name, Action<CustomWorkspace> edits ) => Test( name,
        () =>
    {
        var start = CustomWorkspaces.Validate( DeskWorkspace(), Known ).Workspace;
        var json = CustomWorkspaceFile.Serialize( start );
        edits( start );
        Check( CustomWorkspaceFile.Serialize( start ) == json, "An edit changed the definition it started from" );
        return Task.CompletedTask;
    } );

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

    private async Task CustomWorkspaceChecks()
    {
        // Issue #432 (versioned custom workspace import and export): a custom group over a hidden source tab round-trips
        // exactly, unknown commands stay unresolved and a saved layout migrates.
        await Test( "Workspace files round-trip a custom group over a hidden source tab exactly, keep unknown commands as unresolved and migrate a saved layout",
            async () =>
            {
                var folder = Directory.CreateTempSubdirectory( "bookproof-workspace" ).FullName;
                var path = Path.Combine( folder, "desk.bpworkspace" );
                await CustomWorkspaceFile.WriteAsync( DeskWorkspace(), path, [] );
                var json = await File.ReadAllTextAsync( path );
                var read = CustomWorkspaceFile.Parse( json, Known );
                var workspace = read.Workspace;
                Check( !read.Migrated && read.Unresolved.SequenceEqual( [ "future-command" ] ), "The unknown command was not reported: " + string.Join( ", ", read.Unresolved ) );
                Check( workspace is { Id: "desk-1", Name: "Proofing desk", Base: WorkspaceKind.Edit, InitialTab: "my-tools", Arrangement: EditingArrangement.Proofreading, Layout: WorkspaceLayoutKind.Edit }
                       && workspace.Tabs.SequenceEqual( [ StudioRibbonTab.View ] ) && workspace.Optional.SequenceEqual( [ StudioRibbonTab.Epub ] )
                       && workspace.Preset is { NavigatorPinned: true, InspectorHidden: true, Tools: { NavigatorWidth: 300, BottomVisible: false } },
                    "The definition's tabs, initial surface, pins or sizes changed" );
                // Home, where Paste first lived, is not shown; the placement survives by its command ID alone.
                Check( !workspace.Tabs.Contains( StudioRibbonTab.Home ) && CustomWorkspaces.PlacedCommands( workspace ).SequenceEqual( [ "paste", "future-command", "new-style", "paste" ] )
                                                                        && workspace.Ribbons[ 0 ].Groups[ 0 ].Commands[ 0 ] == new CustomCommandPlacement( "paste", RibbonCommandSize.Large )
                                                                        && workspace.Ribbons[ 0 ].Groups[ 1 ].Commands[ 1 ].Size == RibbonCommandSize.Icon,
                    "The custom group's commands, order or sizes changed" );
                Check( CustomWorkspaceFile.Serialize( workspace ) == json, "A second export of the imported workspace differs from the first" );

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
                Check( migrated is { Migrated: true, Unresolved.Length: 0, Workspace: { Name: "Wide compare", Base: WorkspaceKind.Compare, Layout: WorkspaceLayoutKind.Compare, Preset.InspectorPinned: true } }
                       && migrated.Workspace.Tabs.SequenceEqual( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ).Tabs ) && migrated.Workspace.InitialTab == nameof( StudioRibbonTab.Compare ),
                    "A saved layout was not migrated into a workspace over its built-in one" );
            } );

        // Issue #432 (versioned custom workspace import and export): a malformed, oversized, foreign, newer or
        // contradictory workspace file is refused as a whole and names the reason. Issue #503 (TD-56): the reasons come
        // from the suite's shared Refusal, which an identical local copy used to hide.
        await Test( "Workspace files refuse malformed, oversized, foreign, newer and contradictory definitions as a whole and name the reason",
            () =>
            {
                var json = CustomWorkspaceFile.Serialize( DeskWorkspace() );
                var desk = DeskWorkspace();
                var ribbon = desk.Ribbons[ 0 ];
                Check( Read( "{ not json" ) == ErrorText.TheWorkspaceFileCannotBeRead && Read( "[]" ) == ErrorText.TheWorkspaceFileCannotBeRead
                    && Read( json.Replace( CustomWorkspaceFile.FormatName, "another-format", StringComparison.Ordinal ) ) == ErrorText.TheWorkspaceFileCannotBeRead
                    && Read( json.Replace( "\"View\"", "\"NoSuchTab\"", StringComparison.Ordinal ) ) == ErrorText.TheWorkspaceFileCannotBeRead,
                    "A malformed or foreign file was not refused" );
                Check( Read( json.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ) ) == ErrorText.Format( ErrorText.UnsupportedWorkspaceVersion, 2 ), "A newer version was read" );
                Check( Read( json + new string( ' ', CustomWorkspaceFile.MaximumCharacters ) ) == ErrorText.Format( ErrorText.TheWorkspaceFileIsTooLarge, CustomWorkspaceFile.MaximumCharacters ), "An oversized file was parsed" );
                Check( Checked( desk with
                {
                    InitialTab = nameof( StudioRibbonTab.Epub )
                } ) == ErrorText.Format( ErrorText.WorkspaceInitialTabNotOffered, "Epub" ), "A workspace may open with a tab it only offers on request" );
                Check( Checked( desk with
                {
                    Ribbons = [ ribbon, ribbon with
                           {
                               Groups = []
                           } ]
                } ) == ErrorText.Format( ErrorText.WorkspaceDuplicateEntry, "my-tools" )
                       && Checked( desk with
                       {
                           Ribbons = [ ribbon with
                           {
                               Id = "home"
                           } ],
                           InitialTab = "home"
                       } ) == ErrorText.Format( ErrorText.WorkspaceDuplicateEntry, "Home" )
                       && Checked( desk with
                       {
                           Optional = [ StudioRibbonTab.View ]
                       } ) == ErrorText.Format( ErrorText.WorkspaceDuplicateEntry, "View" )
                       && Checked( desk with
                       {
                           Ribbons = [ ribbon with
                           {
                               Groups = [ ribbon.Groups[ 0 ] with
                               {
                                   Commands = [ new( "paste", RibbonCommandSize.Large ), new( "paste", RibbonCommandSize.Icon ) ]
                               } ]
                           } ]
                       } ) == ErrorText.Format( ErrorText.WorkspaceDuplicateEntry, "paste" ),
                    "A duplicate ribbon, tab or placement inside one group was accepted" );
                Check( Checked( desk with
                {
                    Layout = WorkspaceLayoutKind.Compare
                } ) == ErrorText.WorkspaceLayoutDoesNotFit
                       && Checked( desk with
                       {
                           Name = " "
                       } ) == ErrorText.Format( ErrorText.WorkspaceNameIsInvalid, CustomWorkspaces.MaximumNameLength )
                       && Checked( desk with
                       {
                           Tabs = [],
                           Ribbons = [],
                           InitialTab = ""
                       } ) == ErrorText.WorkspaceHasNoTabs,
                    "A contradictory definition was accepted" );
                return Task.CompletedTask;
                string Read( string text ) => Refusal( () => CustomWorkspaceFile.Parse( text, Known ) );
                string Checked( CustomWorkspace workspace ) => Refusal( () => CustomWorkspaces.Validate( workspace, Known ) );
            } );

        await RibbonEditTest( "Ribbon edits add, place, resize, rename, move and remove entries of a workspace's own tabs without changing the definition they start from",
            start =>
            {
                var ( added, tab ) = CustomRibbonEditing.AddTab( start, "Second" )!.Value;
                var ( grouped, group ) = CustomRibbonEditing.AddGroup( added, tab, "Review" )!.Value;
                var ( placed, command ) = CustomRibbonEditing.AddCommand( grouped, group, "new-style", RibbonCommandSize.Small )!.Value;
                var ( after, second ) = CustomRibbonEditing.AddCommand( placed, command, "paste", RibbonCommandSize.Icon )!.Value;
                Check( tab == new RibbonEntry( 1 ) && group == new RibbonEntry( 1, 0 ) && command == new RibbonEntry( 1, 0, 0 ) && second == new RibbonEntry( 1, 0, 1 )
                       && after.Ribbons[ 1 ] is { Id: "tab-1", Name: "Second" } && after.Ribbons[ 1 ].Groups[ 0 ] is { Id: "group-1", Name: "Review" }
                       && after.Ribbons[ 1 ].Groups[ 0 ].Commands.Select( placement => placement.Command ).SequenceEqual( [ "new-style", "paste" ] ),
                    "Adding did not build the tab, its group and its placements in order" );
                // Paste is intentionally placed in two groups; the same group refuses it twice.
                Check( CustomRibbonEditing.AddCommand( after, second, "paste", RibbonCommandSize.Large ) is null && CustomRibbonEditing.AddCommand( after, tab, "paste", RibbonCommandSize.Large ) is null
                    && CustomWorkspaces.PlacedCommands( after ).Count( id => id == "paste" ) == 3,
                    "A duplicate inside one group, or a command without a group, was placed" );

                var resized = CustomRibbonEditing.Resize( after, second, RibbonCommandSize.Large )!;
                var renamed = CustomRibbonEditing.Rename( resized, group, "Checks" )!;
                Check( resized.Ribbons[ 1 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Large && renamed.Ribbons[ 1 ].Groups[ 0 ].Name == "Checks"
                    && CustomRibbonEditing.Rename( renamed, second, "x" ) is null && CustomRibbonEditing.Resize( renamed, group, RibbonCommandSize.Icon ) is null,
                    "Resize or rename reached the wrong kind of entry" );

                var ( moved, at ) = CustomRibbonEditing.Move( renamed, second, - 1 )!.Value;
                var ( tabsMoved, tabAt ) = CustomRibbonEditing.Move( moved, new( 1 ), - 1 )!.Value;
                Check( at == new RibbonEntry( 1, 0, 0 ) && moved.Ribbons[ 1 ].Groups[ 0 ].Commands[ 0 ].Command == "paste" && CustomRibbonEditing.Move( moved, at, - 1 ) is null
                       && tabAt == new RibbonEntry( 0 ) && tabsMoved.Ribbons.Select( ribbon => ribbon.Id ).SequenceEqual( [ "tab-1", "my-tools" ] ),
                    "Moving did not reorder among siblings or moved past the edge" );

                // Removing the tab the workspace opens with, and hiding a built-in tab, keep the definition valid.
                var ( removed, next ) = CustomRibbonEditing.Remove( tabsMoved, new( 1 ) )!.Value;
                Check( next == new RibbonEntry( 0 ) && removed.Ribbons is [ { Id: "tab-1" } ] && removed.InitialTab == nameof( StudioRibbonTab.View ), "Removing the opening tab left a workspace that opens with nothing" );
                var hidden = CustomRibbonEditing.ShowBuiltIn( removed, StudioRibbonTab.View, false );
                var shown = CustomRibbonEditing.ShowBuiltIn( hidden, StudioRibbonTab.Epub, true );
                Check( hidden.Tabs.IsEmpty && hidden.InitialTab == "tab-1" && shown.Tabs.SequenceEqual( [ StudioRibbonTab.Epub ] ) && shown.Optional.IsEmpty
                       && CustomWorkspaces.Validate( shown, Known ).Unresolved.IsEmpty,
                    "Hiding and showing built-in tabs did not keep a valid definition" );
            } );

        await RibbonEditTest( "Dragging a ribbon entry carries a placement to another group, a group to another tab and a tab to another place, and refuses a drop that would repeat a command",
            start =>
            {
                // Within a group the dragged placement takes the place it is dropped on; on the group it goes to the end.
                var ( swapped, at ) = Dropped( start, new( 0, 0, 0 ), new( 0, 0, 1 ) );
                var ( ended, last ) = Dropped( start, new( 0, 1, 0 ), new( 0, 1 ) );
                Check( at == new RibbonEntry( 0, 0, 1 ) && Placed( swapped, 0, 0 ).SequenceEqual( [ "future-command", "paste" ] ) && swapped.Ribbons[ 0 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Large
                       && last == new RibbonEntry( 0, 1, 1 ) && Placed( ended, 0, 1 ).SequenceEqual( [ "paste", "new-style" ] ),
                    "A placement dropped inside its group did not take that place with its size" );

                // Another group takes it at the dropped place, unless that group already shows the command.
                var ( carried, into ) = Dropped( start, new( 0, 0, 1 ), new( 0, 1, 0 ) );
                Check( into == new RibbonEntry( 0, 1, 0 ) && Placed( carried, 0, 0 ).SequenceEqual( [ "paste" ] ) && Placed( carried, 0, 1 ).SequenceEqual( [ "future-command", "new-style", "paste" ] )
                       && DropsRefused( start,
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
                Check( groupAt == new RibbonEntry( 0, 0 ) && regrouped.Ribbons[ 0 ].Groups.Select( group => group.Id ).SequenceEqual( [ "styles", "clipboard" ] )
                                                          && crossedAt == new RibbonEntry( 1, 0 ) && crossed.Ribbons[ 0 ].Groups is [ { Id: "styles" } ] && crossed.Ribbons[ 1 ].Groups is [ { Id: "clipboard", Commands.Length: 2 } ]
                                                          && tabAt == new RibbonEntry( 0 ) && retabbed.Ribbons.Select( ribbon => ribbon.Id ).SequenceEqual( [ "tab-1", "my-tools" ] )
                                                          && DropsRefused( second,
                                                              ( new( 0, 1 ), new( 0, 1, 0 ) ),
                                                              ( new( 0 ), new( 0, 1 ) ),
                                                              ( new( 0 ), new( 7 ) ) ),
                    "A group or a tab was not carried to the dropped place, or a drop on itself changed something" );
                Check( CustomWorkspaces.Validate( retabbed, Known ).Workspace.Ribbons.Length == 2, "Dragging left an invalid definition" );
                return;

                static ( CustomWorkspace Workspace, RibbonEntry Selected ) Dropped( CustomWorkspace workspace, RibbonEntry from, RibbonEntry onto ) => CustomRibbonEditing.Drop( workspace, from, onto )!.Value;

                static bool DropsRefused( CustomWorkspace workspace, params ( RibbonEntry From, RibbonEntry Onto )[] drops ) => drops.All( drop => CustomRibbonEditing.Drop( workspace, drop.From, drop.Onto ) is null );

                string[] Placed( CustomWorkspace workspace, int tabIndex, int group ) => [ .. workspace.Ribbons[ tabIndex ].Groups[ group ].Commands.Select( placement => placement.Command ) ];
            } );

        // Issue #432 (versioned custom workspace import and export): an import replaces or keeps both workspaces on a
        // collision and a full list refuses it unchanged. Issue #503 (TD-56): the refusal comes from the suite's shared
        // Refusal, which an identical local copy used to hide.
        await Test( "Importing a workspace is transactional: a collision replaces or keeps both under a numbered name, and a full list refuses without changing",
            () =>
            {
                var desk = CustomWorkspaces.Validate( DeskWorkspace(), Known ).Workspace;
                var kept = CustomWorkspaces.Import( [], desk, WorkspaceCollision.Replace );
                var renamed = desk with
                {
                    Id = "desk-2",
                    Name = "PROOFING DESK",
                    Arrangement = EditingArrangement.Reading
                };
                Check( CustomWorkspaces.Collisions( kept, renamed ).SequenceEqual( kept ) && CustomWorkspaces.Collisions( kept, renamed with
                {
                    Name = "Other"
                } ).Length == 0, "A name collision ignores case, and a new name with a new ID is none" );
                var replaced = CustomWorkspaces.Import( kept, renamed, WorkspaceCollision.Replace );
                Check( replaced is [ { Id: "desk-2", Arrangement: EditingArrangement.Reading } ] && kept is [ { Id: "desk-1" } ], "Replace did not swap the collided workspace or changed the previous list" );
                var both = CustomWorkspaces.Import( kept, renamed, WorkspaceCollision.KeepBoth );
                Check( both.Length == 2 && both[ 0 ] == kept[ 0 ] && both[ 1 ].Name == "PROOFING DESK (2)" && both[ 1 ].Id is not ( "desk-1" or "desk-2" ), "Keep both did not add a numbered copy with a new ID" );

                ImmutableArray<CustomWorkspace> full = [ .. Enumerable.Range( 0, CustomWorkspaces.MaximumCount ).Select( index => desk with
                {
                    Id = "w" + index,
                    Name = "Workspace " + index
                } ) ];
                Check( Refusal( () => CustomWorkspaces.Import( full, renamed, WorkspaceCollision.KeepBoth ) ) == ErrorText.Format( ErrorText.TooManyCustomWorkspaces, CustomWorkspaces.MaximumCount )
                       && full.Length == CustomWorkspaces.MaximumCount,
                    "A full list accepted another workspace" );
                Check( CustomWorkspaces.Normalize( [ desk, null, desk, desk with
                    {
                        Id = "bad id"
                    }, renamed with
                    {
                        Name = "Second"
                    } ] ) is [ { Id: "desk-1" }, { Id: "desk-2", Name: "Second" } ],
                    "A stored list kept an invalid or duplicate workspace" );
                return Task.CompletedTask;
            } );
    }
}
