using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Input.Platform;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    /// <summary>Opens the navigation book as the Revision of an editing window, with its bytes taken before it is loaded.</summary>
    private ( StudioWindow Studio, Book Book, Dictionary<string, byte[]> Bytes ) OpenEditNavigationRevisionSnapshot()
    {
        var studio = OpenStudio( "edit" );
        var ( book, bytes ) = LoadSnapshot( studio, BookSide.Revision, NavigationBook() );
        return ( studio, book, bytes );
    }

    /// <summary>Every text run the Design blocks of the studio show; with a side, only those of that book.</summary>
    private static Run[] DesignTextRuns( StudioWindow studio, BookSide? side = null ) => [ .. studio.EditorHost.GetVisualDescendants()
        .OfType<SelectableTextBlock>()
        .Where( block => side is null || ( block.Tag as DocumentLocation )?.Side == side )
        .SelectMany( block => block.Inlines?.OfType<Run>() ?? [] )
        ];

    // Shared by the manual completion checks: one owner for choosing a suggestion of the open popup, required by the duplicate-code
    // gate (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static void InsertCompletion( CompletionWindow popup, string text )
    {
        popup.CompletionList.SelectedItem = popup.CompletionList.CompletionData.Single( d => d.Text == text );
        popup.CompletionList.RequestInsertion( EventArgs.Empty );
        Dispatcher.UIThread.RunJobs();
    }

    // Shared by the input preservation checks: a valid extended draft of the first document and an invalid draft of the second, the
    // unsaved work a refused or cancelled input must keep. Same duplicate-code gate and owner request as InsertCompletion.
    private static ( SourceBuffer Buffer, SourceBuffer Other, string Draft ) LeaveUnsavedDrafts( StudioWindow studio, string suffix )
    {
        var buffer = AppendToDraft( studio, "book.xhtml", suffix );
        var other = WriteDraft( studio, "second.xhtml", "<invalid" );
        return ( buffer, other, buffer.Draft );
    }

    // #159 and #648. Each replacement must stop at its real preview before the test answers.
    private static ( Task Command, Window Dialog ) OpenReplacementPreview( StudioWindow studio, string id, string failure )
    {
        var command = studio.ExecuteAsync( id );
        WaitForUi( () => command.IsCompleted || studio.OwnedWindows.Any( window => window.Name == "StudioReplacementPreview" ) );
        Assert.False( command.IsCompleted, studio.GlobalStatus.Text ?? failure );
        return ( command, studio.OwnedWindows.Single( window => window.Name == "StudioReplacementPreview" ) );
    }

    // Introduced by 73e20753 "Add local context-aware XHTML source completion" (no issue cited): keyboard completion
    // inserts with native Undo and rejects a stale context.
    [ AvaloniaFact( DisplayName = "Local XHTML completion opens by keyboard inserts with native Undo and rejects stale context" ) ]
    public void LocalXhtmlCompletionOpensByKeyboardInserts()
    {
        var ( studio, book, editor ) = OpenNavigationCode();
        var baseline = editor.Text;
        editor.Text = baseline.Replace( "judgement", "<span class='bo'>judgement</span>" );
        var source = editor.Text;
        editor.CaretOffset = source.IndexOf( "class='bo", StringComparison.Ordinal ) + 9;
        editor.TextArea.Focus();
        var other = AppendToDraft( studio, "second.xhtml", "<!-- unrelated -->" );
        var preserved = other.Draft;
        studio.KeyPress( Key.Space, CommandKey, PhysicalKey.Space, " " );
        studio.KeyRelease( Key.Space, CommandKey, PhysicalKey.Space, " " );
        WaitForUi( () => studio.ActiveSourceCompletion is not null );
        var popup = studio.ActiveSourceCompletion!;
        InsertCompletion( popup, "body-text" );
        Assert.True( editor.Text.Contains( "class='body-text'" ) && other.Draft == preserved && book.GetDocumentSource( "book.xhtml" ) == baseline );
        editor.TextArea.Focus();
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Assert.True( editor.Text == source );
        editor.CaretOffset = source.IndexOf( "class='bo", StringComparison.Ordinal ) + 9;
        Execute( studio, "source-complete" );
        KeyStroke( studio, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Assert.True( studio.ActiveSourceCompletion is null && editor.Text == source );
        Execute( studio, "source-complete" );
        studio.KeyTextInput( "d" );
        Dispatcher.UIThread.RunJobs();
        popup = studio.ActiveSourceCompletion ?? throw new CheckFailedException( "Typing a prefix closed completion" );
        InsertCompletion( popup, "body-text" );
        Assert.Contains( "class='body-text'", editor.Text, StringComparison.Ordinal );
        editor.Text = source;
        editor.CaretOffset = source.IndexOf( "class='bo", StringComparison.Ordinal ) + 9;
        Execute( studio, "source-complete" );
        popup = studio.ActiveSourceCompletion!;
        var item = popup.CompletionList.CompletionData.Single( d => d.Text == "body-text" );
        ChangeProfile( studio, profile => profile with
        {
            AllowedClasses = With( profile.AllowedClasses, "profile-changed" )
        } );
        item.Complete( editor.TextArea, new SimpleSegment( editor.CaretOffset - 2, 2 ), EventArgs.Empty );
        Assert.True( editor.Text == source && studio.GlobalStatus.Text!.Contains( "context changed" ) );
        studio.ActiveSourceCompletion?.Close();
        editor.Text = baseline[ .. baseline.LastIndexOf( "</body>", StringComparison.Ordinal ) ] + "<st";
        editor.CaretOffset = editor.Text.Length;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( buffer.Error is not null );
        Execute( studio, "source-complete" );
        popup = studio.ActiveSourceCompletion ?? throw new CheckFailedException( "No completion popup for an incomplete tag" );
        item = popup.CompletionList.CompletionData.Single( d => d.Text == "strong" );
        var offset = editor.CaretOffset - 2;
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "<title>", "<title>New " ) );
        var newer = buffer.Draft;
        item.Complete( editor.TextArea, new SimpleSegment( offset, 2 ), EventArgs.Empty );
        Assert.True( buffer.Draft == newer && studio.GlobalStatus.Text!.Contains( "context changed" ) );
        studio.ActiveSourceCompletion?.Close();
        editor.Text = "<!-- incomplete";
        editor.CaretOffset = editor.Text.Length;
        Execute( studio, "source-complete" );
        Assert.True( studio.ActiveSourceCompletion is null && editor.Text == "<!-- incomplete" );
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        Execute( studio, "view-code", "source-complete" );
        Assert.True( studio.ActiveSourceCompletion is null && other.Draft == preserved && CommandIsDisabled( studio, "Complete XHTML names" ) );
    }

    // Issue #154 (CODE-04): a diagnostic names the actual file, line, column and range, and selecting it navigates
    // to the source; this protects navigation into invalid drafts without applying them or guessing from stale
    // results.
    [ AvaloniaFact( DisplayName = "Source diagnostics navigate exact invalid draft ranges across resources without applying or guessing stale errors" ) ]
    public void SourceDiagnosticsNavigateExactRanges()
    {
        var ( studio, book, bytes ) = OpenEditNavigationRevisionSnapshot();
        var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var valid = first.Draft;
        var other = second.Draft;
        const string bad = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head/><body><p>Čć</wrong></body></html>";
        studio.Session.UpdateDraft( first, bad );
        studio.Session.UpdateDraft( second, other.Replace( "</body>", "<broken></body>" ) );
        Execute( studio, "validation" );
        var list = Find<ListBox>( studio, "StudioSourceDiagnostics" );
        Assert.True( list.ItemCount == 2 && Find<StackPanel>( studio, "StudioSourceDiagnosticsPanel" ).IsVisible );
        var row = list.Items.OfType<SourceDiagnosticRow>().Single( r => r.Path == "book.xhtml" );
        Assert.True( row is { IsDraft: true, Diagnostic.Line: 2 } );
        studio.State.Scope = BookViewScope.EntireEpub;
        list.SelectedItem = row;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( editor is { SelectedText: "wrong", IsKeyboardFocusWithin: true } && studio.State.Scope == BookViewScope.EntireEpub && first.Draft == bad && second.Modified && Preserved( book, bytes ) );
        studio.Session.UpdateDraft( first, valid );
        Assert.Equal( 1, list.ItemCount );
        var active = studio.State.ActivePath;
        Pump( studio.Navigator.OpenAsync( row ) );
        Assert.True( studio.State.ActivePath == active && studio.GlobalStatus.Text!.Contains( "stale" ) );
        row = list.Items.OfType<SourceDiagnosticRow>().Single();
        studio.State.Scope = BookViewScope.CurrentHtml;
        list.SelectedItem = row;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectionLength == row.Diagnostic.Length && second.Draft == row.Source );
        Execute( studio, "discard-draft" );
        Assert.True( list.ItemCount == 0 && !Find<StackPanel>( studio, "StudioSourceDiagnosticsPanel" ).IsVisible && Preserved( book, bytes ) );
    }

    [ AvaloniaFact( DisplayName = "Find representation separates rendered draft text from raw attributes hidden content and broken previews" ) ]
    public void FindSeparatesRenderedTextFromMarkup()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        Execute( studio, "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var draft = buffer.Draft.Replace( "Target <span id='inline-anchor'>inline anchor</span>.", "Find <em>across</em> markup &amp; text." ).Replace( "</body>", "<p hidden='hidden'>HiddenUnique</p><p title='AttributeUnique'>VisibleUnique</p><!-- CommentUnique --></body>" );
        studio.Session.UpdateDraft( buffer, draft );
        var representation = Find<ComboBox>( studio, "StudioFindRepresentation" );
        representation.SelectedIndex = 1;
        RunFind( studio, "Find across markup & text", 1 );
        var list = Find<ListBox>( studio, "StudioFindResults" );
        Assert.True( list.ItemCount == 1 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "rendered proofreading text" ) );
        Execute( studio, "find-next" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        Assert.True( editor.SelectedText == "Find <em>across</em> markup &amp; text" && buffer.Draft == draft && book.GetDocumentSource( "second.xhtml" ) != draft );
        foreach ( var query in new[] { "AttributeUnique", "HiddenUnique", "CommentUnique" } )
        {
            RunFind( studio, query, 0 );
            Assert.Equal( 0, list.ItemCount );
            representation.SelectedIndex = 0;
            RunFind( studio, query, 0 );
            Assert.Equal( 1, list.ItemCount );
            representation.SelectedIndex = 1;
        }
        studio.Session.UpdateDraft( buffer, "<html><broken>VisibleUnique" );
        RunFind( studio, "VisibleUnique", 0 );
        Assert.True( list.ItemCount == 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "1 skipped resources" ) && buffer.Draft == "<html><broken>VisibleUnique" );
        representation.SelectedIndex = 0;
        RunFind( studio, "VisibleUnique", 0 );
        Assert.True( list.ItemCount == 1 && buffer.Error is not null );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.False( representation.IsEnabled );
    }

    // #709, V18 "Saved searches". A saved search brings back its text, target and options and runs on the book as it is now, so a
    // draft changed since then gives current results. Each saved search can be removed.
    [ AvaloniaFact( DisplayName = "Saved searches return with their options and find the current text" ) ]
    public void FindReturnsToASavedSearch()
    {
        var studio = OpenRevision( NavigationBook() );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        var matchCase = Find<MenuItem>( studio, "StudioFindMatchCase" );
        Assert.Equal( NavigationText.SelectASearchTargetAndEnterText, studio.CommandUnavailable( "find-keep" ) );
        Assert.Equal( NavigationText.FindNoSavedSearches, studio.CommandUnavailable( "find-kept" ) );
        Execute( studio, "find" );
        Settle( studio );
        matchCase.IsChecked = true;
        RunFind( studio, "Judge_ment", 0 );
        Execute( studio, "find-keep" );
        Assert.Equal( NavigationText.FindSearchAlreadySaved, studio.CommandUnavailable( "find-keep" ) );
        matchCase.IsChecked = false;
        RunFind( studio, "judgement", 0 );
        Execute( studio, "find-keep" );
        studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "judgement", "Judge_ment", StringComparison.Ordinal ) );

        var menu = OpenSavedSearches();
        var items = menu.Items.OfType<MenuItem>().ToArray();
        Assert.Equal( 3, items.Length );
        Assert.StartsWith( "Judge_ment · ", ( ( TextBlock ) items[ 1 ].Header! ).Text, StringComparison.Ordinal );
        Choose( items[ 1 ] );
        Assert.Equal( "Judge_ment", Find<TextBox>( studio, "StudioFind" ).Text );
        Assert.True( matchCase.IsChecked, "The saved search lost its options" );
        Assert.True( results.ItemCount > 0, "The saved search showed its earlier results instead of the current text" );

        menu = OpenSavedSearches();
        foreach ( var item in ( ( MenuItem ) menu.Items[ ^ 1 ]! ).Items.OfType<MenuItem>().ToArray() )
        {
            Choose( item );
        }
        Assert.Equal( NavigationText.FindNoSavedSearches, studio.CommandUnavailable( "find-kept" ) );
        Assert.Null( studio.CommandUnavailable( "find-keep" ) );
        studio.CloseTestSession();
        return;

        ContextMenu OpenSavedSearches()
        {
            Execute( studio, "find-kept" );
            Settle( studio );
            var button = studio.Commands[ "find-kept" ].OfType<Button>().Single( button => button.ContextMenu is not null );
            Assert.True( button.ContextMenu!.IsOpen );
            return button.ContextMenu;
        }

        void Choose( MenuItem item )
        {
            item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Settle( studio );
            Pump( studio.WhenIdleAsync() );
        }
    }

    [ AvaloniaFact( DisplayName = "Find options expose case word and regex modes without normalizing text or claiming invalid regex success" ) ]
    public void FindOptionsRefuseInvalidRegex()
    {
        var studio = OpenRevision( NavigationBook() );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var offset = source.IndexOf( "judgement", StringComparison.Ordinal );
        var draft = source[ .. offset ] + "Čaj čaj čajnik ć c\u0301" + source[ ( offset + 9 ) .. ];
        studio.Session.UpdateDraft( buffer, draft );
        var matchCase = Find<MenuItem>( studio, "StudioFindMatchCase" );
        var whole = Find<MenuItem>( studio, "StudioFindWholeWord" );
        var regex = Find<MenuItem>( studio, "StudioFindRegex" );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        RunFind( studio, "čaj", 0 );
        Assert.Equal( 3, results.ItemCount );
        matchCase.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( 2, results.ItemCount );
        whole.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( 1, results.ItemCount );
        matchCase.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( 2, results.ItemCount );
        regex.IsChecked = true;
        RunFind( studio, "čaj(?:nik)?", 0 );
        Assert.True( results.ItemCount == 3 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( ".NET regex" ) );
        RunFind( studio, "[", 0 );
        Assert.True( results.ItemCount == 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.StartsWith( "Search failed:", StringComparison.Ordinal ) && buffer.Draft == draft && buffer.Error is null );
        regex.IsChecked = false;
        whole.IsChecked = false;
        RunFind( studio, "ć", 0 );
        Assert.True( results.ItemCount == 1 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "no normalization" ) );
        studio.Width = 980;
        studio.Height = 680;
        studio.UpdateLayout();
        Assert.True( results.Bounds.Height >= 64, "Find options left no readable result area at minimum size" );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.False( Find<Button>( studio, "StudioFindOptions" ).IsEnabled );
        Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.True( Find<Button>( studio, "StudioFindOptions" ).IsEnabled && buffer.Draft == draft );
    }

    [ AvaloniaFact( DisplayName = "Rendered Find Next Previous retains Code Design Split flow scope roles and draft selections" ) ]
    public void RenderedFindKeepsViewAndScope()
    {
        var studio = OpenStudio();
        var original = NavigationBook();
        var revision = NavigationBook();
        var before = Snapshot( original );
        var after = Snapshot( revision );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
        Execute( studio, "sync-manual" );
        var pending = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( pending, pending.Draft.Replace( "Shared title", "Shared title revised" ) );
        var draft = pending.Draft;
        var other = AppendToDraft( studio, "book.xhtml", "<!-- unrelated -->" );
        var preserved = other.Draft;
        Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex = 1;
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            foreach ( var scope in BothViewScopes )
            {
                foreach ( var flow in BothDocumentFlows )
                {
                    foreach ( var editorView in new[] { EditorView.Code, EditorView.Design, EditorView.Split } )
                    {
                        var context = $"{side}/{scope}/{flow}/{editorView}";
                        var path = side == BookSide.Revision ? "book.xhtml" : "second.xhtml";
                        studio.ActivateBookSource( side, path );
                        studio.State.Scope = scope;
                        studio.State.Flow = flow;
                        Pump( studio.ExecuteAsync( "view-" + editorView.ToString().ToLowerInvariant() ) );
                        var target = studio.State.ViewFor( side, "second.xhtml" );
                        target.Editor = editorView;
                        target.ActiveSubview = flow == DocumentFlow.Pages ? EditorView.Code : EditorView.Design;
                        var query = side == BookSide.Revision ? "Shared title revised" : "Shared title";
                        RunFind( studio, query, side == BookSide.Revision ? 1 : 0 );
                        var results = Find<ListBox>( studio, "StudioFindResults" );
                        Assert.True( results.ItemCount == 2, context + " results" );
                        Execute( studio, "find-next" );
                        studio.UpdateLayout();
                        Assert.True( studio.State.ActiveSide == side && studio.State.ActivePath == "second.xhtml" && studio.State.Editor == editorView && studio.State.Scope == scope && studio.State.Flow == flow,
                            context + " presentation: " + studio.GlobalStatus.Text );
                        var first = target.Selection!.Active.BlockIndex;
                        Assert.True( target.Selection.Anchor.BlockIndex == first && target.Selection.Active.TextOffset - target.Selection.Anchor.TextOffset == query.Length, context + " semantic selection" );
                        if ( editorView != EditorView.Design )
                        {
                            Assert.True( studio.Views[ side ].Editors[ "second.xhtml" ].SelectedText == query, context + " source selection" );
                        }

                        if ( editorView != EditorView.Code )
                        {
                            var displays = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where( t => t.Tag is DocumentLocation l && l.Side == side && l.Path == "second.xhtml" ).ToArray();
                            Assert.True( displays.Count( t => t.SelectedText == query ) == 1, context + " Design selection" );
                            if ( editorView == EditorView.Design || flow == DocumentFlow.Continuous )
                            {
                                Assert.True( displays.Any( t => t.IsKeyboardFocusWithin ), context + " Design focus" );
                            }
                        }
                        Execute( studio, "find-next" );
                        Assert.True( target.Selection!.Active.BlockIndex != first, context + " next" );
                        Execute( studio, "find-previous" );
                        Assert.True( target.Selection!.Active.BlockIndex == first, context + " previous" );
                        Assert.True( pending.Draft == draft && other.Draft == preserved && studio.Session.Buffers.Where( b => b.Side == BookSide.Original ).All( b => b is { ReadOnly: true, Modified: false } ),
                            context + " draft safety" );
                    }
                }
            }
        }

        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "view-design" );
        Find<MenuItem>( studio, "StudioFindRegex" ).IsChecked = true;
        RunFind( studio, "(?=inline anchor)", 0 );
        Execute( studio, "find-next" );
        Assert.True( studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection!.Direction == SelectionDirection.None && studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where( t => t.Tag is DocumentLocation { Side: BookSide.Revision, Path: "second.xhtml" } ).All( t => string.IsNullOrEmpty( t.SelectedText ) ),
            "Zero-length rendered match expanded to its inline element" );
        Assert.True( Preserved( original, before ) && Preserved( revision, after ) );
    }

    // #646 and #471 (e9e62d57). The Find shortcut must step through this draft in both directions after registration moves.
    [ AvaloniaFact( DisplayName = "Find F3 and Shift F3 follow the current draft and wrap in opposite directions" ) ]
    public void FindF3AndShiftF3FollowCurrentDraft()
    {
        var ( studio, book, editor ) = OpenNavigationCode();
        var saved = Snapshot( book );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft + "<!-- stepHere 1 stepHere 2 stepHere 3 -->";
        editor.Text = draft;
        Dispatcher.UIThread.RunJobs();
        RunFind( studio, "stepHere", 0 );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        Assert.True( results is { ItemCount: 3, SelectedIndex: - 1 } );
        Step( RawInputModifiers.None, 0 );
        Step( RawInputModifiers.Shift, 2 );
        Step( RawInputModifiers.None, 0 );
        Assert.True( buffer.Draft == draft && Preserved( book, saved ) );
        return;

        void Step( RawInputModifiers modifiers, int expected )
        {
            KeyStroke( studio, Key.F3, modifiers, PhysicalKey.F3, null );
            PumpCommand( studio );
            Assert.True( results.SelectedIndex == expected, "Find selected the wrong row" );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var expectedOffset = draft.IndexOf( "stepHere " + ( expected + 1 ), StringComparison.Ordinal );
            Assert.True( source.SelectedText == "stepHere" && source.SelectionStart == expectedOffset );
        }
    }

    // #648, #646 and #647 (4f142518, 4b9587ed). An old Find row must not navigate after comparison settings change.
    [ AvaloniaFact( DisplayName = "Find F3 refuses a Changes row from obsolete comparison settings" ) ]
    public void FindF3RefusesChangesRowFromObsoleteComparisonSettings()
    {
        var studio = StartupDemo();
        RunFind( studio, "error", 2 );
        var hits = Find<ListBox>( studio, "StudioFindResults" );
        Assert.Contains( hits.Items.OfType<FindPanelResult>(), hit => hit.Target is TextChange );
        var changes = Find<ListBox>( studio, "StudioChanges" );
        changes.SelectedItem = null;
        var settings = studio.Session.Project.Options;
        Assert.True( studio.Session.ChangeComparisonOptions( settings with
        {
            IgnoreSoftHyphens = !settings.IgnoreSoftHyphens
        } ) );
        var selected = changes.SelectedItem;
        KeyStroke( studio, Key.F3, RawInputModifiers.None, PhysicalKey.F3, null );
        PumpCommand( studio );
        Assert.True( ReferenceEquals( selected, changes.SelectedItem ), "Find selected a change from obsolete comparison settings" );
        Assert.True( hits.ItemCount == 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text == NavigationText.SearchResultsChangedRunFindAgain );
        Assert.True( Find<TextBox>( studio, "StudioChangeSearch" ).Text == "error" && !studio.Session.HasDrafts );
        Assert.True( studio.Session.ChangeComparisonOptions( settings ) );
        Execute( studio, "find-run" );
        Assert.True( hits.ItemCount > 0 );
        Execute( studio, "find-next" );
        Assert.True( changes.SelectedItem is TextChange );
    }

    // #648, #634 and #159 (44c49c41, dc266caf). Only the view that applied a replacement owns its batch Undo.
    // #646 and #471 (4f142518). The command router and every button must agree before and after a project switch.
    [ AvaloniaFact( DisplayName = "Find discards Undo replacement when a new project opens at the same resource path" ) ]
    public void FindForgetsReplacementOfPreviousProject()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var path = Path.Combine( TempDirectory, "next-revision.bookproof" );
        Pump( new ReviewProject
        {
            After = studio.Session.Project.After
        }.SaveAsync( path ) );
        var previous = studio.Session;
        var undo = studio.Commands[ "undo-replacement" ];
        Assert.True( undo.Count > 0 && undo.All( control => !control.IsEnabled ) );
        var reason = studio.CommandUnavailable( "undo-replacement" );
        Assert.False( string.IsNullOrWhiteSpace( reason ), "Undo replacement is disabled in Find but offered by its router" );
        RunFind( studio, "judgement", 1 );
        Find<TextBox>( studio, "StudioReplace" ).Text = "verdict";
        var ( command, preview ) = OpenReplacementPreview( studio, "replace-all", "Replacement did not open a preview" );
        Find<Button>( preview, "StudioConfirmReplacement" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( command );
        Assert.True( previous.HasDrafts && undo.All( control => control.IsEnabled ) );
        Assert.True( studio.CommandUnavailable( "undo-replacement" ) is null );

        Pump( studio.LoadProjectLiveAsync( path ) );
        Pump( studio.WhenIdleAsync() );
        Assert.False( ReferenceEquals( previous, studio.Session ) );
        Assert.True( undo.All( control => !control.IsEnabled ), "The replacement from the previous project still offers Undo" );
        Assert.True( studio.CommandUnavailable( "undo-replacement" ) == reason );
        Execute( studio, "undo-replacement" );
        Assert.True( studio.GlobalStatus.Text == reason );
        Assert.True( studio.Session is { HasDrafts: false, CanUndo: false } && previous.HasDrafts );
    }

    // #159 and 44c49c41. Preserve unrelated and invalid drafts and the original while undoing a confirmed batch.
    [ AvaloniaFact( DisplayName = "Replacement preview cancellation application and batch undo retain other drafts and original data" ) ]
    public void ReplacementKeepsOtherDrafts()
    {
        var ( studio, book ) = OpenEditedNavigationBooks();
        Execute( studio, "view-code" );
        var saved = Snapshot( book );
        var a = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var b = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var unrelated = WriteDraft( studio, "nav.xhtml", "<html" );
        studio.Session.UpdateDraft( a, a.Draft.Replace( "judgement", "Shared title" ) );
        var before = a.Draft;
        var other = b.Draft;
        Find<TextBox>( studio, "StudioReplace" ).Text = "NEW";
        RunFind( studio, "Shared title", 1 );
        var ( replace, dialog ) = OpenReplacementPreview( studio, "replace-all", "Preview closed early" );
        Assert.True( a.Draft == before && b.Draft == other );
        Find<Button>( dialog, "StudioCancelReplacement" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( replace );
        Assert.True( a.Draft == before && b.Draft == other );
        ( replace, dialog ) = OpenReplacementPreview( studio, "replace-all", "Preview closed early" );
        Assert.True( ShellActions( dialog ).Buttons.Select( button => button.Name ).SequenceEqual( [ "StudioCancelReplacement", "StudioConfirmReplacement" ] ),
            "The replacement preview does not keep Cancel and Apply in the shell's action row" );
        Find<Button>( dialog, "StudioConfirmReplacement" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( replace );
        Assert.True( a.Draft.Contains( "NEW" ) && b.Draft.Contains( "NEW" ) && unrelated.Draft == "<html" );
        Assert.True( Preserved( book, saved ) );
        Execute( studio, "undo-replacement" );
        Assert.True( a.Draft == before && b.Draft == other && unrelated.Draft == "<html" );
        studio.ActivateBookSource( BookSide.Original, "book.xhtml" );
        RunFind( studio, "title", 0 );
        Execute( studio, "find-next", "replace" );
        Assert.True( studio.GlobalStatus.Text!.Contains( "only for editable revision" ) && studio.OwnedWindows.All( w => w.Name != "StudioReplacementPreview" ) );
    }

    // Issue #159 (FIND-06): replacement across inline tags preserves structure; this protects markup and draft
    // ownership through the Code, Design and Split previews and Undo.
    [ AvaloniaFact( DisplayName = "Structured replacement preserves markup and draft ownership through Code Design Split preview and Undo" ) ]
    public void StructuredReplacementPreservesMarkup()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        var saved = Snapshot( book );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var unrelated = WriteDraft( studio, "nav.xhtml", "<html" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><p id='keep'>Target <span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text</p></body></html>";
        foreach ( var editor in new[] { "code", "design", "split" } )
        {
            studio.Session.UpdateDraft( buffer, source );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Pump( studio.ExecuteAsync( "view-" + editor ) );
            Find<ComboBox>( studio, "StudioFindRepresentation" ).SelectedIndex = 1;
            RunFind( studio, "Target inline & text", 0 );
            Execute( studio, "find-next" );
            Find<TextBox>( studio, "StudioReplace" ).Text = "New <&>";
            var ( command, dialog ) = OpenReplacementPreview( studio, "replace", editor );
            Find<Button>( dialog, "StudioConfirmReplacement" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( command );
            Assert.True( buffer.Draft.Contains( "<p id='keep'>New &lt;&amp;&gt;<span hidden='hidden'>Hidden</span><em id='inline'></em></p>" ) && unrelated.Draft == "<html", editor + " lost markup" );
            Assert.Equal( editor, studio.State.Editor.ToString(), ignoreCase: true );
            Execute( studio, "undo-replacement" );
            Assert.True( buffer.Draft == source && unrelated.Draft == "<html" );
        }
        Find<MenuItem>( studio, "StudioFindRegex" ).IsChecked = true;
        RunFind( studio, "Target (inline)", 0 );
        Find<TextBox>( studio, "StudioReplace" ).Text = "$1";
        Execute( studio, "replace-all" );
        Assert.True( studio.GlobalStatus.Text!.Contains( "substitutions are not supported" ) && buffer.Draft == source && studio.OwnedWindows.All( w => w.Name != "StudioReplacementPreview" ) );
        Find<MenuItem>( studio, "StudioFindRegex" ).IsChecked = false;
        studio.Session.UpdateDraft( buffer, source.Replace( "Target ", "EndFile" ).Replace( "<span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text", "" ) );
        var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( second, source.Replace( "Target ", "NextFile" ).Replace( "<span hidden='hidden'>Hidden</span><em id='inline'>inline</em> &amp; text", "" ) );
        RunFind( studio, "EndFile\nNextFile", 1 );
        Assert.Contains( "cross file/generated boundaries", Find<TextBlock>( studio, "StudioFindStatus" ).Text, StringComparison.Ordinal );
        Execute( studio, "replace-all" );
        Assert.Contains( "cross-file/unmapped", studio.GlobalStatus.Text, StringComparison.Ordinal );
        Assert.True( Preserved( book, saved ) );
    }

    // #735. A newer edit in another chapter must not take the next Undo or Redo away from the active file.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Keyboard Undo and toolbar Redo change only the active chapter in both halves of Split" ) ]
    public void ActiveChapterHistoryAfterEditingAnotherFile()
    {
        const string phrase = "OCR error";
        const string insertion = "Izmena ";
        var ( studio, book ) = OpenEditedNavigationBooks();
        var saved = Snapshot( book );
        ResizeStudio( studio, 1440 );
        Execute( studio, "current-html", "view-split" );
        SelectRibbonPage( studio, StudioRibbonTab.Format );
        var first = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var baseline = first.Draft;
        var start = baseline.IndexOf( phrase, StringComparison.Ordinal );
        new SourceSelection( start, start + phrase.Length ).Restore( Code(), true );
        ClickVisibleCommand( "bold" );
        var formatted = first.Draft;
        Assert.NotEqual( baseline, formatted );

        var other = OpenInCode( studio, BookSide.Revision, "second.xhtml" );
        var second = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        var position = second.Draft.IndexOf( "Paragraph 0:", StringComparison.Ordinal );
        var expected = second.Draft.Insert( position, insertion );
        new SourceSelection( position, position ).Restore( other, true );
        studio.KeyTextInput( insertion );
        Settle( studio );
        Assert.Equal( expected, second.Draft );

        studio.ActivateBookSource( BookSide.Revision, first.Path );
        Execute( studio, "view-split" );
        CheckChapters( true );
        Code().TextArea.Focus();
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        PumpCommand( studio );
        CheckChapters( false );
        ClickVisibleCommand( "redo" );
        CheckChapters( true );
        SaveCapture( studio, "win19-735-active-chapter-redo.png" );
        Assert.True( Preserved( book, saved ) );
        studio.CloseTestSession();
        return;

        TextEditor Code() => studio.Views[ BookSide.Revision ].Editors[ first.Path ];

        void ClickVisibleCommand( string id )
        {
            var button = CommandControls<Button>( studio, id ).First( candidate => candidate.IsEffectivelyVisible && TopLevel.GetTopLevel( candidate ) == studio );
            Assert.True( button.IsEffectivelyEnabled );
            var center = new Point( button.Bounds.Width / 2, button.Bounds.Height / 2 );
            ClickAt( studio, button.TranslatePoint( center, studio )!.Value );
            PumpCommand( studio );
        }

        void CheckChapters( bool bold )
        {
            Assert.Equal( bold ? formatted : baseline, first.Draft );
            Assert.Equal( first.Draft, Code().Text );
            var run = DesignTextRuns( studio, BookSide.Revision ).Single( item => item.Text?.Contains( phrase, StringComparison.Ordinal ) == true );
            Assert.Equal( bold, run.FontWeight == FontWeight.Bold );
            Assert.Equal( bold, first.Modified );
            Assert.True( second.Modified );
            Assert.Equal( expected, second.Draft );
            var drafts = Find<Button>( studio, "StudioStatusDrafts" );
            Assert.Equal( UiText.Format( ShellText.StatusDraftCount, bold ? 2 : 1 ), ( ( TextBlock ) drafts.Content! ).Text );
        }
    }

    [ AvaloniaFact( DisplayName = "Shared draft history spans Code Design Split view rebuilds keyboard Undo Redo and commit boundaries" ) ]
    public void DraftHistorySpansViewRebuilds()
    {
        var ( studio, book ) = OpenEditedNavigationBooks();
        Execute( studio, "sync-manual", "view-split" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var baseline = buffer.Draft;
        var other = WriteDraft( studio, "nav.xhtml", "<html" );
        var committed = Snapshot( book );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.Text = source.Text.Replace( "OCR error", "Code edit" );
        Dispatcher.UIThread.RunJobs();
        WaitForUi( () => studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any( t => t.Text?.Contains( "Code edit" ) == true ) );
        var edit = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single( t => t.Text?.Contains( "Code edit" ) == true );
        var display = ( ( Grid ) edit.Parent! ).Children.OfType<SelectableTextBlock>().Single();
        display.BringIntoView();
        studio.UpdateLayout();
        var point = display.TranslatePoint( new Point( 8, 8 ), studio )!.Value;
        DoubleClickAt( studio, point );
        Assert.True( edit is { IsVisible: true, IsKeyboardFocusWithin: true }, $"Design editor did not activate at {point}; display {display.Bounds}; visible {edit.IsVisible}; focus {edit.IsKeyboardFocusWithin}" );
        edit.Text = edit.Text!.Replace( "Code edit", "Design edit" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( source.Text == buffer.Draft && buffer.Draft.Contains( "Design edit" ) && buffer.CanUndo && source.Document.UndoStack.SizeLimit == 0 && !edit.IsUndoEnabled );
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Assert.True( buffer.Draft.Contains( "Code edit" ) && !buffer.Draft.Contains( "Design edit" ) && buffer.CanRedo );
        Assert.True( studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Any( t => t is { IsVisible: true, IsKeyboardFocusWithin: true } && t.Text!.Contains( "Code edit" ) ),
            "Undo lost the Design typing focus" );
        KeyStroke( studio, Key.Z, CommandKey | RawInputModifiers.Shift, PhysicalKey.Z, "z" );
        Assert.Contains( "Design edit", buffer.Draft, StringComparison.Ordinal );
        Execute( studio, "view-code", "view-design", "view-split" );
        Assert.True( ReferenceEquals( buffer, studio.Session.Open( BookSide.Revision, "book.xhtml" ) ) && buffer.CanUndo );
        source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.TextArea.Focus();
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Assert.True( buffer.Draft.Contains( "Code edit" ) && source.Text == buffer.Draft );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == baseline && !buffer.Modified && other.Draft == "<html" );
        Execute( studio, "redo", "redo" );
        Assert.True( buffer.Draft.Contains( "Design edit" ) && other.Draft == "<html" );
        source.Text = "<html";
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "undo" );
        Assert.True( buffer.Error is null && buffer.Draft.Contains( "Design edit" ) );
        Assert.True( Preserved( book, committed ) );
        other.Discard();
        Execute( studio, "apply-drafts" );
        Assert.True( buffer is { Modified: false, CanUndo: false } && studio.Session.CanUndo );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == baseline && !buffer.Modified );
        Execute( studio, "redo" );
        Assert.Contains( "Design edit", buffer.Draft, StringComparison.Ordinal );
        var after = buffer.Draft;
        var original = OpenInCode( studio, BookSide.Original, "book.xhtml" );
        original.TextArea.Focus();
        KeyStroke( studio, Key.Z, CommandKey, PhysicalKey.Z, "z" );
        Assert.True( buffer.Draft == after && studio.GlobalStatus.Text!.Contains( "read only" ) );
    }

    [ AvaloniaFact( DisplayName = "Validation JSON report exports captured scope and failure state without applying drafts or acknowledging Save" ) ]
    public void ValidationJsonReportExportsCapturedScope()
    {
        var studio = OpenStudio();
        Assert.True( CommandIsDisabled( studio, "validation JSON" ) );
        var book = NavigationBook();
        Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Execute( studio, "view-code", "validation" );
        var baseline = Snapshot( book );
        var captured = studio.CreateValidationReport().CapturedProjectVersion;
        var buffer = WriteDraft( studio, "book.xhtml", "<html>UNSAVED_REPORT_SECRET" );
        var draft = buffer.Draft;
        var version = studio.Session.ChangeVersion;
        var saveLabel = studio.SaveLabel.Text;
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( null );
        Execute( studio, "report" );
        Assert.True( buffer.Draft == draft && studio.Session.ChangeVersion == version );
        var path = Path.Combine( TempDirectory, "validation-report.json" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        Execute( studio, "report" );
        using ( var json = JsonDocument.Parse( File.ReadAllText( path ) ) )
        {
            var value = json.RootElement;
            Assert.True( value.GetProperty( "capturedProjectVersion" ).GetInt64() == captured && value.GetProperty( "scope" ).GetString() == "Committed revision + original semantic audit" );
            Assert.True( value.GetProperty( "atExport" ).GetProperty( "hasUnvalidatedDrafts" ).GetBoolean() && value.GetProperty( "atExport" ).GetProperty( "unvalidatedDrafts" )[ 0 ].GetProperty( "hasSyntaxError" ).GetBoolean() && !File.ReadAllText( path ).Contains( "UNSAVED_REPORT_SECRET" ) );
        }
        Assert.True( buffer.Draft == draft && studio.Session.ChangeVersion == version && studio.SaveLabel.Text == saveLabel && Preserved( book, baseline ) && studio.GlobalStatus.Text!.Contains( "drafts excluded" ) );
        ChangeProfile( studio, profile => profile with
        {
            AllowedClasses = Without( profile.AllowedClasses, "body-text" )
        } );
        Assert.True( studio.CreateValidationReport().AtExport.ProfileChanged && studio.CreateValidationReport().Profile.GetProperty( "AllowedClasses" ).EnumerateArray().Any( value => value.GetString() == "body-text" ) );
        ChangeProfile( studio, profile => profile with
        {
            AllowedElements = null!
        } );
        Execute( studio, "validation" );
        var failed = studio.CreateValidationReport();
        Assert.True( !failed.ValidationCompleted && failed.Failure!.Contains( "AllowedElements" ) && studio.Commands[ "report" ].All( control => control.IsEnabled ) );
        Execute( studio, "report" );
        using ( var json = JsonDocument.Parse( File.ReadAllText( path ) ) )
        {
            Assert.False( json.RootElement.GetProperty( "validationCompleted" ).GetBoolean() );
        }

        Assert.True( buffer.Draft == draft && Preserved( book, baseline ) );
    }

    // Introduced by 27816614 "Export immutable scoped validation reports as protected JSON snapshots" (no issue cited):
    // a failed validation JSON write restores the controls, and concurrent edits do not change the exported snapshot.
    [ AvaloniaFact( DisplayName = "Validation JSON report write failures restore controls and concurrent edits do not change the exported snapshot" ) ]
    public void ValidationJsonReportWriteFailuresRestoreControls()
    {
        var studio = OpenRevision( NavigationBook() );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var path = Path.Combine( TempDirectory, "report-failure.json" );
        var done = new TaskCompletionSource();
        ValidationReportDocument? captured = null;
        studio.Files.WriteReport = ( report, _, _ ) =>
                {
                    captured = report;
                    return done.Task;
                };
        var pending = studio.ExportValidationReportToAsync( path );
        Assert.True( captured is not null && !studio.DocumentHost.IsEnabled && studio.Commands[ "report" ].All( control => !control.IsEnabled ) );
        try
        {
            Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "blocked-during-report.bookproof" ) ) );
            throw new CheckFailedException( "Save raced report export" );
        }
        catch ( InvalidOperationException ex )
        {
            Assert.Contains( "report export", ex.Message, StringComparison.Ordinal );
        }
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer draft -->" );
        Assert.True( !captured!.AtExport.HasUnvalidatedDrafts && studio.Session.HasDrafts );
        done.SetResult();
        Pump( pending );
        Assert.True( studio.DocumentHost.IsEnabled && studio.Commands[ "report" ].All( control => control.IsEnabled ) && buffer.Modified );
        studio.Files.WriteReport = ( _, _, _ ) => throw new IOException( "Simulated report disk failure" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        Execute( studio, "report" );
        // #681. Findings owns the retry hint and error state of every report command surface.
        Assert.True( studio.DocumentHost.IsEnabled && studio.GlobalStatus.Text!.Contains( "Simulated report disk failure" ) );
        var controls = studio.Commands[ ValidationReportCommands.Report ];
        Assert.True( controls.Count > 0 && controls.All( control => control.Classes.Contains( StudioClasses.FileError ) ) );
        Assert.True( controls.All( control => AutomationProperties.GetHelpText( control )?.Contains( "Simulated report disk failure" ) == true ) );
        studio.Files.WriteReport = null;
        Execute( studio, "report" );
        Assert.True( File.Exists( path ) && buffer.Modified );
        Assert.True( controls.All( control => !control.Classes.Contains( StudioClasses.FileError ) ) );
        Assert.True( controls.All( control => AutomationProperties.GetHelpText( control ) == FindingsText.ReportExportHelp ) );
        foreach ( var ( extension, command ) in new[] { ( ".html", "report-html" ), ( ".txt", "report-text" ) } )
        {
            var destination = Path.ChangeExtension( path, extension );
            var saving = new AskedDialog<string>();
            studio.Files.SavePath = ( _, pattern ) => saving.Answer( pattern, destination );
            Execute( studio, command );
            Assert.Equal( "*" + extension, saving.Request );
            var document = File.ReadAllText( destination );
            Assert.True( document.Length > 0 && buffer.Modified && ( extension == ".html" ? document.Contains( "<table>", StringComparison.Ordinal ) : !document.StartsWith( "<!doctype", StringComparison.Ordinal ) ) );
        }
    }

    // Issue #470: the native validation report picker cannot redirect an export to a replacement revision's result.
    [ AvaloniaFact( DisplayName = "A replacement revision during the validation report picker leaves the destination untouched" ) ]
    public void ReplacementDuringReportPickerWritesNothing()
    {
        var studio = OpenRevision( NavigationBook() );
        var replacement = NavigationBook();
        var destination = Path.Combine( TempDirectory, "validation-report-replaced.json" );
        const string existing = "Previously exported validation report";
        File.WriteAllText( destination, existing );
        studio.Files.SavePath = async ( _, _ ) =>
        {
            studio.Session.SetBook( BookSide.Revision, replacement );
            await studio.RefreshLiveAsync();
            return destination;
        };
        Execute( studio, "report" );
        Assert.True( File.ReadAllText( destination ) == existing && studio.GlobalStatus.Text == FindingsText.ValidationReportSourceChanged,
            "The export wrote a different validation result into the selected file" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( destination );
        Execute( studio, "report" );
        Assert.True( File.ReadAllText( destination ) != existing, "Retrying the report of the replacement revision failed" );
    }

    // Introduced by f45a6fa5 "Cover Design review mark isolation through copy preview and persistence" (no issue
    // cited): Design difference and review marks stay out of copied XHTML and CSS, the saved project and the EPUB.
    // Issue #503 (TD-56): the project save and the EPUB export go through SaveAndExport, so renaming the temp
    // folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Design difference and review marks stay outside clipboard XHTML CSS and EPUB when invalid drafts use the last valid preview" ) ]
    public void ReviewMarksStayOutOfBook()
    {
        var before = NavigationBook();
        var after = NavigationBook();
        var source = after.GetDocumentSource( "book.xhtml" );
        Pump( after.ReplaceDocumentSourceAsync( "book.xhtml", source.Replace( "judgement", "judgment" ) ) );
        var originalBytes = Snapshot( before );
        var revisionBytes = Snapshot( after );
        var studio = OpenBooks( before, after );
        Execute( studio, "current-html" );
        var paragraph = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First( block => block.Tag is DocumentLocation
        {
            Side: BookSide.Original
        } && block.Inlines!.OfType<Run>().Any( run => run.TextDecorations == TextDecorations.Strikethrough ) );
        paragraph.Focus();
        paragraph.SelectAll();
        var selected = paragraph.SelectedText;
        paragraph.ContextMenu!.Items.OfType<MenuItem>().Single( item => item.Header as string == "Copy selected text" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        var copy = studio.Clipboard!.TryGetTextAsync();
        Pump( copy );
        Assert.True( copy.GetAwaiter().GetResult() == selected && !string.IsNullOrWhiteSpace( selected ) );
        var change = ComparisonEngine.Compare( before, after, studio.Session.Project.Options ).Changes.First();
        studio.Session.MarkReviewed( change, true );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- unclosed" );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( buffer.Error is not null && studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().Where( block => block.Tag is DocumentLocation
        {
            Side: BookSide.Revision
        } ).SelectMany( block => block.Inlines?.OfType<Run>() ?? [] ).All( run => run.TextDecorations != TextDecorations.Underline && run.TextDecorations != TextDecorations.Strikethrough ) );
        Assert.True( Preserved( after, revisionBytes ) && Preserved( before, originalBytes ) && studio.Session.Project.Reviewed.Contains( change.Fingerprint ) );
        buffer.Discard();
        Pump( studio.RefreshLiveAsync() );
        var ( loaded, exported ) = SaveAndExport( studio, "design-review-isolation" );
        Assert.True( loaded.Reviewed.Contains( change.Fingerprint ) && revisionBytes.All( r => loaded.After!.Resources[ r.Key ].SequenceEqual( r.Value ) && exported.Resources[ r.Key ].SequenceEqual( r.Value ) ) && originalBytes.All( r => loaded.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
    }

    [ AvaloniaFact( DisplayName = "Difference shape cues and accessible legend remain explicit across themes Code and edited Design without changing book markup" ) ]
    public void DifferenceShapeCuesAndAccessibleLegendRemainExplicit()
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var book = studio.Session.Project.After!;
        var bytes = Snapshot( book );
        foreach ( var theme in new[] { "theme-light", "theme-dark" } )
        {
            Pump( studio.ExecuteAsync( theme ) );
            var runs = DesignTextRuns( studio );
            Assert.True( runs.Any( run => run.TextDecorations == TextDecorations.Strikethrough ) && runs.Any( run => run.TextDecorations == TextDecorations.Underline ) );
            var peer = ControlAutomationPeer.CreatePeerForElement( studio.DocumentStatus );
            Assert.True( peer.GetHelpText().Contains( "struck through" ) && peer.GetHelpText().Contains( "underlined" ) && peer.GetHelpText().Contains( "additional cue" ) );
        }
        Execute( studio, "view-code" );
        Assert.Contains( "Raw source view", AutomationProperties.GetHelpText( studio.DocumentStatus ), StringComparison.Ordinal );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- uncommitted difference test -->" );
        Execute( studio, "view-design" );
        Assert.True( AutomationProperties.GetHelpText( studio.DocumentStatus )!.Contains( "without committed difference marks" ) && Preserved( book, bytes ) && buffer.Modified );
    }

    [ AvaloniaFact( DisplayName = "Input opening picker cancellation invalid candidates and stale confirmation preserve every current draft and source" ) ]
    public void RefusedInputKeepsDrafts()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code" );
        var book = studio.Session.Project.After!;
        var ( buffer, other, draft ) = LeaveUnsavedDrafts( studio, "<!-- preserve input draft -->" );
        var prompts = 0;
        studio.Answers.Unsaved = () =>
                {
                    prompts ++;
                    return Task.FromResult( ConfirmationChoice.Discard );
                };
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( null );
        Execute( studio, "open-revision" );
        Assert.True( prompts == 0 && buffer.Draft == draft && other.Draft == "<invalid" );
        var invalid = Path.Combine( TempDirectory, "not-an-epub.epub" );
        File.WriteAllText( invalid, "<html><body>Not an EPUB archive</body></html>" );
        var rejected = false;
        try
        {
            Pump( studio.OpenBookFromPathAsync( BookSide.Revision, invalid ) );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }
        Assert.True( rejected && prompts == 0 && ReferenceEquals( book, studio.Session.Project.After ) && buffer.Draft == draft && other.Draft == "<invalid" );
        studio.Answers.Unsaved = () =>
                {
                    prompts ++;
                    studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer input -->" );
                    return Task.FromResult( ConfirmationChoice.Discard );
                };
        Pump( studio.OpenBookFromPathAsync( BookSide.Revision, Path.Combine( RepositoryRoot, "samples/revision.epub" ) ) );
        Assert.True( prompts == 1 && ReferenceEquals( book, studio.Session.Project.After ) && buffer.Modified && buffer.Draft.Contains( "newer input" ) && other.Draft == "<invalid" );
    }

    // Introduced by 1e027128 "Guard every input replacement and pending-draft close decision" (no issue cited):
    // replacing a book input honors a cancelled Save picker, Cancel and an explicit scoped Discard. Issue #503
    // (TD-56): the three replacement attempts share one local function, so renaming the repository root member to
    // RepositoryRoot leaves no copied block.
    [ AvaloniaFact( DisplayName = "Book input replacement honors Save picker cancellation Cancel and explicit scoped Discard after validation" ) ]
    public void BookReplacementAsksAboutDraftsAfterValidation()
    {
        var studio = OpenRevision( NavigationBook() );
        var before = studio.Session.Project.After!;
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- save picker canceled -->" );
        var draft = buffer.Draft;

        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( null );
        ReplaceRevision( ConfirmationChoice.Save );
        Assert.True( ReferenceEquals( before, studio.Session.Project.After ) && buffer.Modified && buffer.Draft == draft );
        ReplaceRevision( ConfirmationChoice.Cancel );
        Assert.True( ReferenceEquals( before, studio.Session.Project.After ) && buffer.Draft == draft );
        ReplaceRevision( ConfirmationChoice.Discard );
        Assert.True( !ReferenceEquals( before, studio.Session.Project.After ) && !studio.Session.HasDrafts );
        return;

        void ReplaceRevision( ConfirmationChoice unsavedAnswer )
        {
            studio.Answers.Unsaved = () => Task.FromResult( unsavedAnswer );
            Pump( studio.OpenBookFromPathAsync( BookSide.Revision, Path.Combine( RepositoryRoot, "samples/revision.epub" ) ) );
        }
    }

    [ AvaloniaFact( DisplayName = "PDF replacement validates before prompting and retains unrelated valid or invalid book drafts on unsaved replacement" ) ]
    public void PdfReplacementValidatesBeforePrompting()
    {
        var studio = OpenRevision( NavigationBook() );
        studio.PdfPages.Renderer = new PdfPageCache( studio.Options.Pdf, ( _, page ) => PdfPng( 80 + page ) );
        var pdf = SampleBytes( "source.pdf" );
        Pump( studio.LoadLivePdfAsync( pdf, "old-scan.pdf" ) );
        var ( buffer, other, draft ) = LeaveUnsavedDrafts( studio, "<!-- retain PDF draft -->" );
        var prompts = 0;
        var answer = ConfirmationChoice.Replace;
        studio.Answers.ReplacePdf = () =>
        {
            prompts ++;
            return Task.FromResult( answer );
        };
        var invalid = Path.Combine( TempDirectory, "invalid-replacement.pdf" );
        File.WriteAllText( invalid, "not a PDF" );
        var rejected = false;
        try
        {
            Pump( studio.OpenPdfFromPathAsync( invalid ) );
        }
        catch ( Exception )
        {
            rejected = true;
        }
        Assert.True( rejected && prompts == 0 && pdf.SequenceEqual( studio.Session.Project.PdfContent ) && buffer.Draft == draft && other.Draft == "<invalid" );
        answer = ConfirmationChoice.Cancel;
        var sample = Path.Combine( RepositoryRoot, "samples/source.pdf" );
        Pump( studio.OpenPdfFromPathAsync( sample ) );
        Assert.True( prompts == 1 && studio.Session.Project.PdfName == "old-scan.pdf" && buffer.Modified );
        answer = ConfirmationChoice.Replace;
        Pump( studio.OpenPdfFromPathAsync( sample ) );
        Assert.True( prompts == 2 && studio.Session.Project.PdfName == "source.pdf" && buffer.Draft == draft && other.Draft == "<invalid" && buffer.Modified && other.Modified );
    }
}
