using System.Text;
using Vipl.BookProof.Automation.Localization;
using Vipl.BookProof.Projects.Localization;
using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    private protected const string AutomationSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Plan</title></head><body>\n<p>Alpha one</p>\n<p>Beta two</p>\n</body></html>";

    private const string FirstRuleChapter = "<p id='a'>Његош -- песник „Горски вијенац“ (1847) -- крај.</p><p>Djordje -- Đorđe</p>";

    private const string SecondRuleChapter = "<p>Drugo poglavlje -- kraj</p>";

    private protected StudioWindow OpenTransformBooks() => OpenBooks( TransformRuleBook(), TransformRuleBook() );

    /// <summary>Opens the text rule editor over the transform books in the Print workspace with one dash rule, dry run.</summary>
    private protected ( StudioWindow Studio, Window Dialog, Task Command ) PreviewDashRule()
    {
        var studio = OpenTransformBooks();
        Execute( studio, "workspace-print" );
        var ( dialog, command ) = OpenViewDialog<TransformRulesDialog>( studio, "print-text-rules" );
        AddTransformRule( dialog, "Crtice", "--", "—" );
        RunTransformDryRun( dialog );
        return ( studio, dialog, command );
    }

    private protected static void AddTransformRule( Window dialog, string name, string pattern, string replacement, bool regex = false )
    {
        ClickNamed( dialog, "TransformRuleAdd" );
        EnterTransformRule( dialog, name, pattern, replacement, regex );
    }

    /// <summary>The navigation book whose two chapters hold Serbian Cyrillic and Latin text with double hyphens and low quotes.</summary>
    private protected Book TransformRuleBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( FirstRuleChapter ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( SecondRuleChapter ) ) );
        return book;
    }

    private protected static string TransformRuleSource( string body ) => "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Pravila</title></head><body>" + body + "</body></html>";

    /// <summary>Types a rule into the editor's fields for the selected rule, as a person would.</summary>
    private protected static void EnterTransformRule( Window dialog, string name, string pattern, string replacement, bool regex = false )
    {
        Find<TextBox>( dialog, "TransformRuleName" ).Text = name;
        Find<ComboBox>( dialog, "TransformRuleKind" ).SelectedIndex = regex ? 1 : 0;
        Find<TextBox>( dialog, "TransformRulePattern" ).Text = pattern;
        Find<TextBox>( dialog, "TransformRuleReplacement" ).Text = replacement;
    }

    private protected static void RunTransformDryRun( Window dialog )
    {
        ClickNamed( dialog, "TransformDryRun" );
        Pump( () => ReviewOf( dialog ).PreviewTask );
    }

    /// <summary>The review a dialog window shows, whatever its dry run selects (#649: the review is a view of Automation).</summary>
    private protected static ITransformReview ReviewOf( Window dialog ) => ( ITransformReview ) dialog.Content!;
}
