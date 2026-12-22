using System.Diagnostics.CodeAnalysis;

namespace Vipl.BookProof.App.Tests;

// Issue #616 (TD-74, capture-order-dependent dialog layout corruption): #467 moved the dictionary dialog's private
// column-first Place( grid, control, column, row ) into StudioDialog. There it hid the shared row-first
// StudioControls.Place( grid, control, row, column ) in every dialog, so the transform, normalization and OCR review
// grids, the rule editor, the preparation review, the replacement preview, source cleanup and the command palette
// rows put their parts into the wrong cells and drew them over each other.
internal sealed partial class GuiSuite
{
    private void DialogGridPlacementChecks()
    {
        // The invariant behind the defect: no dialog declares a Place of its own, so every dialog places by row, then column.
        Test( "Dialogs place grid children with the shared row-then-column helper and declare no Place of their own",
            () =>
        {
            var shadowing = DialogsDeclaringPlace();
            Check( shadowing.Length == 0, "A dialog hides the shared Place helper: " + string.Join( ", ", shadowing ) );
        } );

        // The review grid of the transform dialog stacks its rows and sets the two compare panes side by side, and a palette
        // row keeps its glyph, text and shortcut in three columns.
        Test( "The transform review stacks its rows and compares side by side, and a palette row keeps its three columns",
            () =>
        {
            var ( studio, dialog, command ) = PreviewDashRule();
            dialog.UpdateLayout();
            var dryRun = Origin( Find<Button>( dialog, "TransformDryRun" ), dialog );
            var accept = Origin( Find<Button>( dialog, "TransformAccept" ), dialog );
            var changes = Origin( Find<ListBox>( dialog, "TransformChanges" ), dialog );
            var before = Origin( Find<Control>( dialog, "TransformCompareBefore" ), dialog );
            var after = Origin( Find<Control>( dialog, "TransformCompareAfter" ), dialog );
            Check( dryRun.Y < accept.Y && accept.Y < changes.Y && changes.Y < before.Y,
                $"The review rows overlap: dry run {dryRun}, decisions {accept}, changes {changes}, compare {before}" );
            Check( Math.Abs( before.Y - after.Y ) < .5 && after.X > before.X + Find<Control>( dialog, "TransformCompareBefore" ).Bounds.Width / 2,
                $"The compare panes are not side by side: before {before}, after {after}" );
            InvokeTextDialogButton( dialog, ControlsText.Cancel, command );

            var ( palette, row ) = ShowPaletteRow( studio, new CommandMatch( "save", "Save", "File", "Ctrl+S", null ) );
            var columns = row.Children.Select( Grid.GetColumn ).ToArray();
            Check( columns.SequenceEqual( [ 0, 1, 2 ] ) && row.Children.All( child => Grid.GetRow( child ) == 0 ),
                "A palette row did not keep its glyph, text and shortcut in three columns: " + string.Join( ",", columns ) );
            palette.Close();
        } );
    }

    /// <summary>
    /// The names of the host and module dialog types that declare a method named Place. The check finds every
    /// dialog by reflection, so a dialog added later is covered without being listed.
    /// </summary>
    [ UnconditionalSuppressMessage( "Trimming", "IL2026:RequiresUnreferencedCode", Justification = DialogDiscovery ) ]
    [ UnconditionalSuppressMessage( "Trimming", "IL2070:DynamicallyAccessedMembers", Justification = DialogDiscovery ) ]
    private static string[] DialogsDeclaringPlace() => [ .. FullStudioModules.Modules
        // #649 extends the #616 guard to every installed dialog module, including shared UI and host adapters.
        .Select( module => module.GetType().Assembly )
        .Append( typeof( StudioDialog ).Assembly )
        .Append( typeof( DialogView ).Assembly )
        .Distinct()
        .SelectMany( assembly => assembly.GetTypes() )
        .Where( type => typeof( StudioDialog ).IsAssignableFrom( type ) || typeof( DialogView ).IsAssignableFrom( type ) )
        .Where( type => type.GetMethods( BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance )
            .Any( method => method.Name == "Place" ) )
        .Select( type => type.Name ) ];

    private const string DialogDiscovery = "TD-75 (#621): the check enumerates every dialog type and its declared methods by reflection on purpose " +
                                           "(#616); the test executable is never trimmed.";

    private static Point Origin( Control control, Visual relativeTo ) => control.TranslatePoint( default, relativeTo )!.Value;

    /// <summary>Shows a command palette over <paramref name="studio"/> that lists only <paramref name="match"/>, with its row.</summary>
    private ( DialogViewWindow Palette, Grid Row ) ShowPaletteRow( StudioWindow studio, CommandMatch match )
    {
        var palette = Track( new DialogViewWindow( new SearchPalette( _ => [ match ] ) ) );
        palette.Show( studio );
        Dispatcher.UIThread.RunJobs();
        return ( palette, palette.GetVisualDescendants().OfType<Grid>().First( grid => grid.Classes.Contains( "studio-command-palette-row" ) ) );
    }
}
