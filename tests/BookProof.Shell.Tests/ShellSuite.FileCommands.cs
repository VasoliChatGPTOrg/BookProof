using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

// #667 and #581. None of these rules needs the application's window, so their checks moved here from GuiSuite.FileCommands,
// GuiSuite.ShellAndSources and GuiSuite.RibbonMigration with the same assertions.
public sealed partial class ShellSuite
{
    // TD-01 (docs/design/LOOP-STATUS.md) gave the availability of file commands an owner outside the window: it answers from explicit
    // inputs and names the one that blocks a command. That a dictionary export blocks and releases the same commands (#646, fdbeb901)
    // is in DictionaryWriteExclusion.
    [ Fact( DisplayName = "File command rules block writes during another write, without inputs, with invalid drafts and for reports without validation" ) ]
    public async Task BlocksFileCommands()
    {
        FileCommandRules rules = new();
        ValidationCheck validation = new();
        EditingSession empty = new();
        Assert.Equal( ShellText.OpenABookOrSourcePDFBeforeSavingA, rules.Unavailable( FileCommandRules.Save, null, empty, validation ) );
        Assert.Equal( ControlsText.OpenARevisionEPUBFirst, rules.Unavailable( FileCommandRules.Export, null, empty, validation ) );
        Assert.Equal( ShellText.WaitForTheProjectSaveToFinish, rules.Unavailable( FileCommandRules.Export, FileWrite.Project, empty, validation ) );

        var session = await RevisionSession( ( "first.xhtml", "<p>First</p>" ), ( "second.xhtml", "<p>Second</p>" ) );
        Assert.Null( rules.Unavailable( FileCommandRules.Save, null, session, validation ) );
        Assert.Null( rules.BlockingIssue( null, session, validation ) );
        session.UpdateDraft( session.Open( BookSide.Revision, "second.xhtml" ), "<html" );
        Assert.Contains( "second.xhtml", rules.Unavailable( FileCommandRules.Export, null, session, validation ), StringComparison.Ordinal );
        Assert.Equal( rules.Unavailable( FileCommandRules.Save, null, session, validation ), rules.BlockingIssue( null, session, validation ) );
        Assert.Equal( ShellText.WaitForTheCurrentFileWriteToFinish, rules.ReportUnavailable( FileWrite.Report, validation ) );
        Assert.Equal( ShellText.OpenARevisionAndRunValidationBeforeExportingIts, rules.ReportUnavailable( null, validation ) );
    }

    // Loading a book and writing a file can both hold the inputs. The last one to finish returns them, and a control that was disabled
    // before stays disabled. The issue behind this check is older than the recorded history, which has it since 5c2a070c9.
    [ AvaloniaFact( DisplayName = "Input leases preserve originally disabled controls and overlapping load or write locks" ) ]
    public void LeasesInputs()
    {
        InputGate gate = new();
        TextBox enabled = new();
        TextBox disabled = new()
        {
            IsEnabled = false
        };
        var first = gate.Lock( enabled, disabled );
        var second = gate.Lock( enabled );
        Assert.True( gate.IsLocked && !enabled.IsEnabled && !disabled.IsEnabled );
        first.Dispose();
        Assert.True( !enabled.IsEnabled && !disabled.IsEnabled );
        second.Dispose();
        Assert.True( enabled.IsEnabled && !disabled.IsEnabled && !gate.IsLocked );
        second.Dispose();
    }

    // Issue #239 (eca48bd8e): the B menu lists project files and book files by the role they were opened in, latest first.
    [ Fact( DisplayName = "Recent projects and source roles survive reopening and repeated opens move the actual path to the front" ) ]
    public void RemembersRecentFiles()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            RecentWorkspaceFile project = new( RecentFileKind.Project, Path.Combine( folder.FullName, "project.bp" ) );
            RecentWorkspaceFile original = new( RecentFileKind.Original, Path.Combine( folder.FullName, "Original", "book.epub" ) );
            RecentWorkspaceFile revision = new( RecentFileKind.Revision, Path.Combine( folder.FullName, "Revision", "book.epub" ) );
            var settings = Path.Combine( folder.FullName, "recent-files.json" );
            RecentWorkspaceFiles files = new( settings );
            foreach ( var file in new[] { project, revision, original, revision } )
            {
                files.Remember( file.Kind, file.Path );
            }
            Assert.Equal( [ revision, original, project ], new RecentWorkspaceFiles( settings ).Read() );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #742 (BP19-002, BP19-003). Old histories have no pin flag. Equal names and distinct source roles must survive a restart.
    [ Fact( DisplayName = "Pinned books retain manual order across restarts and recent file eviction" ) ]
    public void PreservesPinnedHistory()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var settings = Path.Combine( folder.FullName, "recent-files.json" );
            var first = new RecentWorkspaceFile( RecentFileKind.Revision, Path.Combine( folder.FullName, "one", "book.epub" ) );
            var second = new RecentWorkspaceFile( RecentFileKind.Revision, Path.Combine( folder.FullName, "two", "book.epub" ) );
            var original = first with
            {
                Kind = RecentFileKind.Original
            };
            var path = JsonEncodedText.Encode( first.Path );
            File.WriteAllText( settings, $$"""[{"Kind":{{( int ) first.Kind}},"Path":"{{path}}"}]""" );
            var history = new RecentWorkspaceFiles( settings );
            Assert.Equal( first, Assert.Single( history.Read() ) );
            history.Remember( second.Kind, second.Path );
            history.Remember( original.Kind, original.Path );
            Assert.True( history.TogglePin( first ) );
            Assert.False( history.TogglePin( first ) );
            Assert.True( history.TogglePin( second ) );
            var pinnedFirst = first with
            {
                Pinned = true
            };
            var pinnedSecond = second with
            {
                Pinned = true
            };
            Assert.Equal( [ pinnedSecond, pinnedFirst, original ], history.Read() );
            Assert.False( history.Move( pinnedFirst, original ) );
            Assert.True( history.Move( pinnedFirst, pinnedSecond ) );
            history.Remember( second.Kind, second.Path );
            for ( var index = 0; index < 10; index ++ )
            {
                history.Remember( RecentFileKind.Pdf, Path.Combine( folder.FullName, $"scan-{index}.pdf" ) );
            }

            var reopened = new RecentWorkspaceFiles( settings );
            var entries = reopened.Read();
            Assert.Equal( [ pinnedFirst, pinnedSecond ], entries.Where( entry => entry.Pinned ) );
            Assert.DoesNotContain( original, entries );
            Assert.False( reopened.TogglePin( original ) );
            Assert.True( reopened.TogglePin( pinnedFirst ) );
            Assert.Equal( pinnedSecond, Assert.Single( reopened.Read(), entry => entry.Pinned ) );
            Assert.Equal( first, reopened.Read()[ 1 ] );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #742. A successful relocation can point at a known file. Merge that role only, keeping pins and other book sides.
    [ Fact( DisplayName = "Relocation merges a known target without discarding pins or unrelated source roles" ) ]
    public void RelocatesRecentFile()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var settings = Path.Combine( folder.FullName, "recent-files.json" );
            RecentWorkspaceFiles history = new( settings );
            RecentWorkspaceFile missing = new( RecentFileKind.Revision, Path.Combine( folder.FullName, "missing.epub" ) );
            var original = missing with
            {
                Kind = RecentFileKind.Original
            };
            var replacement = missing with
            {
                Path = Path.Combine( folder.FullName, "moved.epub" )
            };
            history.Remember( original.Kind, original.Path );
            history.Remember( replacement.Kind, replacement.Path );
            history.Remember( missing.Kind, missing.Path );
            Assert.True( history.TogglePin( missing ) );

            history.Remember( replacement.Kind, replacement.Path, missing );
            Assert.Equal( [ replacement with
            {
                Pinned = true
            }, original ], new RecentWorkspaceFiles( settings ).Read() );
        }
        finally
        {
            folder.Delete( true );
        }
    }
}
