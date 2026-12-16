using Vipl.BookProof.Catalogs;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private static readonly string SourceDirectory = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../src" ) );

    private async Task SerbianCatalogChecks()
    {
        // Issue #521 (Serbian must have two separately selectable script variants, with correct digraphs, capitalization and
        // preservation of identifiers; future features maintain resource parity in CI): the Cyrillic catalogs are generated from
        // the Latin ones, so a Latin entry added, changed or removed without regenerating them fails here instead of shipping an
        // English fallback or a stale Cyrillic text.
        await Test( "Checked-in Serbian Cyrillic catalogs are exactly the transliteration of the current Serbian Latin catalogs", CheckGeneratedCyrillicCatalogs );
        // Issue #521 (keep technical identifiers, markup vocabulary, shortcuts and placeholders unchanged; correct digraphs and
        // capitalization): format items, acronyms, units, file and address tokens stay Latin, Serbian case endings convert, the
        // SerbianScript digraph exceptions decide lj, nj and dž, and the Latin autonym stays as written.
        await Test( "Serbian Cyrillic catalog transliteration keeps format items and technical tokens and converts Serbian words", CheckCatalogTransliterationRules );
        // Issue #521 (flag uncertain translations for review; never a silent guess): an unlisted word in capitals may be an
        // acronym or a Serbian word, so generation refuses it until it is classified.
        await Test( "Serbian Cyrillic catalog generation refuses words in capitals that are not classified", CheckUnclassifiedCapitals );
    }

    private static Task CheckGeneratedCyrillicCatalogs()
    {
        var catalogs = SerbianCyrillicCatalog.Generate( SourceDirectory );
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
        // #521. Include the catalogs extracted into PrintSetup (ae2bbb07), Publishing (23b831d7) and Shell (2a449996).
        string[] expected =
        [
            "AutomationText.sr-Cyrl.resx",
            "ControlsText.sr-Cyrl.resx",
            "DictionaryUiText.sr-Cyrl.resx",
            "DocumentSurfacesText.sr-Cyrl.resx",
            "EpubStructureText.sr-Cyrl.resx",
            "ErrorText.sr-Cyrl.resx",
            "FindingsText.sr-Cyrl.resx",
            "FormattingText.sr-Cyrl.resx",
            "ModuleText.sr-Cyrl.resx",
            "NavigationText.sr-Cyrl.resx",
            "PdfEvidenceText.sr-Cyrl.resx",
            "PreparationText.sr-Cyrl.resx",
            "PrintModelText.sr-Cyrl.resx",
            "PrintSetupText.sr-Cyrl.resx",
            "PrintText.sr-Cyrl.resx",
            "ProofingText.sr-Cyrl.resx",
            "PublishingText.sr-Cyrl.resx",
            "ReadingText.sr-Cyrl.resx",
            "ReferenceUiText.sr-Cyrl.resx",
            "ReviewText.sr-Cyrl.resx",
            "RichContentText.sr-Cyrl.resx",
            "ShellText.sr-Cyrl.resx",
            "SourceEditingText.sr-Cyrl.resx",
            "StarDictText.sr-Cyrl.resx",
            "UiText.sr-Cyrl.resx",
            "ZoteroUiText.sr-Cyrl.resx"
        ];
        Check( catalogs.Select( catalog => Path.GetFileName( catalog.CyrillicPath ) ).Order( StringComparer.Ordinal ).SequenceEqual( expected ),
            "The generator did not find exactly the interface, domain and feature catalogs" );
        foreach ( var catalog in catalogs )
        {
            var checkedIn = File.Exists( catalog.CyrillicPath ) ? File.ReadAllText( catalog.CyrillicPath ).ReplaceLineEndings( "\n" ) : null;
            Check( checkedIn == catalog.Text, $"{catalog.CyrillicPath} is not the transliteration of {Path.GetFileName( catalog.LatinPath )}; {SerbianCyrillicCatalog.RegenerateHint}" );
        }
        return Task.CompletedTask;
    }

    private static Task CheckCatalogTransliterationRules()
    {
        ( string Key, string Latin, string Cyrillic )[] cases =
        [
            ( "Key", "Ljubav: {0} od {1:N0} · {{page}} · {2,-4:0.0} njiva", "Љубав: {0} од {1:N0} · {{page}} · {2,-4:0.0} њива" ),
            ( "Key", "Nadživeti, injekcija, konjunkcija i podžanr; džak i konj", "Надживети, инјекција, конјункција и поджанр; џак и коњ" ),
            ( "Key", "Izvoz PDF-a, CSS-om i ID-jevi u BookProof-u (macOS, XPath) na 12 mm, 300 ppi", "Извоз PDF-а, CSS-ом и ID-јеви у BookProof-у (macOS, XPath) на 12 mm, 300 ppi" ),
            ( "Key", "Otvorite chapter.xhtml#uvod, https://example.com, .zip, @page i h2 elemente", "Отворите chapter.xhtml#uvod, https://example.com, .zip, @page и h2 елементе" ),
            ( "Key", "Upišite „set NAZIV=VREDNOST“, a Enter potvrđuje", "Упишите „set НАЗИВ=ВРЕДНОСТ“, а Enter потврђује" ),
            ( "Key", "Kôd: Српски (ћирилица)", "Ко\u0302д: Српски (ћирилица)" ),
            ( "SerbianLanguageName", "Srpski (latinica)", "Srpski (latinica)" )
        ];
        foreach ( var ( key, latin, cyrillic ) in cases )
        {
            var converted = SerbianCyrillicCatalog.Transliterate( key, latin );
            Check( converted == cyrillic, $"{latin} became {converted}" );
        }
        return Task.CompletedTask;
    }

    private static Task CheckUnclassifiedCapitals()
    {
        try
        {
            _ = SerbianCyrillicCatalog.Transliterate( "Key", "Uvezi RTF datoteku" );
            Check( false, "An unclassified word in capitals was transliterated" );
        }
        catch ( InvalidDataException refusal )
        {
            Check( refusal.Message.Contains( "RTF", StringComparison.Ordinal ), refusal.Message );
        }
        return Task.CompletedTask;
    }
}
