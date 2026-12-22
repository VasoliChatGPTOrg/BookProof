using System.Reflection;
using Vipl.BookProof.Catalogs;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed class SerbianCatalogTests
{
    // Issue #521 (Serbian must have two separately selectable script variants, with correct digraphs, capitalization and
    // preservation of identifiers; future features maintain resource parity in CI): the Cyrillic catalogs are generated from
    // the Latin ones, so a Latin entry added, changed or removed without regenerating them fails here instead of shipping an
    // English fallback or a stale Cyrillic text.
    [ Fact ]
    public void CheckedInCyrillicMatchesGeneratedCatalogs()
    {
        var sourceDirectory = typeof( SerbianCatalogTests ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single( item => item.Key == "SourceDirectory" ).Value!;
        var catalogs = SerbianCyrillicCatalog.Generate( sourceDirectory );
        // #521, #653 and #659: check the exact set, including the optional dialog and provider catalogs.
        // #649 and #677: Formatting owns the text of its commands, so its catalog joins the set, and so does the catalog
        // of the shared UI package (ControlsText), which owns the text of the dialog base.
        // #658 with the owner direction of 2026-12-15 under #644 (a module owns its localization): the print engine owns the
        // messages only it raises, so its catalog (PrintText) joins the set.
        // #644 with the same direction: source completion and folding moved to the SourceEditing package with their
        // captions, so its catalog (SourceEditingText) joins the set.
        // #649 with the owner direction of 2026-12-15 under #644: Automation and Proofing own the text of their dialogs,
        // so their catalogs (AutomationText, ProofingText) join the set.
        // #649 with the same direction: the preparation domain left Core with the messages only it raises, so its catalog
        // (PreparationText) joins the set.
        // #649 with the same direction: the print model left Core with the messages only it raises, so its catalog
        // (PrintModelText) joins the set.
        // #649: EpubStructure owns the text of its dialogs, so its catalog (EpubStructureText) joins the set.
        // #649: RichContent owns the text of its dialogs, so its catalog (RichContentText) joins the set.
        // #649: Reading owns the text of its dialogs, so its catalog (ReadingText) joins the set.
        // #649: DocumentSurfaces owns the text of its document views, so its catalog (DocumentSurfacesText) joins the set.
        // #649: PdfEvidence owns the text of its PDF display, so its catalog (PdfEvidenceText) joins the set.
        // #649: Review owns the text of its dialogs, so its catalog (ReviewText) joins the set.
        // #649: Findings owns the text of its dialogs, so its catalog (FindingsText) joins the set.
        // #649: Navigation owns the text of its dialogs, so its catalog (NavigationText) joins the set.
        // #649: the ribbon, the synchronization and the Edit and Compare workspaces own their captions and refusals, so their
        // catalogs (RibbonText, SynchronizationText, EditWorkspaceText, CompareWorkspaceText) join the set.
        // #521. Include the catalogs extracted into PrintSetup (ae2bbb07), Publishing (23b831d7) and Shell (2a449996).
        // #643. The modules own their translated errors alongside their code.
        string[] expected =
        [
            "AutomationText.sr-Cyrl.resx",
            "BlockEditingErrors.sr-Cyrl.resx",
            "BookModelErrors.sr-Cyrl.resx",
            "CompareWorkspaceText.sr-Cyrl.resx",
            "ControlsText.sr-Cyrl.resx",
            "DictionaryUiText.sr-Cyrl.resx",
            "DocumentModelErrors.sr-Cyrl.resx",
            "DocumentNavigationErrors.sr-Cyrl.resx",
            "DocumentSurfacesText.sr-Cyrl.resx",
            "EditWorkspaceText.sr-Cyrl.resx",
            "EpubNavigationErrors.sr-Cyrl.resx",
            "EpubStructureErrors.sr-Cyrl.resx",
            "EpubStructureText.sr-Cyrl.resx",
            "FindingsText.sr-Cyrl.resx",
            "FormattingText.sr-Cyrl.resx",
            "MarkupErrors.sr-Cyrl.resx",
            "ModuleText.sr-Cyrl.resx",
            "NavigationText.sr-Cyrl.resx",
            "NotesErrors.sr-Cyrl.resx",
            "PdfEvidenceText.sr-Cyrl.resx",
            "PreparationText.sr-Cyrl.resx",
            "PrintModelText.sr-Cyrl.resx",
            "PrintSetupText.sr-Cyrl.resx",
            "PrintText.sr-Cyrl.resx",
            "ProjectionErrors.sr-Cyrl.resx",
            "ProjectsErrors.sr-Cyrl.resx",
            "ProofingText.sr-Cyrl.resx",
            "PublishingText.sr-Cyrl.resx",
            "ReadingText.sr-Cyrl.resx",
            "ReferenceUiText.sr-Cyrl.resx",
            "ReferencesErrors.sr-Cyrl.resx",
            "ReviewEngineErrors.sr-Cyrl.resx",
            "ReviewText.sr-Cyrl.resx",
            "RibbonContractsErrors.sr-Cyrl.resx",
            "RibbonText.sr-Cyrl.resx",
            "RichContentText.sr-Cyrl.resx",
            "ShellText.sr-Cyrl.resx",
            "SourceEditingErrors.sr-Cyrl.resx",
            "SourceEditingText.sr-Cyrl.resx",
            "SourceModelErrors.sr-Cyrl.resx",
            "StarDictText.sr-Cyrl.resx",
            "StorageErrors.sr-Cyrl.resx",
            "StyleEngineErrors.sr-Cyrl.resx",
            "SynchronizationText.sr-Cyrl.resx",
            "TypographyErrors.sr-Cyrl.resx",
            "UiText.sr-Cyrl.resx",
            "ValidationErrors.sr-Cyrl.resx",
            "WorkspaceModelErrors.sr-Cyrl.resx",
            "ZoteroDesktopErrors.sr-Cyrl.resx",
            "ZoteroErrors.sr-Cyrl.resx",
            "ZoteroUiText.sr-Cyrl.resx"
        ];
        Assert.Equal( expected, catalogs.Select( catalog => Path.GetFileName( catalog.CyrillicPath ) ).Order( StringComparer.Ordinal ) );
        foreach ( var catalog in catalogs )
        {
            var checkedIn = File.Exists( catalog.CyrillicPath ) ? File.ReadAllText( catalog.CyrillicPath ).ReplaceLineEndings( "\n" ) : null;
            Assert.True( checkedIn == catalog.Text, $"{catalog.CyrillicPath} differs from the generated translation. {SerbianCyrillicCatalog.RegenerateHint}" );
        }
    }

    // Issue #521 (keep technical identifiers, markup vocabulary, shortcuts and placeholders unchanged; correct digraphs and
    // capitalization): format items, acronyms, units, file and address tokens stay Latin, Serbian case endings convert, the
    // SerbianScript digraph exceptions decide lj, nj and dž, and the Latin autonym stays as written.
    [ Theory ]
    // #675, run 2438. XPath flags stay Latin while the Serbian suffix and conjunction change script.
    [ InlineData( "XPathPatternNotValid", "re:test-u sa oznakama g i i.", "re:test-у са ознакама g и i." ) ]
    [ InlineData( "Key", "Ljubav: {0} od {1:N0} · {{page}} · {2,-4:0.0} njiva", "Љубав: {0} од {1:N0} · {{page}} · {2,-4:0.0} њива" ) ]
    [ InlineData( "Key", "Nadživeti, injekcija, konjunkcija i podžanr; džak i konj", "Надживети, инјекција, конјункција и поджанр; џак и коњ" ) ]
    [ InlineData( "Key", "Izvoz PDF-a, CSS-om i ID-jevi u BookProof-u (macOS, XPath) na 12 mm, 300 ppi", "Извоз PDF-а, CSS-ом и ID-јеви у BookProof-у (macOS, XPath) на 12 mm, 300 ppi" ) ]
    [ InlineData( "Key", "Otvorite chapter.xhtml#uvod, https://example.com, .zip, @page i h2 elemente", "Отворите chapter.xhtml#uvod, https://example.com, .zip, @page и h2 елементе" ) ]
    [ InlineData( "Key", "Upišite „set NAZIV=VREDNOST“, a Enter potvrđuje", "Упишите „set НАЗИВ=ВРЕДНОСТ“, а Enter потврђује" ) ]
    [ InlineData( "Key", "Kôd: Српски (ћирилица)", "Ко\u0302д: Српски (ћирилица)" ) ]
    [ InlineData( "SerbianLanguageName", "Srpski (latinica)", "Srpski (latinica)" ) ]
    public void PreservesTechnicalTokensAndTransliteratesWords( string key, string latin, string cyrillic ) =>
        Assert.Equal( cyrillic, SerbianCyrillicCatalog.Transliterate( key, latin ) );

    // Issue #521 (flag uncertain translations for review; never a silent guess): an unlisted word in capitals may be an
    // acronym or a Serbian word, so generation refuses it until it is classified.
    [ Fact ]
    public void RefusesUnclassifiedCapitals()
    {
        var refusal = Assert.Throws<InvalidDataException>( () => SerbianCyrillicCatalog.Transliterate( "Key", "Uvezi RTF datoteku" ) );
        Assert.Contains( "RTF", refusal.Message, StringComparison.Ordinal );
    }
}
