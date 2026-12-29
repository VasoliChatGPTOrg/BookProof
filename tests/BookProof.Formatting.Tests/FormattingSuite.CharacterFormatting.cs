using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Modules;
using Vipl.BookProof.SourceEditing;
using Vipl.BookProof.SourceEditing.Tests;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Themes;
using Vipl.BookProof.Validation.Localization;
using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // 206bf6924 and #581. The painter keeps the look of one selection and gives it to another one, without its meaning: strong text
    // gives bold. It has nothing to give before the first copy, and applying is a draft edit like any other.
    [ Fact( DisplayName = "The painter gives the copied format to a later selection" ) ]
    public async Task PaintsCopiedFormat()
    {
        using var host = await CharacterHost.OpenAsync( "<p><strong>Alpha</strong> beta</p>" );
        var router = CharacterRouter( new( host ) );
        host.Select( "Alpha" );
        var draft = host.Buffer.Draft;
        var history = host.Session.HistoryCount;
        Assert.Equal( FormattingText.CopyInlineFormattingFirst, router.Unavailable( InlineFormattingCommands.Apply ) );
        Assert.Null( await router.ExecuteAsync( InlineFormattingCommands.Copy ) );
        Assert.Equal( [ FormattingText.InlineFormattingCopied, "commands" ], host.Shown() );
        Assert.Equal( draft, host.Buffer.Draft );
        Assert.Equal( history, host.Session.HistoryCount );

        host.Select( "beta" );
        Assert.Null( await router.ExecuteAsync( InlineFormattingCommands.Apply ) );
        Assert.Contains( "<p><strong>Alpha</strong> <b>beta</b></p>", host.Buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ FormattingText.CopiedFormattingApplied, "status" ], host.Shown() );
        host.Select( "beta" );
        Assert.Null( await router.ExecuteAsync( InlineFormattingCommands.Clear ) );
        Assert.Contains( "<p><strong>Alpha</strong> beta</p>", host.Buffer.Draft, StringComparison.Ordinal );
        Assert.Equal( [ FormattingText.InlineFormattingCleared, "status" ], host.Shown() );
    }

    // #240 and #581. A profile that leaves out sup or sub refuses the format before the source changes, and the buttons show a
    // format that covers all of the selection or only a part of it. #709 asks for a tooltip on every icon, so the tip names the
    // button as well and the help text alone says that the values are mixed.
    [ AvaloniaFact( DisplayName = "Script formats follow the profile and mark their buttons for the selected text" ) ]
    public async Task FormatsScripts()
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha <sup>beta</sup></p>" );
        CharacterFormatting characters = new( host );
        var router = CharacterRouter( characters );
        host.Select( "beta" );
        characters.ShowScripts();
        Assert.Equal( ( true, null ), Superscript() );
        host.Select( "ha <sup>beta" );
        characters.ShowScripts();
        Assert.Equal( ( false, FormattingText.MixedFormattingValues ), Superscript() );
        host.Select( "Alpha" );
        characters.ShowScripts();
        Assert.Equal( ( false, null ), Superscript() );

        var profile = host.Session.Project.Profile;
        host.Session.ChangeValidationProfile( profile with
        {
            AllowedElements = profile.AllowedElements.Where( element => element != HtmlTags.Superscript ).ToHashSet()
        } );
        var refused = await Assert.ThrowsAsync<InvalidDataException>( () => router.ExecuteAsync( InlineFormattingCommands.Superscript ) );
        Assert.Equal( ValidationErrors.ProfileDisallowsInlineFormatting, refused.Message );
        Assert.False( host.Buffer.Modified );
        Assert.Null( await router.ExecuteAsync( InlineFormattingCommands.Subscript ) );
        Assert.Contains( "<sub>Alpha</sub>", host.Buffer.Draft, StringComparison.Ordinal );
        return;

        ( bool Marked, string? Help ) Superscript()
        {
            var button = host.Commands[ InlineFormattingCommands.Superscript ].OfType<Button>().Single();
            Assert.StartsWith( FormattingText.RibbonSuperscript, ToolTip.GetTip( button ) as string, StringComparison.Ordinal );
            return ( button.Classes.Contains( StudioClasses.EditorActive ), AutomationProperties.GetHelpText( button ) );
        }
    }

    // #218, #239 and #581. A color belongs to the text for which it was picked. Cancel and a selection that moved meanwhile change
    // nothing, and a value that cannot be applied is a reported failure, not a lost command.
    [ Fact( DisplayName = "A picked color formats only the text it was picked for" ) ]
    public async Task AppliesPickedColor()
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha beta</p>" );
        CharacterFormatting characters = new( host );
        var router = CharacterRouter( characters );
        host.Select( "Alpha" );
        host.Pick = () => null;
        await router.ExecuteAsync( CharacterFormatting.CustomHighlight );
        host.Pick = () =>
        {
            host.Select( "beta" );
            return "#112233";
        };
        await router.ExecuteAsync( CharacterFormatting.CustomHighlight );
        Assert.Empty( host.Shown() );
        Assert.Equal( 0, host.Session.HistoryCount );

        host.Pick = () => "#112233";
        await router.ExecuteAsync( CharacterFormatting.CustomHighlight );
        Assert.Equal( [ FormattingText.CharacterFormattingApplied ], host.Shown() );
        Assert.Equal( 1, host.Session.HistoryCount );
        Assert.Contains( host.Session.Project.After!.Resources,
            resource => resource.Key.EndsWith( ".css", StringComparison.Ordinal ) &&
            Book.Decode( resource.Value ).Contains( "background-color", StringComparison.Ordinal ) );

        host.Select( "beta" );
        await characters.ApplyAsync( "font-size", CssProperties.FontSize, "}" );
        Assert.Equal( [ FormattingText.CharacterFormattingCouldNotBeApplied ], host.Shown() );
        Assert.Equal( 1, host.Session.HistoryCount );
    }

    // #218 and #646. A color in the menu is its own command, whose value follows the prefix.
    [ Theory( DisplayName = "Each color command writes its own property and value" ) ]
    [ InlineData( "text-color:#8b0000", "color", "#8b0000" ), InlineData( "highlight:#fff59d", "background-color", "#fff59d" ) ]
    [ InlineData( "color-default", "color", "inherit" ), InlineData( "custom-text-color", "color", "#112233" ) ]
    public async Task ColorCommands( string command, string property, string value )
    {
        using var host = await CharacterHost.OpenAsync( "<p>Alpha beta</p>" );
        host.Select( "beta" );
        host.Pick = () => "#112233";
        Assert.Null( await CharacterRouter( new( host ) ).ExecuteAsync( command ) );
        Assert.Equal( [ FormattingText.CharacterFormattingApplied ], host.Shown() );
        var styles = host.Session.Project.After!.Resources.Where( resource => resource.Key.EndsWith( ".css", StringComparison.Ordinal ) ).Select( resource => Book.Decode( resource.Value ) );
        Assert.Matches( $@"[{{;\s]{property}:\s*{value}\s*[;}}]", string.Concat( styles ) );
    }

    private static CommandRegistry<ICommandDeclaration> CharacterRouter( CharacterFormatting characters )
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        characters.Register( router );
        return router;
    }

    /// <summary>A chapter in Design with a text selected in it. The log keeps what the formatting and the typography showed.</summary>
    private sealed class CharacterHost : ICharacterFormattingHost, ITypographyHost, IDisposable
    {
        private readonly List<string> _log = [];
        private readonly DesignSelectionHost _selection;

        private CharacterHost( EditingSession session )
        {
            Session = session;
            Buffer = session.Open( Revision, Chapter );
            _selection = new( session, _log );
        }

        public static async Task<CharacterHost> OpenAsync( string body )
        {
            var session = RevisionSession( await ChapterBook( ( Chapter, body ) ) );
            session.Workspace.Editor = EditorView.Design;
            return new( session );
        }

        public EditingSession Session { get; }

        public SourceBuffer Buffer { get; }

        public SourceSelectionState Selections => _selection.Selections;

        public SourceContentEdits ContentEdits => _selection.Edits;

        public IReadOnlyDictionary<string, List<Control>> Commands { get; } = new Dictionary<string, List<Control>>
        {
            [ InlineFormattingCommands.Superscript ] = [ new Button() ]
        };

        /// <summary>Answers the color picker.</summary>
        public Func<string?> Pick { get; set; } = () => throw new InvalidOperationException();

        /// <summary>Answers a dialog. A null cancels it.</summary>
        public Func<DialogView, object?> Answer { get; set; } = _ => null;

        /// <summary>Ends when the user closes the open dialog.</summary>
        public Task Closing { get; set; } = Task.CompletedTask;

        public string? EditRefusal { get; set; }

        public string? PositionRefusal { get; set; }

        public bool DesignFocused { get; set; }

        /// <summary>Puts the caret into the text block that Design shows for this place of the source.</summary>
        public void PlaceCaret( string before )
        {
            using DesignDocument design = new( Buffer.Draft );
            var view = Session.Workspace.ViewFor( Buffer.Side, Buffer.Path );
            view.Selection = null;
            view.Position = design.LocationAtSource( Buffer.Side, Buffer.Path, OffsetOf( Buffer.Draft, before ) );
        }

        public void Select( string text )
        {
            DocumentLocation first = new( Buffer.Side, Buffer.Path )
            {
                SourceOffset = OffsetOf( Buffer.Draft, text )
            };
            var view = Session.Workspace.ViewFor( Buffer.Side, Buffer.Path );
            view.Selection = new( first, first with
            {
                SourceOffset = first.SourceOffset + text.Length
            } );
            view.Position = view.Selection.Active;
        }

        public string[] Shown() => TakeShown( _log );

        public string? EditingUnavailable() => EditRefusal;

        public string? SelectionUnavailable() => PositionRefusal;

        public void ResumeParagraph( SourceBuffer buffer ) => _log.Add( "resumed" );

        public async Task<T> ShowAsync<T>( DialogView view )
        {
            await Closing;
            return ( T ) Answer( view )!;
        }

        public Task<TypographyPreview?> ReviewAsync( TypographyDialogRequest request ) => throw new InvalidOperationException();

        public void UpdateContentCommands() => _log.Add( "commands" );

        public Task<string?> PickColorAsync() => Task.FromResult( Pick() );

        public bool IsExpected( Exception failure ) => failure is InvalidDataException;

        public void ReportFailure( Exception failure, string operation, string? message ) => _log.Add( message ?? operation );

        public void Dispose() => _selection.Dispose();
    }
}
