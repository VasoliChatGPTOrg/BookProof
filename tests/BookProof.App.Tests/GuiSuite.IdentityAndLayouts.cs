using Avalonia.LogicalTree;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void IdentityAndLayouts()
    {
        // Introduced by 51f56cb2 "Persist open document state and validate versioned project review data" (no issue
        // cited): the versioned workspace restores open HTML and CSS tabs and inactive selections, then clears only
        // replaced-book tabs. Issue #503 (TD-56): the save, close and reopen call ReopenAfterClosing, so renaming the
        // temp folder member to TempDirectory leaves no copied block.
        Test( "Versioned workspace restores independent open HTML CSS tabs and inactive selections then clears only replaced-book tabs",
            () =>
        {
            var seed = new EditingSession( new ReviewProject
            {
                After = NavigationBook()
            } );
            Pump( seed.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
            {
                Properties = new()
                {
                    [ "font-size" ] = "12pt"
                }
            } ) );
            var book = seed.Project.After!;
            var css = book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
            var original = NavigationBook();
            var bytes = Snapshot( book );
            var studio = OpenBooks( original, book );
            Execute( studio, "current-html" );
            studio.State.OpenDocuments[ BookSide.Revision ] = [ "nav.xhtml", css, "book.xhtml", "nav.xhtml", "missing.xhtml" ];
            studio.State.OpenDocuments[ BookSide.Original ] = [ "second.xhtml", "book.xhtml" ];
            studio.State.ViewFor( BookSide.Revision, "nav.xhtml" ).Editor = EditorView.Code;
            Pump( studio.RefreshLiveAsync() );
            string[] Tabs( StudioWindow window ) => window.State.OpenDocumentPathsFor( window.State.ActiveSide, window.Session.BookFor( window.State.ActiveSide )! ).ToArray();
            Check( Tabs( studio ).SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) );
            studio.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            var nav = studio.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ];
            nav.Select( 12, 4 );
            nav.TextArea.Focus();
            studio.ActivateBookSource( BookSide.Revision, css );
            Pump( studio.RefreshLiveAsync() );
            Check( !studio.Views[ BookSide.Revision ].Editors[ css ].IsReadOnly && Tabs( studio ).Contains( "nav.xhtml" ) );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            Check( Tabs( studio ).SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) );
            var reopened = ReopenAfterClosing( studio, "versioned-open-documents.bookproof" );
            Check( Tabs( reopened ).SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) && reopened.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) );
            reopened.ActivateBookSource( BookSide.Revision, "nav.xhtml" );
            Pump( reopened.RefreshLiveAsync() );
            Check( Tabs( reopened ).SequenceEqual( new[] { "nav.xhtml", css, "book.xhtml" } ) && reopened.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].SelectionStart == 12 && reopened.Views[ BookSide.Revision ].Editors[ "nav.xhtml" ].SelectionLength == 4 && bytes.All( r => reopened.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            Pump( reopened.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Check( Tabs( reopened ).SequenceEqual( new[] { "book.xhtml", "second.xhtml" } ) && reopened.State.OpenDocuments[ BookSide.Original ].SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) );
            reopened.CloseTestSession();
        } );

        Test( "Accessible command names identify active Code Design and Split independently of tooltips and name focused source owners",
            () =>
        {
            var studio = OpenStudio();
            Check( new[] { "view-code", "view-design", "view-split" }.SelectMany( id => studio.Commands[ id ] ).All( control => !Avalonia.Automation.AutomationProperties.GetName( control )!.Contains( "(active)" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            foreach ( var view in new[] { EditorView.Code, EditorView.Split, EditorView.Design } )
            {
                Pump( studio.ExecuteAsync( "view-" + view.ToString().ToLowerInvariant() ) );
                foreach ( var candidate in new[] { EditorView.Code, EditorView.Split, EditorView.Design } )
                {
                    foreach ( var control in studio.Commands[ "view-" + candidate.ToString().ToLowerInvariant() ].OfType<Button>() )
                    {
                        ToolTip.SetTip( control, null );
                        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( control );
                        Check( peer.GetName() == candidate + " view" + ( candidate == view ? " (active)" : "" ) && peer.GetHelpText().Contains( "preserve drafts" ) && peer.GetHelpText().Contains( "Active view." ) == ( candidate == view ) );
                    }
                }
                if ( view != EditorView.Design )
                {
                    var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
                    var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( editor );
                    var area = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( editor.TextArea );
                    Check( peer.GetName() == "Revision source code · book.xhtml · Editable draft" && area.GetName() == peer.GetName() );
                }
            }
            studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
            Execute( studio, "view-code" );
            Check( Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ] ).GetName().Contains( "Read-only" ) );
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "accessible-scan.pdf" ) );
            Execute( studio, "three-way" );
            studio.ActivatePdfSource();
            Check( new[] { "view-code", "view-design", "view-split" }.SelectMany( id => studio.Commands[ id ] ).All( control => !control.IsVisible && !Avalonia.Automation.AutomationProperties.GetName( control )!.Contains( "(active)" ) ) );
            studio.CloseTestSession();
        } );
        Test( "Accessible icon commands retain meaningful automation peer names with tooltips removed across ribbon panels and live PDF controls",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            var count = 0;
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                foreach ( var index in Enumerable.Range( 1, studio.Ribbon.Items.Count - 1 ) )
                {
                    Pump( studio.ExecuteAsync( theme ) );
                    studio.Ribbon.SelectedIndex = index;
                    studio.UpdateLayout();
                    Dispatcher.UIThread.RunJobs();
                    var commands = studio.Commands.Values.SelectMany( controls => controls ).OfType<Button>().ToHashSet();
                    foreach ( var button in studio.GetVisualDescendants().OfType<Button>().Where( button => commands.Contains( button ) && button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Any() ) )
                    {
                        ToolTip.SetTip( button, null );
                        var peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement( button );
                        var name = peer.GetName();
                        Check( !string.IsNullOrWhiteSpace( name ) && name.Length >= 3, $"Unnamed icon command {button.Tag ?? button.Name ?? button.GetType().Name}" );
                        count ++;
                    }
                }
            }

            Check( count >= 40, "Too few live icon controls were audited" );
            studio.CloseTestSession();
        } );

        Test( "Document states expose active sources read-only roles and dirty invalid drafts without changing inputs or losing selection",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var revision = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
            studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;
            Execute( studio, "view-code" );
            Border Header( BookSide side ) => SourceHeader( studio, side );
            studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ].TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
            Check( Header( BookSide.Original ).Classes.Contains( "studio-active-source" ) && !Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) && Header( BookSide.Original ).Classes.Contains( "studio-read-only" ) );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( Header( BookSide.Original ) )!.Contains( "Active source" ) );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.TextArea.Focus();
            editor.Select( 12, 4 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            studio.Session.UpdateDraft( buffer, source + "<!-- visible draft -->" );
            var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is BookSide.Revision );
            Check( tab.Classes.Contains( "studio-draft" ) && ( ( TextBlock ) tab.Header! ).Text!.EndsWith( " ●", StringComparison.Ordinal ) && Avalonia.Automation.AutomationProperties.GetHelpText( tab )!.Contains( "Unapplied draft" ) );
            var sibling = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            Check( Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) && Header( BookSide.Revision ).BorderThickness.Bottom == 2 && Header( BookSide.Revision ).Classes.Contains( "studio-read-only" ) == false,
                $"Active revision classes {string.Join( ",", Header( BookSide.Revision ).Classes )}, border {Header( BookSide.Revision ).BorderThickness}" );
            Check( tab.Classes.Contains( "studio-draft" ) && Avalonia.Automation.AutomationProperties.GetHelpText( tab )!.Contains( "Invalid unapplied draft" ) );
            Execute( studio, "undo" );
            Check( buffer.Draft == source && sibling.Draft == "<invalid" && tab.Classes.Contains( "studio-draft" ) && editor.SelectionStart == 12 && editor.SelectionLength == 4 );
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "state-scan.pdf" ) );
            Execute( studio, "three-way" );
            studio.ActivatePdfSource();
            var pdf = studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == "StudioPdfSourceHeader" );
            Check( pdf.Classes.Contains( "studio-active-source" ) && pdf.Classes.Contains( "studio-read-only" ) && !Header( BookSide.Revision ).Classes.Contains( "studio-active-source" ) );
            Check( Preserved( original, bytes ) && sibling.Draft == "<invalid" && buffer.Draft == source );
            studio.CloseTestSession();
        } );
        Test( "Document states keep keyboard focus selected tabs and hover distinct in both themes",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                foreach ( var text in studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>() )
                {
                    foreach ( var run in text.Inlines?.OfType<Run>() ?? [] )
                    {
                        if ( run.Background is null )
                        {
                            Check( Equals( run.Foreground, text.Foreground ), $"Paper text color changed under {theme}: run {run.Foreground}, paragraph {text.Foreground}" );
                        }
                    }
                }

                var tab = studio.DocumentTabs.Items.OfType<TabItem>().First();
                Check( tab.Focus( NavigationMethod.Tab ) );
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                var outline = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "FocusOutline" );
                var line = tab.GetVisualDescendants().OfType<Border>().Single( border => border.Name == "SelectionLine" );
                Check( outline.IsVisible && outline.BorderThickness.Left == 2 && line.IsVisible, "Keyboard focus outline and selected-tab line were not distinct" );
                var command = studio.Commands[ "search-everywhere" ].OfType<Button>().Single();
                Check( command.Focus( NavigationMethod.Tab ) );
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                Check( command.BorderThickness.Left == 2 && !outline.IsVisible && line.IsVisible, "Moving keyboard focus removed selection or retained the old outline" );
                var other = studio.DocumentTabs.Items.OfType<TabItem>().Last();
                var point = other.TranslatePoint( new( other.Bounds.Width / 2, other.Bounds.Height / 2 ), studio )!.Value;
                studio.MouseMove( point );
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                Check( other.IsPointerOver && !other.IsSelected && other.Background is Avalonia.Media.ISolidColorBrush, "Hover did not remain separate from selection" );
                PumpPosition( studio );
                foreach ( var visual in studio.GetVisualDescendants() )
                {
                    visual.InvalidateVisual();
                }

                studio.InvalidateVisual();
                Dispatcher.UIThread.RunJobs();
                studio.UpdateLayout();
                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
                {
                    Directory.CreateDirectory( captures );
                    studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "document-states-" + theme + ".png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
                }
            }
            studio.CloseTestSession();
        } );

        // Issue #181 (DIFF-14): comparison decorations stay apart from source and semantic formatting and are never
        // written as book markup; this protects that separation through source formatting, Save and EPUB export. Issue
        // #503 (TD-56): the project save and the EPUB export go through SaveAndExport, so renaming the temp folder
        // member to TempDirectory leaves no copied block.
        Test( "Comparison decorations remain view-only through source formatting semantic author markup Save and EPUB export",
            () =>
        {
            var studio = OpenStudio();
            var before = NavigationBook();
            var after = NavigationBook();
            const string author = "<p  id = 'author-underline' style = 'text-decoration: underline'>Author underline <s>author strike</s> <strong>author emphasis</strong></p>";
            var first = before.GetDocumentSource( "book.xhtml" ).Replace( "</body>", author + "</body>" );
            var second = first.Replace( "judgement of taste", "judgment of taste" );
            Pump( before.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
            Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", second ) );
            var original = Snapshot( before );
            Pump( studio.LoadBookAsync( BookSide.Original, before ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
            ChangeProfile( studio, profile => profile with
            {
                AllowInlineStyles = true
            } );
            var runs = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().SelectMany( text => text.Inlines?.OfType<Run>() ?? [] ).ToArray();
            Check( runs.Any( run => run.TextDecorations == Avalonia.Media.TextDecorations.Strikethrough ) && runs.Any( run => run.TextDecorations == Avalonia.Media.TextDecorations.Underline ) );
            var baseline = Snapshot( after );
            foreach ( var command in new[]
            {
                "theme-dark",
                "paper-theme",
                "view-split",
                "view-code",
                "view-design",
                "reviewed",
                "mode-edit",
                "mode-compare"
            } )
            {
                Pump( studio.ExecuteAsync( command ) );
            }

            Check( !studio.Session.HasDrafts && baseline.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && Preserved( before, original ),
                "A view or review command serialized decorations" );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var text = buffer.Draft;
            Execute( studio, "format-source" );
            Check( buffer.Modified && buffer.Draft != text && buffer.Draft.Contains( "author-underline" ) && buffer.Draft.Contains( "text-decoration: underline" ) && buffer.Draft.Contains( "<s>author strike</s>" ) && buffer.Draft.Contains( "<strong>author emphasis</strong>" ) );
            var formatted = buffer.Draft;
            Execute( studio, "undo" );
            Check( buffer.Draft == text );
            Execute( studio, "redo" );
            Check( buffer.Draft == formatted );
            Execute( studio, "apply-drafts" );
            Check( !studio.Session.HasDrafts );
            var applied = studio.Session.Project.After!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            foreach ( var command in new[]
            {
                "view-design",
                "theme-light",
                "paper-theme",
                "reviewed",
                "view-split"
            } )
            {
                Pump( studio.ExecuteAsync( command ) );
            }

            var ( restored, exported ) = SaveAndExport( studio, "decoration-isolation" );
            Check( applied.Count == restored.After!.Resources.Count && applied.Count == exported.Resources.Count && applied.All( r => restored.After.Resources[ r.Key ].SequenceEqual( r.Value ) && exported.Resources[ r.Key ].SequenceEqual( r.Value ) && studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ),
                "Saved or exported book bytes contain view decorations" );
            Check( original.All( r => before.Resources[ r.Key ].SequenceEqual( r.Value ) && restored.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            Check( exported.GetDocumentSource( "book.xhtml" ).Contains( "text-decoration: underline" ) && exported.GetDocumentSource( "book.xhtml" ).Contains( "<s>author strike</s>" ) );
            studio.CloseTestSession();
        } );

        Test( "Comparison normalization options update checked states and actual committed diffs while preserving draft selections and source bytes",
            () =>
        {
            var studio = OpenStudio();
            var before = NavigationBook();
            var after = NavigationBook();
            var baseline = before.GetDocumentSource( "book.xhtml" );
            var changed = baseline.Replace( "judgement of taste", "judge\u00adment  of taste" );
            Check( changed != baseline );
            Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", changed ) );
            var original = Snapshot( before );
            Pump( studio.LoadBookAsync( BookSide.Original, before ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
            Execute( studio, "view-code" );
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 0 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- options preserve draft -->" );
            var other = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( other, "<invalid" );
            var draft = buffer.Draft;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Select( 12, 4 );
            editor.TextArea.Focus();
            var scope = studio.State.Scope;
            var flow = studio.State.Flow;
            MenuItem Option( string command ) => ComparisonOption( studio, command );
            Check( Option( "ignore-whitespace" ).IsChecked && Option( "ignore-soft-hyphens" ).IsChecked && !Option( "include-hidden" ).IsChecked && Option( "ignore-soft-hyphens" ).ToggleType == MenuItemToggleType.CheckBox );
            Option( "ignore-soft-hyphens" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( Find<MenuItem>( studio, "StudioComparisonOptions" ).Header!.ToString()!.Contains( "Custom" ) );
            Check( !studio.Session.Project.Options.IgnoreSoftHyphens && !Option( "ignore-soft-hyphens" ).IsChecked && list.ItemCount > 0 );
            Execute( studio, "ignore-soft-hyphens" );
            Check( list.ItemCount == 0 );
            Execute( studio, "ignore-whitespace" );
            Check( !studio.Session.Project.Options.IgnoreWhitespace && !Option( "ignore-whitespace" ).IsChecked && list.ItemCount > 0 );
            Execute( studio, "ignore-whitespace" );
            Check( list.ItemCount == 0 && Option( "ignore-whitespace" ).IsChecked );
            editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( editor.SelectionStart == 12 && editor.SelectionLength == 4 && buffer.Draft == draft && other.Draft == "<invalid" && other.Modified && before.Resources.All( r => r.Value.SequenceEqual( original[ r.Key ] ) ) && after.GetDocumentSource( "book.xhtml" ) == changed && studio.State.Scope == scope && studio.State.Flow == flow );
            var help = Avalonia.Automation.AutomationProperties.GetHelpText( Find<MenuItem>( studio, "StudioComparisonOptions" ) )!;
            Check( help.Contains( "Ignore whitespace: On" ) && help.Contains( "Ignore soft hyphens: On" ) && help.Contains( "pending drafts are not compared" ) && help.Contains( "Hidden text: Excluded" ) );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( Option( "ignore-soft-hyphens" ) )!.Contains( "U+00AD" ) );
            studio.CloseTestSession();
        } );
        Test( "Comparison, Find, Explorer and review labels come from the UI catalog and one command table",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            MenuItem Option( string command ) => ComparisonOption( studio, command );
            var options = Find<MenuItem>( studio, "StudioComparisonOptions" );
            foreach ( var ( command, label, caption ) in new[]
            {
                ( "compare-notes", UiText.FootnotesAndEndnotes, UiText.OptionsNotes ),
                ( "compare-all", UiText.MainTextAndFootnotes, UiText.OptionsAllText ),
                ( "compare-main", UiText.MainText, UiText.Options2 )
            } )
            {
                Check( Option( command ).Header as string == label );
                Execute( studio, command );
                Check( options.Header as string == caption + " ▾", "Scope caption for " + command + " was " + options.Header );
                Check( new[] { "compare-main", "compare-notes", "compare-all" }.All( other => Option( other ).IsChecked == ( other == command ) ) );
            }

            foreach ( var ( command, label, help ) in new[]
            {
                ( "ignore-whitespace", UiText.IgnoreWhitespace, UiText.IgnoreWhitespaceHelp ),
                ( "ignore-soft-hyphens", UiText.IgnoreSoftHyphens, UiText.IgnoreSoftHyphensHelp ),
                ( "include-hidden", UiText.IncludeHiddenText, UiText.IncludeHiddenTextHelp )
            } )
            {
                Check( Option( command ).Header as string == label && Avalonia.Automation.AutomationProperties.GetHelpText( Option( command ) ) == help );
            }

            Execute( studio, "include-hidden" );
            Check( options.Header as string == UiText.Options2 + UiText.CustomOptionsSuffix + " ▾" );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( options ) == UiText.Format( UiText.ComparisonOptionsSummary, UiText.MainText, UiText.On, UiText.On, UiText.Included ) );
            Execute( studio, "include-hidden" );

            Check( Find<MenuItem>( studio, "StudioFindMatchCase" ).Header as string == UiText.MatchCase && Find<MenuItem>( studio, "StudioFindRegex" ).Header as string == UiText.RegularExpressionDotNet );
            Check( Avalonia.Automation.AutomationProperties.GetHelpText( Find<Button>( studio, "StudioFindOptions" ) )!.Contains( SourceSearch.RegexTimeout.TotalMilliseconds + " ms", StringComparison.Ordinal ),
                "Find help diverged from the regex timeout" );

            var nodes = Find<TreeView>( studio, "StudioBookTree" ).GetLogicalDescendants().OfType<TreeViewItem>().Select( item => item.Header as string ?? "" ).ToArray();
            Check( nodes.Any( header => header.StartsWith( BookSide.Original + " · ", StringComparison.Ordinal ) && header.EndsWith( UiText.ReadOnlySuffix, StringComparison.Ordinal ) ) );
            Check( nodes.Any( header => header.StartsWith( UiText.PackageAndNavigation + " (", StringComparison.Ordinal ) ) && nodes.Any( header => header.StartsWith( UiText.TextResources + " (", StringComparison.Ordinal ) ) );

            var reviewed = studio.Commands[ "reviewed" ].OfType<Button>().First();
            Check( Avalonia.Automation.AutomationProperties.GetName( reviewed ) == UiText.MarkReviewed );
            Execute( studio, "reviewed" );
            Check( Avalonia.Automation.AutomationProperties.GetName( reviewed ) == UiText.MarkPending, "Review toggle did not offer the pending state" );

            string[] tones = [ "studio-accent-command", "studio-success-command", "studio-danger-command" ];
            bool Toned( string command, params string[] expected )
            {
                var buttons = studio.Commands[ command ].OfType<Button>().ToArray();
                return buttons.Length > 0 && buttons.All( button => button.Classes.Intersect( tones ).SequenceEqual( expected ) );
            }
            Check( Toned( "reviewed", tones[ 0 ] ) && Toned( "accept", tones[ 1 ] ) && Toned( "open-pdf", tones[ 2 ] ) && Toned( "export" ),
                "A placed command lost or gained the tone of its definition" );
            studio.CloseTestSession();
        } );
        // Introduced by 2cdf9ebe "Wire explicit persistent semantic comparison options" (no issue cited):
        // normalization, hidden content and footnote scope stay explicit, independent and portable through a saved
        // project. Issue #503 (TD-56): the save, close and reopen call ReopenAfterClosing, so renaming the temp folder
        // member to TempDirectory leaves no copied block.
        Test( "Comparison normalization hidden content and footnote scope stay explicit independent and portable",
            () =>
        {
            var studio = OpenStudio();
            var before = NavigationBook();
            var after = NavigationBook();
            var source = before.GetDocumentSource( "book.xhtml" );
            var first = source.Replace( "</head>", "<style>.comparison-hidden{display:none}</style></head>" ).Replace( "</body>", "<p class='comparison-hidden'>Hidden original</p><script>ignored original</script></body>" );
            var second = first.Replace( "Hidden original", "Hidden revision" ).Replace( "ignored original", "ignored revision" );
            Pump( before.ReplaceDocumentSourceAsync( "book.xhtml", first ) );
            Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", second ) );
            Pump( studio.LoadBookAsync( BookSide.Original, before ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, after ) );
            var list = Find<ListBox>( studio, "StudioChanges" );
            Check( list.ItemCount == 0 );
            Execute( studio, "include-hidden" );
            Check( studio.Session.Project.Options.IncludeHidden && MenuChecked( studio, "include-hidden" ) && list.ItemCount > 0 && list.Items.OfType<TextChange>().All( change => !change.BeforeText.Contains( "ignored" ) && !change.AfterText.Contains( "ignored" ) ) );
            Execute( studio, "compare-notes" );
            Check( studio.Session.Project.Options.Scope == TextScope.Footnotes && studio.Session.Project.Options.IncludeHidden && list.ItemCount == 0 );
            Execute( studio, "compare-all" );
            Check( list.ItemCount > 0 && studio.Session.Project.Options.IncludeHidden );
            Execute( studio, "ignore-whitespace", "ignore-soft-hyphens" );
            var expected = studio.Session.Project.Options;
            var reopened = ReopenAfterClosing( studio, "comparison-normalization.bookproof" );
            Check( reopened.Session.Project.Options == expected && MenuChecked( reopened, "include-hidden" ) && CommandMenuItems( reopened, "ignore-whitespace" ).All( item => !item.IsChecked ) && !MenuChecked( reopened, "ignore-soft-hyphens" ) && Find<ListBox>( reopened, "StudioChanges" ).ItemCount > 0 );
            reopened.CloseTestSession();
        } );

        Test( "Comparison normalization unavailable inputs retain options without dirtying the empty workspace",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var expected = studio.Session.Project.Options;
            foreach ( var command in new[] { "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" } )
            {
                Check( CommandMenuItems( studio, command ).All( item => !item.IsEnabled ) );
                Pump( studio.ExecuteAsync( command ) );
                Check( studio.Session.Project.Options == expected && !studio.Session.Dirty && studio.GlobalStatus.Text!.Contains( "Open an original and revision" ) );
            }
            studio.CloseTestSession();
        } );

        Test( "Source pane identities show independent files and persistent readable roles across both sources renderers and PDF",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var revision = NavigationBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
            Execute( studio, "sync-manual" );
            TextBlock Label( BookSide side, string suffix ) => studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == $"Studio{side}Source{suffix}" );
            Border Heading( BookSide side ) => studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == $"Studio{side}SourceHeader" );
            foreach ( var command in new[] { "view-code", "view-split", "view-design" } )
            {
                Pump( studio.ExecuteAsync( command ) );
                Check( Label( BookSide.Original, "Role" ).Text == "Read-only" && Label( BookSide.Revision, "Role" ).Text == "Editable" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" && ShownResource( Label( BookSide.Revision, "File" ) ) == "book.xhtml" );
                Check( Avalonia.Automation.AutomationProperties.GetName( Heading( BookSide.Original ) ) == $"Original · {original.Name} · book.xhtml · Read-only" && Avalonia.Automation.AutomationProperties.GetHelpText( Heading( BookSide.Revision ) )!.Contains( "revision draft" ) );
            }
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Pump( studio.RefreshLiveAsync( false ) );
            Check( ShownResource( Label( BookSide.Revision, "File" ) ) == "second.xhtml" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" );
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- roles retain draft -->" );
            var draft = buffer.Draft;
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
            var bytes = SampleBytes( "source.pdf" );
            Pump( studio.LoadLivePdfAsync( bytes, "identity-scan.pdf" ) );
            Execute( studio, "three-way" );
            Check( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Count( item => item.Classes.Contains( "studio-source-role" ) ) == 3 && ShownResource( Label( BookSide.Revision, "File" ) ) == "second.xhtml" && ShownResource( Label( BookSide.Original, "File" ) ) == "book.xhtml" );
            foreach ( var theme in new[] { "theme-light", "theme-dark" } )
            {
                Pump( studio.ExecuteAsync( theme ) );
                ResizeStudio( studio, 980 );
                // Roles such as Draft are shorter than Read-only, so the check compares each role with its own text width.
                foreach ( var role in studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Where( item => item.Classes.Contains( "studio-source-role" ) ) )
                {
                    Check( role.IsEffectivelyVisible && role.Bounds.Width + 0.5 >= NaturalTextWidth( role ) && role.Bounds.Height > 10, $"The {role.Text} role was clipped at minimum width" );
                }

                if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
                {
                    Directory.CreateDirectory( captures );
                    studio.CaptureRenderedFrame()?.Save( Path.Combine( captures, "source-identities-" + theme + ".png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
                }
            }
            Check( buffer.Draft == draft && buffer.Modified && Preserved( original, baseline ) && studio.Session.Project.PdfContent.SequenceEqual( bytes ) );
            studio.CloseTestSession();
        } );
        Test( "Source pane Revision metadata and CSS resources are editable and identities survive repeated pane rebuilds",
            () =>
        {
            var seed = new EditingSession( new ReviewProject
            {
                After = NavigationBook()
            } );
            Pump( seed.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
            {
                Properties = new()
                {
                    [ "font-size" ] = "12pt"
                }
            } ) );
            var book = seed.Project.After!;
            var path = book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
            var studio = OpenBooks( NavigationBook(), book );
            studio.ActivateBookSource( BookSide.Revision, path );
            Pump( studio.RefreshLiveAsync( false ) );
            var source = studio.Views[ BookSide.Revision ].Editors[ path ];
            Check( !source.IsReadOnly && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceRole" ).Text == UiText.Editable );
            foreach ( var resource in new[] { "book.xhtml", "second.xhtml", book.PackagePath!, "book.xhtml" } )
            {
                studio.ActivateBookSource( BookSide.Revision, resource );
                Pump( studio.RefreshLiveAsync( false ) );
                Check( studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceFile" ).Text!.EndsWith( resource, StringComparison.Ordinal ) && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == "StudioRevisionSourceRole" ).Text == UiText.Editable );
            }
            studio.CloseTestSession();
        } );

        Test( "Workspace layouts preserve valid and invalid drafts selections source views and custom panel slots",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            var book = NavigationBook();
            var bytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            studio.State.ViewFor( BookSide.Original, "book.xhtml" ).Editor = EditorView.Code;
            Execute( studio, "view-split" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- layout draft -->" );
            var sibling = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            var draft = buffer.Draft;
            var version = studio.Session.ChangeVersion;
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            source.Select( 15, 5 );
            source.TextArea.Focus();
            studio.State.NavigatorPinned = studio.State.InspectorPinned = true;
            studio.State.TwoWayPaneWeights = [ .35, .65 ];
            studio.State.StackedSplits[ BookSide.Revision ] = true;
            studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio = .4;
            studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom = 1.3;
            studio.Body.ColumnDefinitions[ 0 ].Width = new( 300 );
            studio.Body.ColumnDefinitions[ 4 ].Width = new( 280 );
            var host = ( Grid ) studio.DocumentHost.Content!;
            host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 220 );
            Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex = 1;
            Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = 2;
            Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex = 2;
            studio.Ribbon.SelectedItem = studio.Ribbon.Items.OfType<TabItem>().Single( item => Equals( item.Tag, StudioRibbonTab.Epub ) );
            host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 220 );
            Execute( studio, "layout-save" );
            var saved = studio.State.LayoutPresets[ WorkspaceLayoutKind.Compare ];
            Check( saved.Tools.NavigatorWidth == 300 && saved.Tools.InspectorWidth == 280 && saved.Tools.BottomHeight == 220 && saved.Tools.ToolTab == BottomTool.Find && saved.RibbonTab == StudioRibbonTab.Epub && saved.Sources[ BookSide.Original ].Editor == EditorView.Code && saved.Sources[ BookSide.Revision ].Editor == EditorView.Split,
                $"Saved tools {saved.Tools.NavigatorWidth}/{saved.Tools.InspectorWidth}/{saved.Tools.BottomHeight}/tab{saved.Tools.ToolTab}, sources {saved.Sources[ BookSide.Original ].Editor}/{saved.Sources[ BookSide.Revision ].Editor}" );
            Execute( studio, "layout-edit" );
            Check( studio.State.Mode == WorkMode.Edit && !studio.BottomHost.IsVisible && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 0 && host.RowDefinitions[ StudioWindow.DocumentToolDividerRow ].Height.Value == 0 && Find<TabControl>( studio, "StudioNavigator" ).SelectedIndex == 1 );
            Execute( studio, "layout-compare" );
            Check( studio.State.Mode == WorkMode.Compare && !studio.State.ThreeWay && studio.State.NavigatorPinned && studio.State.InspectorPinned && studio.Body.ColumnDefinitions[ 0 ].Width.Value == 300 && studio.Body.ColumnDefinitions[ 4 ].Width.Value == 280 && studio.BottomHost.IsVisible && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 220 && studio.State.RibbonTab == StudioRibbonTab.Epub );
            Check( Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex == 2 && Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex == 2 && studio.State.TwoWayPaneWeights.SequenceEqual( new[] { .35, .65 } ) && studio.State.StackedSplits[ BookSide.Revision ] && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SplitRatio == .4 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.3 );
            source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( source.SelectionStart == 15 && source.SelectionLength == 5, "Code selection changed across layout presets" );
            Check( buffer.Draft == draft && buffer.Modified && sibling.Draft == "<invalid" && sibling.Modified && Preserved( original, bytes ) && studio.Session.ChangeVersion == version + 1, "Layout applied or changed book drafts" );
            ResizeStudio( studio, 980 );
            Check( studio.Body.ColumnDefinitions[ 0 ].Width.Value + studio.Body.ColumnDefinitions[ 4 ].Width.Value <= 478.01 && studio.EditorHost.Bounds.Width >= 470, "Pinned panels starved the editor" );
            studio.CloseTestSession();
        } );
        // Issue #470 (shared contextual validation ribbon): the Validation ribbon joins the header after the print ribbons
        // (#442, c9c6ed9a) and before Compare and View. The check came with typed workspace tab identities (d0a1a0f6), which
        // saved layouts select by tag, so the header order is part of that contract.
        Test( "Workspace tabs carry typed identities so saved layouts restore the same inspector ribbon and tool tabs after reordering",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            var inspector = Find<TabControl>( studio, "StudioInspectorTabs" );
            var tools = Find<TabControl>( studio, "StudioToolTabs" );
            Check( inspector.Items.OfType<TabItem>().Select( tab => tab.Tag ).SequenceEqual( Enum.GetValues<InspectorTab>().Cast<object>() ) );
            Check( studio.Ribbon.Items.OfType<TabItem>().Take( 15 ).Select( tab => tab.Tag ).SequenceEqual( new object[]
            {
                StudioRibbonTab.Home,
                StudioRibbonTab.Styles,
                StudioRibbonTab.Design,
                StudioRibbonTab.Insert,
                StudioRibbonTab.References,
                StudioRibbonTab.Epub,
                StudioRibbonTab.Proofing,
                StudioRibbonTab.PageLayout,
                StudioRibbonTab.Typesetting,
                StudioRibbonTab.Preparation,
                StudioRibbonTab.BookMatter,
                StudioRibbonTab.PrintOutput,
                StudioRibbonTab.Validation,
                StudioRibbonTab.Compare,
                StudioRibbonTab.View
            } ) );
            Check( tools.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( Enum.GetValues<BottomTool>().Select( WorkspaceTabs.PaneId ) ) );
            var css = inspector.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, InspectorTab.Css ) );
            var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );
            inspector.Items.Remove( css );
            inspector.Items.Insert( 0, css );
            inspector.SelectedItem = css;
            studio.Ribbon.Items.Remove( compare );
            studio.Ribbon.Items.Insert( 0, compare );
            studio.Ribbon.SelectedItem = compare;
            Check( studio.State.RibbonTab == StudioRibbonTab.Compare );
            Execute( studio, "layout-save" );
            var saved = studio.State.LayoutPresets[ WorkspaceLayoutKind.Compare ];
            Check( saved.Tools.InspectorTab == InspectorTab.Css && saved.RibbonTab == StudioRibbonTab.Compare, $"Saved {saved.Tools.InspectorTab}/{saved.RibbonTab}" );
            inspector.SelectedIndex = 1;
            studio.Ribbon.SelectedIndex = 1;
            Execute( studio, "layout-edit" );
            Execute( studio, "layout-compare" );
            Check( ReferenceEquals( inspector.SelectedItem, css ) && ReferenceEquals( studio.Ribbon.SelectedItem, compare ) && studio.State.RibbonTab == StudioRibbonTab.Compare );
            studio.CloseTestSession();
        } );
        Test( "Workspace layouts restore PDF slots reset without deleting presets and reopen saved tools without moving scan data",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            var bytes = SampleBytes( "source.pdf" );
            studio.PdfRenderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
            Pump( studio.LoadLivePdfAsync( bytes, "layout.pdf" ) );
            Execute( studio, "sync-manual", "layout-pdf" );
            Check( studio.State.ThreeWay && studio.State.InspectorHidden );
            studio.State.InspectorHidden = false;
            studio.State.InspectorPinned = true;
            studio.State.ThreeWayPaneWeights = [ .25, .45, .3 ];
            studio.State.PdfView.NightColors = true;
            Execute( studio, "view-code", "pdf-zoom-in" );
            var zoom = studio.State.PdfView.Zoom;
            Find<TabControl>( studio, "StudioToolTabs" ).SelectedIndex = 1;
            var host = ( Grid ) studio.DocumentHost.Content!;
            host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height = new( 210 );
            Execute( studio, "layout-save" );
            var page = studio.Session.Project.PdfPage;
            Execute( studio, "layout-reset" );
            Check( studio.State.ThreeWay && studio.State.InspectorHidden && !studio.State.InspectorPinned && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Design && studio.State.LayoutPresets.ContainsKey( WorkspaceLayoutKind.PdfCompare ) );
            Execute( studio, "layout-pdf" );
            Check( !studio.State.InspectorHidden && studio.State.InspectorPinned && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor == EditorView.Code && studio.State.ThreeWayPaneWeights.SequenceEqual( new[] { .25, .45, .3 } ) && host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 210 && studio.State.PdfView.Zoom == zoom && studio.State.PdfView.NightColors && studio.Session.Project.PdfPage == page && studio.Session.Project.PdfContent.SequenceEqual( bytes ),
                $"PDF restored hidden={studio.State.InspectorHidden}, pinned={studio.State.InspectorPinned}, source={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Editor}, weights={string.Join( ",", studio.State.ThreeWayPaneWeights )}, tools={host.RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value}, zoom={studio.State.PdfView.Zoom}, night={studio.State.PdfView.NightColors}, page={studio.Session.Project.PdfPage}/{page}" );
            var path = Path.Combine( TempDirectory, "saved-workspace-layout.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            studio.CloseTestSession();
            var reopened = OpenStudio( "edit" );
            reopened.PdfRenderer = new PdfPageCache( reopened.Options.Pdf, ( _, p ) => PdfPng( 80 + p ) );
            Pump( reopened.LoadProjectLiveAsync( path ) );
            Check( reopened.State.ThreeWay && reopened.State.LayoutPresets.Count == 1 && reopened.State.InspectorPinned && !reopened.State.InspectorHidden && Find<TabControl>( reopened, "StudioToolTabs" ).SelectedIndex == 1 && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value == 210 && reopened.State.PdfView.Zoom == zoom && reopened.State.PdfView.NightColors && reopened.Session.Project.PdfContent.SequenceEqual( bytes ) );
            Execute( reopened, "layout-edit" );
            Check( !reopened.BottomHost.IsVisible );
            Execute( reopened, "focus-find" );
            Check( reopened.BottomHost.IsVisible && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolRow ].Height.Value >= 240 && ( ( Grid ) reopened.DocumentHost.Content! ).RowDefinitions[ StudioWindow.DocumentToolDividerRow ].Height.Value == 5 );
            reopened.CloseTestSession();
        } );
        Test( "Workspace layouts explain unavailable sources and keep empty and revision-only workspaces safe",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Execute( studio, "layout-pdf" );
            Check( !studio.State.ThreeWay && studio.GlobalStatus.Text!.Contains( "Open original, revision and PDF" ) );
            Execute( studio, "layout-save" );
            Check( studio.State.LayoutPresets.Count == 0 && studio.GlobalStatus.Text!.Contains( "Open a book source" ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Execute( studio, "layout-edit", "layout-save", "layout-reset" );
            Check( studio.State.Mode == WorkMode.Edit && studio.State.LayoutPresets.ContainsKey( WorkspaceLayoutKind.Edit ) && !studio.BottomHost.IsVisible );
            studio.CloseTestSession();
        } );

        Test( "Shared UI palette themes primary actions and style errors while preserving author colors preview paper and CSS",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- keep draft -->" );
            var draft = buffer.Draft;
            var bytes = Snapshot( book );
            var style = BookStyles.Defaults[ 0 ] with
            {
                Properties = new()
                {
                    [ "font-size" ] = "12pt",
                    [ "color" ] = "#203040",
                    [ "background-color" ] = "#f4ecd8"
                }
            };
            var dialog = new StyleEditorDialog( style );
            dialog.Show( studio );
            var expected = dialog.Candidate!.Css;
            var preview = Find<TextBlock>( dialog, "StyleVisualPreview" );
            var paper = Find<Border>( dialog, "StylePreviewPaper" );
            var error = Find<TextBlock>( dialog, "StyleError" );
            var apply = Find<Button>( dialog, "StyleApply" );
            var color = Find<TextBox>( dialog, "Style-color" );
            Avalonia.Media.Color Brush( Avalonia.Media.IBrush? brush ) => ( ( Avalonia.Media.ISolidColorBrush ) brush! ).Color;
            foreach ( var ( preference, name ) in new[]
            {
                ( AppearancePreference.Light, "light" ),
                ( AppearancePreference.Dark, "dark" )
            } )
            {
                StudioAppearance.Show( preference );
                Dispatcher.UIThread.RunJobs();
                dialog.UpdateLayout();
                color.Text = "#203040";
                Dispatcher.UIThread.RunJobs();
                Check( dialog.Candidate!.Css == expected && Brush( preview.Foreground ) == Avalonia.Media.Color.Parse( "#203040" ) && Brush( preview.Background ) == Avalonia.Media.Color.Parse( "#f4ecd8" ) );
                Check( Brush( paper.Background ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( "Studio.Document.LightPaper" )! ) && Brush( paper.BorderBrush ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( "Studio.Document.LightEdge" )! ) );
                Check( Brush( apply.Background ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.PrimaryBackground" )! ) && Brush( apply.Foreground ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.OnPrimary" )! ) );
                color.Text = "not-a-color";
                Dispatcher.UIThread.RunJobs();
                Check( dialog.Candidate is null && !apply.IsEnabled && !string.IsNullOrWhiteSpace( error.Text ) && Brush( error.Foreground ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Danger" )! ) );
                SaveCapture( dialog, "shared-style-palette-" + name + ".png" );
            }
            color.Text = "";
            Dispatcher.UIThread.RunJobs();
            Check( Brush( preview.Foreground ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( "Studio.Document.LightInk" )! ) && !dialog.Candidate!.Properties.ContainsKey( "color" ) );
            Check( buffer.Draft == draft && Preserved( book, bytes ) );
            dialog.Close();
            StudioAppearance.Show( AppearancePreference.Light );
            studio.CloseTestSession();
        } );
        Test( "Shared UI palette reaches detached docking headers and real unsaved-project dialogs through live theme changes",
            () =>
        {
            var host = Track( new Window
            {
                Width = 900,
                Height = 650,
                Classes = { "studio" }
            } );
            var container = new Grid();
            host.Content = container;
            var content = new TextBox
            {
                Text = "Retained floating content"
            };
            var workspace = DockTools( host, container, ( "theme-pane", "Theme panel", content ) );
            host.Show();
            workspace.Float( "theme-pane" );
            var floating = workspace.FloatingWindow( "theme-pane" )!;
            var header = ( ( DockPanel ) floating.Content! ).Children.OfType<Border>().Single();
            var studio = OpenStudio( "edit" );
            var task = new StudioChoices().UnsavedProjectAsync( studio );
            var unsaved = studio.OwnedWindows.Single( window => window.Name == "StudioUnsavedDialog" );
            Avalonia.Media.Color Brush( Avalonia.Media.IBrush? brush ) => ( ( Avalonia.Media.ISolidColorBrush ) brush! ).Color;
            foreach ( var preference in new[] { AppearancePreference.Light, AppearancePreference.Dark } )
            {
                StudioAppearance.Show( preference );
                Dispatcher.UIThread.RunJobs();
                Check( floating.Classes.Contains( "studio" ) && unsaved.Classes.Contains( "studio" ) && Brush( header.Background ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Source" )! ) );
                Check( Brush( floating.Background ) == Brush( unsaved.Background ) && Brush( unsaved.Background ) == Brush( ( Avalonia.Media.IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Canvas" )! ) && Brush( floating.Foreground ) == Brush( unsaved.Foreground ) && content.Text == "Retained floating content" );
            }
            unsaved.GetVisualDescendants().OfType<Button>().Single( button => button.Content?.ToString() == "Cancel" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( task );
            Check( task.GetAwaiter().GetResult() == ConfirmationChoice.Cancel );
            floating.Close();
            Check( content.Parent is TabItem );
            host.Close();
            StudioAppearance.Show( AppearancePreference.Light );
            studio.CloseTestSession();
        } );
    }

    /// <summary>The width a text block's text needs on one line in its font, without trimming.</summary>
    private static double NaturalTextWidth( TextBlock text )
    {
        var probe = new TextBlock
        {
            Text = text.Text,
            FontFamily = text.FontFamily,
            FontSize = text.FontSize,
            FontWeight = text.FontWeight,
            FontStyle = text.FontStyle,
            Padding = text.Padding
        };
        probe.Measure( Size.Infinity );
        return probe.DesiredSize.Width;
    }
}
