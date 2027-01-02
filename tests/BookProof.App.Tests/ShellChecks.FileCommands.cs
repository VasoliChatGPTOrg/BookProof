using System.Xml.Linq;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>The sample revision with a cover image that is not text.</summary>
    private static Book SampleWithCover()
    {
        var book = Sample( "revision.epub" );
        book.Resources[ "cover.png" ] = [ 0xff, 0x89, 0 ];
        return book;
    }

    private static bool CommandControlsNamed( StudioWindow studio, string id, string name ) => studio.Commands[ id ].All( c => AutomationProperties.GetName( c ) == name );

    /// <summary>The Design block of an element of one document.</summary>
    private static Grid DesignBlockAt( StudioWindow studio, string path, string elementId ) => studio.EditorHost.GetVisualDescendants()
        .OfType<Grid>()
        .Single( c => c.Tag is DocumentLocation { Path: var blockPath, ElementId: var id } && blockPath == path && id == elementId );

    // Shared by the held Save and held Export checks: while a write holds the session a later draft edit is accepted and the
    // workspace refuses to leave Edit. One owner for the three steps, required by the duplicate-code gate (CodeMetrics clones);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static void DraftEditKeepsEditMode( StudioWindow studio, SourceBuffer buffer, string from, string to )
    {
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( from, to ) );
        Execute( studio, "mode-compare" );
        Assert.Equal( WorkMode.Edit, studio.State.Mode );
    }

    // Introduced by 527928c7 "Implement SAVE-04 atomic save acknowledgement and retained late drafts": a save
    // writes its snapshot, never marks a later draft as saved and restores editor input. Issue #503 (TD-56): the
    // held save comes from StartHeldSave, so renaming the temp folder member to TempDirectory leaves no copied
    // block.
    [ AvaloniaFact( DisplayName = "Saving a snapshot cannot mark a later draft as saved and restores editor input" ) ]
    public void SavingSnapshotCannotMarkLaterDraft()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Saved snapshot" );
        var ( path, saving, release ) = StartHeldSave( studio, "save-snapshot.bookproof" );
        var repeatedPath = Path.Combine( TempDirectory, "repeated-save.bookproof" );
        var repeatedSave = studio.SaveProjectToAsync( repeatedPath );
        Assert.False( repeatedSave.IsCompleted );
        Assert.True( !studio.DocumentHost.IsEnabled && CommandControlsDisabled( studio, "save" ) );
        Assert.True( studio.SaveLabel.Text == "Saving…" && CommandControlsDisabled( studio, "export" ) );
        Assert.True( CommandControlsNamed( studio, "save", "Saving… project" ) );
        DraftEditKeepsEditMode( studio, buffer, "Saved snapshot", "Newer unsaved draft" );
        release.SetResult();
        Pump( Task.WhenAll( saving, repeatedSave ) );
        Assert.False( File.Exists( repeatedPath ) );
        var saved = Task.Run( () => ReviewProject.LoadAsync( path ) ).GetAwaiter().GetResult();
        Assert.True( saved.After!.GetDocumentSource( buffer.Path ).Contains( "Saved snapshot" ) && !saved.After.GetDocumentSource( buffer.Path ).Contains( "Newer unsaved draft" ) );
        Assert.True( studio.Session.Dirty && buffer.Modified && buffer.Draft.Contains( "Newer unsaved draft" ) && studio.SaveLabel.Text != "✓ Saved" );
        Assert.True( studio.DocumentHost.IsEnabled && CommandControlsEnabled( studio, "save" ) && studio.GlobalStatus.Text!.Contains( "newer changes" ) );
    }

    [ AvaloniaFact( DisplayName = "Failed save preserves the existing file and never displays Saved" ) ]
    public void FailedSavePreservesExistingFile()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var path = Path.Combine( TempDirectory, "failed-save.bookproof" );
        Pump( studio.Session.Project.SaveAsync( path ) );
        var previous = File.ReadAllBytes( path );
        studio.Session.MarkSaved();
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Retained after failure" );
        studio.Files.SaveProject = ( _, _ ) => Task.FromException( new IOException( "Simulated write failure" ) );
        var failed = false;
        try
        {
            Pump( studio.SaveProjectToAsync( path ) );
        }
        catch ( IOException )
        {
            failed = true;
        }
        Assert.True( failed && studio.SaveLabel.Text == "Save failed" && studio.Session.Dirty && buffer.Draft.Contains( "Retained after failure" ) );
        Assert.True( File.ReadAllBytes( path ).SequenceEqual( previous ) && studio.DocumentHost.IsEnabled && studio.GlobalStatus.Text!.Contains( "Simulated write failure" ) );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.SaveLabel.Text == "Save failed" && studio.Commands[ "save" ].All( c => c.Classes.Contains( "studio-file-error" ) ) );
        Assert.True( CommandControlsNamed( studio, "save", "Retry save project" ) );
        studio.Files.SaveProject = null;
        Pump( studio.SaveProjectToAsync( path ) );
        Assert.True( studio.SaveLabel.Text == "✓ Saved" && studio.Commands[ "save" ].All( c => !c.Classes.Contains( "studio-file-error" ) ) && !File.ReadAllBytes( path ).SequenceEqual( previous ) );
    }

    // Introduced by 527928c7 "Implement SAVE-04 atomic save acknowledgement and retained late drafts": closing
    // during a save waits until the atomic project file is complete. Issue #503 (TD-56): the held save comes from
    // StartHeldSave, so renaming the temp folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Closing during a save waits for the completed atomic project" ) ]
    public void ClosingDuringSaveWaitsForCompletedAtomicProject()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var ( path, saving, release ) = StartHeldSave( studio, "close-save.bookproof" );
        studio.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.IsVisible );
        release.SetResult();
        Pump( saving );
        Dispatcher.UIThread.RunJobs();
        Assert.True( !studio.IsVisible && File.Exists( path ) );
    }

    // #744. Read the actual project files after a keyboard save to distinguish a copy from a renamed working project.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Save a Copy preserves the working project and draft history while Save As redirects the next keyboard save" ) ]
    [ InlineData( "save-project-copy", true ) ]
    [ InlineData( "save-project-as", false ) ]
    public void ProjectDestinationAfterSavingElsewhere( string command, bool copy )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime( configurationDirectory: TempDirectory ), "edit" ) );
        studio.Show();
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        Execute( studio, "view-code" );
        var working = Path.Combine( TempDirectory, "working.bookproof" );
        var destination = Path.Combine( TempDirectory, "elsewhere.bookproof" );
        Pump( studio.SaveProjectToAsync( working ) );
        var previous = File.ReadAllBytes( working );
        var recent = studio.RecentFiles.Read();
        var session = studio.Session;
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "First correction" );
        var draft = buffer.Draft;
        var history = session.HistoryCount;
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( destination );
        Execute( studio, command );

        Assert.Same( session, studio.Session );
        Assert.Equal( previous, File.ReadAllBytes( working ) );
        Assert.Contains( "First correction", ReadChapter( destination ), StringComparison.Ordinal );
        var copied = File.ReadAllBytes( destination );
        Assert.Equal( copy, session.Dirty );
        Assert.Equal( copy, buffer.Modified );
        SaveCapture( studio, copy ? "win19-744-save-copy.png" : "win19-744-save-as.png" );
        if ( copy )
        {
            Assert.Equal( recent, studio.RecentFiles.Read() );
            Assert.Equal( history, session.HistoryCount );
            Assert.True( buffer.CanUndo );
            Execute( studio, "undo" );
            Assert.False( buffer.Modified );
            Execute( studio, "redo" );
            Assert.Equal( draft, buffer.Draft );
        }
        else
        {
            Assert.Contains( studio.RecentFiles.Read(), entry => entry.Kind == RecentFileKind.Project && entry.Path == destination );
        }

        studio.Files.SavePath = ( _, _ ) => throw new InvalidOperationException( "The active project already has a path" );
        RewriteDraft( studio, buffer.Path, "First correction", "Second correction" );
        KeyStroke( studio, Key.S, CommandKey, PhysicalKey.S, "s" );
        PumpCommand( studio );
        Assert.False( session.Dirty );
        Assert.Contains( "Second correction", ReadChapter( copy ? working : destination ), StringComparison.Ordinal );
        Assert.Equal( copy ? copied : previous, File.ReadAllBytes( copy ? destination : working ) );
        studio.CloseTestSession();
        return;

        string ReadChapter( string path ) => Task.Run( () => ReviewProject.LoadAsync( path ) ).GetAwaiter().GetResult().After!.GetDocumentSource( buffer.Path );
    }

    [ AvaloniaFact( DisplayName = "Save paths keep the format extension that a platform dialog omitted without replacing an unconfirmed file" ) ]
    public void SavePathsKeepFormatExtension()
    {
        var directory = Directory.CreateDirectory( Path.Combine( TempDirectory, "save-extensions" ) ).FullName;
        var exported = Path.Combine( directory, "book.reviewed" );
        Assert.True( FilePatterns.Extension( FilePatterns.Epub ) == ".epub" && FilePatterns.Extension( "*" ) == "" );
        Assert.True( FilePatterns.WithExtension( exported, FilePatterns.Epub, File.Exists ) == exported + ".epub", "A typed export name lost the EPUB extension" );
        Assert.True( FilePatterns.WithExtension( exported + ".EPUB", FilePatterns.Epub, File.Exists ) == exported + ".EPUB", "An existing extension was doubled" );
        var project = Path.Combine( directory, "book" );
        File.WriteAllText( project + ReviewProject.FileExtension, "existing" );
        Assert.True( FilePatterns.WithExtension( project, FilePatterns.Project, File.Exists ) == project && File.ReadAllText( project + ReviewProject.FileExtension ) == "existing",
            "An unconfirmed existing project would have been replaced" );
    }

    // #63. The system shows the name of the running program in a save dialog that has no title.
    [ AvaloniaFact ]
    public void SaveDialogHasTitle()
    {
        var options = WorkspaceStorage.SaveOptions( "Reviewed book.bookproof", FilePatterns.Project );
        Assert.Equal( UiText.SaveFileTitle, options.Title );
        Assert.Equal( "Reviewed book.bookproof", options.SuggestedFileName );
        Assert.Equal( FilePatterns.Project, options.FileTypeChoices!.Single().Patterns!.Single() );
        Assert.True( options.ShowOverwritePrompt );
        Assert.Equal( "bookproof", options.DefaultExtension );
    }

    // #575, acceptance 3, run 2725: the Android picker offered "revision.bookproof.bookproof", because Avalonia appends the default extension there.
    [ AvaloniaTheory( DisplayName = "Where the picker appends the default extension, only a name without one gets it" ) ]
    [ InlineData( "revision.edited.epub", null ) ]
    [ InlineData( "Revision.EPUB", null ) ]
    [ InlineData( "revision.edited", "epub" ) ]
    public void SaveDialogKeepsOneExtension( string name, string? appended )
    {
        var options = WorkspaceStorage.SaveOptions( name, FilePatterns.Epub, true );
        Assert.Equal( name, options.SuggestedFileName );
        Assert.Equal( appended, options.DefaultExtension );
    }

    // #709. V18 keyboard help must coexist with the platform command modifier plus F1 for ribbon collapse.
    [ AvaloniaFact( DisplayName = "F1 opens searchable command help without folding the ribbon" ) ]
    public void KeyboardHelpShowsShortcuts()
    {
        var studio = OpenStudio();
        var folded = studio.State.RibbonCollapsed;
        KeyStroke( studio, Key.F1, RawInputModifiers.None, PhysicalKey.F1, null );
        var palette = studio.ActiveCommandPalette;
        Assert.NotNull( palette );
        palette.Query.Text = "save";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains( palette.Results.Items.OfType<CommandMatch>(), item => item.Id == "save" && !string.IsNullOrEmpty( item.Shortcut ) );
        SendKey( palette, Key.Escape );
        Dispatcher.UIThread.RunJobs();
        Assert.Null( studio.ActiveCommandPalette );
        Assert.Equal( folded, studio.State.RibbonCollapsed );
    }

    [ AvaloniaFact( DisplayName = "Command search opens by keyboard and explains unavailable commands" ) ]
    public void CommandSearchOpensByKeyboard()
    {
        var studio = OpenStudio();
        studio.KeyPress( Key.P, CommandKey | RawInputModifiers.Shift, PhysicalKey.P, "P" );
        Dispatcher.UIThread.RunJobs();
        var palette = studio.ActiveCommandPalette;
        Assert.True( palette is not null && TopLevel.GetTopLevel( palette ) is Window { IsVisible: true } );
        palette.Query.Text = "export";
        Dispatcher.UIThread.RunJobs();
        var result = palette.Results.Items.OfType<CommandMatch>().Single( c => c.Id == "export" );
        Assert.True( result.DisabledReason is not null );
        palette.Results.SelectedItem = result;
        SendKey( palette, Key.Enter );
        Dispatcher.UIThread.RunJobs();
        Assert.True( ReferenceEquals( studio.ActiveCommandPalette, palette ) && Find<TextBlock>( palette, "CommandHint" ).Text!.Contains( "revision EPUB" ) );
        SendKey( palette, Key.Escape );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.ActiveCommandPalette is null && !studio.Session.Dirty );
    }

    [ AvaloniaFact( DisplayName = "Command search runs a real content command and navigates to Inspector without losing three sources" ) ]
    public void CommandSearchRunsRealContentCommand()
    {
        var studio = StartupDemo();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = ReplaceDemoError( studio, buffer, "Search draft" );
        var task = studio.ExecuteAsync( "command-search" );
        Dispatcher.UIThread.RunJobs();
        var palette = studio.ActiveCommandPalette!;
        palette.Query.Text = "footnotes";
        Dispatcher.UIThread.RunJobs();
        palette.Results.SelectedItem = palette.Results.Items.OfType<CommandMatch>().Single( c => c.Id == "compare-notes" );
        SendKey( palette, Key.Enter );
        Pump( task );
        Assert.True( studio.Session.Project.Options.Scope == TextScope.Footnotes && buffer.Modified && buffer.Draft == draft );
        Execute( studio, "three-way" );
        Assert.False( studio.InspectorHost.IsVisible );
        task = studio.ExecuteAsync( "command-search" );
        Dispatcher.UIThread.RunJobs();
        palette = studio.ActiveCommandPalette!;
        palette.Query.Text = "inspector";
        Dispatcher.UIThread.RunJobs();
        palette.Results.SelectedIndex = 0;
        SendKey( palette, Key.Enter );
        Pump( task );
        Assert.True( studio.InspectorHost.IsVisible && studio.State is { ThreeWay: true, InspectorPinned: true } && ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 5 );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.InspectorHost.IsVisible && buffer.Draft == draft );
    }

    // #744. Both project copies and EPUB exports must refuse the same set of live inputs.
    private ( StudioWindow Studio, string[] Inputs ) OpenProtectedInputs( string projectName )
    {
        var directory = Path.Combine( TempDirectory, "export-inputs" );
        Directory.CreateDirectory( directory );
        var original = Path.Combine( directory, "original.epub" );
        var revision = Path.Combine( directory, "revision.epub" );
        var pdf = Path.Combine( directory, "scan.epub" );
        File.Copy( Path.Combine( RepositoryRoot, "samples/revision.epub" ), original );
        File.Copy( original, revision );
        File.Copy( Path.Combine( RepositoryRoot, "samples/source.pdf" ), pdf );
        var studio = OpenBooks( Task.Run( () => Book.LoadAsync( original ) ).GetAwaiter().GetResult(),
            Task.Run( () => Book.LoadAsync( revision ) ).GetAwaiter().GetResult() );
        Pump( studio.LoadLivePdfAsync( File.ReadAllBytes( pdf ), "scan.pdf", sourcePath: pdf ) );
        var projectPath = Path.Combine( directory, projectName );
        Pump( studio.SaveProjectToAsync( projectPath ) );
        return ( studio, [ original, revision, pdf, projectPath ] );
    }

    // #744 and #733. A picker can return an existing input even if its extension differs from the requested format.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Project copies and XHTML exports protect the current project, both books and the source PDF" ) ]
    [ InlineData( "save-project-copy" ) ]
    [ InlineData( "export-xhtml" ) ]
    public void SeparateFileWritesProtectEveryLiveInput( string command )
    {
        var ( studio, paths ) = OpenProtectedInputs( "current.bookproof" );
        OpenInCode( studio, BookSide.Revision, "book.xhtml" );
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Pending correction" );
        var draft = buffer.Draft;
        var recent = studio.RecentFiles.Read();
        foreach ( var path in paths )
        {
            var previous = File.ReadAllBytes( path );
            var asked = false;
            studio.Files.SavePath = ( _, _ ) =>
            {
                asked = true;
                return Task.FromResult<string?>( path );
            };
            Execute( studio, command );
            Assert.True( asked );
            Assert.Equal( previous, File.ReadAllBytes( path ) );
            Assert.True( buffer is { Modified: true, CanUndo: true } );
            Assert.Equal( draft, buffer.Draft );
            Assert.Equal( recent, studio.RecentFiles.Read() );
        }
        SaveCapture( studio, command == "save-project-copy" ? "win19-744-protected-destination.png" : "win19-733-protected-destination.png" );
        studio.CloseTestSession();
    }

    // #733. Export the second draft without consuming either edit, then save both together and open the file in a fresh window.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Standalone XHTML contains only the selected chapter while a keyboard save persists both chapters" ) ]
    public void SaveBothChaptersAndExportOnlyTheSelectedOne()
    {
        var ( studio, revision ) = OpenEditedNavigationBooks();
        var original = Snapshot( studio.Session.Project.Before! );
        var committed = Snapshot( revision );
        var first = RewriteDraft( studio, "book.xhtml", "OCR error", "First chapter correction" );
        OpenInCode( studio, BookSide.Revision, "second.xhtml" );
        var second = RewriteDraft( studio, "second.xhtml", "Paragraph 0:", "<em xml:lang='sr'>Izmena &amp; ispravka</em>" );
        var exported = Path.Combine( TempDirectory, "selected.xhtml" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( exported );
        Execute( studio, "export-xhtml" );

        XNamespace xhtml = XmlNamespaces.Xhtml;
        var root = XDocument.Load( exported ).Root!;
        Assert.Equal( xhtml + HtmlTags.Html, root.Name );
        var emphasis = root.Descendants( xhtml + HtmlTags.Emphasis ).Single();
        Assert.Equal( "sr", ( string? ) emphasis.Attribute( XNamespace.Xml + "lang" ) );
        Assert.Equal( "Izmena & ispravka", emphasis.Value );
        Assert.DoesNotContain( "First chapter correction", root.Value, StringComparison.Ordinal );
        Assert.True( first.Modified && second.Modified && Preserved( revision, committed ) );
        SaveCapture( studio, "win19-733-selected-chapter-export.png" );

        var project = Path.Combine( TempDirectory, "both.bookproof" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( project );
        KeyStroke( studio, Key.S, CommandKey, PhysicalKey.S, "s" );
        PumpCommand( studio );
        Assert.False( studio.Session.HasDrafts || studio.Session.Dirty );
        Assert.True( Preserved( studio.Session.Project.Before!, original ) );
        studio.CloseTestSession();

        var ( exitCode, chapters, error ) = GuiProbe.Run( TempDirectory, false, "--project-chapters", project );
        Assert.True( exitCode == 0, error );
        Assert.Contains( "First chapter correction", chapters, StringComparison.Ordinal );
        Assert.Contains( "Izmena &amp; ispravka", chapters, StringComparison.Ordinal );

        var reopened = OpenStudio( "edit" );
        Pump( reopened.LoadProjectLiveAsync( project ) );
        var book = reopened.Session.Project.After!;
        Assert.Contains( "First chapter correction", book.GetDocumentSource( first.Path ), StringComparison.Ordinal );
        Assert.Equal( emphasis.Value, XDocument.Parse( book.GetDocumentSource( second.Path ) ).Descendants( xhtml + HtmlTags.Emphasis ).Single().Value );
        Assert.True( Preserved( reopened.Session.Project.Before!, original ) );
        SaveCapture( reopened, "win19-733-reopened-project.png" );
        reopened.CloseTestSession();
    }

    // #733. A late picker result belongs to the version of the document that requested it.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "An XHTML picker cannot export a later draft under an earlier name" ) ]
    public void StandaloneExportRejectsStaleChoice()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        var destination = Path.Combine( TempDirectory, "stale.xhtml" );
        studio.Files.SavePath = ( _, _ ) =>
        {
            RewriteDraft( studio, "book.xhtml", "OCR error", "Later edit" );
            return Task.FromResult<string?>( destination );
        };
        Execute( studio, "export-xhtml" );
        Assert.Contains( "Later edit", studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft, StringComparison.Ordinal );
        Assert.False( File.Exists( destination ) );
        SaveCapture( studio, "win19-733-stale-destination.png" );
        studio.CloseTestSession();
    }

    // #733. A directory at the requested file path denies the write even when CI runs as a privileged user.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A cancelled or denied XHTML export keeps the selected draft available for retry" ) ]
    public void StandaloneExportCanRetryWithoutLosingEdits()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Retry export" );
        var draft = buffer.Draft;
        var destination = Path.Combine( TempDirectory, "retry.xhtml" );
        var denied = Directory.CreateDirectory( Path.Combine( TempDirectory, "denied.xhtml" ) ).FullName;
        var choices = new Queue<string?>( [ null, denied, destination ] );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult( choices.Dequeue() );
        Execute( studio, "export-xhtml" );
        Assert.False( File.Exists( destination ) );
        var before = studio.GlobalStatus.Text;
        Execute( studio, "export-xhtml" );
        Assert.NotEqual( before, studio.GlobalStatus.Text );
        Assert.True( Directory.Exists( denied ) );
        Assert.Empty( Directory.EnumerateFileSystemEntries( denied ) );
        SaveCapture( studio, "win19-733-export-denied.png" );
        Assert.True( buffer is { Modified: true, CanUndo: true } );
        Assert.Equal( draft, buffer.Draft );
        Execute( studio, "export-xhtml" );
        Assert.Empty( choices );
        Assert.Contains( "Retry export", XDocument.Load( destination ).Root!.Value, StringComparison.Ordinal );
        Assert.Equal( draft, buffer.Draft );
        studio.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "EPUB export protects every live input before applying pending drafts" ) ]
    public void EpubExportProtectsEveryLiveInput()
    {
        var ( studio, paths ) = OpenProtectedInputs( "project.epub" );
        var before = paths.Select( File.ReadAllBytes ).ToArray();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = ReplaceDemoError( studio, buffer, "Protected draft" );
        foreach ( var path in paths )
        {
            var rejected = false;
            try
            {
                Pump( studio.ExportRevisionToAsync( path ) );
            }
            catch ( InvalidOperationException )
            {
                rejected = true;
            }
            Assert.True( rejected && buffer.Modified && buffer.Draft == draft );
        }
        for ( var i = 0; i < paths.Length; i ++ )
        {
            Assert.True( File.ReadAllBytes( paths[ i ] ).SequenceEqual( before[ i ] ) );
        }
    }

    [ AvaloniaFact( DisplayName = "EPUB export writes a revision copy and malformed drafts cannot reach the destination" ) ]
    public void EpubExportWritesRevisionCopy()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Exported draft" );
        var path = Path.Combine( TempDirectory, "reviewed-copy.epub" );
        Pump( studio.ExportRevisionToAsync( path ) );
        var loaded = Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
        Assert.True( loaded.GetDocumentSource( "book.xhtml" ).Contains( "Exported draft" ) && !buffer.Modified && studio.Session.Dirty );
        Assert.True( studio.Session.Project.After!.SourcePath == Path.Combine( RepositoryRoot, "samples/revision.epub" ) );
        var bytes = File.ReadAllBytes( path );
        studio.Session.UpdateDraft( buffer, "<html><broken>" );
        var invalid = buffer.Draft;
        var rejected = false;
        try
        {
            Pump( studio.ExportRevisionToAsync( path ) );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }
        Assert.True( rejected && buffer.Modified && buffer.Draft == invalid && File.ReadAllBytes( path ).SequenceEqual( bytes ) );
    }

    [ AvaloniaFact( DisplayName = "File commands follow live inputs, invalid drafts and export validation" ) ]
    public void FileCommandsFollowLiveInputs()
    {
        var studio = OpenStudio( "edit" );
        Assert.True( CommandControlsDisabled( studio, "save" ) && CommandControlsDisabled( studio, "export" ) );
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "revision.epub" ) ) );
        Assert.True( CommandControlsEnabled( studio, "save" ) && CommandControlsDisabled( studio, "export" ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
        Assert.True( studio.Commands[ "export" ].All( c => c.IsEnabled && c.Classes.Contains( "studio-primary" ) ) );
        var ( buffer, valid ) = BreakBookDraft( studio );
        Assert.True( CommandControlsDisabled( studio, "save" ) && CommandControlsDisabled( studio, "export" ) );
        Assert.True( studio.Commands[ "save" ].All( c => AutomationProperties.GetHelpText( c )?.Contains( "book.xhtml" ) == true ) );
        studio.Session.UpdateDraft( buffer, valid.Replace( "</body>", "<script>void(0)</script></body>" ) );
        Assert.True( CommandControlsEnabled( studio, "save" ) && CommandControlsEnabled( studio, "export" ) );
        Execute( studio, "apply-drafts" );
        Assert.True( buffer.Modified && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == valid,
            "A typed executable element bypassed the active profile" );
        Assert.True( studio.GlobalStatus.Text?.Contains( "<script>", StringComparison.Ordinal ), "The profile refusal did not name the executable element" );
        studio.Session.UpdateDraft( buffer, valid );
        Assert.True( CommandControlsEnabled( studio, "export" ) );

        var existing = Sample( "revision.epub" );
        Pump( existing.ReplaceDocumentSourceAsync( "book.xhtml", valid.Replace( "</body>", "<script>void(0)</script></body>", StringComparison.Ordinal ) ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, existing ) );
        Assert.True( CommandControlsEnabled( studio, "save" ) && CommandControlsDisabled( studio, "export" ),
            "Committed validation errors did not block Export independently of Save" );
        Assert.True( studio.SearchCommandsFor( "export" ).Single( c => c.Id == "export" ).DisabledReason == ShellText.ValidationExportBlocked );
    }

    // Introduced by 0ef5d224 "Open guarded source errors when Save or Export is blocked" (no issue cited): blocked Save
    // and Export navigate to inactive invalid drafts without applying source or writing files.
    // Issue #501 (TD-54): the first document's draft before the change was never read, so it is no longer kept.
    [ AvaloniaFact( DisplayName = "Blocked Save and Export navigate inactive invalid drafts without applying any source or writing files" ) ]
    public void BlockedSaveAndExportNavigateInactiveInvalidDrafts()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        var bytes = Snapshot( book );
        var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( first, first.Draft + "<!-- valid pending draft -->" );
        const string bad = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body><p>Č😀</wrong></body></html>";
        studio.Session.UpdateDraft( second, bad );
        var pending = first.Draft;
        var version = studio.Session.ChangeVersion;
        var saves = 0;
        var exports = 0;
        studio.Files.SaveProject = ( _, _ ) =>
                {
                    saves ++;
                    return Task.CompletedTask;
                };
        studio.Files.WriteRevision = ( _, _, _ ) =>
                {
                    exports ++;
                    return Task.CompletedTask;
                };
        SendKey( studio, Key.S, CommandKeyModifiers );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State is { ActivePath: "second.xhtml", Editor: EditorView.Code } && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectedText == "wrong" && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].IsKeyboardFocusWithin );
        Assert.True( Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 1 && studio.GlobalStatus.Text!.Contains( "No files were written" ) && studio.GlobalStatus.Text.Contains( "second.xhtml" ) );
        Assert.True( first.Draft == pending && second.Draft == bad && studio.Session.ChangeVersion == version && Preserved( book, bytes ) && saves == 0 && exports == 0 );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design", "export" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.GlobalStatus.Text!.Contains( "exporting" ) && second.Draft == bad && saves == 0 && exports == 0 );
        Assert.True( studio.SearchCommandsFor( "blocking Save" ).Single().DisabledReason is null );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "show-blocking-error" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && first.Draft == pending && second.Draft == bad );
        var path = Path.Combine( TempDirectory, "invalid-blocked.bookproof" );
        try
        {
            Pump( studio.SaveProjectToAsync( path ) );
            throw new CheckFailedException( "Invalid project was saved" );
        }
        catch ( InvalidDataException )
        {
        }
        Assert.True( !File.Exists( path ) && saves == 0 && first.Modified && second.Draft == bad && Preserved( book, bytes ) );
    }

    [ AvaloniaFact( DisplayName = "Blocked semantic Export navigates committed errors and profile failures without claiming a write" ) ]
    public void BlockedSemanticExportNavigatesCommittedErrors()
    {
        var book = NavigationBook();
        var source = book.GetDocumentSource( "second.xhtml" ).Replace( "</body>", "<p id='export-duplicate'>A</p><p id='export-duplicate'>B</p></body>" );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
        var studio = OpenRevision( book );
        Find<ComboBox>( studio, "StudioProblemFilter" ).SelectedIndex = 2;
        Execute( studio, "export" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectedText == "<p id='export-duplicate'>" && studio.GlobalStatus.Text!.Contains( "Export blocked" ) && studio.GlobalStatus.Text.Contains( "No files were written" ) );
        Assert.True( Find<ComboBox>( studio, "StudioProblemFilter" ).SelectedIndex == 1 && Find<ListBox>( studio, "StudioProblems" ).SelectedItem is InspectionRow { Severity: "Error" } );
        ChangeProfile( studio, profile => profile with
        {
            AllowedElements = Without( profile.AllowedElements, "p" )
        } );
        Execute( studio, "export" );
        Assert.True( studio.GlobalStatus.Text!.Contains( "stale" ) && studio.GlobalStatus.Text.Contains( "No files were written" ) );
        ChangeProfile( studio, profile => profile with
        {
            AllowedElements = null!
        } );
        // #646 and b9ec5fc8. A malformed profile must block list creation without preventing validation from reporting the export error.
        Assert.True( studio.CommandUnavailable( "list" ) == UiText.Format( SourceEditingText.TheActiveProfileDoesNotPermitElements, "<ul>, <li>" ) );
        Assert.True( studio.CommandUnavailable( "ordered-list" ) == UiText.Format( SourceEditingText.TheActiveProfileDoesNotPermitElements, "<ol>, <li>" ) );
        Execute( studio, "validation", "export" );
        Assert.True( studio.GlobalStatus.Text!.Contains( "Validation failed" ) && Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 1 && !studio.Session.HasDrafts );
        studio.Session.ChangeValidationProfile( new ValidationProfile
        {
            BlockExportOnErrors = false
        } );
        Execute( studio, "validation" );
        Assert.True( CommandIsDisabled( studio, "blocking Save" ) );
    }

    // UI-09 (7536605d, stateful Save and Export with safe busy states): a busy export locks input and keeps a late draft.
    // Issue #537 moved its held export into StartHeldExport, which the position lookup check shares.
    [ AvaloniaFact( DisplayName = "Busy export locks input and defers closing without losing a late draft" ) ]
    public void BusyExportLocksInput()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        Execute( studio, "view-code" );
        var ( buffer, path, exporting, release ) = StartHeldExport( studio, "busy-export.epub" );
        Assert.True( !studio.DocumentHost.IsEnabled && CommandControlsDisabled( studio, "save" ) && CommandControlsDisabled( studio, "export" ) );
        Assert.True( CommandControlsNamed( studio, "export", "Exporting…" ) );
        DraftEditKeepsEditMode( studio, buffer, "Export snapshot", "Late export draft" );
        var rejected = false;
        try
        {
            Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "export-busy.bookproof" ) ) );
        }
        catch ( InvalidOperationException )
        {
            rejected = true;
        }
        Assert.True( rejected );
        var confirms = 0;
        studio.Answers.Unsaved = () =>
                {
                    confirms ++;
                    return Task.FromResult( ConfirmationChoice.Cancel );
                };
        studio.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.IsVisible && confirms == 0 );
        release.SetResult();
        Pump( exporting );
        var exported = Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
        Assert.True( exported.GetDocumentSource( "book.xhtml" ).Contains( "Export snapshot" ) && !exported.GetDocumentSource( "book.xhtml" ).Contains( "Late export draft" ) );
        Assert.True( studio.IsVisible && confirms == 1 && studio.DocumentHost.IsEnabled && buffer.Modified && buffer.Draft.Contains( "Late export draft" ) && studio.Session.Dirty );
        Assert.True( CommandControlsEnabled( studio, "export" ) && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].IsKeyboardFocusWithin );
    }

    // Issue #537 (a large EPUB export completes and downloads in the browser head): the refresh inside the export
    // queued a position lookup that rebuilt the navigation map, and the single-threaded browser ran that rebuild
    // before the download continued. The lookup now waits for the write and still resolves afterwards.
    [ AvaloniaFact( DisplayName = "Export holds the position lookup and its navigation map build until the file write ends" ) ]
    public void ExportHoldsPositionLookup()
    {
        var ( studio, editor ) = OpenSampleRevisionCode();
        editor.TextArea.Focus();
        editor.CaretOffset = editor.Text.IndexOf( "OCR error", StringComparison.Ordinal );
        Dispatcher.UIThread.RunJobs();
        Settle( studio );
        var built = studio.NavigationMapBuild;
        Assert.True( built is { IsCompletedSuccessfully: true } && studio.PositionStatus.Text!.Length > 0, "The caret position did not build the navigation map" );

        var ( _, _, exporting, release ) = StartHeldExport( studio, "position-export.epub" );
        Settle( studio );
        Assert.True( ReferenceEquals( studio.NavigationMapBuild, built ), "A position lookup rebuilt the navigation map while the export was writing" );

        release.SetResult();
        Pump( exporting );
        Settle( studio );
        var rebuilt = studio.NavigationMapBuild;
        Assert.True( rebuilt is { IsCompletedSuccessfully: true } && !ReferenceEquals( rebuilt, built ) && studio.PositionStatus.Text!.Length > 0,
            $"The held position lookup did not resolve after the export: {studio.PositionStatus.Text}" );
    }

    [ AvaloniaFact( DisplayName = "Export failure retains output and shows an accessible retry state until success" ) ]
    public void ExportFailureRetainsOutput()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.Session.MarkSaved();
        var path = Path.Combine( TempDirectory, "retry-export.epub" );
        File.WriteAllText( path, "Previous exported copy" );
        studio.Files.WriteRevision = ( _, _, _ ) => Task.FromException( new IOException( "Export target is unavailable" ) );
        var failed = false;
        try
        {
            Pump( studio.ExportRevisionToAsync( path ) );
        }
        catch ( IOException )
        {
            failed = true;
        }
        Assert.True( failed && File.ReadAllText( path ) == "Previous exported copy" && studio.DocumentHost.IsEnabled && !studio.Session.Dirty );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.Commands[ "export" ].All( c => c.IsEnabled && c.Classes.Contains( "studio-file-error" ) && AutomationProperties.GetName( c ) == "Retry export" ) );
        Assert.True( studio.Commands[ "export" ].All( c => AutomationProperties.GetHelpText( c )?.Contains( "Export target is unavailable" ) == true ) );
        SaveLaidOutCapture( studio, "file-command-error.png" );
        studio.Files.WriteRevision = null;
        Pump( studio.ExportRevisionToAsync( path ) );
        Assert.True( studio.Commands[ "export" ].All( c => !c.Classes.Contains( "studio-file-error" ) && AutomationProperties.GetName( c ) == "Export EPUB" ) );
        Assert.True( !studio.Session.Dirty && File.ReadAllBytes( path ).Take( 2 ).SequenceEqual( [ .. "PK"u8 ] ) );
    }

    [ AvaloniaFact( DisplayName = "Book explorer lists every resource and exposes original roles and real source navigation" ) ]
    public void BookExplorerListsEveryResource()
    {
        var book = SampleWithCover();
        book.Resources[ "body.woff2" ] = [ 0xff, 0x80 ];
        book.Resources[ "reader.css" ] = [ .. "p { color: blue; }"u8 ];
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( "baseline.epub", book.ExportBytesAsync().GetAwaiter().GetResult() ) ).GetAwaiter().GetResult() ) );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var nodes = TreeNodes( tree ).ToArray();
        var files = nodes.Where( n => n.Tag is ExplorerResource or DocumentLocation { SourceOffset: null } ).ToArray();
        Assert.True( files.Length == book.Resources.Count * 2 && files.Select( n => n.Tag ).Distinct().Count() == files.Length );
        foreach ( var group in Enum.GetValues<ResourceGroup>() )
        {
            Assert.Contains( nodes, n => Equals( n.Tag, "Revision:group:" + group ) );
        }

        Assert.True( nodes.Where( n => n.Tag is ExplorerResource { Side: BookSide.Original } or DocumentLocation { Side: BookSide.Original, SourceOffset: null } ).All( n => AutomationProperties.GetName( n )?.Contains( "Read-only" ) == true ) );
        tree.SelectedItem = nodes.Single( n => n.Tag is DocumentLocation { Side: BookSide.Revision, Path: "reader.css", SourceOffset: null } );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State is { ActivePath: "reader.css", Editor: EditorView.Code } && !studio.Views[ BookSide.Revision ].Editors[ "reader.css" ].IsReadOnly && studio.Views[ BookSide.Revision ].Editors[ "reader.css" ].SyntaxHighlighting.Name == "CSS" );
        var folder = TreeNodes( tree ).Single( n => Equals( n.Tag, "Revision:group:Styles" ) );
        Assert.True( folder.IsExpanded );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( TreeNodes( tree ).Single( n => Equals( n.Tag, "Revision:group:Styles" ) ).IsExpanded );
    }

    [ AvaloniaFact( DisplayName = "Book explorer binary inspection and failed text opening preserve the current editor and drafts" ) ]
    public void InspectingBinaryResourceKeepsEditor()
    {
        var book = SampleWithCover();
        book.Resources[ "invalid.css" ] = [ 0xff, 0xff ];
        var studio = OpenRevision( book );
        var ( buffer, editor, draft ) = DraftRevisionCode( studio, "Explorer draft" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerResource { Side: BookSide.Revision, Path: "cover.png" } );
        Dispatcher.UIThread.RunJobs();
        var details = Find<SelectableTextBlock>( studio, "StudioResourceDetails" );
        Assert.True( details.IsVisible && details.Text!.Contains( "image/png" ) && details.Text.Contains( "3 committed bytes" ) && studio.InspectorHost.IsVisible );
        Assert.True( studio.State.ActivePath == "book.xhtml" && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && studio.Session.Buffers.All( b => b.Path != "cover.png" ) && buffer.Draft == draft );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( tree.SelectedItem is TreeViewItem { Tag: ExplorerResource { Path: "cover.png" } } && details.IsVisible );
        tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is DocumentLocation { Path: "invalid.css", SourceOffset: null } );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.GlobalStatus.Text!.StartsWith( "Could not open resource:", StringComparison.Ordinal ) && studio.State.ActivePath == "book.xhtml" && buffer.Draft == draft && studio.Session.Buffers.All( b => b.Path != "invalid.css" ) );
        SaveLaidOutCapture( studio, "resource-explorer.png" );
    }

    [ AvaloniaFact( DisplayName = "Explorer navigation reveals actual Design anchors in both flows and book scopes" ) ]
    public void ExplorerNavigationRevealsActualDesignAnchorsInBothFlows()
    {
        foreach ( var flow in Enum.GetValues<DocumentFlow>() )
        {
            foreach ( var scope in Enum.GetValues<BookViewScope>() )
            {
                var studio = OpenRevision( NavigationBook() );
                studio.State.Flow = flow;
                studio.State.Scope = scope;
                Pump( studio.RefreshLiveAsync() );
                studio.Session.MarkSaved();
                var tree = Find<TreeView>( studio, "StudioBookTree" );
                SelectTreeHeading( tree, BookSide.Revision, "second.xhtml", "target-heading" );
                studio.UpdateLayout();
                Assert.True( studio.State.ActivePath == "second.xhtml" && studio.State.Scope == scope && studio.State.Flow == flow && studio.State.Editor == EditorView.Design );
                var target = DesignBlockAt( studio, "second.xhtml", "target-heading" );
                var scroll = target.GetVisualAncestors().OfType<ScrollViewer>().First();
                var y = target.TranslatePoint( default, scroll )!.Value.Y;
                Assert.True( scroll.Offset.Y > 0 && y >= - 2 && y < scroll.Bounds.Height,
                    $"Design anchor stayed outside {flow}/{scope}: offset={scroll.Offset.Y}, y={y}, viewport={scroll.Bounds.Height}" );
                Assert.True( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId == "target-heading" && studio.Session is { Dirty: false, HasDrafts: false } );
                studio.CloseTestSession();
            }
        }
    }

    [ AvaloniaFact( DisplayName = "Explorer navigation resolves shifted draft anchors and refuses invalid source positions" ) ]
    public void ExplorerNavigationResolvesShiftedDraftAnchors()
    {
        var studio = OpenRevision( NavigationBook() );
        studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Editor = EditorView.Code;
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var target = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: "target-heading" } } );
        var buffer = RewriteDraft( studio, "second.xhtml", "<body>", "<body><!-- moved source anchor -->\n" );
        var draft = buffer.Draft;
        tree.SelectedItem = target;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        Assert.True( editor.CaretOffset == draft.IndexOf( "<h2 id='target-heading'>", StringComparison.Ordinal ) && editor.IsKeyboardFocusWithin && buffer.Draft == draft && buffer.Modified );
        Assert.Equal( "target-heading", studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId );
        editor.Text = "<html><broken>";
        editor.CaretOffset = 3;
        tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is DocumentLocation { Path: "second.xhtml", SourceOffset: null } );
        Dispatcher.UIThread.RunJobs();
        editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        editor.CaretOffset = 3;
        SelectTreeHeading( tree, BookSide.Revision, "second.xhtml", "target-heading" );
        Assert.True( editor is { Text: "<html><broken>", CaretOffset: 3 } && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && studio.GlobalStatus.Text!.Contains( "invalid source draft" ) );
    }

    [ AvaloniaFact( DisplayName = "Explorer navigation refreshes ambiguous draft headings before selecting a current source location" ) ]
    public void ExplorerNavigationRefreshesAmbiguousDraftHeadings()
    {
        var book = NavigationBook();
        var draft = book.GetDocumentSource( "second.xhtml" ).Replace( "<h2 id='target-heading'>Shared title</h2>", "<h2>Duplicate</h2>\n<h2>Duplicate</h2>" );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", draft ) );
        var studio = OpenRevision( book );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-code" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var target = TreeNodes( tree ).Last( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: null }, Label: "h2 · Duplicate" } );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        var buffer = RewriteDraft( studio, "second.xhtml", "<body>", "<body><!-- inserted before duplicate headings -->" );
        var changed = buffer.Draft;
        tree.SelectedItem = target;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.GlobalStatus.Text!.Contains( "outline was refreshed" ) && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && buffer.Draft == changed );
        tree.SelectedItem = TreeNodes( tree ).Last( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: null }, Label: "h2 · Duplicate" } );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].CaretOffset == changed.LastIndexOf( "<h2>Duplicate</h2>", StringComparison.Ordinal ) && buffer.Draft == changed );
    }

    [ AvaloniaFact( DisplayName = "Explorer navigation retains original bytes and opens auxiliary document anchors" ) ]
    public void ExplorerNavigationRetainsOriginalBytes()
    {
        var book = NavigationBook();
        var bytes = Snapshot( book );
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
        Pump( studio.LoadBookAsync( BookSide.Original, book ) );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        SelectTreeHeading( tree, BookSide.Original, "second.xhtml", "inline-anchor" );
        studio.UpdateLayout();
        Assert.True( studio.State is { ActiveSide: BookSide.Original, ActivePath: "second.xhtml" } && studio.Session.Open( BookSide.Original, "second.xhtml" ).ReadOnly );
        Assert.True( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.ElementId == "inline-anchor" && Preserved( book, bytes ) );
        studio.State.Scope = BookViewScope.EntireEpub;
        Pump( studio.RefreshLiveAsync() );
        SelectTreeHeading( tree, BookSide.Revision, "nav.xhtml", "toc-heading" );
        studio.UpdateLayout();
        Assert.True( studio.State is { ActiveSide: BookSide.Revision, ActivePath: "nav.xhtml", Scope: BookViewScope.EntireEpub } && studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position?.ElementId == "toc-heading" );
    }

    private sealed record HeldExport( SourceBuffer Buffer, string Path, Task Exporting, TaskCompletionSource Release );

    /// <summary>Exports the revision with a pending draft and holds the file write, after the draft is applied, until Release completes.</summary>
    private HeldExport StartHeldExport( StudioWindow studio, string fileName )
    {
        var buffer = RewriteDraft( studio, "book.xhtml", "OCR error", "Export snapshot" );
        var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        studio.Files.WriteRevision = async ( book, path, inputs ) =>
                {
                    entered.SetResult();
                    await release.Task;
                    await EpubExport.WriteCopyAsync( book, path, inputs );
                };
        var path = Path.Combine( TempDirectory, fileName );
        var exporting = studio.ExportRevisionToAsync( path );
        Pump( entered.Task );
        return new( buffer, path, exporting, release );
    }
}
