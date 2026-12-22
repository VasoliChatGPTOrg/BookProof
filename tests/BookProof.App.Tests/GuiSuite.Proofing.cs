using System.Xml.Linq;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Proofing.Localization;
using InputPointer = Avalonia.Input.Pointer;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected StudioWindow OpenFindingsNavigationStudio( ReviewAnalysis analysis, string revisionSource )
    {
        var studio = ShowValidationStudio( analysis );
        var revision = Sample( "revision.epub" );
        Pump( revision.ReplaceDocumentSourceAsync( "book.xhtml", revisionSource ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
        return studio;
    }

    // #649, #677 and the owner direction of 2026-12-15 under #644: a dialog that a module owns is a view shown in the
    // application's dialog window, so a check finds that window by the type of the view it shows.
    private protected static ( Window Dialog, Task Operation ) OpenViewDialog<T>( StudioWindow studio, string command ) where T : DialogView
    {
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => ViewWindows<T>( studio ).Any() || operation.IsCompleted );
        return ( ViewWindows<T>( studio ).Single(), operation );
    }

    /// <summary>The open dialog windows of a studio that show a view of the given type.</summary>
    private protected static IEnumerable<Window> ViewWindows<T>( StudioWindow studio ) where T : DialogView =>
        studio.OwnedWindows.OfType<DialogViewWindow>().Where( window => window.Content is T );

    /// <summary>The module's view that a dialog window shows.</summary>
    private protected static T ViewOf<T>( Window dialog ) where T : DialogView => ( T ) dialog.Content!;

    private protected static void InvokeTextDialogButton( Window dialog, string label, Task operation )
    {
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, label ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( operation );
    }

    /// <summary>A shown Studio window whose validation runs through <paramref name="analysis"/>.</summary>
    private protected StudioWindow ShowValidationStudio( ReviewAnalysis analysis )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "edit" ) );
        studio.Show();
        return studio;
    }

    /// <summary>
    /// Validation through the real inspection that, while blocked, signals <see cref="Entered"/> and waits for
    /// <see cref="Release"/>; a check that must hold a validation run open owns one gate.
    /// </summary>
    private protected sealed class ValidationGate : IDisposable
    {
        private const int ReleaseSeconds = 20;
        private int _blocked;

        internal ValidationGate() => Analysis = new( project =>
        {
            if ( Volatile.Read( ref _blocked ) != 1 )
            {
                return ReviewAnalysis.Inspect( project );
            }

            Entered.Set();
            return Release.Wait( TimeSpan.FromSeconds( ReleaseSeconds ) )
                ? ReviewAnalysis.Inspect( project )
                : throw new TimeoutException( "Validation was not released." );
        } );

        internal ManualResetEventSlim Entered { get; } = new();
        internal ManualResetEventSlim Release { get; } = new();
        internal ReviewAnalysis Analysis { get; }

        internal bool Blocked
        {
            set => Volatile.Write( ref _blocked, value ? 1 : 0 );
        }

        internal void WhilePaused( Task operation, Action change )
        {
            try
            {
                WaitForUi( () => Entered.IsSet || operation.IsCompleted );
                Assert.True( Entered.IsSet && !operation.IsCompleted, "Navigation did not pause during validation" );
                change();
            }
            finally
            {
                Release.Set();
                Pump( operation );
            }
        }

        /// <summary>
        /// Changes the validation profile, so the committed result turns stale, and starts a validation that this gate holds
        /// until <see cref="Release"/>. Issue #602 gave this blocked run one owner for the cancel checks of #470 and #602.
        /// </summary>
        internal Task StartOutdatedValidation( StudioWindow studio )
        {
            studio.Session.ChangeValidationProfile( studio.Session.Project.Profile with
            {
                Ruleset = EpubRuleset.Epub2
            } );
            Blocked = true;
            return studio.ExecuteAsync( "validation" );
        }

        public void Dispose()
        {
            Entered.Dispose();
            Release.Dispose();
        }
    }
}
