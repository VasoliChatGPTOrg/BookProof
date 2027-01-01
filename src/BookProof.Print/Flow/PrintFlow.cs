using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Xhtml;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Print;

/// <summary>
/// The content documents of a book in reading order as one XHTML flow for the layout engine, built from a copy of the
/// snapshot's bytes; the book itself is never changed. Each document becomes one <see cref="DocumentElement"/> that
/// starts a new page and carries the language, direction, class and style of the document's body. Stylesheets apply
/// in the order the documents first link them, links between the documents point into the flow, every other book
/// reference is an absolute address the render context serves, and every element carries an ID that leads back to its
/// source anchor. What the flow cannot carry over is a finding.
/// </summary>
internal sealed class PrintFlow
{
    /// <summary>The element each content document becomes: a custom element, so that no author rule styles it.</summary>
    internal const string DocumentElement = "bookproof-document";

    /// <summary>The attribute that names the book path of the document an element came from.</summary>
    internal const string DocumentPathAttribute = "data-bookproof-document";

    /// <summary>
    /// Issue #588 (columns): the elements the documents of the book become, which carry their book path; the pages the print
    /// generates (title page, contents, collected notes and an index of its own) carry none.
    /// </summary>
    internal const string BookDocuments = DocumentElement + "[" + DocumentPathAttribute + "]";

    /// <summary>The attribute that lists the stylesheets a document uses and not every document does (#450).</summary>
    private const string StylesAttribute = "data-bookproof-styles";

    /// <summary>The attribute that lists the author's IDs of an element that has another ID in the flow, for the book's stylesheets (#450).</summary>
    private const string IdsAttribute = "data-bookproof-ids";

    /// <summary>
    /// The style of the flow: every document is a block, and every document after the first starts a new page. What the print
    /// writes of its own structure is important, here and in the styles of its notes and generated pages, so that neither the
    /// book nor what the profile states of paragraphs changes it. The pages the print generates go across the columns the book
    /// states on its root or body (#588).
    /// </summary>
    internal const string Style = DocumentElement + " { display: block !important; overflow: visible !important } " + DocumentElement + " + " + DocumentElement + " { break-before: page !important } "
        + DocumentElement + ":not([" + DocumentPathAttribute + "]) { column-span: all !important }";

    private const string TitlePageClass = "bookproof-title-page", TitlePageAuthorClass = "bookproof-title-author", TitlePageLabelClass = "bookproof-title-label";
    private const string CoverFilledClass = "bookproof-cover-filled", LabelSeparator = ": ", BackgroundImage = "background-image: url(\"", BackgroundImageEnd = "\")";

    /// <summary>The class of the replacement cover page, which <see cref="PrintPageStyle"/> sizes to the text area of its own named page (#593).</summary>
    internal const string CoverPageClass = "bookproof-cover-page";

    /// <summary>
    /// The generated front matter. The title page: centred, the title a little down the page, the author under it and the
    /// details below, small enough for the smallest paper. The replacement cover (#593): one page whose image takes the
    /// whole text area, which the page style gives the cover page as its height, as the page's background fitted with its
    /// proportions or stretched to fill it, which the engine paints exactly as sized.
    /// </summary>
    internal const string TitlePageStyle = "." + TitlePageClass + " h1, ." + TitlePageClass + " p { text-align: center !important; text-indent: 0 !important } ."
        + TitlePageClass + " h1 { margin-top: 10% !important; break-after: avoid !important } ." + TitlePageAuthorClass + " { font-size: 1.2em !important; margin-bottom: 1.5em !important } ."
        + TitlePageLabelClass + " { font-style: italic } ." + CoverPageClass + " { overflow: hidden; background-repeat: no-repeat; background-position: center; background-size: contain } ."
        + CoverFilledClass + " { background-size: 100% 100% }";

    private const string GeneratedIdPrefix = "bookproof-print-";
    private const string DocumentIdPrefix = "bookproof-document-";
    private const string IndexIdPrefix = "bookproof-print-index-";
    private const string XmlnsPrefix = "xmlns:";
    private const string FragmentStart = "#";

    // Attributes of the root and body that mean nothing to the layout of a page or that the flow carries over.
    private static readonly FrozenSet<string> CarriedRootAttributes = FrozenSet.Create( StringComparer.Ordinal,
        MarkupAttributes.Lang,
        MarkupAttributes.XmlLang,
        MarkupAttributes.Direction,
        MarkupAttributes.Class,
        MarkupAttributes.Style,
        MarkupAttributes.Id,
        MarkupAttributes.Xmlns,
        MarkupAttributes.EpubType,
        MarkupAttributes.Prefix,
        "epub:prefix" );

    private static readonly XhtmlMarkupFormatter Formatter = new( false );

    private PrintFlow( string xhtml, Uri baseUri, ImmutableArray<string> stylesheets, PrintAnchors anchors, ImmutableArray<PrintFinding> findings, FlowContents contents )
    {
        Contents = contents.Targets;
        Index = contents.Index;
        Footnotes = contents.Footnotes;
        ElementOrder = contents.ElementOrder;
        PageBreaks = contents.PageBreaks;
        ReadingStart = contents.ReadingStart;
        OpensWithCover = contents.OpensWithCover;
        Xhtml = xhtml;
        BaseUri = baseUri;
        Stylesheets = stylesheets;
        Anchors = anchors;
        Findings = findings;
    }

    /// <summary>The flow as a well-formed XHTML document.</summary>
    internal string Xhtml { get; }

    /// <summary>The address of the first document, which relative references the flow leaves alone resolve against.</summary>
    internal Uri BaseUri { get; }

    /// <summary>What the flow makes of the book's stylesheets for the documents that use them.</summary>
    internal required PrintStyleUses StyleUses { get; init; }

    /// <summary>The text of the book's stylesheets in the order they apply, for the print settings the book's CSS states.</summary>
    internal ImmutableArray<string> Stylesheets { get; }

    internal PrintAnchors Anchors { get; }

    /// <summary>The entries of the contents with the flow elements they lead to (#458).</summary>
    internal ImmutableArray<PrintContentsTarget> Contents { get; }

    /// <summary>The entries of the printed index with the flow elements of their occurrences (#595); empty where nothing is indexed.</summary>
    internal PrintIndexFlow Index { get; }

    /// <summary>The footnotes the flow sets at the foot of a page, whose text the PDF must hold (#594).</summary>
    internal ImmutableArray<PrintPlacedFootnote> Footnotes { get; }

    /// <summary>The position of every element ID in the flow, which orders the lines of the layout by where their elements stand.</summary>
    internal IReadOnlyDictionary<string, int> ElementOrder { get; }

    /// <summary>The page-break markers of the book in the flow, each with the label of its source page, which the running matter names as historical labels (#590).</summary>
    internal ImmutableArray<PrintContentsTarget> PageBreaks { get; }

    /// <summary>The element where reading starts (<c>startXpath</c>, #690), which the PDF opens at; empty where the profile names none or it selects nothing.</summary>
    internal ImmutableArray<PrintContentsTarget> ReadingStart { get; }

    /// <summary>Whether the first page of the flow is a cover page: the book's own cover page or the replacement cover (#593), which carries no running text (#689).</summary>
    internal bool OpensWithCover { get; }

    /// <summary>
    /// What a print adds to the documents of the book: front matter, where the footnotes go, the contents and the printed
    /// index, with the page label each entry of the printed contents shows where the labels are not the engine's page
    /// numbers (#589) and the label of each occurrence the printed index names once the layout has given them (#595).
    /// </summary>
    internal sealed record Additions( PrintFrontMatter Matter, PrintNoteSettings Notes, PrintContents Contents, PrintContentsSettings ContentsSettings )
    {
        public PrintIndex Index { get; init; } = PrintIndex.None;

        public PrintPageLabels PageLabels { get; init; } = PrintPageLabels.Engine;

        /// <summary>The replacement cover image the profile names, read for this print, or null where none is named or it cannot be read (#593).</summary>
        public PrintReplacementCover? ReplacementCover { get; init; }
    }

    /// <summary>
    /// The page labels the generated pages print: one for each entry of the printed contents and one for each
    /// occurrence the printed index names, in their order; empty, they print the engine's page numbers.
    /// </summary>
    internal sealed record PrintPageLabels( ImmutableArray<string> Contents, ImmutableArray<string> Index )
    {
        public static PrintPageLabels Engine { get; } = new( [], [] );

        public bool SameAs( PrintPageLabels other ) => Contents.SequenceEqual( other.Contents ) && Index.SequenceEqual( other.Index );
    }

    private readonly record struct FlowContents( ImmutableArray<PrintContentsTarget> Targets, PrintIndexFlow Index, IReadOnlyDictionary<string, int> ElementOrder, ImmutableArray<PrintPlacedFootnote> Footnotes,
        ImmutableArray<PrintContentsTarget> PageBreaks, ImmutableArray<PrintContentsTarget> ReadingStart, bool OpensWithCover );

    internal ImmutableArray<PrintFinding> Findings { get; }

    /// <summary>The formulas of the book, whose laid-out width the engine does not report as cut off (#417).</summary>
    internal ImmutableArray<PrintFormula> Formulas { get; private init; } = [];

    /// <param name="book">The snapshot of the book whose documents the flow joins.</param>
    /// <param name="styles">The profile's CSS settings, applied to the copies of the documents and stylesheets the flow is built from.</param>
    /// <param name="additions">The front matter, notes and contents the profile adds to the flow.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    internal static PrintFlow Build( BookSnapshot book, PrintStyles styles, Additions additions, CancellationToken cancellationToken )
    {
        var matter = additions.Matter;
        var findings = ImmutableArray.CreateBuilder<PrintFinding>();
        var documents = Parse( book, findings, cancellationToken );
        try
        {
            // The book's cover page is left out only where something else is left to print (#457); the replacement image takes its place (#593).
            var hasCover = documents.Count > 1 && PrintFrontMatter.IsCoverPage( documents[ 0 ].Dom );
            var cover = matter.Arrange( hasCover, additions.ReplacementCover is not null );
            if ( cover.ReplacementUnused is { } unused )
            {
                findings.Add( new( PrintFindingKind.ReplacementCoverNotUsed, PrintFrontMatter.Message( unused ) ) );
            }

            var omitsSource = hasCover && !cover.PrintsSourceCover;
            var printed = omitsSource ? documents[ 1 .. ] : documents;
            var omitted = omitsSource ? documents[ 0 ].Path : null;
            return Compose( book,
                printed,
                styles,
                new( matter.TitlePage, hasCover && cover.PrintsSourceCover, matter.TitlePageLanguage, cover.PrintsReplacement ? additions.ReplacementCover : null,
                    matter.PreservesCoverAspect ),
                additions with
                {
                    // An entry that leads to the cover page the output leaves out has nothing to lead to and is no finding.
                    Contents = additions.Contents with
                    {
                        Entries = [ .. additions.Contents.Entries.Where( entry => entry.Path != omitted ) ]
                    }
                },
                findings,
                cancellationToken );
        }
        finally
        {
            foreach ( var document in documents )
            {
                document.Dom.Dispose();
            }
        }
    }

    private static List<SourceDocument> Parse( BookSnapshot book, ImmutableArray<PrintFinding>.Builder findings, CancellationToken cancellationToken )
    {
        var documents = new List<SourceDocument>();
        foreach ( var path in book.ReadingOrder )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( !book.TryGetResource( path, out var bytes ) )
            {
                findings.Add( new( PrintFindingKind.MissingDocument, ErrorText.Format( PrintText.ThePrintLayoutMissesADocument, path ), path ) );
                continue;
            }

            string source;
            try
            {
                source = Book.Decode( bytes );
            }
            catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
            {
                findings.Add( new( PrintFindingKind.MissingDocument, ErrorText.Format( PrintText.ThePrintLayoutCannotReadADocument, path ), path ) );
                continue;
            }

            documents.Add( new( documents.Count, path, source, PrintSourceElements.Parse( source ) ) );
        }
        return documents;
    }

    private static PrintFlow Compose( BookSnapshot book, List<SourceDocument> documents, PrintStyles styles, TitlePagePlace titlePage, Additions additions,
        ImmutableArray<PrintFinding>.Builder findings, CancellationToken cancellationToken )
    {
        var flow = new HtmlParser().ParseDocument( "<html><head></head><body></body></html>" );
        var root = flow.DocumentElement;
        root.SetAttribute( MarkupAttributes.Xmlns, XmlNamespaces.Xhtml );
        root.SetAttribute( MarkupAttributes.XmlnsEpub, XmlNamespaces.Epub );
        root.SetAttribute( XmlnsPrefix + "xlink", XmlNamespaces.Xlink );
        if ( book.Metadata.FirstOrDefault( item => item.Name == EpubElements.Language )?.Value is { Length: > 0 } language )
        {
            root.SetAttribute( MarkupAttributes.Lang, language );
            root.SetAttribute( MarkupAttributes.XmlLang, language );
        }

        var ids = new PrintIds( documents.SelectMany( document => document.Dom.All ).Select( element => element.Id ).OfType<string>().Where( id => id.Length > 0 ) );
        var sectionIds = documents.ToDictionary( document => document.Path, _ => ids.Next( DocumentIdPrefix ), StringComparer.Ordinal );
        var repeated = new PrintRepeatedIds( documents.Select( document => ( document.Path, document.Dom, sectionIds[ document.Path ] ) ), ids );
        var head = new PrintFlowHead( book, documents, repeated, findings );
        var uses = new PrintStyleUses( new( new( DocumentElement, DocumentPathAttribute, StylesAttribute, IdsAttribute ), repeated.Replaced ), head.UsedByMost );
        var stylesheets = head.Write( flow, styles, uses, findings );
        var anchors = new PrintAnchors();
        var indexHolder = additions.Index.Entries.IsEmpty ? null : ids.Next( IndexIdPrefix );
        var indexPlaced = false;
        var notes = new PrintFootnotes( flow, additions.Notes );
        foreach ( var document in documents )
        {
            cancellationToken.ThrowIfCancellationRequested();
            DeclareNamespaces( document.Dom.DocumentElement, root );
            styles.ApplyToStyleAttributes( document.Dom, document.Path );
            styles.ApplyToText( document.Dom );
            PrintHyphenationLanguages.PreserveExplicitResets( document.Dom, cancellationToken );
            findings.AddRange( PrintUnsupportedContent.Findings( document.Dom, document.Path ) );
            var section = Section( flow, document, sectionIds[ document.Path ], findings );
            StateUses( section, head.Uses( document.Path ) );
            AnchorElements( document, section.Id!, ids, repeated, anchors );
            PrintFormulaMarkup.Expand( document.Dom );
            RewriteReferences( document, sectionIds, repeated );
            notes.Prepare( document.Dom, document.Path, document.Source, book.Resources );
            if ( indexHolder is not null && document.Path == additions.Index.SectionPath && !indexPlaced )
            {
                indexPlaced = PrintIndexPages.MakeRoom( document.Dom, indexHolder );
            }

            var collected = notes.Collect( document.Dom );
            foreach ( var child in document.Dom.Body?.ChildNodes.ToArray() ?? [] )
            {
                section.AppendChild( flow.Import( child ) );
            }

            if ( collected is not null )
            {
                section.AppendChild( collected );
            }

            flow.Body!.AppendChild( section );
        }

        if ( notes.CollectedBehindBook() is { } bookNotes )
        {
            // The notes of the whole book are a document of their own behind the last one, so they start on a new page.
            var last = flow.CreateElement( DocumentElement );
            last.Id = ids.Next( DocumentIdPrefix );
            last.AppendChild( bookNotes );
            flow.Body!.AppendChild( last );
        }

        findings.AddRange( PrintFootnotes.Problems( flow, DocumentPathAttribute, repeated ) );

        var ( printedIndex, indexEntry ) = AddIndex( flow, additions, anchors, indexPlaced ? indexHolder : null, ids, findings );
        var targets = PrintContentsPages.Resolve( additions.Contents, anchors, sectionIds );
        if ( indexEntry is not null )
        {
            targets = targets.Add( indexEntry );
        }

        findings.AddRange( additions.Contents.Problems.Select( problem => new PrintFinding( PrintFindingKind.ContentsSettingNotValid, problem ) ) );
        findings.AddRange( targets.Where( target => target.ElementId is null )
            .Select( target => new PrintFinding( PrintFindingKind.ContentsEntryLeadsNowhere, ErrorText.Format( PrintText.PrintContentsEntryLeadsNowhere, target.Label ) ) ) );
        AddGeneratedPages( flow, titlePage, additions, targets, ids );
        DirectGeneratedPages( flow );
        foreach ( var page in GeneratedPages( flow ) )
        {
            StateUses( page, head.UsualUses() );
        }

        var baseUri = documents is [ var first, .. ] ? BookRenderContext.ResourceUri( first.Path ) : new Uri( EpubFormat.DocumentBase );
        var start = MarkReadingStart( flow, ids );
        var order = flow.Body!.QuerySelectorAll( "[id]" ).Select( ( element, index ) => ( element.Id!, index ) ).ToDictionary( item => item.Item1, item => item.index, StringComparer.Ordinal );
        ImmutableArray<PrintContentsTarget> pageBreaks = [ .. flow.Body.Descendants<IElement>()
            .Where( element => Semantics.IsPage( element ) && element.Id is { Length: > 0 } id && order.ContainsKey( id ) )
            .Select( element => new PrintContentsTarget( Semantics.PageLabel( element ), 0, element.Id ) ) ];
        var formulas = PrintUnsupportedContent.Formulas( flow, ids );
        return new( root.ToHtml( Formatter ),
            baseUri,
            stylesheets,
            anchors,
            findings.ToImmutable(),
            new( targets, printedIndex, order, notes.Placed, pageBreaks, start,
                titlePage.AfterFirstDocument || titlePage.Cover is not null ) )
        {
            Formulas = formulas,
            StyleUses = uses
        };
    }

    /// <summary>The element the output copy marks as where reading starts, given an ID of the flow when it has none, or nothing.</summary>
    private static ImmutableArray<PrintContentsTarget> MarkReadingStart( IDocument flow, PrintIds ids )
    {
        if ( flow.Body?.QuerySelector( "." + PrintOutputStructure.ReadingStartClass ) is not { } element )
            return [];

        if ( string.IsNullOrEmpty( element.Id ) )
        {
            element.Id = ids.Next( GeneratedIdPrefix );
        }

        return [ new( "", 0, element.Id ) ];
    }

    /// <summary>
    /// Fills the printed index (#595) into the holder made in the book's index section or, where the book has none, into
    /// a document of its own behind the last one under the index heading, and returns its entries with the flow elements
    /// of their occurrences. A document of its own with a heading is also an entry of the contents, so the PDF outline and
    /// the printed contents name it as they name the book's own index section where its contents list that.
    /// </summary>
    private static ( PrintIndexFlow Index, PrintContentsTarget? Entry ) AddIndex( IDocument flow, Additions additions, PrintAnchors anchors, string? holderId, PrintIds ids,
        ImmutableArray<PrintFinding>.Builder findings )
    {
        if ( additions.Index.Entries.IsEmpty || flow.Body!.ChildElementCount == 0 )
            return ( PrintIndexFlow.None, null );

        var targets = PrintIndexPages.Resolve( additions.Index, anchors, findings );
        var holder = holderId is null ? null : flow.GetElementById( holderId );
        PrintContentsTarget? entry = null;
        if ( holder is null )
        {
            var document = flow.CreateElement( DocumentElement );
            document.Id = ids.Next( DocumentIdPrefix );
            var holderOfItsOwn = ids.Next( IndexIdPrefix );
            document.AppendChild( PrintIndexPages.Section( flow, additions.Index.Title, holderOfItsOwn ) );
            flow.Body.AppendChild( document );
            holder = flow.GetElementById( holderOfItsOwn )!;
            entry = additions.Index.Title.Length > 0 ? new( additions.Index.Title, 1, document.Id ) : null;
        }

        PrintIndexPages.Fill( holder, targets, additions.PageLabels.Index );
        return ( PrintIndexPages.Map( flow, targets ), entry );
    }

    /// <summary>
    /// Adds the pages a print generates around the documents of the book: the title page before them, or behind the
    /// book's cover page where that is printed (#457), the contents behind the title page or behind the last document
    /// (#458). A book without a document to print gets none of them.
    /// </summary>
    private static void AddGeneratedPages( IDocument flow, TitlePagePlace titlePage, Additions additions, ImmutableArray<PrintContentsTarget> targets, PrintIds ids )
    {
        var contents = additions.ContentsSettings;
        var body = flow.Body!;
        var front = titlePage.AfterFirstDocument ? 1 : 0;
        if ( body.ChildElementCount <= front )
            return;

        var first = body.Children[ front ];
        if ( !titlePage.Lines.IsEmpty )
        {
            body.InsertBefore( TitlePage( flow, titlePage, ids.Next( DocumentIdPrefix ) ), first );
        }

        if ( titlePage.Cover is { } cover )
        {
            body.InsertBefore( CoverPage( flow, cover, titlePage.PreservesCoverAspect, ids.Next( DocumentIdPrefix ) ), body.FirstElementChild );
        }

        if ( contents.Placement == PrintContentsPlacement.None || targets.IsEmpty )
            return;

        var page = PrintContentsPages.Page( flow, contents.Title, targets, additions.PageLabels.Contents, ids.Next( DocumentIdPrefix ) );
        if ( contents.Placement == PrintContentsPlacement.Beginning )
        {
            body.InsertBefore( page, first );
        }
        else
        {
            body.AppendChild( page );
        }
    }

    /// <summary>
    /// Gives the pages the print writes itself (title page, contents, collected notes and an index of its own) the direction their
    /// language is written in (#618), which the layout takes from <c>dir</c> alone. The documents of the book keep what they state.
    /// </summary>
    private static void DirectGeneratedPages( IDocument flow )
    {
        foreach ( var page in GeneratedPages( flow ).Where( TextDirection.IsRightToLeft ) )
        {
            page.SetAttribute( MarkupAttributes.Direction, TextDirection.RightToLeft );
        }
    }

    private static IEnumerable<IElement> GeneratedPages( IDocument flow ) => flow.Body!.Children.Where( page => !page.HasAttribute( DocumentPathAttribute ) );

    /// <summary>Lists on an element of the flow the stylesheets it uses among those not every document uses.</summary>
    private static void StateUses( IElement page, string uses )
    {
        if ( uses.Length > 0 )
        {
            page.SetAttribute( StylesAttribute, uses );
        }
    }

    /// <summary>
    /// The generated title page as a document of the flow: a heading for the title and one paragraph for each further line
    /// (#457), a detail after its label where it has one, in the language of the output (#593).
    /// </summary>
    private static IElement TitlePage( IDocument flow, TitlePagePlace place, string id )
    {
        var page = flow.CreateElement( DocumentElement );
        page.Id = id;
        page.ClassName = TitlePageClass;
        if ( place.Language.Length > 0 )
        {
            page.SetAttribute( MarkupAttributes.Lang, place.Language );
            page.SetAttribute( MarkupAttributes.XmlLang, place.Language );
        }

        foreach ( var line in place.Lines )
        {
            var element = flow.CreateElement( line.Kind == PrintTitleLineKind.Title ? HtmlTags.Heading1 : HtmlTags.Paragraph );
            element.ClassName = line.Kind == PrintTitleLineKind.Author ? TitlePageAuthorClass : "";
            if ( line.Label.Length > 0 )
            {
                var label = flow.CreateElement( HtmlTags.Span );
                label.ClassName = TitlePageLabelClass;
                label.TextContent = line.Label + LabelSeparator;
                element.AppendChild( label );
            }

            element.AppendChild( flow.CreateTextNode( line.Text ) );
            page.AppendChild( element );
        }

        return page;
    }

    /// <summary>The replacement cover as the first document of the flow: one image over the whole text area (#593).</summary>
    private static IElement CoverPage( IDocument flow, PrintReplacementCover cover, bool preservesAspect, string id )
    {
        var page = flow.CreateElement( DocumentElement );
        page.Id = id;
        page.ClassName = preservesAspect ? CoverPageClass : CoverPageClass + " " + CoverFilledClass;
        page.SetAttribute( MarkupAttributes.Style, BackgroundImage + cover.DataAddress + BackgroundImageEnd );
        return page;
    }

    /// <summary>
    /// The generated front matter: the lines of the title page, whether it stands after the first document, the book's
    /// cover page, or before everything, the language it is written in, and the replacement cover that opens the print.
    /// </summary>
    private readonly record struct TitlePagePlace( ImmutableArray<PrintTitleLine> Lines, bool AfterFirstDocument, string Language, PrintReplacementCover? Cover, bool PreservesCoverAspect );

    /// <summary>Declares on the flow's root the namespace prefixes a document declares on its own, so that its attributes stay well formed.</summary>
    private static void DeclareNamespaces( IElement? source, IElement root )
    {
        foreach ( var attribute in source?.Attributes.Where( attribute => attribute.Name.StartsWith( XmlnsPrefix, StringComparison.Ordinal ) ) ?? [] )
        {
            if ( !root.HasAttribute( attribute.Name ) )
            {
                root.SetAttribute( attribute.Name, attribute.Value );
            }
        }
    }

    /// <summary>The element a document becomes, with what its root and body state for the whole document.</summary>
    private static IElement Section( IDocument flow, SourceDocument document, string id, ImmutableArray<PrintFinding>.Builder findings )
    {
        var section = flow.CreateElement( DocumentElement );
        section.Id = id;
        section.SetAttribute( DocumentPathAttribute, document.Path );
        var root = document.Dom.DocumentElement;
        var body = document.Dom.Body;
        if ( ( StatedLanguage( body ) ?? StatedLanguage( root ) ) is { } language )
        {
            section.SetAttribute( MarkupAttributes.Lang, language );
            section.SetAttribute( MarkupAttributes.XmlLang, language );
        }

        // The element stands for the root and the body: it has the classes, the IDs and the declarations of both, those of the body last.
        State( MarkupAttributes.Direction, body?.GetAttribute( MarkupAttributes.Direction ) ?? root.GetAttribute( MarkupAttributes.Direction ) );
        State( MarkupAttributes.Class, Joined( " ", MarkupAttributes.Class ) );
        State( MarkupAttributes.Style, Joined( "; ", MarkupAttributes.Style ) );
        State( IdsAttribute, string.Join( " ", PrintRepeatedIds.OfRootAndBody( document.Dom ) ) );

        var dropped = new[] { root, body }
            .SelectMany( element => element?.Attributes ?? Enumerable.Empty<IAttr>() )
            .Select( attribute => attribute.Name )
            .Where( name => !CarriedRootAttributes.Contains( name ) && !name.StartsWith( XmlnsPrefix, StringComparison.Ordinal ) )
            .Distinct( StringComparer.Ordinal )
            .ToArray();
        if ( dropped.Length > 0 )
        {
            findings.Add( new( PrintFindingKind.DocumentAttributesNotCarried, ErrorText.Format( PrintText.ThePrintLayoutDoesNotCarryRootAttributes, document.Path, string.Join( ", ", dropped ) ),
                document.Path ) );
        }
        return section;

        string Joined( string separator, string name ) =>
            string.Join( separator, new[] { root, body }.Select( element => element?.GetAttribute( name ) ).Where( value => !string.IsNullOrWhiteSpace( value ) ) );

        void State( string name, string? value )
        {
            if ( !string.IsNullOrEmpty( value ) )
            {
                section.SetAttribute( name, value );
            }
        }

        static string? StatedLanguage( IElement? element ) =>
            ( element?.GetAttribute( MarkupAttributes.Lang ) ?? element?.GetAttribute( MarkupAttributes.XmlLang ) )
            is { Length: > 0 } tag ? tag : null;
    }

    /// <summary>
    /// Gives every element of the body that the source contains an ID and records where it stands in its document. The body
    /// itself is anchored by the document's element, which takes its place. An ID the flow already uses is replaced by the
    /// flow ID <paramref name="repeated"/> gives it (#594); its source anchor keeps the author's ID.
    /// </summary>
    private static void AnchorElements( SourceDocument document, string sectionId, PrintIds ids, PrintRepeatedIds repeated, PrintAnchors anchors )
    {
        var body = document.Dom.Body;
        if ( body is null )
            return;

        foreach ( var ( element, anchor ) in PrintSourceElements.Anchors( document.Dom, document.Path ) )
        {
            if ( element == body )
            {
                anchors.Add( sectionId, document.Index, anchor );
                continue;
            }
            if ( !body.Contains( element ) )
                continue;

            // The DOM reports an element without an id attribute as having an empty one.
            if ( string.IsNullOrEmpty( element.Id ) )
            {
                element.Id = ids.Next( GeneratedIdPrefix );
            }
            else if ( repeated.Of( element ) is { } flowId )
            {
                element.SetAttribute( IdsAttribute, element.Id );
                element.Id = flowId;
            }

            anchors.Add( element.Id, document.Index, anchor );
        }
    }

    /// <summary>
    /// Points links between the documents into the flow and makes every other reference to a resource of the book an
    /// absolute address. A fragment names the flow ID of a repeated ID (#594), and so does an ID in a style, in a presentation
    /// attribute of a drawing and in a list of labels; other fragments, data, remote and unresolvable references stay as they are.
    /// </summary>
    private static void RewriteReferences( SourceDocument document, Dictionary<string, string> sectionIds, PrintRepeatedIds repeated )
    {
        foreach ( var element in document.Dom.Body?.Descendants<IElement>() ?? [] )
        {
            foreach ( var attribute in element.Attributes.ToArray() )
            {
                if ( Rewritten( element, attribute ) is { } value && value != attribute.Value )
                {
                    attribute.Value = value;
                }
            }
        }

        return;

        string? Rewritten( IElement element, IAttr attribute )
        {
            if ( HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.LocalName ) )
                return Reference( document.Path, attribute.Value, element.LocalName == HtmlTags.Anchor, sectionIds, repeated );
            return HtmlGrammar.IdListAttributes.Contains( attribute.LocalName ) ? repeated.InList( document.Path, attribute.Value ) : repeated.InStyle( document.Path, attribute.Value );
        }
    }

    private static string? Reference( string documentPath, string value, bool link, Dictionary<string, string> sectionIds, PrintRepeatedIds repeated )
    {
        if ( value.StartsWith( FragmentStart, StringComparison.Ordinal ) )
        {
            var id = Uri.UnescapeDataString( value[ 1 .. ] );
            return repeated.Target( documentPath, id ) is var target && target != id ? FragmentStart + target : null;
        }

        if ( value.Length == 0 || value.StartsWith( "data:", StringComparison.OrdinalIgnoreCase ) || Book.IsRemote( value ) )
            return null;

        if ( ResolvePath( documentPath, value ) is not { } path )
            return null;

        var fragment = value.Split( FragmentStart, 2 ) is [ _, { Length: > 0 } stated ] ? stated : null;
        if ( link && sectionIds.TryGetValue( path, out var sectionId ) )
            return FragmentStart + ( fragment is null ? sectionId : repeated.Target( path, Uri.UnescapeDataString( fragment ) ) );
        var address = BookRenderContext.ResourceUri( path ).AbsoluteUri;
        return fragment is null ? address : address + FragmentStart + fragment;
    }

    /// <summary>The book path a relative reference of a document names, or null for one that leaves the book.</summary>
    internal static string? ResolvePath( string documentPath, string reference )
    {
        try
        {
            return Book.ResolvePath( documentPath, reference );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    /// <summary>A parsed content document of the reading order and its position among the documents that could be read.</summary>
    internal sealed record SourceDocument( int Index, string Path, string Source, IDocument Dom );
}
