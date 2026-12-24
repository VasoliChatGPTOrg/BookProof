using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

// Issue #421 ("Add purpose-specific presets with panels/commands per matrix"; "Validate actual command routing, editable/read-only eligibility,
// persistence, touch/desktop/browser layouts, screenshots and tests"). SingleViewTests.PurposeWorkspace has the touch layouts. The commands of a panel have
// their checks with the panel: StyleChecks, ReferenceChecks, ProofingChecks.AccessibilityAudit and PreparationChecks.AutomationWorkspace.
public sealed partial class ShellChecks
{
    private const string PurposeSource = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Purpose</title><style>.pale { color: #999 }</style></head><body>"
        + "<h1>First chapter</h1><p>Text that everyone can read.</p><h3>Skipped level</h3><p class='pale'>Pale text</p><p><img src='a.png'/></p></body></html>";

    /// <summary>
    /// A workspace of #421 with the panes that it opens with, the ones that stand in front, and the commands of its purpose that change or examine
    /// the revision.
    /// </summary>
    public static TheoryData<string, string[], string[], string[]> PurposeWorkspaces => new()
    {
        {
            "styles", [ "styles", FormattingModule.InventoryPane, WorkspaceDockingState.InspectorPane ], [ WorkspaceDockingState.InspectorPane ], [ "new-style", "modify-style", "optimize-styles" ]
        },
        {
            "references", [ "notes", RichContentModule.IndexPane, ReferencesModule.SourcesPane ], [ ReferencesModule.SourcesPane ], [ "add-citation", "insert-bibliography", "insert-index" ]
        },
        {
            "accessibility", [ EpubStructureModule.StructurePane, WorkspaceDockingState.ValidationPane ], [ WorkspaceDockingState.ValidationPane ],
            [ "accessibility-audit", "manage-languages" ]
        },
        {
            "automation", [ "automation" ], [ "automation" ], [ "automation-dry-run", "automation-apply", "automation-report" ]
        }
    };

    [ AvaloniaTheory( DisplayName = "A workspace with a purpose opens with its panes and keeps the reader's arrangement in the project, in another window and in its exported file" ) ]
    [ MemberData( nameof( PurposeWorkspaces ) ) ]
    public void PurposeWorkspacePanes( string workspace, string[] panes, string[] front, string[] commands )
    {
        var studio = OpenRevisionSource( PurposeSource );
        ResizeStudio( studio, 1440 );
        var ( buffer, draft, baseline ) = DraftParagraph( studio, "Drafted before the workspace opened." );
        Execute( studio, "workspace-" + workspace );
        Assert.Equal( panes, Docked( studio ) );
        Assert.All( front, pane => Assert.True( studio.ToolDock!.IsSelected( pane ), pane + " is not in front" ) );
        Assert.True( studio.DocumentHost.IsEffectivelyVisible && studio.InspectorHost.IsEffectivelyVisible, "The panes do not stand beside the text" );
        Assert.All( commands, command => Assert.NotEmpty( studio.Commands[ command ] ) );
        SaveCapture( studio, "purpose-" + workspace + ".png" );

        // What the reader closes stays closed in the project, in a second window and in the workspace that is given to somebody else.
        Execute( studio, "toggle-panel:" + front[ 0 ] );
        var kept = panes.Except( [ front[ 0 ] ] ).ToArray();
        Assert.Equal( kept, Docked( studio ) );
        var file = Path.Combine( TempDirectory, workspace + ".bpworkspace" );
        ExportTo( studio, "workspace-export", file );
        Assert.True( buffer.Draft == draft && buffer.Modified && Preserved( studio.Session.Project.After!, baseline ), "A workspace changed the draft or the book" );
        ReopenProject( studio, workspace + ".bookproof" );
        var saved = Snapshot( studio.Session.Project.After! );
        Assert.Equal( kept, Docked( studio ) );
        var second = RestoreInSecondWindow( studio, workspace + "-second.bookproof" );
        Assert.Equal( kept, Docked( second ) );
        second.CloseTestSession();

        Execute( studio, "layout-reset" );
        Assert.Equal( panes, Docked( studio ) );
        var exported = CustomWorkspaceFile.Parse( File.ReadAllText( file ), _ => true ).Workspace;
        File.WriteAllText( file, CustomWorkspaceFile.Serialize( exported with
        {
            Id = "own",
            Name = "Own"
        } ) );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
        Execute( studio, "workspace-import", "workspace-custom:own" );
        Assert.Equal( kept, Docked( studio ) );
        Assert.True( Preserved( studio.Session.Project.After!, saved ), "The arrangement of a workspace changed the saved book" );
        studio.CloseTestSession();
        return;

        string[] Docked( StudioWindow window ) => [ .. panes.Where( pane => !window.ToolDock!.IsHidden( pane ) ) ];
    }

    // "editable/read-only eligibility": the original is the edition that nobody changes. Without a revision neither the workspace nor a command of it
    // acts, and each says why.
    [ AvaloniaTheory( DisplayName = "A workspace with a purpose and its commands refuse a read-only book with a reason" ) ]
    [ MemberData( nameof( PurposeWorkspaces ) ) ]
    public void PurposeWorkspaceRefusesReadOnlyBook( string workspace, string[] panes, string[] front, string[] commands )
    {
        var studio = OpenStudio();
        Pump( studio.LoadBookAsync( BookSide.Original, Sample( "revision.epub" ) ) );
        var baseline = Snapshot( studio.Session.Project.Before! );
        var open = studio.State.ActiveWorkspace;
        foreach ( var command in commands.Prepend( "workspace-" + workspace ) )
        {
            Assert.False( string.IsNullOrWhiteSpace( studio.CommandUnavailable( command ) ), command + " offers to act on the original" );
            Execute( studio, command );
            Assert.True( studio.State.ActiveWorkspace == open && studio.Session.HistoryCount == 0, command + " acted on the original" );
        }

        Assert.All( panes.Except( [ WorkspaceDockingState.InspectorPane, WorkspaceDockingState.ValidationPane ] ), pane => Assert.True( studio.ToolDock!.IsHidden( pane ), pane + " opened" ) );
        Assert.True( Preserved( studio.Session.Project.Before!, baseline ) && front.Length > 0, "The original changed" );
        studio.CloseTestSession();
    }

    // "contrast, audit and exact navigation": the audit fills Problems below the text, and a row opens the element that it names. The Structure pane
    // beside the text shows the same document in reading order.
    [ AvaloniaFact( DisplayName = "The Accessibility workspace lists the audit with contrast in Problems and opens the exact element of a row" ) ]
    public void AccessibilityWorkspaceAudit()
    {
        var studio = OpenRevisionSource( PurposeSource );
        ResizeStudio( studio, 1440 );
        studio.DialogAnswers.AccessibilityFindings = _ => Task.FromResult<AccessibilityAuditFinding?>( null );
        Execute( studio, "workspace-accessibility", "accessibility-audit" );
        var problems = Find<ListBox>( studio, "StudioProblems" );
        var findings = problems.Items.OfType<AccessibilityAuditFinding>().ToArray();
        Assert.Equal( [ AccessibilityRule.ImageWithoutAlternative, AccessibilityRule.SkippedHeadingLevel, AccessibilityRule.LowContrast ], findings.Select( finding => finding.Audit.Rule ) );
        Assert.Contains( "h3 · Skipped level", Pane( studio, "StudioStructure" ).Rows( "Blocks" ) );
        SaveCapture( studio, "purpose-accessibility-audit.png" );

        problems.SelectedItem = findings[ ^ 1 ];
        Find<Button>( studio, "StudioProblemOpenSource" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.Equal( "<p class='pale'>", studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText );
        studio.CloseTestSession();
    }
}
