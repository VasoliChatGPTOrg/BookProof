using static BookProof.Core.InspectionRow;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;

namespace BookProof.Core;

public sealed class ValidationProfile
{
    public void ValidateConfiguration()
    {
        foreach ( var ( name, values ) in new[]
        {
            ( nameof( AllowedElements ), AllowedElements ),
            ( nameof( AllowedClasses ), AllowedClasses ),
            ( nameof( AllowedCssProperties ), AllowedCssProperties ),
            ( nameof( AllowedMetadata ), AllowedMetadata ),
            ( nameof( AllowedMetadataProperties ), AllowedMetadataProperties ),
            ( nameof( AllowedAttributes ), AllowedAttributes )
        } )
        {
            if ( values is null )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheValidationProfileIsMissing, name ) );
            }
        }
    }

    public HashSet<string> AllowedElements { get; set; } = [
        HtmlTags.Html,
        HtmlTags.Head,
        HtmlTags.Title,
        HtmlTags.Meta,
        HtmlTags.Link,
        HtmlTags.Style,
        HtmlTags.Body,
        HtmlTags.Paragraph,
        HtmlTags.Div,
        HtmlTags.Span,
        HtmlTags.Section,
        HtmlTags.Article,
        HtmlTags.Header,
        HtmlTags.Footer,
        HtmlTags.Main,
        HtmlTags.Nav,
        HtmlTags.Aside,
        HtmlTags.Heading1,
        HtmlTags.Heading2,
        HtmlTags.Heading3,
        HtmlTags.Heading4,
        HtmlTags.Heading5,
        HtmlTags.Heading6,
        HtmlTags.Anchor,
        HtmlTags.Emphasis,
        HtmlTags.Italic,
        HtmlTags.Strong,
        HtmlTags.Bold,
        HtmlTags.Small,
        HtmlTags.Superscript,
        HtmlTags.Subscript,
        HtmlTags.LineBreak,
        HtmlTags.HorizontalRule,
        HtmlTags.Blockquote,
        HtmlTags.Cite,
        HtmlTags.Quote,
        HtmlTags.OrderedList,
        HtmlTags.UnorderedList,
        HtmlTags.ListItem,
        HtmlTags.DescriptionList,
        HtmlTags.DescriptionTerm,
        HtmlTags.DescriptionDetail,
        HtmlTags.Figure,
        HtmlTags.FigureCaption,
        HtmlTags.Image,
        HtmlTags.Table,
        HtmlTags.TableHead,
        HtmlTags.TableBody,
        HtmlTags.TableFoot,
        HtmlTags.TableRow,
        HtmlTags.TableHeader,
        HtmlTags.TableCell,
        HtmlTags.TableColumns,
        HtmlTags.TableColumn,
        HtmlTags.Preformatted,
        HtmlTags.Code,
        HtmlTags.Abbr,
        HtmlTags.Strikethrough,
        HtmlTags.Underline,
        HtmlTags.Ruby,
        HtmlTags.RubyText,
        HtmlTags.RubyParenthesis,
        HtmlTags.WordBreak
    ];
    public HashSet<string> AllowedClasses { get; set; } = [
        "title",
        "subtitle",
        "author",
        "chapter",
        "section",
        "body-text",
        "first-paragraph",
        "quotation",
        "poetry",
        "verse",
        "footnote",
        "footnote-ref",
        "pagebreak",
        "caption",
        "center",
        "right",
        "small-caps",
        "indent",
        "no-indent",
        "epigraph",
        "reference",
        "keep-with-footnote",
        "label",
        "block"
    ];
    public HashSet<string> AllowedCssProperties { get; set; } = [
        CssProperties.FontFamily,
        CssProperties.FontSize,
        CssProperties.FontWeight,
        CssProperties.FontStyle,
        CssProperties.FontVariant,
        CssProperties.FontVariantCaps,
        CssProperties.LineHeight,
        CssProperties.TextAlign,
        CssProperties.TextIndent,
        CssProperties.TextDecoration,
        CssProperties.TextTransform,
        CssProperties.LetterSpacing,
        CssProperties.WordSpacing,
        CssProperties.WhiteSpace,
        CssProperties.VerticalAlign,
        CssProperties.Color,
        CssProperties.BackgroundColor,
        CssProperties.Margin,
        CssProperties.MarginTop,
        CssProperties.MarginBottom,
        CssProperties.MarginLeft,
        CssProperties.MarginRight,
        CssProperties.Padding,
        CssProperties.PaddingTop,
        CssProperties.PaddingBottom,
        CssProperties.PaddingLeft,
        CssProperties.PaddingRight,
        CssProperties.Border,
        CssProperties.BorderTop,
        CssProperties.BorderBottom,
        CssProperties.BorderLeft,
        CssProperties.BorderRight,
        CssProperties.BorderCollapse,
        CssProperties.BorderSpacing,
        CssProperties.BorderColor,
        CssProperties.BorderWidth,
        CssProperties.BorderStyle,
        CssProperties.Width,
        CssProperties.Height,
        CssProperties.MaxWidth,
        CssProperties.MaxHeight,
        CssProperties.MinWidth,
        CssProperties.Display,
        CssProperties.BreakBefore,
        CssProperties.BreakAfter,
        CssProperties.BreakInside,
        CssProperties.PageBreakBefore,
        CssProperties.PageBreakAfter,
        CssProperties.PageBreakInside,
        CssProperties.Orphans,
        CssProperties.Widows,
        CssProperties.ListStyle,
        CssProperties.ListStyleType,
        CssProperties.ListStylePosition,
        CssProperties.Hyphens,
        CssProperties.EpubHyphens,
        CssProperties.WebkitHyphens,
        CssProperties.CounterReset,
        CssProperties.CounterIncrement,
        CssProperties.Content,
        CssProperties.Src
    ];
    public HashSet<string> AllowedMetadata { get; set; } = [ "title", "creator", "contributor", "language", "identifier", "publisher", "date", "description", "subject", "rights", "source", "type", "format", "relation", "coverage", "meta", "link" ];
    public HashSet<string> AllowedMetadataProperties { get; set; } = [ "dcterms:modified", "title-type", "file-as", "role", "belongs-to-collection", "collection-type", "group-position", "rendition:layout", "rendition:orientation", "rendition:spread" ];
    public HashSet<string> AllowedAttributes { get; set; } = [
        MarkupAttributes.Id,
        MarkupAttributes.Class,
        MarkupAttributes.Href,
        MarkupAttributes.Src,
        MarkupAttributes.Alt,
        MarkupAttributes.Title,
        MarkupAttributes.Lang,
        MarkupAttributes.XmlLang,
        MarkupAttributes.EpubType,
        MarkupAttributes.Role,
        MarkupAttributes.AriaLabel,
        MarkupAttributes.AriaLabelledby,
        MarkupAttributes.AriaDescribedby,
        MarkupAttributes.Xmlns,
        MarkupAttributes.XmlnsEpub,
        MarkupAttributes.Type,
        MarkupAttributes.Rel,
        MarkupAttributes.Media,
        MarkupAttributes.Charset,
        MarkupAttributes.Content,
        MarkupAttributes.HttpEquiv,
        MarkupAttributes.Name,
        MarkupAttributes.Property,
        MarkupAttributes.Refines,
        MarkupAttributes.Prefix,
        MarkupAttributes.Width,
        MarkupAttributes.Height,
        MarkupAttributes.Colspan,
        MarkupAttributes.Rowspan,
        MarkupAttributes.Scope,
        MarkupAttributes.Abbr,
        MarkupAttributes.Span,
        MarkupAttributes.Start,
        MarkupAttributes.Reversed,
        MarkupAttributes.Value,
        MarkupAttributes.Style,
        MarkupAttributes.Hidden,
        MarkupAttributes.DataPage
    ];
    public bool AllowInlineStyles { get; set; }
    public bool BlockExportOnErrors { get; set; } = true;

    public string ToJson() => JsonSerializer.Serialize( this, JsonOptions );

    public static ValidationProfile FromJson( string json ) => JsonSerializer.Deserialize<ValidationProfile>( json, JsonOptions ) ?? throw new InvalidDataException( ErrorText.InvalidProfile );

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}

public enum FindingLevel
{
    Error, Warning, Suggestion
}

public sealed record InspectionRow( string Category, string Name, string Value, string Location, string Severity = InformationSeverity, string Detail = "" )
{
    public const string ErrorSeverity = "Error";
    public const string WarningSeverity = "Warning";
    public const string InformationSeverity = "Info";
    public const string IssueCategory = "Issues";
    public const string ChangeCategory = "Changes";

    public FindingLevel Level => Severity switch
    {
        ErrorSeverity => FindingLevel.Error,
        WarningSeverity => FindingLevel.Warning,
        _ => FindingLevel.Suggestion
    };

    public InspectionSource? Source { get; init; }

    public override string ToString() => $"{Severity,- 7}  {Name}   {Value}";
}

public static class Inspector
{
    public static List<InspectionRow> Inspect( Book book, ValidationProfile profile, BookSide side = BookSide.Revision, CancellationToken cancellationToken = default )
    {
        ArgumentNullException.ThrowIfNull( profile );
        profile.ValidateConfiguration();
        return new BookInspection( book, profile, side, cancellationToken ).Run();
    }

    private sealed class BookInspection( Book book, ValidationProfile profile, BookSide side, CancellationToken cancellationToken )
    {
        private readonly List<InspectionRow> rows = [];
        private readonly InspectionSourceIndex sourceIndex = new( book, side, cancellationToken );
        private InspectionSource? issueSource;
        private ContentDocument? issueDocument;
        private IElement? issueElement;
        private readonly Dictionary<string, int> elements = [], classes = [], attributes = [], pageLabels = [];
        private readonly Dictionary<string, ( string Css, InspectionSource? Source )> cssSources = [];
        private readonly HashSet<IElement> referenceTargets = [];
        private readonly List<( ContentDocument Doc, IElement Note )> allNotes = [];
        private int noteNumber, pageNumber;

        private void Issue( string name, string message, string location, string severity = WarningSeverity, InspectionSource? source = null ) => rows.Add( new InspectionRow( IssueCategory, name, message, location, severity )
        {
            Source = source ?? issueSource ?? ( issueDocument is not null && issueElement is not null ? sourceIndex.Element( issueDocument, issueElement ) : null )
        } );

        internal List<InspectionRow> Run()
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach ( var warning in book.ImportWarnings )
            {
                Issue( "Import", warning, book.Name, ErrorSeverity );
            }

            foreach ( var document in book.AllDocuments )
            {
                InspectDocument( document );
            }

            InspectCrossReferences();
            ReportUsage();
            InspectMetadata();
            InspectStyles();
            return rows;
        }

        private void InspectDocument( ContentDocument doc )
        {
            issueDocument = doc;
            var ids = new HashSet<string>();
            rows.Add( new InspectionRow( "Structure",
                book.Documents.Contains( doc ) ? "Spine document" : "Auxiliary document",
                doc.Title,
                doc.Path,
                Detail: $"{doc.Path}\n{doc.Dom.Body?.TextContent.Length ?? 0:N0} body characters" ) );
            foreach ( var element in doc.Dom.All )
            {
                InspectElement( doc, element, ids );
            }

            issueDocument = null;
            issueElement = null;
        }

        private void InspectElement( ContentDocument doc, IElement e, HashSet<string> ids )
        {
            if ( e.HasAttribute( MarkupAttributes.DataBookproofInjected ) )
                return;
            cancellationToken.ThrowIfCancellationRequested();
            issueElement = e;
            var location = doc.Path + ( !string.IsNullOrEmpty( e.Id ) ? "#" + e.Id : " · " + e.LocalName );
            elements[ e.LocalName ] = elements.GetValueOrDefault( e.LocalName ) + 1;
            foreach ( var c in e.ClassList )
            {
                classes[ c ] = classes.GetValueOrDefault( c ) + 1;
            }

            foreach ( var a in e.Attributes )
            {
                attributes[ a.Name ] = attributes.GetValueOrDefault( a.Name ) + 1;
            }

            foreach ( var a in e.Attributes.Where( a => !profile.AllowedAttributes.Contains( a.Name ) ) )
            {
                Issue( "Unapproved attribute", a.Name, location );
            }

            if ( !profile.AllowedElements.Contains( e.LocalName ) )
            {
                Issue( "Unapproved element", "<" + e.LocalName + ">", location, HtmlGrammar.IsExecutableElement( e.LocalName ) ? ErrorSeverity : WarningSeverity );
            }

            if ( !string.IsNullOrEmpty( e.Id ) && !ids.Add( e.Id ) )
            {
                Issue( "Duplicate ID", e.Id, location, ErrorSeverity );
            }

            if ( e.HasAttribute( MarkupAttributes.Style ) && !profile.AllowInlineStyles )
            {
                Issue( "Inline style", e.GetAttribute( MarkupAttributes.Style )!, location );
            }

            foreach ( var a in e.Attributes.Where( a => a.Name.StartsWith( "on", StringComparison.OrdinalIgnoreCase ) ) )
            {
                Issue( "Event handler", a.Name, location, ErrorSeverity );
            }

            InspectResourceReferences( e, location );
            if ( e.LocalName == HtmlTags.Style )
            {
                cssSources[ location ] = ( e.TextContent, sourceIndex.Element( doc, e ) );
            }

            InspectLinks( doc, e, location );
            if ( e.LocalName.Length == 2 && e.LocalName[ 0 ] == 'h' && char.IsDigit( e.LocalName[ 1 ] ) )
            {
                rows.Add( new InspectionRow( "Structure", e.LocalName, Clip( e.TextContent ), location, Detail: e.OuterHtml ) );
            }

            InspectPage( e, location );
            if ( Semantics.IsNote( e ) )
            {
                allNotes.Add( ( doc, e ) );
            }

            InspectFootnote( doc, e, location );
            if ( e.HasAttribute( MarkupAttributes.Hidden ) )
            {
                Issue( "Hidden content", Clip( e.TextContent ), location );
            }
        }

        private void InspectResourceReferences( IElement e, string location )
        {
            foreach ( var name in HtmlGrammar.ResourceReferenceAttributes )
            {
                var value = e.GetAttribute( name );
                if ( value is null )
                    continue;
                if ( value.TrimStart().StartsWith( "javascript:", StringComparison.OrdinalIgnoreCase ) )
                {
                    Issue( "Executable URL", value, location, ErrorSeverity );
                }
                else if ( Book.IsRemote( value ) && ( name != MarkupAttributes.Href || e.LocalName == HtmlTags.Link ) )
                {
                    Issue( "External resource", value, location, ErrorSeverity );
                }
            }
        }

        private void InspectLinks( ContentDocument doc, IElement e, string location )
        {
            if ( e.LocalName == HtmlTags.Anchor && e.GetAttribute( MarkupAttributes.Href ) is { } internalHref && internalHref.Contains( '#' ) && internalHref.Split( '#', 2 )[ 1 ].Length > 0 && !Book.IsRemote( internalHref ) )
            {
                var target = Semantics.ResolveLink( book, doc, internalHref, out _ );
                if ( target is null )
                {
                    Issue( "Broken internal link", internalHref, location, ErrorSeverity );
                }

                if ( e.ParentElement?.Ancestors<IElement>().Any( x => Semantics.HasType( x, "page-list" ) ) == true && target is not null && !Semantics.IsPage( target ) )
                {
                    Issue( "Page-list target is not a page marker", internalHref, location );
                }
            }
            if ( e.LocalName == HtmlTags.Link && ( e.GetAttribute( MarkupAttributes.Rel ) ?? "" ).Contains( HtmlGrammar.StylesheetRelation ) && e.GetAttribute( MarkupAttributes.Href ) is { } href && !Book.IsRemote( href ) )
            {
                var path = Book.ResolvePath( doc.Path, href );
                if ( book.Resources.TryGetValue( path, out var bytes ) )
                {
                    cssSources[ path ] = ( Book.Decode( bytes ), sourceIndex.Resource( path ) );
                }
                else
                {
                    Issue( "Missing stylesheet", path, location, ErrorSeverity );
                }
            }
        }

        private void InspectPage( IElement e, string location )
        {
            if ( Semantics.IsPage( e ) )
            {
                var label = Semantics.PageLabel( e );
                pageLabels[ label ] = pageLabels.GetValueOrDefault( label ) + 1;
                rows.Add( new InspectionRow( "Pages", $"{++ pageNumber:000} · {label}", e.Id ?? "", location, Detail: e.OuterHtml ) );
                if ( string.IsNullOrWhiteSpace( label ) )
                {
                    Issue( "Page label missing", "Add aria-label or title to the page marker.", location, ErrorSeverity );
                }

                if ( string.IsNullOrEmpty( e.Id ) )
                {
                    Issue( "Page ID missing", "The page cannot be linked by ID.", location );
                }
            }
        }

        private void InspectFootnote( ContentDocument doc, IElement e, string location )
        {
            if ( Semantics.IsNoteRef( e ) )
            {
                var target = Semantics.ResolveLink( book, doc, e.GetAttribute( MarkupAttributes.Href ) ?? "", out var targetDoc );
                if ( target is null || !Semantics.IsNote( target ) )
                {
                    Issue( "Broken footnote reference", e.GetAttribute( MarkupAttributes.Href ) ?? "Missing href", location, ErrorSeverity );
                }
                else
                {
                    referenceTargets.Add( target );
                    var backlinks = target.QuerySelectorAll( HtmlGrammar.LocalLinks ).Where( a =>
                    {
                        var resolved = Semantics.ResolveLink( book, targetDoc!, a.GetAttribute( MarkupAttributes.Href )!, out _ );
                        return resolved == e;
                    } ).ToList();
                    if ( backlinks.Count == 0 )
                    {
                        Issue( "Missing footnote backlink", "No link back to this reference.", location );
                    }
                }
                rows.Add( new InspectionRow( "Footnotes",
                    $"{++ noteNumber:000} · {e.TextContent.Trim()}",
                    e.GetAttribute( MarkupAttributes.Href ) ?? "",
                    location,
                    target is null ? ErrorSeverity : InformationSeverity,
                    $"REFERENCE\n{e.OuterHtml}\n\nNOTE\n{target?.TextContent}\n\nMARKUP\n{target?.OuterHtml}" ) );
            }
        }

        private void InspectCrossReferences()
        {
            foreach ( var ( doc, note ) in allNotes )
            {
                if ( !referenceTargets.Contains( note ) )
                {
                    Issue( "Unreferenced footnote", note.Id ?? "(no ID)", doc.Path + "#" + note.Id, source: sourceIndex.Element( doc, note ) );
                }
            }

            foreach ( var ( label, count ) in pageLabels.Where( x => x.Value > 1 ) )
            {
                Issue( "Repeated page label", $"{label}: {count} markers. Disambiguated by document and ID.", book.Name );
            }
        }

        private void ReportUsage()
        {
            foreach ( var ( tag, count ) in elements.OrderBy( x => x.Key ) )
            {
                rows.Add( new InspectionRow( "Elements", "<" + tag + ">", count.ToString(), book.Name ) );
            }

            foreach ( var ( name, count ) in classes.OrderBy( x => x.Key ) )
            {
                rows.Add( new InspectionRow( "Classes",
                    "." + name,
                    count.ToString(),
                    book.Name,
                    profile.AllowedClasses.Contains( name ) ? InformationSeverity : WarningSeverity,
                    profile.AllowedClasses.Contains( name ) ? "Allowed by the active profile." : "Not present in AllowedClasses." ) );
            }

            foreach ( var name in classes.Keys.Where( x => !profile.AllowedClasses.Contains( x ) ) )
            {
                Issue( "Unapproved class", "." + name, book.Name );
            }

            foreach ( var ( name, count ) in attributes.OrderBy( x => x.Key ) )
            {
                rows.Add( new InspectionRow( "Attributes", name, count.ToString(), book.Name ) );
            }
        }

        private void InspectMetadata()
        {
            foreach ( var m in book.Metadata )
            {
                var approved = profile.AllowedMetadata.Contains( m.Name ) && ( m.Property is null || profile.AllowedMetadataProperties.Contains( m.Property ) );
                rows.Add( new InspectionRow( "Metadata", m.Key, Clip( m.Value ), book.PackagePath ?? book.Name, approved ? InformationSeverity : WarningSeverity, m.Value + "\n\n" + m.Attributes ) );
                if ( !approved )
                {
                    Issue( "Unapproved metadata", m.Key, book.PackagePath ?? book.Name, source: book.PackagePath is { } package ? sourceIndex.Resource( package ) : null );
                }
            }
        }

        private void InspectStyles()
        {
            var parser = new CssParser();
            foreach ( var ( source, entry ) in cssSources )
            {
                var css = entry.Css;
                issueSource = entry.Source;
                if ( Regex.IsMatch( css, @"@import\b", RegexOptions.IgnoreCase ) )
                {
                    Issue( "CSS import", "Imported stylesheets need explicit review; nested resources are not fetched.", source );
                }

                if ( Regex.IsMatch( css, "url\\(\\s*['\"]?\\s*(?:https?:|//|file:|javascript:)", RegexOptions.IgnoreCase ) )
                {
                    Issue( "External CSS resource", "A CSS URL points outside the book.", source, ErrorSeverity );
                }

                try
                {
                    InspectRules( CssRules.Descendants( parser.ParseStyleSheet( css ).Rules, cancellationToken ), source );
                }
                catch ( Exception e ) when ( e is not OperationCanceledException )
                {
                    Issue( "CSS parse", e.Message, source, ErrorSeverity );
                }
            }
        }

        private void InspectRules( IEnumerable<ICssRule> rules, string source )
        {
            foreach ( var item in rules )
            {
                if ( item is ICssStyleRule rule )
                {
                    rows.Add( new InspectionRow( "Styles", rule.SelectorText, rule.Style.CssText, source, Detail: rule.CssText ) );
                    foreach ( var name in rule.Style )
                    {
                        if ( !profile.AllowedCssProperties.Contains( name.Name ) )
                        {
                            Issue( "Unapproved CSS property", $"{rule.SelectorText}: {name.Name}", source );
                        }
                    }

                    if ( CssRules.HidesContent( rule.Style ) )
                    {
                        Issue( "CSS hides content", rule.SelectorText, source );
                    }

                    if ( rule.SelectorText.Contains( "::before" ) || rule.SelectorText.Contains( "::after" ) )
                    {
                        Issue( "Generated CSS content", rule.SelectorText + ": inspect content/counter rules separately from the lexical diff.", source );
                    }
                }
                else
                {
                    rows.Add( new InspectionRow( "Styles", item.GetType().Name, item.CssText, source, Detail: item.CssText ) );
                }
            }
        }
    }

    public static List<InspectionRow> CompareSemantics( Book before, Book after, CancellationToken cancellationToken = default )
    {
        var rows = new List<InspectionRow>();
        var beforeSource = new InspectionSourceIndex( before, BookSide.Original, cancellationToken );
        var afterSource = new InspectionSourceIndex( after, BookSide.Revision, cancellationToken );
        var left = TextProjection.Build( before, new(), cancellationToken );
        var right = TextProjection.Build( after, new(), cancellationToken );
        var rightByKey = right.Pages.GroupBy( x => x.Key ).ToDictionary( x => x.Key, x => new Queue<PageMarker>( x ) );
        var used = new HashSet<PageMarker>();
        foreach ( var page in left.Pages )
        {
            PageMarker? match = null;
            if ( rightByKey.TryGetValue( page.Key, out var matches ) && matches.Count > 0 )
            {
                match = matches.Dequeue();
            }

            match ??= right.Pages.FirstOrDefault( p => p.Label == page.Label && !used.Contains( p ) );
            if ( match is null )
            {
                rows.Add( new InspectionRow( ChangeCategory, "Page marker removed", page.Label, page.Key, ErrorSeverity )
                {
                    Source = beforeSource.Page( page )
                } );
            }
            else
            {
                used.Add( match );
                if ( match.Label != page.Label )
                {
                    rows.Add( new InspectionRow( ChangeCategory, "Page label changed", $"{page.Label} → {match.Label}", page.Key, ErrorSeverity )
                    {
                        Source = afterSource.Page( match )
                    } );
                }

                if ( Context( left, page.Position ) != Context( right, match.Position ) )
                {
                    rows.Add( new InspectionRow( ChangeCategory, "Page context changed", page.Label + " · verify marker position", page.Key, WarningSeverity, "BEFORE\n" + Context( left, page.Position ) + "\n\nAFTER\n" + Context( right, match.Position ) )
                    {
                        Source = afterSource.Page( match )
                    } );
                }
            }
        }
        foreach ( var page in right.Pages.Where( x => !used.Contains( x ) ) )
        {
            rows.Add( new InspectionRow( ChangeCategory, "Page marker added", page.Label, page.Key, WarningSeverity )
            {
                Source = afterSource.Page( page )
            } );
        }

        var beforeRefs = before.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNoteRef ) );
        var afterRefs = after.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNoteRef ) );
        var beforeNotes = before.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNote ) );
        var afterNotes = after.AllDocuments.Sum( d => d.Dom.All.Count( Semantics.IsNote ) );
        rows.Add( new InspectionRow( ChangeCategory, "Footnote references", $"{beforeRefs} → {afterRefs}", "Whole book", beforeRefs == afterRefs ? InformationSeverity : ErrorSeverity ) );
        rows.Add( new InspectionRow( ChangeCategory, "Footnote bodies", $"{beforeNotes} → {afterNotes}", "Whole book", beforeNotes == afterNotes ? InformationSeverity : ErrorSeverity ) );
        var sourceRefs = before.AllDocuments.SelectMany( d => d.Dom.All.Where( Semantics.IsNoteRef ).Select( e => ( Doc: d, Element: e ) ) ).ToList();
        var resultRefs = after.AllDocuments.SelectMany( d => d.Dom.All.Where( Semantics.IsNoteRef ).Select( e => ( Doc: d, Element: e ) ) ).ToList();
        for ( var i = 0; i < Math.Min( sourceRefs.Count, resultRefs.Count ); i ++ )
        {
            var a = sourceRefs[ i
    ];
            var b = resultRefs.FirstOrDefault( x => Semantics.Key( x.Doc.Path, x.Element ) == Semantics.Key( a.Doc.Path, a.Element ) );
            if ( b.Element is null )
            {
                b = resultRefs[ i
    ];
            }

            var location = Semantics.Key( a.Doc.Path, a.Element );
            var referenceSource = afterSource.Element( b.Doc, b.Element );
            if ( a.Element.TextContent.Trim() != b.Element.TextContent.Trim() )
            {
                rows.Add( new InspectionRow( ChangeCategory, "Footnote label changed", $"{a.Element.TextContent.Trim()} → {b.Element.TextContent.Trim()}", location, WarningSeverity )
                {
                    Source = referenceSource
                } );
            }

            var aNote = Semantics.ResolveLink( before, a.Doc, a.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            var bNote = Semantics.ResolveLink( after, b.Doc, b.Element.GetAttribute( MarkupAttributes.Href ) ?? "", out _ );
            if ( Normalize( aNote?.TextContent ?? "" ) != Normalize( bNote?.TextContent ?? "" ) )
            {
                rows.Add( new InspectionRow( ChangeCategory, "Footnote text / association changed", a.Element.TextContent.Trim(), location, WarningSeverity, "ORIGINAL NOTE\n" + aNote?.TextContent + "\n\nREVISION NOTE\n" + bNote?.TextContent )
                {
                    Source = referenceSource
                } );
            }

            if ( left.ReferencePositions.TryGetValue( location, out var aPos ) && right.ReferencePositions.TryGetValue( Semantics.Key( b.Doc.Path, b.Element ), out var bPos ) && Context( left, aPos ) != Context( right, bPos ) )
            {
                rows.Add( new InspectionRow( ChangeCategory, "Footnote anchor context changed", a.Element.TextContent.Trim(), location, WarningSeverity, "BEFORE\n" + Context( left, aPos ) + "\n\nAFTER\n" + Context( right, bPos ) )
                {
                    Source = referenceSource
                } );
            }
        }
        foreach ( var key in before.Metadata.Select( x => x.Key ).Union( after.Metadata.Select( x => x.Key ) ) )
        {
            var a = string.Join( "\n", before.Metadata.Where( x => x.Key == key ).Select( x => x.Value + " " + x.Attributes ) );
            var b = string.Join( "\n", after.Metadata.Where( x => x.Key == key ).Select( x => x.Value + " " + x.Attributes ) );
            if ( a != b )
            {
                rows.Add( new InspectionRow( ChangeCategory, "Metadata: " + key, "Changed", "Package metadata", WarningSeverity, "BEFORE\n" + a + "\n\nAFTER\n" + b )
                {
                    Source = after.PackagePath is { } package ? afterSource.Resource( package ) : null
                } );
            }
        }
        return rows;
    }

    private static string Context( TextProjection p, int position )
    {
        const int ContextTokens = 5;
        var low = 0;
        var high = p.Tokens.Count;
        while ( low < high )
        {
            var middle = low + ( high - low ) / 2;
            if ( p.Tokens[ middle ].End <= position )
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return string.Join( " ", p.Tokens.Skip( Math.Max( 0, low - ContextTokens ) ).Take( ContextTokens * 2 ).Select( token => token.Key ) );
    }

    private static string Clip( string value ) => Regex.Replace( value, @"\s+", " " ).Trim() is var t && t.Length > 180 ? t[ .. 180 ] + "…" : t;

    private static string Normalize( string value ) => Regex.Replace( value, @"\s+", " " ).Trim().Normalize();
}
