namespace Vipl.BookProof.Print;

/// <summary>A rectangle on a page, in points from the top-left corner of the sheet.</summary>
public readonly record struct PrintRect( double Left, double Top, double Width, double Height );

/// <summary>
/// One line of laid-out text, or the part of a line inside or outside a link: the text as it was drawn in logical order,
/// where it is, and the element of the book it came from. <see cref="Source"/> names the block element (paragraph,
/// heading, list item, table cell, note) the line belongs to; it is null for text the engine lays out outside any
/// element of the book, such as generated content or text directly in a container beside blocks.
/// </summary>
public sealed record PrintTextRun( string Text, PrintRect Bounds, double Baseline, StructureAnchor? Source );

/// <summary>One page of the layout: its zero-based index, its sheet in points and its text in reading order.</summary>
public sealed record PrintPage( int Index, double WidthPoints, double HeightPoints, ImmutableArray<PrintTextRun> TextRuns )
{
    /// <summary>
    /// What the page carries beside its text (#459): the label the profile's numbering gives it, which differs from its
    /// physical position <see cref="Index"/> where numbering starts later or elsewhere, and the header and footer painted
    /// in its margins. Each is empty where the page has none.
    /// </summary>
    public PrintRunningPage Running { get; init; } = new( "", "", "" );

    /// <summary>Where the engine laid out the content of the page (#688): inside the margins the profile or the book's <c>@page</c> rules gave it.</summary>
    public PrintRect TextArea { get; init; }
}

/// <summary>What a finding reports about the print layout of a book.</summary>
public enum PrintFindingKind
{
    /// <summary>No font has a glyph for a character; the page shows the font's empty box in its place.</summary>
    MissingGlyph,

    /// <summary>A resource the book refers to is not in the book or is remote; what refers to it prints without it.</summary>
    UnavailableResource,

    /// <summary>An image is in the book but could not be drawn.</summary>
    ImageNotDrawn,

    /// <summary>Text is cut off by the container that clips it.</summary>
    ClippedText,

    /// <summary>The engine leaves an element of the book out or sets it as something else than the book says (#417).</summary>
    ContentNotSupported,

    /// <summary>A formula runs past the edge of its page, which cuts it off (#417).</summary>
    ContentCutOff,

    /// <summary>The profile names a margin preset this version does not know; the default preset is used.</summary>
    UnknownMarginPreset,

    /// <summary>Heuristic proposals whose evidence is too weak to apply unattended were left for the Heuristics review.</summary>
    PreparationLeftForReview,

    /// <summary>A normalization or heuristic step of the profile could not run on a document; the document prints as written.</summary>
    PreparationNotApplied,

    /// <summary>The odd/even shift moves the text past an edge of the trim; that margin prints as zero.</summary>
    TextAreaOutsideTrim,

    /// <summary>The reading order lists a document the book does not contain; it is not printed.</summary>
    MissingDocument,

    /// <summary>A document's root or body element has attributes that do not apply once the documents form one flow.</summary>
    DocumentAttributesNotCarried,

    /// <summary>A document links stylesheets the earlier documents do not; every stylesheet applies to the whole flow.</summary>
    StylesheetsApplyToWholeFlow,

    /// <summary>The profile's list of CSS properties to remove holds a name that is no property name; it is ignored.</summary>
    StyleFilterNameIgnored,

    /// <summary>A part of the profile's print-only CSS would load or run something, or is a rule it does not take; that part is not used.</summary>
    PrintOnlyCssNotUsed,

    /// <summary>Shorthand declarations were kept as written although the profile expands shorthands, because their value cannot be split with certainty.</summary>
    ShorthandNotExpanded,

    /// <summary>Line heights the profile's minimum could not compare, such as absolute lengths or those in a <c>font</c> shorthand, were kept as written (#689, from #587).</summary>
    LineHeightNotCompared,

    /// <summary>Shorthands that may hold a colour were kept as written although the profile filters colours, so their colour stays (#689, from #587).</summary>
    ColorShorthandNotFiltered,

    /// <summary>The profile switches on both paragraph spacing modes, which exclude each other; neither applies.</summary>
    ParagraphSpacingModesConflict,

    /// <summary>Hyphenation is on, but the book states no language, so the engine has no patterns to hyphenate by.</summary>
    HyphenationLanguageUnknown,

    /// <summary>Hyphenation is on and the engine found no breakpoints in the sampled words of a language (#588).</summary>
    HyphenationPatternsMissing,

    /// <summary>A font family the profile states is not installed and the book does not bring it; the engine's fallback is used.</summary>
    FontNotAvailable,

    /// <summary>The profile's font size scale is not one size for each absolute-size keyword; the default scale is used.</summary>
    FontSizeScaleNotValid,

    /// <summary>The profile switches font embedding or subsetting off, which the engine cannot do: a PDF always embeds subsets of its fonts.</summary>
    FontEmbeddingNotAdjustable,

    /// <summary>
    /// The license of a font the print would embed does not permit embedding, subsetting or outlines (#592). A font file of the
    /// book is left out and its text falls back; an installed font the print sets text in is reported, because the engine
    /// cannot leave a font it draws with out of the PDF.
    /// </summary>
    FontLicenseForbidsEmbedding,

    /// <summary>A font file of the book states no embedding rights this reader can read (#592); the print uses it without confirming them.</summary>
    FontEmbeddingRightsUnknown,

    /// <summary>A font file of the book gives no face, because it is damaged, encrypted or of an unknown kind (#688); its text falls back to another font.</summary>
    BookFontNotLoaded,

    /// <summary>The language the profile states for the output is no language tag; the book's language is used.</summary>
    OutputLanguageNotValid,

    /// <summary>The output metadata states a publication date or a rating that is none (#593); the PDF does not state it.</summary>
    OutputMetadataNotValid,

    /// <summary>Output metadata fields the PDF has no place for: without a publication date, or outside the schemas PDF/A declares (#593).</summary>
    OutputMetadataNotWritten,

    /// <summary>The profile's replacement cover image is printed only in place of a cover, which the cover mode or the book's own preferred cover leaves no room for (#593).</summary>
    ReplacementCoverNotUsed,

    /// <summary>The profile's replacement cover image cannot be read or is no image (#593); the book's own cover is printed.</summary>
    ReplacementCoverNotReadable,

    /// <summary>A contents setting of the profile cannot be used as stated; the message names it.</summary>
    ContentsSettingNotValid,

    /// <summary>An entry of the contents leads to no place in the printed book; it is listed without a page and left out of the PDF outline.</summary>
    ContentsEntryLeadsNowhere,

    /// <summary>The page labels the printed contents show still moved the pages they name after the last layout allowed for them (#589).</summary>
    ContentsPageLabelsUnsettled,

    /// <summary>A locator of the book's index, or an occurrence it names, leads to no marked term of the printed book; the printed index names no page for it (#595).</summary>
    IndexEntryUnresolved,

    /// <summary>The book's index lists a term in several entries, or an occurrence under several locators; the printed index names it once (#595).</summary>
    IndexEntryDuplicated,

    /// <summary>The printed index has no index section to stand in, so it stands behind the last document, or the book marks no index term to list (#595).</summary>
    IndexNotPlaced,

    /// <summary>The page labels the printed index shows still moved the pages they name after the last layout allowed for them (#595).</summary>
    IndexPageLabelsUnsettled,

    /// <summary>A note reference leads to no element of the printed book, or out of it; its link leads nowhere (#594).</summary>
    NoteReferenceUnresolved,

    /// <summary>A note reference leads to an ID that several elements of its document carry; the print links it to the first (#594).</summary>
    NoteTargetDuplicated,

    /// <summary>A footnote set at the foot of a page is taller than the foot of a page; the engine cannot split it, and it is missing from the print (#594).</summary>
    FootnoteNotPrinted,

    /// <summary>The profile states a PDF or diagnostics setting this version cannot apply; the PDF is written without it.</summary>
    PdfSettingNotApplied,

    /// <summary>The profile states PDF/UA-1, but the output has no language to claim it with (#596); the file is tagged without the claim.</summary>
    PdfAccessibilityNotClaimed,

    /// <summary>A header or footer template names a token this version does not know; it is printed as written.</summary>
    RunningTokenUnknown,

    /// <summary>A header or footer has no room in the margin at its offset, or is wider than the text area; it is not printed, or is cut off.</summary>
    RunningTextDoesNotFit,

    /// <summary>A statement of the page map cannot be read or repeats what an earlier one states (#590); it is left out and the rest applies.</summary>
    PageMapNotValid,

    /// <summary>A bottom-of-page footnote was printed on a different physical page from its first call (#588).</summary>
    FootnoteOnDifferentPage
}

/// <summary>Something the layout could not print as the book states it, with the localized explanation.</summary>
public sealed record PrintFinding( PrintFindingKind Kind, string Message, string? DocumentPath = null, int? PageIndex = null );

/// <summary>
/// One entry of the contents of the output with where it landed: its label, its level from 1, the zero-based index of the
/// page it leads to and how far below the top edge of that page its place is, in points. An entry that leads nowhere has
/// no page. <see cref="PageLabel"/> is the label of that page in the final numbering, which the printed contents show (#589).
/// </summary>
public sealed record PrintContentsLine( string Label, int Level, int? PageIndex, double TopPoints )
{
    public string PageLabel { get; init; } = "";
}

/// <summary>
/// One entry of the printed index with where its occurrences landed (#595): its term and, for each occurrence in reading
/// order, the page it is on with that page's final label. <see cref="PageLabels"/> are the labels the entry prints,
/// each once.
/// </summary>
public sealed record PrintIndexLine( string Term, ImmutableArray<PrintContentsLine> Occurrences )
{
    public ImmutableArray<string> PageLabels => [ .. Occurrences.Select( occurrence => occurrence.PageLabel ).Where( label => label.Length > 0 ).Distinct( StringComparer.Ordinal ) ];
}

/// <summary>
/// The immutable page layout of a book revision: its pages and what the layout could not print as the book states it.
/// The PDF of the same layout is <see cref="PrintOutput.Pdf"/>.
/// </summary>
public sealed record PrintLayout( ImmutableArray<PrintPage> Pages, ImmutableArray<PrintFinding> Findings )
{
    public int PageCount => Pages.Length;

    /// <summary>The contents of the output in reading order (#458): what its printed contents list and its PDF outline holds.</summary>
    public ImmutableArray<PrintContentsLine> Contents { get; init; } = [];

    /// <summary>The entries of the printed index in their printed order (#595); empty where the output prints none.</summary>
    public ImmutableArray<PrintIndexLine> Index { get; init; } = [];

    /// <summary>The faces the print sets text in (#592), each with the embedding rights its license states, in the order of their names.</summary>
    public ImmutableArray<PrintFontUse> Fonts { get; init; } = [];
}

/// <summary>
/// A face the print sets text in (#592): its family, its full name and the embedding rights its license states, which are
/// null where the engine does not hand out the font's data or the font states none. The PDF embeds a subset of each face it draws with.
/// </summary>
public sealed record PrintFontUse( string Family, string Face, FontEmbeddingRights? Rights );

/// <summary>A print layout and the PDF drawn from it.</summary>
public sealed record PrintOutput( PrintLayout Layout, ImmutableArray<byte> Pdf )
{
    /// <summary>What the PDF says of itself, which the sheets imposed from it (#688) and a part taken out of either (#418) say too.</summary>
    public required PrintPdfIdentity PdfIdentity { get; init; }

    /// <summary>The stages of the conversion where <c>debugStages</c> keeps them for the diagnostics (#596); null otherwise.</summary>
    public PrintStages? Stages { get; init; }

    /// <summary>The paper the pages were asked for (#427).</summary>
    public PrintPageSize? Paper { get; init; }

    /// <summary>What preparing the printed copy changed in the content documents of the book, in reading order (#427).</summary>
    public ImmutableArray<PrintPreparationChange> PreparationChanges { get; init; } = [];
}
