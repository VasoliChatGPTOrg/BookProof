using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite
{
    // #621. Use generated metadata to exercise the saved layout contract under trimming.
    [ JsonSerializable( typeof( NamedWorkspaceLayout ) ) ]
    [ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
    private sealed partial class LayoutFixtureJson : JsonSerializerContext;

    private async Task NamedLayoutChecks()
    {
        // Issue #363: named workspace layouts keep unique names and survive damaged entries. Issue #498 (TD-51): stored layouts
        // drop only the entries that are null or unreadable.
        await Test( "Named layouts keep unique names, protect built-in names, survive damaged entries and change only through new lists",
            () =>
            {
                string[] reserved = [ "Editing", "Reading" ];
                var preset = new WorkspaceLayoutPreset
                {
                    InspectorHidden = true
                };
                var layouts = NamedLayouts.Save( [], " Proofing desk ", WorkspaceLayoutKind.Edit, preset );
                layouts = NamedLayouts.Save( layouts, "Wide compare", WorkspaceLayoutKind.Compare, new() );
                Check( layouts.Select( layout => layout.Name ).SequenceEqual( [ "Wide compare", "Proofing desk" ] ), "Saved layouts are not trimmed and listed newest first" );
                Check( NamedLayouts.Check( layouts, reserved, " " ) == LayoutNameProblem.Empty && NamedLayouts.Check( layouts, reserved, new string( 'x', NamedLayouts.MaximumNameLength + 1 ) ) == LayoutNameProblem.TooLong
                    && NamedLayouts.Check( layouts, reserved, "editing" ) == LayoutNameProblem.Reserved && NamedLayouts.Check( layouts, reserved, "PROOFING DESK" ) == LayoutNameProblem.Taken
                    && NamedLayouts.Check( layouts, reserved, "proofing desk", "Proofing desk" ) == LayoutNameProblem.None && NamedLayouts.Check( layouts, reserved, "New" ) == LayoutNameProblem.None,
                    "A layout name was checked wrongly" );

                var replaced = NamedLayouts.Save( layouts, "proofing DESK", WorkspaceLayoutKind.Compare, new() );
                Check( replaced is [ { Name: "proofing DESK", Kind: WorkspaceLayoutKind.Compare }, _ ] && layouts is [ _,
                { Kind: WorkspaceLayoutKind.Edit } ],
                    "Saving an existing name did not replace exactly that layout in a new list" );
                var copied = NamedLayouts.Duplicate( NamedLayouts.Duplicate( layouts, reserved, "Proofing desk" ), reserved, "Proofing desk" );
                Check( copied.Select( layout => layout.Name ).SequenceEqual( [ "Wide compare", "Proofing desk", "Proofing desk (3)", "Proofing desk (2)" ] ) && copied[ 2 ].Preset.InspectorHidden,
                    "Duplicates did not get the first free numbered name: " + string.Join( ", ", copied.Select( layout => layout.Name ) ) );
                var renamed = NamedLayouts.Rename( copied, "proofing desk (2)", " Evening " );
                Check( NamedLayouts.Find( renamed, "evening" ) is { Kind: WorkspaceLayoutKind.Edit } && NamedLayouts.Delete( renamed, "EVENING" ).Length == 3 && NamedLayouts.Find( renamed, "missing" ) is null,
                    "Rename, find or delete ignored the name rules" );

                NamedWorkspaceLayout[] stored =
                [
                    new()
                    {
                        Name = "  ", Kind = WorkspaceLayoutKind.Edit
                    },
                    new()
                    {
                        Name = "Reading", Kind = WorkspaceLayoutKind.Edit
                    },
                    new()
                    {
                        Name = "Kept", Kind = WorkspaceLayoutKind.Edit, Preset = new()
                        {
                            Version = 0, InspectorHidden = true
                        }
                    },
                    new()
                    {
                        Name = "kept", Kind = WorkspaceLayoutKind.Compare
                    },
                    new()
                    {
                        Name = "Unknown kind", Kind = ( WorkspaceLayoutKind ) 42
                    },
                    new()
                    {
                        Name = "Odd sizes", Kind = WorkspaceLayoutKind.Compare, Preset = new()
                        {
                            Tools = new()
                            {
                                NavigatorWidth = double.NaN, BottomHeight = 9999
                            }
                        }
                    }
                ];
                // The store reads entry by entry: a null or unreadable entry is dropped and the others are kept.
                var entries = JsonSerializer.Deserialize( """[ null, { "Name": null }, { "Name": "Kept", "Kind": 0, "Extra": 1 }, { "Name": "Other" } ]""",
                    SavedEntries.ForEntries<NamedWorkspaceLayout>( LayoutFixtureJson.Default.Options ).GetTypeInfo<NamedWorkspaceLayout[]>() );
                Check( entries is [ { Name: "Kept" }, { Name: "Other" } ], "The stored layouts did not keep exactly the readable entries" );
                var read = NamedLayouts.Normalize( stored, reserved );
                Check( read.Select( layout => layout.Name ).SequenceEqual( [ "Kept", "Odd sizes" ] ), "Damaged, reserved, duplicate or unknown entries were kept: " + string.Join( ", ", read.Select( layout => layout.Name ) ) );
                Check( read[ 0 ].Preset is { InspectorHidden: false, Version: WorkspaceLayoutPreset.CurrentVersion }, "A layout of an older version was not reset to the defaults of its kind" );
                Check( read[ 1 ].Preset.Tools is { NavigatorWidth: WorkspaceToolLayout.DefaultNavigatorWidth, BottomHeight: < 9999 }, "Unusable sizes were kept" );
                Check( NamedLayouts.Normalize( null, reserved ).IsEmpty && NamedLayouts.Normalize( Enumerable.Repeat( new NamedWorkspaceLayout
                {
                    Name = "Same",
                    Kind = WorkspaceLayoutKind.Edit
                }, 3 ), reserved ).Length == 1 );
                return Task.CompletedTask;
            } );
    }
}
