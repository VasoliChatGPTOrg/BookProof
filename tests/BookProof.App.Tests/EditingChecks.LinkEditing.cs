using System.Xml.Linq;
using Avalonia.Automation;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    // Introduced by bafac142 "Edit and validate links in shared Revision source drafts" (no issue cited): link commands
    // preserve the Original, invalid drafts and profile restrictions while still allowing removal.
    [ AvaloniaFact( DisplayName = "Link commands preserve Original invalid drafts and profile restrictions while allowing removal" ) ]
    public void LinkCommandsPreserveOriginalInvalidDrafts()
    {
        var ( studio, original, baseline ) = OpenLinkOriginal();
        Execute( studio, "view-code" );
        studio.DialogAnswers.Link = _ => throw new CheckFailedException( "A protected source must not open the link dialog" );
        var ( code, buffer, _, _ ) = RefuseOriginalAndInvalidDraft( studio, new( "insert-link" ) );
        Assert.True( Preserved( original, baseline ) );
        ChangeProfile( studio, NoElementsAllowed );
        code.Select( code.Text.IndexOf( "Alpha", StringComparison.Ordinal ), 5 );
        var restricted = new AskedDialog<LinkDialogRequest>();
        studio.DialogAnswers.Link = request => restricted.Answer( request, new LinkEdit( "#target" ) );
        var before = buffer.Draft;
        Execute( studio, "insert-link" );
        Assert.True( buffer.Draft == before && !restricted.Request.CanSet );
        PlaceCaretInText( code, "existing", 2 );
        var removing = new AskedDialog<LinkDialogRequest>();
        studio.DialogAnswers.Link = request => removing.Answer( request, new LinkEdit( "", Remove: true ) );
        Execute( studio, "insert-link" );
        Assert.True( removing.Request.Target.Existing && !removing.Request.CanSet );
        var xml = XDocument.Parse( buffer.Draft );
        Assert.True( GuiListElement( xml, "old" ).Name.LocalName == "span" && GuiListElement( xml, "old" ).Value == "existing", studio.GlobalStatus.Text ?? "Link removal did not update the active draft" );
    }

    [ AvaloniaFact( DisplayName = "A link dialog rejects changed selection source target drafts profile and active resource" ) ]
    public void LinkDialogRejectsChangedContext()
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
                    AppendToDraft( studio, "second.xhtml", "<!-- target changed -->" );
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
            Assert.True( buffer.Draft == expected && studio.GlobalStatus.Text == RichContentText.LinkContextChanged, change );
        }
    }

    [ AvaloniaFact( DisplayName = "The link editor exposes accessible reference and ID choices with themed geometry and profile-aware actions" ) ]
    public void LinkEditorExposesAccessibleReference()
    {
        var dialog = Track( new DialogViewWindow( new SourceLinkDialog( new( new( true, "#target" ), [ "#target" ], false ) ) ) );
        dialog.Show();
        Dispatcher.UIThread.RunJobs();
        var reference = dialog.FindControl<TextBox>( "LinkReference" )!;
        var targets = dialog.FindControl<ComboBox>( "LinkTargets" )!;
        Assert.True( AutomationProperties.GetName( reference ) == RichContentText.LinkReference && AutomationProperties.GetName( targets ) == RichContentText.ExistingLinkTargets );
        Assert.True( reference.Text == "#target" && targets.Items.Count == 1 );
        Assert.True( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceLinkDialog.Width" )! );
        var buttons = dialog.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.False( buttons.Single( button => Equals( button.Content, ControlsText.ApplyToDrafts ) ).IsEnabled );
        Assert.True( buttons.Single( button => Equals( button.Content, RichContentText.RemoveLink ) ).IsEnabled );
        dialog.Close();
    }

    // #753. Exercise both editor surfaces on Windows and capture the changed object.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Links are inserted edited and removed through the shared draft with Undo Redo and export" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckLinkWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var ( book, baseline ) = LoadSnapshot( studio, BookSide.Revision, LinkBook() );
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
        var inserting = new AskedDialog<LinkDialogRequest>();
        studio.DialogAnswers.Link = request => inserting.Answer( request, new LinkEdit( "#target" ) );
        Execute( studio, "insert-link" );
        Assert.True( !inserting.Request.Target.Existing && inserting.Request.CanSet && inserting.Request.Targets.Contains( "#target" ) );
        var buffer = ModifiedValidDraft( studio, "book.xhtml", () => Preserved( book, baseline ) );
        var inserted = buffer.Draft;
        var xml = XDocument.Parse( inserted );
        var anchor = GuiListElement( xml, "a" ).Descendants().Single( element => element.Name.LocalName == "a" );
        Assert.True( anchor.Attribute( "href" )?.Value == "#target" && anchor.Value == "Alpha" );
        var editing = new AskedDialog<LinkDialogRequest>();
        studio.DialogAnswers.Link = request => editing.Answer( request, new LinkEdit( "https://example.com/" ) );
        Execute( studio, "insert-link" );
        Assert.True( editing.Request.Target is { Existing: true, Href: "#target" } );
        var edited = buffer.Draft;
        xml = XDocument.Parse( edited );
        Assert.Equal( "https://example.com/", GuiListElement( xml, "a" ).Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value );
        SaveLaidOutCapture( studio, $"win19-753-link-{mode}.png" );
        studio.DialogAnswers.Link = _ => Task.FromResult<LinkEdit?>( new( "javascript:run" ) );
        Execute( studio, "insert-link" );
        Assert.True( buffer.Draft == edited );
        studio.DialogAnswers.Link = _ => Task.FromResult<LinkEdit?>( new( "", Remove: true ) );
        Execute( studio, "insert-link" );
        var removed = buffer.Draft;
        xml = XDocument.Parse( removed );
        Assert.True( GuiListElement( xml, "a" ).Descendants().All( element => element.Name.LocalName != "a" ) );
        Assert.Equal( "strong", GuiListElement( xml, "mark" ).Name.LocalName );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == edited );
        Execute( studio, "redo" );
        Assert.True( buffer.Draft == removed && Preserved( book, baseline ) );
        Execute( studio, "apply-drafts" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == removed && !buffer.Modified );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => studio.Session.Project.After!.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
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
        private readonly TaskCompletionSource _entered = new();
        private readonly TaskCompletionSource<TResult?> _choice = new();

        /// <summary>The dialog answer: records that it was asked and stays open.</summary>
        public Task<TResult?> Ask()
        {
            _entered.SetResult();
            return _choice.Task;
        }

        /// <summary>Starts a command and returns once its dialog has been asked; the command stays pending.</summary>
        public Task Show( StudioWindow studio, string command )
        {
            var editing = studio.ExecuteAsync( command );
            Pump( _entered.Task );
            return editing;
        }

        /// <summary>Closes the dialog with its result.</summary>
        public void Close( TResult? result ) => _choice.SetResult( result );
    }

    // Shared by the content command checks: a command refused by the restricted profile leaves the draft as it was, and the earlier
    // profile then returns. One owner for the three steps (same gate and owner request as above).
    private static void RestrictedCommandKeepsDraft( StudioWindow studio, string command, SourceBuffer buffer, string before, ValidationProfile profile )
    {
        Execute( studio, command );
        Assert.True( buffer.Draft == before );
        studio.Session.ChangeValidationProfile( profile );
    }

    // Shared by the content command checks: a command run on the link book, with the revision draft it left and its parsed markup.
    // One owner for the steps (same gate and owner request as above).
    private static ( SourceBuffer Buffer, string Draft, XDocument Xml ) ExecuteOnLinkBook( StudioWindow studio, string command )
    {
        Execute( studio, command );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var ( draft, xml ) = ParsedDraft( buffer );
        return ( buffer, draft, xml );
    }

    /// <summary>Inserts through a dialog on the link book. The dialog opens once, for a target that does not exist yet and can be set.</summary>
    private static ( SourceBuffer Buffer, string Draft, XDocument Xml ) InsertOnLinkBook( StudioWindow studio, string command, AskedDialog<( bool Existing, bool CanSet )> dialog )
    {
        var inserted = ExecuteOnLinkBook( studio, command );
        Assert.Equal( ( false, true ), dialog.Request );
        return inserted;
    }

    /// <summary>A draft as it stands with its parsed markup.</summary>
    private static ( string Draft, XDocument Xml ) ParsedDraft( SourceBuffer buffer )
    {
        var draft = buffer.Draft;
        return ( draft, XDocument.Parse( draft ) );
    }

    // Shared by the content command checks: undo returns the created draft and redo, shown in Split, the updated one. One owner for
    // the four steps (same gate and owner request as above).
    private static void UndoThenRedoInSplit( StudioWindow studio, SourceBuffer buffer, string created, string updated )
    {
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == created );
        Execute( studio, "redo", "view-split" );
        Assert.True( buffer.Draft == updated );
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
        var ( code, buffer ) = ShowRevisionCode( studio, LinkBook() );
        code.Text = "<html";
        Execute( studio, refusal.Command );
        Assert.True( buffer.Draft == "<html" && ( !refusal.RequireError || buffer.Error is not null ) );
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

    // Shared by the link, table, list and paragraph formatting workflows: one owner for opening the Revision draft an
    // edit produced and checking that it is modified and valid, with the caller's further condition in the same check,
    // required by the duplicate-code gate (tools/BookProof.CodeMetrics);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static SourceBuffer ModifiedValidDraft( StudioWindow studio, string path, Func<bool>? alsoHolds = null )
    {
        var buffer = studio.Session.Open( BookSide.Revision, path );
        Assert.True( buffer is { Modified: true, Error: null } && ( alsoHolds is null || alsoHolds() ) );
        return buffer;
    }
}
