using System.Xml.Linq;
using Avalonia.Automation;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    private void LinkEditing()
    {
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} inserts edits and removes links through the shared draft with Undo Redo and export",
                () => CheckLinkWorkflow( mode ) );
        }
        // Introduced by bafac142 "Edit and validate links in shared Revision source drafts" (no issue cited): link commands
        // preserve the Original, invalid drafts and profile restrictions while still allowing removal.
        Test( "Link commands preserve Original invalid drafts and profile restrictions while allowing removal",
            () =>
        {
            var studio = OpenStudio();
            var original = LinkBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            studio.DialogAnswers.Link = _ => throw new CheckFailedException( "A protected source must not open the link dialog" );
            var ( code, buffer, _, _ ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-link" ) );
            Check( Preserved( original, baseline ) );
            ChangeProfile( studio, NoElementsAllowed );
            code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ), 5 );
            studio.DialogAnswers.Link = request =>
            {
                Check( !request.CanSet );
                return Task.FromResult<LinkEdit?>( new( "#target" ) );
            };
            var before = buffer.Draft;
            Execute( studio, "insert-link" );
            Check( buffer.Draft == before );
            PlaceCaretInText( code, "existing", 2 );
            studio.DialogAnswers.Link = request =>
            {
                Check( request.Target.Existing && !request.CanSet );
                return Task.FromResult<LinkEdit?>( new( "", Remove: true ) );
            };
            Execute( studio, "insert-link" );
            var xml = XDocument.Parse( buffer.Draft );
            Check( GuiListElement( xml, "old" ).Name.LocalName == "span" && GuiListElement( xml, "old" ).Value == "existing", studio.GlobalStatus.Text ?? "Link removal did not update the active draft" );
        } );
        Test( "A link dialog rejects changed selection source target drafts profile and active resource",
            () =>
        {
            var ( studio, buffer ) = OpenLinkBookCodeBuffer();
            foreach ( var change in new[]
            {
                "selection", "source", "target", "profile", "resource"
            } )
            {
                studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
                Pump( studio.RefreshLiveAsync( false ) );
                var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
                code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ), 5 );
                code.TextArea.Focus();
                var held = new HeldAnswer<LinkEdit>();
                studio.DialogAnswers.Link = _ => held.Ask();
                var editing = held.Show( studio, "insert-link" );
                var expected = buffer.Draft;
                switch ( change )
                {
                    case "selection":
                        code.CaretOffset ++;
                        break;
                    case "source":
                        expected += "<!-- newer edit -->";
                        code.Text = expected;
                        break;
                    case "target":
                        var target = AppendToDraft( studio, "second.xhtml", "<!-- target changed -->" );
                        break;
                    case "profile":
                        AllowAttribute( studio, "data-link-test" );
                        break;
                    default:
                        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                        break;
                }
                held.Close( new( "#target" ) );
                Pump( editing );
                Check( buffer.Draft == expected && studio.GlobalStatus.Text == RichContentText.LinkContextChanged, change );
            }
        } );
        Test( "The link editor exposes accessible reference and ID choices with themed geometry and profile-aware actions",
            () =>
        {
            var dialog = Track( new DialogViewWindow( new SourceLinkDialog( new( new( true, "#target" ), [ "#target" ], false ) ) ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            var reference = dialog.FindControl<TextBox>( "LinkReference" )!;
            var targets = dialog.FindControl<ComboBox>( "LinkTargets" )!;
            Check( AutomationProperties.GetName( reference ) == RichContentText.LinkReference && AutomationProperties.GetName( targets ) == RichContentText.ExistingLinkTargets );
            Check( reference.Text == "#target" && targets.Items.Count == 1 );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceLinkDialog.Width" )! );
            var buttons = dialog.GetVisualDescendants().OfType<Button>().ToArray();
            Check( !buttons.Single( button => Equals( button.Content, ControlsText.ApplyToDrafts ) ).IsEnabled );
            Check( buttons.Single( button => Equals( button.Content, RichContentText.RemoveLink ) ).IsEnabled );
            dialog.Close();
        } );
    }

    private void CheckLinkWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var book = LinkBook();
        var baseline = Snapshot( book );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var start = code.Text.IndexOf( "Alpha", StringComparison.Ordinal );
            new SourceSelection( start + 5, start ).Restore( code, true );
        }
        else
        {
            var paragraph = RevisionDesignParagraph( studio, "a" );
            paragraph.OpenEditor( 5, 0 );
        }
        studio.DialogAnswers.Link = request =>
        {
            Check( !request.Target.Existing && request.CanSet && request.Targets.Contains( "#target" ) );
            return Task.FromResult<LinkEdit?>( new( "#target" ) );
        };
        Execute( studio, "insert-link" );
        var buffer = ModifiedValidDraft( studio, "book.xhtml", () => Preserved( book, baseline ) );
        var inserted = buffer.Draft;
        var xml = XDocument.Parse( inserted );
        var anchor = GuiListElement( xml, "a" ).Descendants().Single( element => element.Name.LocalName == "a" );
        Check( anchor.Attribute( "href" )?.Value == "#target" && anchor.Value == "Alpha" );
        studio.DialogAnswers.Link = request =>
        {
            Check( request.Target is { Existing: true, Href: "#target" } );
            return Task.FromResult<LinkEdit?>( new( "https://example.com/" ) );
        };
        Execute( studio, "insert-link" );
        var edited = buffer.Draft;
        xml = XDocument.Parse( edited );
        Check( GuiListElement( xml, "a" ).Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "https://example.com/" );
        studio.DialogAnswers.Link = _ => Task.FromResult<LinkEdit?>( new( "javascript:run" ) );
        Execute( studio, "insert-link" );
        Check( buffer.Draft == edited );
        studio.DialogAnswers.Link = _ => Task.FromResult<LinkEdit?>( new( "", Remove: true ) );
        Execute( studio, "insert-link" );
        var removed = buffer.Draft;
        xml = XDocument.Parse( removed );
        Check( GuiListElement( xml, "a" ).Descendants().All( element => element.Name.LocalName != "a" ) );
        Check( GuiListElement( xml, "mark" ).Name.LocalName == "strong" );
        Execute( studio, "undo" );
        Check( buffer.Draft == edited );
        Execute( studio, "redo" );
        Check( buffer.Draft == removed && Preserved( book, baseline ) );
        Execute( studio, "apply-drafts" );
        Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == removed && !buffer.Modified );
        Check( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => studio.Session.Project.After!.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
        studio.CloseTestSession();
    }

    /// <summary>A validation profile restriction that allows no elements.</summary>
    private static ValidationProfile NoElementsAllowed( ValidationProfile current ) => current with
    {
        AllowedElements = ValidationProfile.Set( [] )
    };

    /// <summary>
    /// A note, table, image or link command whose refusals are checked: <see cref="Restrict"/> narrows the profile once the
    /// caret is <see cref="AlphaOffset"/> characters into "Alpha".
    /// </summary>
    private sealed record InvalidDraftCase( string Command, Func<ValidationProfile, ValidationProfile>? Restrict = null, int AlphaOffset = 2, bool Focus = true,
        bool RequireError = true );

    // Shared by the content command checks: a dialog answer that stays open until the check closes it, so the document can change
    // while the dialog is shown. One owner for the two completion sources, required by the duplicate-code gate (CodeMetrics clones);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private sealed class HeldAnswer<TResult>
        where TResult : class
    {
        private readonly TaskCompletionSource entered = new();
        private readonly TaskCompletionSource<TResult?> choice = new();

        /// <summary>The dialog answer: records that it was asked and stays open.</summary>
        public Task<TResult?> Ask()
        {
            entered.SetResult();
            return choice.Task;
        }

        /// <summary>Starts a command and returns once its dialog has been asked; the command stays pending.</summary>
        public Task Show( StudioWindow studio, string command )
        {
            var editing = studio.ExecuteAsync( command );
            Pump( entered.Task );
            return editing;
        }

        /// <summary>Closes the dialog with its result.</summary>
        public void Close( TResult? result ) => choice.SetResult( result );
    }

    // Shared by the content command checks: a command refused by the restricted profile leaves the draft as it was, and the earlier
    // profile then returns. One owner for the three steps (same gate and owner request as above).
    private void RestrictedCommandKeepsDraft( StudioWindow studio, string command, SourceBuffer buffer, string before, ValidationProfile profile )
    {
        Execute( studio, command );
        Check( buffer.Draft == before );
        studio.Session.ChangeValidationProfile( profile );
    }

    // Shared by the content command checks: a command run on the link book, with the revision draft it left and its parsed markup.
    // One owner for the steps (same gate and owner request as above).
    private ( SourceBuffer Buffer, string Draft, XDocument Xml ) ExecuteOnLinkBook( StudioWindow studio, string command )
    {
        Execute( studio, command );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var ( draft, xml ) = ParsedDraft( buffer );
        return ( buffer, draft, xml );
    }

    /// <summary>A draft as it stands with its parsed markup.</summary>
    private static ( string Draft, XDocument Xml ) ParsedDraft( SourceBuffer buffer )
    {
        var draft = buffer.Draft;
        return ( draft, XDocument.Parse( draft ) );
    }

    // Shared by the content command checks: undo returns the created draft and redo, shown in Split, the updated one. One owner for
    // the four steps (same gate and owner request as above).
    private void UndoThenRedoInSplit( StudioWindow studio, SourceBuffer buffer, string created, string updated )
    {
        Execute( studio, "undo" );
        Check( buffer.Draft == created );
        Execute( studio, "redo", "view-split" );
        Check( buffer.Draft == updated );
    }

    /// <summary>Whether the link book still carries its emphasis and the old link's target.</summary>
    private static bool KeepsEmphasisAndOldLink( XDocument xml )
        => GuiListElement( xml, "mark" ).Name.LocalName == "strong" && GuiListElement( xml, "old" ).Attribute( "href" )?.Value == "#a";

    /// <summary>
    /// Runs the command while only the Original is open, then loads a Revision link book and checks that the command keeps an
    /// invalid Code draft (with its error when required) and undoes it. A restricting case then places the caret, optionally
    /// focusing Code, and narrows the validation profile. Returns the draft and the profile before any restriction.
    /// </summary>
    private ( TextEditor Code, SourceBuffer Buffer, string Before, ValidationProfile Profile ) RefuseOriginalAndInvalidDraft( StudioWindow studio,
        InvalidDraftCase refusal )
    {
        Execute( studio, refusal.Command );
        Pump( studio.LoadBookAsync( BookSide.Revision, LinkBook() ) );
        Execute( studio, "view-code" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        code.Text = "<html";
        Execute( studio, refusal.Command );
        Check( buffer.Draft == "<html" && ( !refusal.RequireError || buffer.Error is not null ) );
        Execute( studio, "undo" );
        var profile = studio.Session.Project.Profile;
        if ( refusal.Restrict is null )
            return ( code, buffer, buffer.Draft, profile );
        code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ) + refusal.AlphaOffset, 0 );
        if ( refusal.Focus )
        {
            code.TextArea.Focus();
        }

        ChangeProfile( studio, refusal.Restrict );
        return ( code, buffer, buffer.Draft, profile );
    }

    private Book LinkBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Links</title></head><body><p id='a'>Alpha <strong id='mark'>bold</strong></p><p id='target'>Target <a id='old' href='#a'>existing</a></p></body></html>" ) );
        return book;
    }
}
