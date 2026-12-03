using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Vipl.BookProof.App.Shell.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void PrintRibbons() => Test( "The Print workspace shows the five print ribbons with every print command placed, fitted from 480 to 1440 DIP, and each command names its tracked issue",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        StudioRibbonTab[] print = [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput ];
        StudioRibbonTab[] Shown() => [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).Select( tab => tab.Tag ).OfType<StudioRibbonTab>() ];
        Check( !Shown().Intersect( print ).Any(), "The Edit workspace shows a print ribbon" );

        Execute( studio, "workspace-print" );
        studio.UpdateLayout();
        Check( studio.State.ActiveWorkspace == WorkspaceKind.Print && Shown().SequenceEqual( [ .. print, StudioRibbonTab.View ] )
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.PageLayout ),
            "Print does not open on Page Layout with its five ribbons and View: " + string.Join( ", ", Shown() ) );

        // Every catalog command is placed, every placed print command is in the catalog, and nothing is cut off at any width.
        var catalog = PrintRibbonCommands.Create();
        var placed = new HashSet<string>( StringComparer.Ordinal );
        var faults = new List<string>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            foreach ( var ( tab, group ) in RibbonGroupsAt( studio, width ).Where( entry => print.Contains( entry.Tab ) ) )
            {
                var where = $"{tab}/{AutomationProperties.GetName( group )} at {width}";
                var strip = ( RibbonStrip ) group.Parent!;
                if ( group.IsVisible && group.Bounds.Right > strip.Bounds.Width + 0.5 )
                {
                    faults.Add( where + " runs past the ribbon" );
                }

                var buttons = group.GetLogicalDescendants().OfType<Button>().Where( button => button.Tag is string id && id.StartsWith( "print-", StringComparison.Ordinal ) ).ToArray();
                placed.UnionWith( buttons.Select( button => ( string ) button.Tag! ) );
                faults.AddRange( buttons.Where( button => string.IsNullOrWhiteSpace( AutomationProperties.GetName( button ) ) || ToolTip.GetTip( button ) is null )
                    .Select( button => where + ": " + button.Tag + " has no accessible name or tooltip" ) );
                faults.AddRange( SharedGlyphs( buttons.Where( button => button.Classes.Contains( "studio-icon-command" ) ) ).Select( same => where + ": one glyph for " + same ) );
            }
        }

        Check( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Check( placed.SetEquals( catalog.Select( command => command.Id ) ),
            "Placed and catalogued print commands differ: " + string.Join( ", ", catalog.Select( command => command.Id ).Except( placed ).Concat( placed.Except( catalog.Select( command => command.Id ) ) ) ) );
        Check( catalog.Select( command => command.Title ).Distinct().Count() == catalog.Length && catalog.All( command => command.Issue > 0 ), "Two print commands share a title, or one has no issue" );

        // No engine is behind the ribbons yet: a command only names its issue and changes nothing.
        ResizeStudio( studio, 1440 );
        foreach ( var id in new[]
        {
            "print-paper", "print-hyphenation", "print-text-rules", "print-contents", "print-export-pdf"
        } )
        {
            var command = catalog.Single( entry => entry.Id == id );
            Check( studio.SearchCommandsFor( command.Title ).Any( match => match.Id == id ), id + " is not found by its title" );
            ExpectTrackedNotice( studio, id, command.Title, command.Issue );
        }

        Check( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "A print command changed the book or a draft" );

        // Leaving Print takes its ribbons out of the header again.
        Execute( studio, "workspace-edit" );
        Check( !Shown().Intersect( print ).Any() && Shown().Contains( StudioRibbonTab.Home ), "The print ribbons stayed in the Edit workspace" );
        studio.CloseTestSession();
    } );
}
