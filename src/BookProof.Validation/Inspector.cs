using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Validation.Localization;
using static Vipl.BookProof.Validation.InspectionRow;

namespace Vipl.BookProof.Validation;

public static partial class Inspector
{
    private const int MaximumInspectionExcerpt = 180;

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex ExcerptWhitespace();

    private static string Clip( string value )
    {
        var text = ExcerptWhitespace().Replace( value, " " ).Trim();
        return text.Length > MaximumInspectionExcerpt ? text[ .. MaximumInspectionExcerpt ] + "…" : text;
    }

    // The rule name holds no pattern metacharacter, so it matches literally.
    [ GeneratedRegex( CssRules.ImportRule + @"\b", RegexOptions.IgnoreCase ) ]
    private static partial Regex CssImport();

    [ GeneratedRegex( "url\\(\\s*['\"]?\\s*(?:https?:|//|file:|javascript:)", RegexOptions.IgnoreCase ) ]
    private static partial Regex ExternalCssUrl();

    public static List<InspectionRow> Inspect( Book book, ValidationProfile profile, BookSide side = BookSide.Revision, CancellationToken cancellationToken = default )
        => Inspect( book, profile, side, includeInventory: true, cancellationToken );

    public static List<InspectionRow> InspectIssues( Book book, ValidationProfile profile, CancellationToken cancellationToken )
        => Inspect( book, profile, BookSide.Revision, includeInventory: false, cancellationToken );

    private static List<InspectionRow> Inspect( Book book, ValidationProfile profile, BookSide side, bool includeInventory, CancellationToken cancellationToken )
    {
        ArgumentNullException.ThrowIfNull( profile );
        profile.ValidateConfiguration();
        return new BookInspection( book, profile, side, includeInventory, cancellationToken ).Run();
    }

    private sealed class BookInspection( Book book, ValidationProfile profile, BookSide side, bool includeInventory, CancellationToken cancellationToken )
    {
        private readonly List<InspectionRow> _rows = [];
        private readonly InspectionSourceIndex _sourceIndex = new( book, side, cancellationToken );
        private InspectionSource? _issueSource;
        private ContentDocument? _issueDocument;
        private IElement? _issueElement;
        private readonly Dictionary<string, int> _elements = [], _classes = [], _attributes = [], _pageLabels = [];
        private readonly Dictionary<string, ( string Css, InspectionSource? Source )> _cssSources = [];
        private readonly HashSet<string> _classesOutsideGeneratedBibliography = new( StringComparer.Ordinal );
        private readonly HashSet<IElement> _referenceTargets = [];
        private readonly List<( ContentDocument Doc, IElement Note )> _allNotes = [];
        private readonly ImmutableHashSet<string> _generatedClasses = profile.AllowGeneratedStyleClasses
            ? DocumentStylePolicy.Current?.ApprovedClasses( book, profile ) ?? [] : [];
        private int _noteNumber, _pageNumber;

        private void Issue( InspectionRule rule, string message, string location, string severity = WarningSeverity, InspectionSource? source = null, InspectionMessage? caption = null )
        {
            var row = ForRule( IssueCategory, rule, message, location, severity ) with
            {
                Source = source ?? _issueSource ?? ( _issueDocument is not null && _issueElement is not null ? _sourceIndex.Element( _issueDocument, _issueElement ) : null ),
                LocalizedValue = caption?.Localized()
            };
            _rows.Add( row );
        }

        private void Issue( InspectionRule rule, InspectionMessage message, string location, string severity = WarningSeverity )
            => Issue( rule, message.Invariant(), location, severity, caption: message );

        internal List<InspectionRow> Run()
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach ( var warning in book.ImportWarnings )
            {
                Issue( InspectionRule.Import, warning, book.Name, ErrorSeverity );
            }

            foreach ( var document in book.AllDocuments )
            {
                InspectDocument( document );
            }

            InspectReadingOrder();

            foreach ( var finding in EpubRulesetInspection.Check( book, side == BookSide.Revision ? profile.Ruleset : EpubRuleset.Custom ) )
            {
                Issue( finding.Rule, finding.Message.Invariant(), finding.Path, ErrorSeverity,
                    source: _sourceIndex.Resource( finding.Path ), caption: finding.Message );
            }

            InspectCrossReferences();
            ReportUsage();
            InspectMetadata();
            InspectStyles();
            return _rows;
        }

        /// <summary>Items of the spine that are not text, such as an SVG page, stay in the book and are not among its documents.</summary>
        private void InspectReadingOrder()
        {
            if ( book.PackagePath is not { } packagePath || !book.IsEpub )
                return;
            var package = PackageDocument.Read( book );
            var items = EpubFormat.PackageChildren( package, EpubElements.Manifest ).ToLookup( item => ( string? ) item.Attribute( MarkupAttributes.Id ) ?? "" );
            var skipped = EpubFormat.PackageChildren( package, EpubElements.Spine )
                .Select( item => items[ ( string? ) item.Attribute( MarkupAttributes.Idref ) ?? "" ].FirstOrDefault() )
                .Select( item => Book.FindPath( packagePath, ( string? ) item?.Attribute( MarkupAttributes.Href ) ) )
                .OfType<string>()
                .Where( path => book.Resources.ContainsKey( path ) && book.FindDocument( path ) is null );
            foreach ( var path in skipped )
            {
                Issue( InspectionRule.Import, new InspectionMessage( nameof( ValidationErrors.InspectionSpineItemIsNotText ), path ), path );
            }
        }

        private void InspectDocument( ContentDocument doc )
        {
            _issueDocument = doc;
            InspectSyntax( doc );
            var ids = new HashSet<string>();
            if ( includeInventory )
            {
                _rows.Add( new InspectionRow( "Structure",
                    book.Documents.Contains( doc ) ? "Spine document" : "Auxiliary document",
                    doc.Title,
                    doc.Path,
                    Detail: $"{doc.Path}\n{doc.Dom.Body?.TextContent.Length ?? 0:N0} body characters" ) );
            }

            foreach ( var element in doc.Dom.All )
            {
                InspectElement( doc, element, ids );
            }

            _issueDocument = null;
            _issueElement = null;
        }

        /// <summary>A reading system refuses a content document that is not well-formed, although the tolerant parser of the views shows it.</summary>
        private void InspectSyntax( ContentDocument doc )
        {
            if ( !book.IsEpub )
                return;
            var source = doc.Serialize();
            try
            {
                using var reader = SourceText.ReadXml( source );
                while ( reader.Read() )
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            catch ( XmlException error )
            {
                var place = SourceDiagnostic.Syntax( source, error );
                Issue( InspectionRule.XhtmlSyntax, place.Message, doc.Path, ErrorSeverity, new( side, doc.Path, source, place.Offset, place.Length, place.Line, place.Column ) );
            }
        }

        private void InspectElement( ContentDocument doc, IElement e, HashSet<string> ids )
        {
            if ( e.HasAttribute( MarkupAttributes.DataBookproofInjected ) )
                return;
            cancellationToken.ThrowIfCancellationRequested();
            _issueElement = e;
            var location = doc.Path + ( !string.IsNullOrEmpty( e.Id ) ? "#" + e.Id : " · " + e.LocalName );
            if ( includeInventory )
            {
                _elements[ e.LocalName ] = _elements.GetValueOrDefault( e.LocalName ) + 1;
            }

            var generatedBibliography = InGeneratedBibliography( e );
            foreach ( var c in e.ClassList )
            {
                _classes[ c ] = _classes.GetValueOrDefault( c ) + 1;
                if ( !generatedBibliography || !BibliographySemantics.GeneratedClasses.Contains( c ) )
                {
                    _classesOutsideGeneratedBibliography.Add( c );
                }
            }

            foreach ( var a in e.Attributes )
            {
                if ( includeInventory )
                {
                    _attributes[ a.Name ] = _attributes.GetValueOrDefault( a.Name ) + 1;
                }
                if ( !profile.AllowedAttributes.Contains( a.Name ) && !IsGeneratedBibliographyMarker( e, a ) )
                {
                    Issue( InspectionRule.UnapprovedAttribute, a.Name, location );
                }
            }

            var profileName = ProfileElementName( e );
            if ( !profile.AllowedElements.Contains( profileName ) )
            {
                Issue( InspectionRule.UnapprovedElement, "<" + profileName + ">", location, HtmlGrammar.IsExecutableElement( profileName ) ? ErrorSeverity : WarningSeverity );
            }

            if ( !string.IsNullOrEmpty( e.Id ) && !ids.Add( e.Id ) )
            {
                Issue( InspectionRule.DuplicateId, e.Id, location, ErrorSeverity );
            }

            if ( !profile.AllowInlineStyles && e.GetAttribute( MarkupAttributes.Style ) is { } inlineStyle &&
                !( generatedBibliography && e.LocalName == HtmlTags.Span && BibliographySemantics.WritesInlineStyle( inlineStyle ) ) )
            {
                Issue( InspectionRule.InlineStyle, inlineStyle, location );
            }

            foreach ( var a in e.Attributes.Where( a => HtmlGrammar.IsEventHandlerAttribute( a.Name ) ) )
            {
                Issue( InspectionRule.EventHandler, a.Name, location, ErrorSeverity );
            }

            InspectResourceReferences( doc, e, location );
            if ( e.LocalName == HtmlTags.Style )
            {
                _cssSources[ location ] = ( e.TextContent, _sourceIndex.Element( doc, e ) );
            }

            InspectLinks( doc, e, location );
            if ( includeInventory && e.LocalName is [ 'h', _ ] && char.IsDigit( e.LocalName[ 1 ] ) )
            {
                _rows.Add( new InspectionRow( "Structure", e.LocalName, Clip( e.TextContent ), location, Detail: e.OuterHtml ) );
            }

            InspectPage( e, location );
            if ( Semantics.IsNote( e ) )
            {
                _allNotes.Add( ( doc, e ) );
            }

            InspectFootnote( doc, e, location );
            if ( e.HasAttribute( MarkupAttributes.Hidden ) )
            {
                Issue( InspectionRule.HiddenContent, Clip( e.TextContent ), location );
            }
        }

        private static string ProfileElementName( IElement element )
        {
            // The tolerant HTML DOM retains an XML prefix inside LocalName.
            // Only an in-scope XHTML declaration makes its local name an HTML profile name.
            var name = element.LocalName;
            var separator = name.IndexOf( ':' );
            if ( separator < 1 )
                return name;
            var declaration = MarkupAttributes.Xmlns + ":" + name[ .. separator ];
            for ( var owner = element; owner is not null; owner = owner.ParentElement )
            {
                if ( owner.GetAttribute( declaration ) is { } ns )
                    return ns == XmlNamespaces.Xhtml ? name[ ( separator + 1 ) .. ] : name;
            }
            return name;
        }

        private static bool IsStylesheetLink( IElement e ) => e.LocalName == HtmlTags.Link && ( e.GetAttribute( MarkupAttributes.Rel ) ?? "" ).Contains( HtmlGrammar.StylesheetRelation );

        private static bool LoadsResource( IElement link ) => IsStylesheetLink( link ) || ( link.GetAttribute( MarkupAttributes.Rel ) ?? "" ).Contains( HtmlGrammar.IconRelation );

        /// <summary>Whether a reference inside the book leads to a file that the book does not have, or out of the book.</summary>
        private bool NamesMissingFile( string from, string reference ) => !string.IsNullOrWhiteSpace( reference ) && !SourceNavigation.IsExternal( reference )
            && ( Book.FindPath( from, reference ) is not { } path || !book.Resources.ContainsKey( path ) );

        private void InspectResourceReferences( ContentDocument doc, IElement e, string location )
        {
            foreach ( var name in HtmlGrammar.ResourceReferenceAttributes )
            {
                var value = e.GetAttribute( name );
                if ( value is null )
                    continue;
                if ( LinkUris.IsExecutable( value ) )
                {
                    Issue( InspectionRule.ExecutableUrl, value, location, ErrorSeverity );
                }
                else if ( Book.IsRemote( value ) )
                {
                    // Only a link that a reading system follows for the page is a resource; schema.DC and the like name a vocabulary.
                    if ( name != MarkupAttributes.Href || e.LocalName == HtmlTags.Link && LoadsResource( e ) )
                    {
                        Issue( InspectionRule.ExternalResource, value, location, ErrorSeverity );
                    }
                }
                else if ( book.IsEpub && NamesMissingFile( doc.Path, value ) && !IsStylesheetLink( e ) )
                {
                    Issue( InspectionRule.BrokenInternalLink, value, location, ErrorSeverity );
                }
            }
        }

        private void InspectLinks( ContentDocument doc, IElement e, string location )
        {
            if ( e.LocalName == HtmlTags.Anchor && e.GetAttribute( MarkupAttributes.Href ) is { } internalHref && internalHref.Contains( '#' ) && internalHref.Split( '#', 2 )[ 1 ].Length > 0 && !Book.IsRemote( internalHref )
                && !( book.IsEpub && NamesMissingFile( doc.Path, internalHref ) ) )
            {
                var target = Semantics.ResolveLink( book, doc, internalHref, out _ );
                if ( target is null )
                {
                    Issue( InspectionRule.BrokenInternalLink, internalHref, location, ErrorSeverity );
                }

                if ( e.ParentElement?.Ancestors<IElement>().Any( x => Semantics.HasType( x, "page-list" ) ) == true && target is not null && !Semantics.IsPage( target ) )
                {
                    Issue( InspectionRule.PageListTargetIsNotAPageMarker, internalHref, location );
                }
            }
            if ( !IsStylesheetLink( e ) || e.GetAttribute( MarkupAttributes.Href ) is not { } href || SourceNavigation.IsExternal( href ) )
                return;
            if ( Book.FindPath( doc.Path, href ) is { } path && book.Resources.TryGetValue( path, out var bytes ) )
            {
                _cssSources[ path ] = ( Book.DecodeStylesheet( bytes ), _sourceIndex.Resource( path ) );
            }
            else
            {
                Issue( InspectionRule.MissingStylesheet, Book.FindPath( doc.Path, href ) ?? href, location, ErrorSeverity );
            }
        }

        private void InspectPage( IElement e, string location )
        {
            if ( !Semantics.IsPage( e ) )
                return;
            var label = Semantics.PageLabel( e );
            _pageLabels[ label ] = _pageLabels.GetValueOrDefault( label ) + 1;
            if ( includeInventory )
            {
                _rows.Add( new InspectionRow( "Pages", $"{++ _pageNumber:000} · {label}", e.Id ?? "", location, Detail: e.OuterHtml ) );
            }
            if ( string.IsNullOrWhiteSpace( label ) )
            {
                Issue( InspectionRule.PageLabelMissing, new InspectionMessage( nameof( ValidationErrors.InspectionMissingPageLabelHelp ) ), location, ErrorSeverity );
            }

            if ( string.IsNullOrEmpty( e.Id ) )
            {
                Issue( InspectionRule.PageIdMissing, new InspectionMessage( nameof( ValidationErrors.InspectionMissingPageIdHelp ) ), location );
            }
        }

        private void InspectFootnote( ContentDocument doc, IElement e, string location )
        {
            if ( !Semantics.IsNoteRef( e ) )
                return;
            var target = Semantics.ResolveLink( book, doc, e.GetAttribute( MarkupAttributes.Href ) ?? "", out var targetDoc );
            if ( target is null || !Semantics.IsNote( target ) )
            {
                if ( e.GetAttribute( MarkupAttributes.Href ) is { } href )
                {
                    Issue( InspectionRule.BrokenFootnoteReference, href, location, ErrorSeverity );
                }
                else
                {
                    Issue( InspectionRule.BrokenFootnoteReference, new InspectionMessage( nameof( ValidationErrors.InspectionMissingHref ) ), location, ErrorSeverity );
                }
            }
            else
            {
                _referenceTargets.Add( target );
                var backlinks = target.QuerySelectorAll( HtmlGrammar.LocalLinks ).Where( a =>
                {
                    var resolved = Semantics.ResolveLink( book, targetDoc!, a.GetAttribute( MarkupAttributes.Href )!, out _ );
                    return resolved == e;
                } ).ToList();
                if ( backlinks.Count == 0 )
                {
                    Issue( InspectionRule.MissingFootnoteBacklink, new InspectionMessage( nameof( ValidationErrors.InspectionMissingFootnoteBacklinkHelp ) ), location );
                }
            }
            if ( includeInventory )
            {
                _rows.Add( new InspectionRow( "Footnotes",
                    $"{++ _noteNumber:000} · {e.TextContent.Trim()}",
                    e.GetAttribute( MarkupAttributes.Href ) ?? "",
                    location,
                    target is null ? ErrorSeverity : InformationSeverity,
                    $"REFERENCE\n{e.OuterHtml}\n\nNOTE\n{target?.TextContent}\n\nMARKUP\n{target?.OuterHtml}" ) );
            }
        }

        private void InspectCrossReferences()
        {
            foreach ( var ( doc, note ) in _allNotes )
            {
                if ( _referenceTargets.Contains( note ) )
                    continue;
                var unnamed = new InspectionMessage( nameof( ValidationErrors.InspectionMissingId ) );
                Issue( InspectionRule.UnreferencedFootnote,
                    note.Id ?? unnamed.Invariant(),
                    doc.Path + "#" + note.Id,
                    source: _sourceIndex.Element( doc, note ),
                    caption: note.Id is null ? unnamed : null );
            }

            foreach ( var ( label, count ) in _pageLabels.Where( x => x.Value > 1 ) )
            {
                Issue( InspectionRule.RepeatedPageLabel, new InspectionMessage( nameof( ValidationErrors.InspectionRepeatedPageLabelHelp ), label, count ), book.Name );
            }
        }

        private void ReportUsage()
        {
            if ( includeInventory )
            {
                foreach ( var ( tag, count ) in _elements.OrderBy( x => x.Key, StringComparer.Ordinal ) )
                {
                    _rows.Add( new InspectionRow( "Elements", "<" + tag + ">", count.ToString( CultureInfo.InvariantCulture ), book.Name ) );
                }

                foreach ( var ( name, count ) in _classes.OrderBy( x => x.Key, StringComparer.Ordinal ) )
                {
                    var approved = ApprovedClass( name );
                    _rows.Add( new InspectionRow( "Classes", "." + name, count.ToString( CultureInfo.InvariantCulture ), book.Name,
                        approved ? InformationSeverity : WarningSeverity,
                        approved ? "Allowed by the active profile." : "Not present in AllowedClasses." ) );
                }
            }

            foreach ( var name in _classes.Keys.Where( name => !ApprovedClass( name ) ) )
            {
                Issue( InspectionRule.UnapprovedClass, "." + name, book.Name );
            }

            if ( !includeInventory )
                return;
            foreach ( var ( name, count ) in _attributes.OrderBy( x => x.Key, StringComparer.Ordinal ) )
            {
                _rows.Add( new InspectionRow( "Attributes", name, count.ToString( CultureInfo.InvariantCulture ), book.Name ) );
            }
        }

        /// <summary>
        /// A class is approved by the profile, as a generated style class, or as generated bibliography vocabulary that the
        /// book uses only inside generated bibliographies.
        /// </summary>
        private bool ApprovedClass( string name ) => profile.AllowedClasses.Contains( name ) || _generatedClasses.Contains( name ) ||
            BibliographySemantics.GeneratedClasses.Contains( name ) && !_classesOutsideGeneratedBibliography.Contains( name );

        /// <summary>Whether <paramref name="attribute"/> is the marker of a generated bibliography section.</summary>
        private static bool IsGeneratedBibliographyMarker( IElement element, IAttr attribute )
            => attribute.Name == MarkupAttributes.DataBookproofGenerated && element.LocalName == HtmlTags.Section && IsGeneratedBibliographySection( element );

        private static bool IsGeneratedBibliographySection( IElement element )
            => BibliographySemantics.IsGeneratedContainer( element.LocalName, element.NamespaceUri, element.GetAttribute( MarkupAttributes.DataBookproofGenerated ),
                element.GetAttribute( MarkupAttributes.Class ) );

        private static bool InGeneratedBibliography( IElement element )
        {
            for ( var current = element; current is not null; current = current.ParentElement )
            {
                if ( IsGeneratedBibliographySection( current ) )
                    return true;
            }
            return false;
        }

        private void InspectMetadata()
        {
            foreach ( var m in book.Metadata )
            {
                var approved = profile.AllowedMetadata.Contains( m.Name ) && ( m.Property is null || profile.AllowedMetadataProperties.Contains( m.Property ) );
                if ( includeInventory )
                {
                    _rows.Add( new InspectionRow( "Metadata", m.Key, Clip( m.Value ), book.PackagePath ?? book.Name, approved ? InformationSeverity : WarningSeverity, m.Value + "\n\n" + m.Attributes ) );
                }
                if ( !approved )
                {
                    Issue( InspectionRule.UnapprovedMetadata, m.Key, book.PackagePath ?? book.Name, source: book.PackagePath is { } package ? _sourceIndex.Resource( package ) : null );
                }
            }
        }

        private void InspectStyles()
        {
            var parser = new CssParser();
            foreach ( var ( source, ( css, issueSource ) ) in _cssSources )
            {
                _issueSource = issueSource;
                if ( CssImport().IsMatch( css ) )
                {
                    Issue( InspectionRule.CssImport, new InspectionMessage( nameof( ValidationErrors.InspectionCssImportHelp ) ), source );
                }

                if ( ExternalCssUrl().IsMatch( css ) )
                {
                    Issue( InspectionRule.ExternalCssResource, new InspectionMessage( nameof( ValidationErrors.InspectionExternalCssResourceHelp ) ), source, ErrorSeverity );
                }

                try
                {
                    InspectRules( CssRules.Descendants( parser.ParseStyleSheet( css ).Rules, cancellationToken ), source );
                }
                catch ( Exception e ) when ( e is not OperationCanceledException )
                {
                    Issue( InspectionRule.CssParse, FailureReason.Of( e ), source, ErrorSeverity );
                }
            }
        }

        private void InspectRules( IEnumerable<ICssRule> rules, string source )
        {
            foreach ( var item in rules )
            {
                if ( item is ICssStyleRule rule )
                {
                    if ( includeInventory )
                    {
                        _rows.Add( new InspectionRow( "Styles", rule.SelectorText, rule.Style.CssText, source, Detail: rule.CssText ) );
                    }
                    foreach ( var name in rule.Style )
                    {
                        if ( !profile.AllowedCssProperties.Contains( name.Name ) )
                        {
                            Issue( InspectionRule.UnapprovedCssProperty, $"{rule.SelectorText}: {name.Name}", source );
                        }
                    }

                    if ( CssRules.HidesContent( rule.Style ) )
                    {
                        Issue( InspectionRule.CssHidesContent, rule.SelectorText, source );
                    }

                    if ( CssRules.GeneratesContent( rule.SelectorText ) )
                    {
                        Issue( InspectionRule.GeneratedCssContent, new InspectionMessage( nameof( ValidationErrors.InspectionGeneratedCssHelp ), rule.SelectorText ), source );
                    }
                }
                else if ( includeInventory )
                {
                    _rows.Add( new InspectionRow( "Styles", item.GetType().Name, item.CssText, source, Detail: item.CssText ) );
                }
            }
        }
    }
}
