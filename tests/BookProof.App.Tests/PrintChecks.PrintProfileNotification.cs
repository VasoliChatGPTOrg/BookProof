

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // TD-78 (#625: "establish a single notification owner, preserve undo/stale guards, avoid duplicate preview refresh, and
    // test changed/no-op/refused/reset/undo paths and real UI preview matching the committed profile"; parent #611, related
    // #443/#446/#590/#591): a profile the inspector shows through PrintSettings.Change once never reached the project or the
    // preview, because Change raised no Edited event and only StudioWindow.ChangePrintProfile kept the profile beside it.
    // The inspector now reports every committed change itself, once; a change that changes nothing and a refused profile
    // report nothing, and the preview lays out the print of the profile the project keeps after each step.
    [ AvaloniaFact( DisplayName = "The print inspector reports each committed profile change once, so the project and the print preview follow changes, resets, undo and redo but not no-op or refused changes" ) ]
    public void PrintProfileChangeNotification()
    {
        var studio = OpenPrintBook( 10 );
        Execute( studio, "workspace-print" );
        studio.UpdateLayout();
        var panel = studio.PrintSettings;
        var preview = studio.PrintPreview;
        Settled( PaperWidth( "A5" ), "The print preview did not show the default A5 print" );
        var edits = 0;
        var touches = 0;
        panel.Edited += _ => edits ++;
        studio.Session.Changed += ( _, _ ) => touches ++;

        // The inspector's Change is a committed change: the project keeps it, once, and the preview lays it out again.
        var a6 = PrintProfiles.Edit( panel.Profile, "paper", PrintSettingValue.Of( "A6" ) );
        panel.Change( a6, "A6" );
        Reported( a6, "A changed profile shown by the inspector" );
        Settled( PaperWidth( "A6" ), "The print preview did not lay out the A6 profile the inspector committed" );

        // The window's change takes the same single path: one report, one project change.
        var a4 = PrintProfiles.Edit( panel.Profile, "paper", PrintSettingValue.Of( "A4" ) );
        studio.ChangePrintProfile( a4, "A4" );
        Reported( a4, "A changed profile taken by the window" );
        Settled( PaperWidth( "A4" ), "The print preview did not lay out the A4 profile the window committed" );

        // A change to the profile already shown is no step and reports nothing; the shown print stays current.
        var last = panel.LastChange;
        var shown = preview.Artifacts;
        panel.Change( PrintProfileFile.Parse( PrintProfileFile.Serialize( panel.Profile ) ), "Nothing" );
        Assert.True( edits == 0 && touches == 0 && panel.LastChange == last && !preview.Stale && preview.Artifacts == shown && PrintProfileFile.Parse( studio.State.PrintProfile! ) == a4,
            $"A change that changes nothing was reported: {edits} edits, {touches} project changes" );

        // A refused profile file changes neither the inspector nor the project.
        ImportPrintProfileFile( studio, "refused.bpprint", "{ \"format\": \"something-else\" }" );
        Assert.True( edits == 0 && touches == 0 && panel.Profile == a4 && panel.LastChange == last && !preview.Stale && PrintProfileFile.Parse( studio.State.PrintProfile! ) == a4,
            $"A refused profile was reported: {edits} edits, {touches} project changes" );

        // A field reset, undo and redo are committed changes too.
        panel.Reveal( PrintSettingCategory.PageSetup, "paper", false );
        panel.ResetOf( "paper" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Reported( PrintProfiles.Reset( a4, "paper" ), "A field reset" );
        Settled( PaperWidth( "A5" ), "The print preview did not lay out the reset profile" );
        Assert.True( panel.UndoChange(), "Undo found no step to return" );
        Reported( a4, "Undo" );
        Settled( PaperWidth( "A4" ), "The print preview did not lay out the profile undo returned" );
        Assert.True( panel.UndoChange(), "Undo found no second step to return" );
        Reported( a6, "A second undo" );
        Settled( PaperWidth( "A6" ), "The print preview did not lay out the profile the second undo returned" );
        Assert.True( panel.RedoChange(), "Redo found no step to repeat" );
        Reported( a4, "Redo" );
        Settled( PaperWidth( "A4" ), "The print preview did not lay out the profile redo repeated" );
        studio.CloseTestSession();
        return;

        // The profile is shown, kept by the project as it is and reported exactly once, and the preview lays it out again.
        void Reported( PrintProfile expected, string path )
        {
            Assert.True( panel.Profile == expected && studio.State.PrintProfile is { } kept && PrintProfileFile.Parse( kept ) == expected && edits == 1 && touches == 1 && preview.Stale,
                $"{path} was not reported once to the project and the preview: {edits} edits, {touches} project changes, stale {preview.Stale}" );
            edits = 0;
            touches = 0;
        }

        void Settled( long width, string message )
        {
            Pump( studio.WhenIdleAsync() );
            Assert.True( !preview.Stale && preview.Artifacts?.PageWidthMicrometers == width, $"{message}: {preview.Artifacts?.PageWidthMicrometers} µm wide, {preview.Message}" );
        }

        static long PaperWidth( string paper ) => PaperCatalog.Resolve( paper )!.WidthMicrometers;
    }
}
