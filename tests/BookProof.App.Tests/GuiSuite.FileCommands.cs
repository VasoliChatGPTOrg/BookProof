namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void FileCommands()
    {
        Test( "File command rules block writes during another write, without inputs, with invalid drafts and for reports without validation",
            () =>
        {
            var validation = new ValidationCheck();
            var empty = new EditingSession();
            Check( FileCommandRules.Unavailable( FileCommandRules.Save, null, empty, validation ) == UiText.OpenABookOrSourcePDFBeforeSavingA );
            Check( FileCommandRules.Unavailable( FileCommandRules.Export, null, empty, validation ) == UiText.OpenARevisionEPUBFirst );
            Check( FileCommandRules.Unavailable( FileCommandRules.Export, FileWrite.Project, empty, validation ) == UiText.WaitForTheProjectSaveToFinish );
            var session = new EditingSession( new ReviewProject
            {
                After = NavigationBook()
            } );
            Check( FileCommandRules.Unavailable( FileCommandRules.Save, null, session, validation ) is null && FileCommandRules.BlockingIssue( null, session, validation ) is null );
            var buffer = session.Open( BookSide.Revision, "second.xhtml" );
            session.UpdateDraft( buffer, "<html" );
            var blocked = FileCommandRules.Unavailable( FileCommandRules.Export, null, session, validation );
            Check( blocked is not null && blocked.Contains( "second.xhtml" ) );
            Check( FileCommandRules.BlockingIssue( null, session, validation ) == FileCommandRules.Unavailable( FileCommandRules.Save, null, session, validation ) );
            Check( FileCommandRules.ReportUnavailable( FileWrite.Report, validation ) == UiText.WaitForTheCurrentFileWriteToFinish );
            Check( FileCommandRules.ReportUnavailable( null, validation ) == UiText.OpenARevisionAndRunValidationBeforeExportingIts );
        } );
        Test( "Saving a snapshot cannot mark a later draft as saved and restores editor input",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Saved snapshot" ) );
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.Files.SaveProject = async ( project, path ) =>
                    {
                        entered.SetResult();
                        await release.Task;
                        await project.SaveAsync( path );
                    };
            var path = Path.Combine( temp, "save-snapshot.bookproof" );
            var saving = studio.SaveProjectToAsync( path );
            Pump( entered.Task );
            var repeatedPath = Path.Combine( temp, "repeated-save.bookproof" );
            var repeatedSave = studio.SaveProjectToAsync( repeatedPath );
            Check( !repeatedSave.IsCompleted );
            Check( !studio.DocumentHost.IsEnabled && studio.Commands[ "save" ].All( c => !c.IsEnabled ) );
            Check( studio.SaveLabel.Text == "Saving…" && studio.Commands[ "export" ].All( c => !c.IsEnabled ) );
            Check( studio.Commands[ "save" ].All( c => Avalonia.Automation.AutomationProperties.GetName( c ) == "Saving… project" ) );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Saved snapshot", "Newer unsaved draft" ) );
            Execute( studio, "mode-compare" );
            Check( studio.State.Mode == WorkMode.Edit );
            release.SetResult();
            Pump( Task.WhenAll( saving, repeatedSave ) );
            Check( !File.Exists( repeatedPath ) );
            var saved = Task.Run( () => ReviewProject.LoadAsync( path ) ).GetAwaiter().GetResult();
            Check( saved.After!.GetDocumentSource( buffer.Path ).Contains( "Saved snapshot" ) && !saved.After.GetDocumentSource( buffer.Path ).Contains( "Newer unsaved draft" ) );
            Check( studio.Session.Dirty && buffer.Modified && buffer.Draft.Contains( "Newer unsaved draft" ) && studio.SaveLabel.Text != "✓ Saved" );
            Check( studio.DocumentHost.IsEnabled && studio.Commands[ "save" ].All( c => c.IsEnabled ) && studio.GlobalStatus.Text!.Contains( "newer changes" ) );
            studio.CloseTestSession();
        } );
        Test( "Failed save preserves the existing file and never displays Saved",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var path = Path.Combine( temp, "failed-save.bookproof" );
            Pump( studio.Session.Project.SaveAsync( path ) );
            var previous = File.ReadAllBytes( path );
            studio.Session.MarkSaved();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Retained after failure" ) );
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
            Check( failed && studio.SaveLabel.Text == "Save failed" && studio.Session.Dirty && buffer.Draft.Contains( "Retained after failure" ) );
            Check( File.ReadAllBytes( path ).SequenceEqual( previous ) && studio.DocumentHost.IsEnabled && studio.GlobalStatus.Text!.Contains( "Simulated write failure" ) );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.SaveLabel.Text == "Save failed" && studio.Commands[ "save" ].All( c => c.Classes.Contains( "studio-file-error" ) ) );
            Check( studio.Commands[ "save" ].All( c => Avalonia.Automation.AutomationProperties.GetName( c ) == "Retry save project" ) );
            studio.Files.SaveProject = null;
            Pump( studio.SaveProjectToAsync( path ) );
            Check( studio.SaveLabel.Text == "✓ Saved" && studio.Commands[ "save" ].All( c => !c.Classes.Contains( "studio-file-error" ) ) && !File.ReadAllBytes( path ).SequenceEqual( previous ) );
            studio.CloseTestSession();
        } );
        Test( "Closing during a save waits for the completed atomic project",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.Files.SaveProject = async ( project, path ) =>
                    {
                        entered.SetResult();
                        await release.Task;
                        await project.SaveAsync( path );
                    };
            var path = Path.Combine( temp, "close-save.bookproof" );
            var saving = studio.SaveProjectToAsync( path );
            Pump( entered.Task );
            studio.Close();
            Dispatcher.UIThread.RunJobs();
            Check( studio.IsVisible );
            release.SetResult();
            Pump( saving );
            Dispatcher.UIThread.RunJobs();
            Check( !studio.IsVisible && File.Exists( path ) );
        } );

        Test( "Save paths keep the format extension that a platform dialog omitted without replacing an unconfirmed file",
            () =>
        {
            var directory = Directory.CreateDirectory( Path.Combine( temp, "save-extensions" ) ).FullName;
            var exported = Path.Combine( directory, "book.reviewed" );
            Check( FilePatterns.Extension( FilePatterns.Epub ) == ".epub" && FilePatterns.Extension( "*" ) == "" );
            Check( FilePatterns.WithExtension( exported, FilePatterns.Epub, File.Exists ) == exported + ".epub", "A typed export name lost the EPUB extension" );
            Check( FilePatterns.WithExtension( exported + ".EPUB", FilePatterns.Epub, File.Exists ) == exported + ".EPUB", "An existing extension was doubled" );
            var project = Path.Combine( directory, "book" );
            File.WriteAllText( project + ReviewProject.FileExtension, "existing" );
            Check( FilePatterns.WithExtension( project, FilePatterns.Project, File.Exists ) == project && File.ReadAllText( project + ReviewProject.FileExtension ) == "existing",
                "An unconfirmed existing project would have been replaced" );
        } );
        Test( "Command search opens by keyboard and explains unavailable commands",
            () =>
        {
            var studio = OpenStudio();
            studio.KeyPress( Key.P, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.P, "P" );
            Dispatcher.UIThread.RunJobs();
            var palette = studio.ActiveCommandPalette;
            Check( palette is not null && palette.IsVisible );
            palette!.Query.Text = "export";
            Dispatcher.UIThread.RunJobs();
            var result = palette.Results.Items.OfType<CommandMatch>().Single( c => c.Id == "export" );
            Check( result.DisabledReason is not null );
            palette.Results.SelectedItem = result;
            palette.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Dispatcher.UIThread.RunJobs();
            Check( palette.IsVisible && Find<TextBlock>( palette, "CommandHint" ).Text!.Contains( "revision EPUB" ) );
            palette.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape
            } );
            Dispatcher.UIThread.RunJobs();
            Check( studio.ActiveCommandPalette is null && !studio.Session.Dirty );
            studio.CloseTestSession();
        } );
        Test( "Command search runs a real content command and navigates to Inspector without losing three sources",
            () =>
        {
            var studio = StartupDemo();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Search draft" ) );
            var draft = buffer.Draft;
            var task = studio.ExecuteAsync( "command-search" );
            Dispatcher.UIThread.RunJobs();
            var palette = studio.ActiveCommandPalette!;
            palette.Query.Text = "footnotes";
            Dispatcher.UIThread.RunJobs();
            palette.Results.SelectedItem = palette.Results.Items.OfType<CommandMatch>().Single( c => c.Id == "compare-notes" );
            palette.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Pump( task );
            Check( studio.Session.Project.Options.Scope == TextScope.Footnotes && buffer.Modified && buffer.Draft == draft );
            Execute( studio, "three-way" );
            Check( !studio.InspectorHost.IsVisible );
            task = studio.ExecuteAsync( "command-search" );
            Dispatcher.UIThread.RunJobs();
            palette = studio.ActiveCommandPalette!;
            palette.Query.Text = "inspector";
            Dispatcher.UIThread.RunJobs();
            palette.Results.SelectedIndex = 0;
            palette.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Pump( task );
            Check( studio.InspectorHost.IsVisible && studio.State.ThreeWay && studio.State.InspectorPinned && ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 5 );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.InspectorHost.IsVisible && buffer.Draft == draft );
            studio.CloseTestSession();
        } );

        Test( "EPUB export protects every live input before applying pending drafts",
            () =>
        {
            var directory = Path.Combine( temp, "export-inputs" );
            Directory.CreateDirectory( directory );
            var original = Path.Combine( directory, "original.epub" );
            var revision = Path.Combine( directory, "revision.epub" );
            var pdf = Path.Combine( directory, "scan.epub" );
            File.Copy( Path.Combine( root, "samples/revision.epub" ), original );
            File.Copy( original, revision );
            File.Copy( Path.Combine( root, "samples/source.pdf" ), pdf );
            var studio = OpenBooks( Task.Run( () => Book.LoadAsync( original ) ).GetAwaiter().GetResult(),
                Task.Run( () => Book.LoadAsync( revision ) ).GetAwaiter().GetResult() );
            Pump( studio.LoadLivePdfAsync( File.ReadAllBytes( pdf ), "scan.pdf", sourcePath: pdf ) );
            var projectPath = Path.Combine( directory, "project.epub" );
            Pump( studio.SaveProjectToAsync( projectPath ) );
            var paths = new[] { original, revision, pdf, projectPath };
            var before = paths.Select( File.ReadAllBytes ).ToArray();
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Protected draft" ) );
            var draft = buffer.Draft;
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
                Check( rejected && buffer.Modified && buffer.Draft == draft );
            }
            for ( var i = 0; i < paths.Length; i ++ )
            {
                Check( File.ReadAllBytes( paths[ i ] ).SequenceEqual( before[ i ] ) );
            }

            studio.CloseTestSession();
        } );
        Test( "EPUB export writes a revision copy and malformed drafts cannot reach the destination",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Exported draft" ) );
            var path = Path.Combine( temp, "reviewed-copy.epub" );
            Pump( studio.ExportRevisionToAsync( path ) );
            var loaded = Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
            Check( loaded.GetDocumentSource( "book.xhtml" ).Contains( "Exported draft" ) && !buffer.Modified && studio.Session.Dirty );
            Check( studio.Session.Project.After!.SourcePath == Path.Combine( root, "samples/revision.epub" ) );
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
            Check( rejected && buffer.Modified && buffer.Draft == invalid && File.ReadAllBytes( path ).SequenceEqual( bytes ) );
            studio.CloseTestSession();
        } );

        Test( "File commands follow live inputs, invalid drafts and export validation",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Check( studio.Commands[ "save" ].All( c => !c.IsEnabled ) && studio.Commands[ "export" ].All( c => !c.IsEnabled ) );
            var sample = Path.Combine( root, "samples/revision.epub" );
            Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadAsync( sample ) ).GetAwaiter().GetResult() ) );
            Check( studio.Commands[ "save" ].All( c => c.IsEnabled ) && studio.Commands[ "export" ].All( c => !c.IsEnabled ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Task.Run( () => Book.LoadAsync( sample ) ).GetAwaiter().GetResult() ) );
            Check( studio.Commands[ "export" ].All( c => c.IsEnabled && c.Classes.Contains( "studio-primary" ) ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var valid = buffer.Draft;
            studio.Session.UpdateDraft( buffer, "<html><broken>" );
            Check( studio.Commands[ "save" ].All( c => !c.IsEnabled ) && studio.Commands[ "export" ].All( c => !c.IsEnabled ) );
            Check( studio.Commands[ "save" ].All( c => Avalonia.Automation.AutomationProperties.GetHelpText( c )?.Contains( "book.xhtml" ) == true ) );
            studio.Session.UpdateDraft( buffer, valid.Replace( "</body>", "<script>void(0)</script></body>" ) );
            Check( studio.Commands[ "save" ].All( c => c.IsEnabled ) && studio.Commands[ "export" ].All( c => c.IsEnabled ) );
            Execute( studio, "apply-drafts" );
            Check( buffer.Modified && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == valid,
                "A typed executable element bypassed the active profile" );
            Check( studio.GlobalStatus.Text?.Contains( "<script>", StringComparison.Ordinal ) == true,
                "The profile refusal did not name the executable element" );
            studio.Session.UpdateDraft( buffer, valid );
            Check( studio.Commands[ "export" ].All( c => c.IsEnabled ) );

            var existing = Sample( "revision.epub" );
            Pump( existing.ReplaceDocumentSourceAsync( "book.xhtml", valid.Replace( "</body>", "<script>void(0)</script></body>", StringComparison.Ordinal ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, existing ) );
            Check( studio.Commands[ "save" ].All( c => c.IsEnabled ) && studio.Commands[ "export" ].All( c => !c.IsEnabled ),
                "Committed validation errors did not block Export independently of Save" );
            Check( studio.SearchCommandsFor( "export" ).Single( c => c.Id == "export" ).DisabledReason == UiText.ValidationExportBlocked );
            studio.CloseTestSession();
        } );
        Test( "Blocked Save and Export navigate inactive invalid drafts without applying any source or writing files",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var bytes = Snapshot( book );
            var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            var valid = first.Draft;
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
            studio.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.S,
                KeyModifiers = KeyModifiers.Control
            } );
            Pump( studio.FileBlockNavigationTask );
            Check( studio.State.ActivePath == "second.xhtml" && studio.State.Editor == EditorView.Code && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectedText == "wrong" && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].IsKeyboardFocusWithin );
            Check( Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 1 && studio.GlobalStatus.Text!.Contains( "No files were written" ) && studio.GlobalStatus.Text.Contains( "second.xhtml" ) );
            Check( first.Draft == pending && second.Draft == bad && studio.Session.ChangeVersion == version && Preserved( book, bytes ) && saves == 0 && exports == 0 );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-design", "export" );
            Check( studio.State.ActivePath == "second.xhtml" && studio.GlobalStatus.Text!.Contains( "exporting" ) && second.Draft == bad && saves == 0 && exports == 0 );
            Check( studio.SearchCommandsFor( "blocking Save" ).Single().DisabledReason is null );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "show-blocking-error" );
            Check( studio.State.ActivePath == "second.xhtml" && first.Draft == pending && second.Draft == bad );
            var path = Path.Combine( temp, "invalid-blocked.bookproof" );
            try
            {
                Pump( studio.SaveProjectToAsync( path ) );
                throw new Exception( "Invalid project was saved" );
            }
            catch ( InvalidDataException )
            {
            }
            Check( !File.Exists( path ) && saves == 0 && first.Modified && second.Draft == bad && Preserved( book, bytes ) );
            studio.CloseTestSession();
        } );
        Test( "Blocked semantic Export navigates committed errors and profile failures without claiming a write",
            () =>
        {
            var book = NavigationBook();
            var source = book.GetDocumentSource( "second.xhtml" ).Replace( "</body>", "<p id='export-duplicate'>A</p><p id='export-duplicate'>B</p></body>" );
            Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            var studio = OpenRevision( book );
            Find<ComboBox>( studio, "StudioProblemFilter" ).SelectedIndex = 2;
            Execute( studio, "export" );
            Check( studio.State.ActivePath == "second.xhtml" && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectedText == "<p id='export-duplicate'>" && studio.GlobalStatus.Text!.Contains( "Export blocked" ) && studio.GlobalStatus.Text.Contains( "No files were written" ) );
            Check( Find<ComboBox>( studio, "StudioProblemFilter" ).SelectedIndex == 1 && Find<ListBox>( studio, "StudioProblems" ).SelectedItem is InspectionRow { Severity: "Error" } );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = Without( profile.AllowedElements, "p" )
            } );
            Execute( studio, "export" );
            Check( studio.GlobalStatus.Text!.Contains( "stale" ) && studio.GlobalStatus.Text.Contains( "No files were written" ) );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = null!
            } );
            Execute( studio, "validation", "export" );
            Check( studio.GlobalStatus.Text!.Contains( "Validation failed" ) && Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 1 && !studio.Session.HasDrafts );
            studio.Session.ChangeValidationProfile( new ValidationProfile
            {
                BlockExportOnErrors = false
            } );
            Execute( studio, "validation" );
            Check( studio.SearchCommandsFor( "blocking Save" ).Single().DisabledReason is not null );
            studio.CloseTestSession();
        } );
        Test( "Busy export locks input and defers closing without losing a late draft",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Export snapshot" ) );
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.Files.WriteRevision = async ( book, path, inputs ) =>
                    {
                        entered.SetResult();
                        await release.Task;
                        await EpubExport.WriteCopyAsync( book, path, inputs );
                    };
            var path = Path.Combine( temp, "busy-export.epub" );
            var exporting = studio.ExportRevisionToAsync( path );
            Pump( entered.Task );
            Check( !studio.DocumentHost.IsEnabled && studio.Commands[ "save" ].All( c => !c.IsEnabled ) && studio.Commands[ "export" ].All( c => !c.IsEnabled ) );
            Check( studio.Commands[ "export" ].All( c => Avalonia.Automation.AutomationProperties.GetName( c ) == "Exporting…" ) );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "Export snapshot", "Late export draft" ) );
            Execute( studio, "mode-compare" );
            Check( studio.State.Mode == WorkMode.Edit );
            var rejected = false;
            try
            {
                Pump( studio.SaveProjectToAsync( Path.Combine( temp, "export-busy.bookproof" ) ) );
            }
            catch ( InvalidOperationException )
            {
                rejected = true;
            }
            Check( rejected );
            var confirms = 0;
            studio.Answers.Unsaved = () =>
                    {
                        confirms ++;
                        return Task.FromResult( ConfirmationChoice.Cancel );
                    };
            studio.Close();
            Dispatcher.UIThread.RunJobs();
            Check( studio.IsVisible && confirms == 0 );
            release.SetResult();
            Pump( exporting );
            var exported = Task.Run( () => Book.LoadAsync( path ) ).GetAwaiter().GetResult();
            Check( exported.GetDocumentSource( "book.xhtml" ).Contains( "Export snapshot" ) && !exported.GetDocumentSource( "book.xhtml" ).Contains( "Late export draft" ) );
            Check( studio.IsVisible && confirms == 1 && studio.DocumentHost.IsEnabled && buffer.Modified && buffer.Draft.Contains( "Late export draft" ) && studio.Session.Dirty );
            Check( studio.Commands[ "export" ].All( c => c.IsEnabled ) && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].IsKeyboardFocusWithin );
            studio.CloseTestSession();
        } );
        Test( "Export failure retains output and shows an accessible retry state until success",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            studio.Session.MarkSaved();
            var path = Path.Combine( temp, "retry-export.epub" );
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
            Check( failed && File.ReadAllText( path ) == "Previous exported copy" && studio.DocumentHost.IsEnabled && !studio.Session.Dirty );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.Commands[ "export" ].All( c => c.IsEnabled && c.Classes.Contains( "studio-file-error" ) && Avalonia.Automation.AutomationProperties.GetName( c ) == "Retry export" ) );
            Check( studio.Commands[ "export" ].All( c => Avalonia.Automation.AutomationProperties.GetHelpText( c )?.Contains( "Export target is unavailable" ) == true ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.UpdateLayout();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "file-command-error.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.Files.WriteRevision = null;
            Pump( studio.ExportRevisionToAsync( path ) );
            Check( studio.Commands[ "export" ].All( c => !c.Classes.Contains( "studio-file-error" ) && Avalonia.Automation.AutomationProperties.GetName( c ) == "Export EPUB" ) );
            Check( !studio.Session.Dirty && File.ReadAllBytes( path ).Take( 2 ).SequenceEqual( new byte[] { 0x50, 0x4b } ) );
            studio.CloseTestSession();
        } );

        Test( "Book explorer lists every resource and exposes original roles and real source navigation",
            () =>
        {
            var book = Sample( "revision.epub" );
            book.Resources[ "cover.png" ] = [ 0xff, 0x89, 0 ];
            book.Resources[ "body.woff2" ] = [ 0xff, 0x80 ];
            book.Resources[ "reader.css" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "p { color: blue; }" ) ];
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Pump( studio.LoadBookAsync( BookSide.Original, Task.Run( () => Book.LoadBytesAsync( "baseline.epub", book.ExportBytesAsync().GetAwaiter().GetResult() ) ).GetAwaiter().GetResult() ) );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            var nodes = TreeNodes( tree ).ToArray();
            var files = nodes.Where( n => n.Tag is ExplorerResource || n.Tag is DocumentLocation { SourceOffset: null } ).ToArray();
            Check( files.Length == book.Resources.Count * 2 && files.Select( n => n.Tag ).Distinct().Count() == files.Length );
            foreach ( var group in Enum.GetValues<ResourceGroup>() )
            {
                Check( nodes.Any( n => Equals( n.Tag, "Revision:group:" + group ) ) );
            }

            Check( nodes.Where( n => n.Tag is ExplorerResource { Side: BookSide.Original } || n.Tag is DocumentLocation { Side: BookSide.Original, SourceOffset: null } ).All( n => Avalonia.Automation.AutomationProperties.GetName( n )?.Contains( "Read-only" ) == true ) );
            tree.SelectedItem = nodes.Single( n => n.Tag is DocumentLocation { Side: BookSide.Revision, Path: "reader.css", SourceOffset: null } );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActivePath == "reader.css" && studio.State.Editor == EditorView.Code && !studio.Views[ BookSide.Revision ].Editors[ "reader.css" ].IsReadOnly && studio.Views[ BookSide.Revision ].Editors[ "reader.css" ].SyntaxHighlighting.Name == "CSS" );
            var folder = TreeNodes( tree ).Single( n => Equals( n.Tag, "Revision:group:Styles" ) );
            Check( folder.IsExpanded );
            Pump( studio.RefreshLiveAsync() );
            Check( TreeNodes( tree ).Single( n => Equals( n.Tag, "Revision:group:Styles" ) ).IsExpanded );
            studio.CloseTestSession();
        } );
        Test( "Book explorer binary inspection and failed text opening preserve the current editor and drafts",
            () =>
        {
            var book = Sample( "revision.epub" );
            book.Resources[ "cover.png" ] = [ 0xff, 0x89, 0 ];
            book.Resources[ "invalid.css" ] = [ 0xff, 0xff ];
            var studio = OpenRevision( book );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Explorer draft" ) );
            var draft = buffer.Draft;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerResource { Side: BookSide.Revision, Path: "cover.png" } );
            Dispatcher.UIThread.RunJobs();
            var details = Find<SelectableTextBlock>( studio, "StudioResourceDetails" );
            Check( details.IsVisible && details.Text!.Contains( "image/png" ) && details.Text.Contains( "3 committed bytes" ) && studio.InspectorHost.IsVisible );
            Check( studio.State.ActivePath == "book.xhtml" && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && !studio.Session.Buffers.Any( b => b.Path == "cover.png" ) && buffer.Draft == draft );
            Pump( studio.RefreshLiveAsync() );
            Check( tree.SelectedItem is TreeViewItem { Tag: ExplorerResource { Path: "cover.png" } } && details.IsVisible );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is DocumentLocation { Path: "invalid.css", SourceOffset: null } );
            Dispatcher.UIThread.RunJobs();
            Check( studio.GlobalStatus.Text!.StartsWith( "Could not open resource:" ) && studio.State.ActivePath == "book.xhtml" && buffer.Draft == draft && !studio.Session.Buffers.Any( b => b.Path == "invalid.css" ) );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                studio.UpdateLayout();
                studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "resource-explorer.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            studio.CloseTestSession();
        } );

        Test( "Explorer navigation reveals actual Design anchors in both flows and book scopes",
            () =>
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
                    tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Side: BookSide.Revision, Path: "second.xhtml", ElementId: "target-heading" } } );
                    Dispatcher.UIThread.RunJobs();
                    studio.UpdateLayout();
                    Check( studio.State.ActivePath == "second.xhtml" && studio.State.Scope == scope && studio.State.Flow == flow && studio.State.Editor == EditorView.Design );
                    var target = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Path: "second.xhtml", ElementId: "target-heading" } );
                    var scroll = target.GetVisualAncestors().OfType<ScrollViewer>().First();
                    var y = target.TranslatePoint( default, scroll )!.Value.Y;
                    Check( scroll.Offset.Y > 0 && y >= - 2 && y < scroll.Bounds.Height,
                        $"Design anchor stayed outside {flow}/{scope}: offset={scroll.Offset.Y}, y={y}, viewport={scroll.Bounds.Height}" );
                    Check( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId == "target-heading" && !studio.Session.Dirty && !studio.Session.HasDrafts );
                    studio.CloseTestSession();
                }
            }
        } );
        Test( "Explorer navigation resolves shifted draft anchors and refuses invalid source positions",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Editor = EditorView.Code;
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            var target = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: "target-heading" } } );
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "<body>", "<body><!-- moved source anchor -->\n" ) );
            var draft = buffer.Draft;
            tree.SelectedItem = target;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( editor.CaretOffset == draft.IndexOf( "<h2 id='target-heading'>", StringComparison.Ordinal ) && editor.IsKeyboardFocusWithin && buffer.Draft == draft && buffer.Modified );
            Check( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId == "target-heading" );
            editor.Text = "<html><broken>";
            editor.CaretOffset = 3;
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is DocumentLocation { Path: "second.xhtml", SourceOffset: null } );
            Dispatcher.UIThread.RunJobs();
            editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            editor.CaretOffset = 3;
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: "target-heading" } } );
            Dispatcher.UIThread.RunJobs();
            Check( editor.Text == "<html><broken>" && editor.CaretOffset == 3 && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && studio.GlobalStatus.Text!.Contains( "invalid source draft" ) );
            studio.CloseTestSession();
        } );
        Test( "Explorer navigation refreshes ambiguous draft headings before selecting a current source location",
            () =>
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
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "<body>", "<body><!-- inserted before duplicate headings -->" ) );
            var changed = buffer.Draft;
            tree.SelectedItem = target;
            Dispatcher.UIThread.RunJobs();
            Check( studio.GlobalStatus.Text!.Contains( "outline was refreshed" ) && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && buffer.Draft == changed );
            tree.SelectedItem = TreeNodes( tree ).Last( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: null }, Label: "h2 · Duplicate" } );
            Dispatcher.UIThread.RunJobs();
            Check( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].CaretOffset == changed.LastIndexOf( "<h2>Duplicate</h2>", StringComparison.Ordinal ) && buffer.Draft == changed );
            studio.CloseTestSession();
        } );

        Test( "Explorer navigation retains original bytes and opens auxiliary document anchors",
            () =>
        {
            var book = NavigationBook();
            var bytes = Snapshot( book );
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Original, book ) );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Side: BookSide.Original, Path: "second.xhtml", ElementId: "inline-anchor" } } );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( studio.State.ActiveSide == BookSide.Original && studio.State.ActivePath == "second.xhtml" && studio.Session.Open( BookSide.Original, "second.xhtml" ).ReadOnly );
            Check( studio.State.ViewFor( BookSide.Original, "second.xhtml" ).Position?.ElementId == "inline-anchor" && Preserved( book, bytes ) );
            studio.State.Scope = BookViewScope.EntireEpub;
            Pump( studio.RefreshLiveAsync() );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Side: BookSide.Revision, Path: "nav.xhtml", ElementId: "toc-heading" } } );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( studio.State.ActiveSide == BookSide.Revision && studio.State.ActivePath == "nav.xhtml" && studio.State.Scope == BookViewScope.EntireEpub && studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Position?.ElementId == "toc-heading" );
            studio.CloseTestSession();
        } );
    }
}
