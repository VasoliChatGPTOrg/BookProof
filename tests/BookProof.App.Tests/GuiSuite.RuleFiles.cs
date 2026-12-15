using Vipl.BookProof.Automation.Localization;


using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #585 (import/export buttons reusing the bounded rule file codecs; round trips, rule order and disabled rules;
    // transferred #454 text-rule round trip): the text rule editor exports its rules as a .bprules file in order with their
    // state, another kind of editor refuses that file by its kind and changes nothing, and a fresh text editor imports it back
    // to the same rules, whose earlier dry run is no longer current. Neither export nor import changes the book.
    private void RuleFileImportExport() => Test( "Rule editors export rules files in order with their state, refuse a file of another kind and import a file back to the same rules",
        () =>
    {
        var studio = OpenRevisionSource( AutomationSource );
        var revision = Snapshot( studio.Session.Project.After! );
        var directory = Directory.CreateTempSubdirectory( "bookproof-rules-" ).FullName;
        var path = Path.Combine( directory, "rules" + TransformRuleFile.FileExtension );
        studio.Files.SavePath = ( name, pattern ) => Task.FromResult<string?>( name == FilePatterns.TransformRulesFileName && pattern == "*.bprules" ? path : null );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.bprules" ) ? path : null );

        var ( text, closing ) = OpenViewDialog<TransformRulesDialog>( studio, "print-add-rule" );
        EnterTransformRule( text, "First", "Alpha", "Gamma" );
        AddTransformRule( text, "Second", "Beta", "Delta" );
        Find<CheckBox>( text, "TransformRuleEnabled" ).IsChecked = false;
        ClickNamed( text, "TransformRuleExport" );
        Pump( () => ViewOf<TransformRulesDialog>( text ).FileTask );
        var exported = TransformRuleFile.Parse( File.ReadAllText( path ) ).Rules;
        Check( exported.Select( rule => ( rule.Name, rule.Pattern, rule.Enabled ) ).SequenceEqual( [ ( "First", "Alpha", true ), ( "Second", "Beta", false ) ] )
            && Find<TextBlock>( text, "TransformRuleFileStatus" ).Text == UiText.Format( AutomationText.TransformRulesExported, 2, "rules.bprules" ),
            "The export did not write both rules in order with their state" );
        SaveCapture( text, "rule-files.png" );
        InvokeTextDialogButton( text, ControlsText.Cancel, closing );

        var ( css, cssClosing ) = OpenViewDialog<CssRulesDialog>( studio, "print-css-rules" );
        var cssRules = RuleRows( css );
        ClickNamed( css, "TransformRuleImport" );
        Pump( () => ViewOf<CssRulesDialog>( css ).FileTask );
        Check( Find<TextBlock>( css, "TransformRuleFileStatus" ).Text
               == UiText.Format( AutomationText.TransformRulesNotImported, CoreErrorText.Format( PreparationText.UnsupportedTransformRuleKind, "text" ) )
               && RuleRows( css ).SequenceEqual( cssRules ),
            "The CSS editor took a text rules file or did not say why it refused it: " + Find<TextBlock>( css, "TransformRuleFileStatus" ).Text );
        InvokeTextDialogButton( css, ControlsText.Cancel, cssClosing );

        var ( again, againClosing ) = OpenViewDialog<TransformRulesDialog>( studio, "print-text-rules" );
        RunTransformDryRun( again );
        ClickNamed( again, "TransformRuleImport" );
        Pump( () => ViewOf<TransformRulesDialog>( again ).FileTask );
        Check( RuleRows( again ).SequenceEqual( [ UiText.Format( AutomationText.TransformRuleRow, 1, "First" ), UiText.Format( AutomationText.TransformRuleRowOff, UiText.Format( AutomationText.TransformRuleRow, 2, "Second" ) ) ] )
               && Find<TextBlock>( again, "TransformRuleFileStatus" ).Text == UiText.Format( AutomationText.TransformRulesImported, 2, "rules.bprules" )
               && !Find<Button>( again, "TransformApply" ).IsEnabled,
            "The import did not restore both rules, or the earlier dry run still offers Apply: " + string.Join( " | ", RuleRows( again ) ) );
        InvokeTextDialogButton( again, ControlsText.Cancel, againClosing );
        Directory.Delete( directory, true );
        Check( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo && studio.TransformRules.Rules.IsEmpty,
            "Exporting or importing rules changed the book, the history or the window's rules" );
        studio.CloseTestSession();
    } );
}
