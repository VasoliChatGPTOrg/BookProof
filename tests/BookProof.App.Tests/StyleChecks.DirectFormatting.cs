using System.Xml.Linq;
using Avalonia.Media;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    private StudioWindow DirectWorkspace() => OpenRevision( DirectStyleSession().Project.After! );

    private static EditingSession DirectStyleSession()
    {
        // The window installs the policy that allows the generated classes. This session edits before the first window of the process opens (#752).
        ManagedStyles.Register();
        var book = Sample( "revision.epub" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Direct formatting</title></head><body><p id='a' class='bp-body'>Alpha <strong id='importance'>word</strong> <em id='emphasis' lang='sr'>other</em> <a id='link' href='#a'>plain</a>.</p><p id='b' class='bp-body'>Other paragraph.</p></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        var setup = new EditingSession( new ReviewProject
        {
            After = book
        } );
        Pump( setup.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults.Single( style => style.Id == BookStyles.BodyId ) ) ) );
        return setup;
    }

    // #752. Both paragraphs share a generated rule and a named style. Returning one field to the named style must isolate the change.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Inheriting alignment keeps local spacing, the other paragraph, the named style and the other book" ) ]
    public void ClearSelectedParagraphOverride()
    {
        var setup = DirectStyleSession();
        var before = setup.Project.After!;
        var named = before.StylesheetPaths.Single();
        var shared = before.Resources[ named ];
        var chapter = setup.Open( BookSide.Revision, "book.xhtml" );
        Pump( setup.ApplyParagraphPropertiesAsync( new( chapter.Side, chapter.Path, 0, chapter.Revision ),
            [ 0, 1 ],
            new Dictionary<string, string>
            {
                [ CssProperties.TextAlign ] = "right",
                [ CssProperties.MarginTop ] = "12px"
            } ) );
        var source = setup.Project.After!.GetDocumentSource( chapter.Path );
        var original = DirectStyleSession().Project.After!;
        var preserved = Snapshot( original );
        var studio = OpenBooks( original, setup.Project.After!, "edit" );
        SelectBookParagraph( studio, 0 );
        studio.DialogAnswers.ParagraphFormatting = request =>
        {
            string[] local = [ .. request.Fields.Where( field => field.Local ).Select( field => field.Property ) ];
            Assert.Contains( CssProperties.TextAlign, local );
            Assert.Contains( CssProperties.MarginTop, local );
            return Task.FromResult<ImmutableDictionary<string, string>?>( ParagraphFormatRequest.InheritValues( [ CssProperties.TextAlign ] ) );
        };
        Execute( studio, "paragraph-properties" );

        var revision = studio.Session.Project.After!;
        var layer = DirectFormattingLayer.Read( revision, TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( revision.GetDocumentSource( chapter.Path ) );
        var first = Classes( "a" );
        Assert.Contains( "bp-body", first );
        var local = layer.PropertiesFor( first );
        Assert.False( local.ContainsKey( CssProperties.TextAlign ) );
        Assert.Equal( "12px", local[ CssProperties.MarginTop ] );
        Assert.Equal( "right", layer.PropertiesFor( Classes( "b" ) )[ CssProperties.TextAlign ] );
        Assert.Equal( "justify", ParagraphValue( studio, "Alignment" ) );
        SaveCapture( studio, "win19-752-inherited-alignment.png" );
        Assert.True( shared.SequenceEqual( revision.Resources[ named ] ) );
        Assert.True( Preserved( studio.Session.Project.Before!, preserved ) );
        UndoSingleStyleChange( studio, chapter.Path, source );
        studio.CloseTestSession();
        return;

        string[] Classes( string id ) => GuiListElement( xml, id ).Attribute( MarkupAttributes.Class )!.Value.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
    }

    [ AvaloniaFact( DisplayName = "Paragraph formatting changes only approved fields on the selected paragraph and keeps named CSS unchanged" ) ]
    public void ParagraphFormattingChangesOnlyApprovedFields()
    {
        var studio = DirectWorkspace();
        var before = studio.Session.Project.After!;
        var named = before.StylesheetPaths.Single();
        var namedBytes = before.Resources[ named ];
        var source = before.GetDocumentSource( "book.xhtml" );
        SelectBookParagraph( studio, 0 );
        var inspected = false;
        studio.DialogAnswers.ParagraphFormatting = request =>
        {
            inspected = true;
            Assert.Equal( 1, request.Paragraphs );
            Assert.Contains( request.Fields, field => field.Property == CssProperties.MarginTop );
            Assert.Contains( request.Fields, field => field.Property == CssProperties.MarginBottom );
            return Task.FromResult<ImmutableDictionary<string, string>?>( new Dictionary<string, string>
            {
                [ CssProperties.MarginTop ] = "12px",
                [ CssProperties.TextAlign ] = "justify"
            }.ToImmutableDictionary() );
        };
        // #709. Opening the shared spacing dialog from Format must keep the paragraph selection.
        ClickCommandButton( studio, "paragraph-properties", StudioRibbonTab.Format );
        Pump( studio.WhenIdleAsync() );
        Assert.True( inspected && studio.GlobalStatus.Text == FormattingText.DirectParagraphFormattingApplied, "The paragraph command did not apply its approved values" );
        Assert.True( studio.Session.Project.After!.Resources[ named ].SequenceEqual( namedBytes ), "The local command changed the shared style" );
        Assert.True( ParagraphValue( studio, "SpaceBefore" ) == "12px" && ParagraphValue( studio, "Alignment" ) == "justify", "The Inspector did not reflect the local paragraph values" );
        var changed = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
        Assert.True( GuiListElement( changed, "b" ).Attribute( "class" )?.Value == "bp-body", "The local command changed another paragraph" );
        UndoSingleStyleChange( studio, "book.xhtml", source );
    }

    [ AvaloniaFact( DisplayName = "Canceled or stale paragraph approvals preserve current source drafts selections and history" ) ]
    public void StaleParagraphApprovalsKeepDrafts()
    {
        foreach ( var cancel in new[] { true, false } )
        {
            var studio = DirectWorkspace();
            var buffer = SelectBookParagraph( studio, 0 );
            var revision = studio.Session.Project.After;
            studio.DialogAnswers.ParagraphFormatting = _ =>
            {
                if ( cancel )
                    return Task.FromResult<ImmutableDictionary<string, string>?>( null );
                studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer -->" );
                return Task.FromResult<ImmutableDictionary<string, string>?>( ImmutableDictionary<string, string>.Empty.Add( CssProperties.MarginTop, "12px" ) );
            };
            Execute( studio, "paragraph-properties" );
            Assert.True( ReferenceEquals( revision, studio.Session.Project.After ) && !studio.Session.CanUndo, "A canceled or stale dialog changed committed state" );
            Assert.True( cancel || buffer.Draft.EndsWith( "<!-- newer -->", StringComparison.Ordinal ), "A stale dialog replaced the newer draft" );
            Assert.True( cancel || studio.GlobalStatus.Text == FormattingText.DirectParagraphTargetChanged, "A stale approval did not explain why it was refused" );
            studio.CloseTestSession();
        }
    }

    // TD-30 (#529): the paragraph dialog applied "studio-error", which no theme declares, so a refused CSS value showed
    // in the ordinary foreground. Its message now carries the declared error class and the danger color in every theme.
    [ AvaloniaFact( DisplayName = "The paragraph formatting error carries the error role in the light dark and system themes" ) ]
    public void ParagraphFormattingErrorCarriesErrorRole()
    {
        var previous = Application.Current!.RequestedThemeVariant;
        var studio = OpenStudio( "edit" );
        try
        {
            foreach ( var theme in new[] { "theme-light", "theme-dark", "theme-system" } )
            {
                Execute( studio, theme );
                var dialog = TrackView( new ParagraphFormattingDialog( new( 2, [ new( CssProperties.LineHeight, ControlsText.LineSpacing, "1.5", false ) ] ) ) );
                dialog.Show();
                Dispatcher.UIThread.RunJobs();
                Find<CheckBox>( dialog, "ParagraphUse_line_height" ).IsChecked = true;
                Find<TextBox>( dialog, "ParagraphValue_line_height" ).Text = "invalid";
                Dispatcher.UIThread.RunJobs();
                var error = Find<TextBlock>( dialog, "ParagraphFormattingError" );
                var danger = dialog.FindResource( dialog.ActualThemeVariant, "Studio.Danger" ) as ISolidColorBrush;
                var ordinary = dialog.FindResource( dialog.ActualThemeVariant, "Studio.Foreground" ) as ISolidColorBrush;
                Assert.True( !string.IsNullOrEmpty( error.Text ) && error.Classes.Contains( StudioClasses.FileError ), $"The refused value lost its error class in {theme}" );
                Assert.True( danger is not null && ordinary is not null && danger.Color != ordinary.Color && error.Foreground is ISolidColorBrush shown && shown.Color == danger.Color,
                    $"The refused value is not drawn in the danger color in {theme}: {error.Foreground}" );
                dialog.Close();
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = previous;
            studio.CloseTestSession();
        }
    }

    [ AvaloniaFact( DisplayName = "Visual ribbon formatting uses b and i and clearing it preserves author strong em language and links" ) ]
    public void RibbonFormattingKeepsAuthorMarkup()
    {
        var studio = DirectWorkspace();
        Execute( studio, "view-code" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var start = code.Text.IndexOf( "word</", StringComparison.Ordinal );
        var end = code.Text.IndexOf( "plain</", StringComparison.Ordinal ) + 5;
        code.Select( start, end - start );
        code.TextArea.Focus();
        Execute( studio, "bold", "italic" );
        var xml = XDocument.Parse( code.Text );
        Assert.True( xml.Descendants().Any( element => element.Name.LocalName == "b" ) && xml.Descendants().Any( element => element.Name.LocalName == "i" ), "The visual commands still authored strong/em" );
        Execute( studio, "clear-formatting" );
        xml = XDocument.Parse( code.Text );
        Assert.True( GuiListElement( xml, "importance" ).Name.LocalName == "strong", "Clear removed semantic importance" );
        Assert.True( GuiListElement( xml, "emphasis" ).Name.LocalName == "em" && GuiListElement( xml, "emphasis" ).Attribute( "lang" )?.Value == "sr", "Clear removed semantic emphasis or language" );
        Assert.True( GuiListElement( xml, "link" ).Attribute( "href" )?.Value == "#a", "Clear changed the link" );
    }
}
