using System.Xml.Linq;
using Avalonia.Automation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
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
            code.Select( code.Text.IndexOf( "existing", StringComparison.Ordinal ) + 2, 0 );
            code.TextArea.Focus();
            studio.DialogAnswers.Link = request =>
            {
                Check( request.Target.Existing && !request.CanSet );
                return Task.FromResult<LinkEdit?>( new( "", Remove: true ) );
            };
            Execute( studio, "insert-link" );
            var xml = XDocument.Parse( buffer.Draft );
            Check( GuiListElement( xml, "old" ).Name.LocalName == "span" && GuiListElement( xml, "old" ).Value == "existing", studio.GlobalStatus.Text ?? "Link removal did not update the active draft" );
            studio.CloseTestSession();
        } );
        Test( "A link dialog rejects changed selection source target drafts profile and active resource",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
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
                var entered = new TaskCompletionSource();
                var choice = new TaskCompletionSource<LinkEdit?>();
                studio.DialogAnswers.Link = _ =>
                {
                    entered.SetResult();
                    return choice.Task;
                };
                var editing = studio.ExecuteAsync( "insert-link" );
                Pump( entered.Task );
                var expected = buffer.Draft;
                if ( change == "selection" )
                {
                    code.CaretOffset ++;
                }
                else if ( change == "source" )
                {
                    expected += "<!-- newer edit -->";
                    code.Text = expected;
                }
                else if ( change == "target" )
                {
                    var target = studio.Session.Open( BookSide.Revision, "second.xhtml" );
                    studio.Session.UpdateDraft( target, target.Draft + "<!-- target changed -->" );
                }
                else if ( change == "profile" )
                {
                    ChangeProfile( studio, profile => profile with
                    {
                        AllowedAttributes = With( profile.AllowedAttributes, "data-link-test" )
                    } );
                }
                else
                {
                    studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
                }
                choice.SetResult( new( "#target" ) );
                Pump( editing );
                Check( buffer.Draft == expected && studio.GlobalStatus.Text == UiText.LinkContextChanged, change );
            }
            studio.CloseTestSession();
        } );
        Test( "The link editor exposes accessible reference and ID choices with themed geometry and profile-aware actions",
            () =>
        {
            var dialog = Track( new SourceLinkDialog( new( new( true, "#target" ), [ "#target" ], false ) ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            var reference = dialog.FindControl<TextBox>( "LinkReference" )!;
            var targets = dialog.FindControl<ComboBox>( "LinkTargets" )!;
            Check( AutomationProperties.GetName( reference ) == UiText.LinkReference && AutomationProperties.GetName( targets ) == UiText.ExistingLinkTargets );
            Check( reference.Text == "#target" && targets.Items.Count == 1 );
            Check( dialog.Width == ( double ) dialog.FindResource( "Studio.Layout.SourceLinkDialog.Width" )! );
            var buttons = dialog.GetVisualDescendants().OfType<Button>().ToArray();
            Check( !buttons.Single( button => Equals( button.Content, UiText.ApplyToDrafts ) ).IsEnabled );
            Check( buttons.Single( button => Equals( button.Content, UiText.RemoveLink ) ).IsEnabled );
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
            var paragraph = ( EditableDesignParagraph ) studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "a" } ).Value;
            paragraph.OpenEditor( 5, 0 );
        }
        studio.DialogAnswers.Link = request =>
        {
            Check( !request.Target.Existing && request.CanSet && request.Targets.Contains( "#target" ) );
            return Task.FromResult<LinkEdit?>( new( "#target" ) );
        };
        Execute( studio, "insert-link" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Check( buffer.Modified && buffer.Error is null && Preserved( book, baseline ) );
        var inserted = buffer.Draft;
        var xml = XDocument.Parse( inserted );
        var anchor = GuiListElement( xml, "a" ).Descendants().Single( element => element.Name.LocalName == "a" );
        Check( anchor.Attribute( "href" )?.Value == "#target" && anchor.Value == "Alpha" );
        studio.DialogAnswers.Link = request =>
        {
            Check( request.Target.Existing && request.Target.Href == "#target" );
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
        Check( !GuiListElement( xml, "a" ).Descendants().Any( element => element.Name.LocalName == "a" ) );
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

    /// <summary>
    /// Runs the command while only the Original is open, then loads a Revision link book and checks that the command keeps an
    /// invalid Code draft (with its error when required) and undoes it. A restricting case then places the caret, optionally
    /// focusing Code, and narrows the validation profile. Returns the draft and the profile before any restriction.
    /// </summary>
    private ( AvaloniaEdit.TextEditor Code, SourceBuffer Buffer, string Before, ValidationProfile Profile ) RefuseOriginalAndInvalidDraft( StudioWindow studio,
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
