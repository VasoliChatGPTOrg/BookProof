using System.Security;
using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

public static partial class BookFiles
{
    /// <summary>A part of a document to write: a run of the source of a document as it was, or new markup when it names none.</summary>
    private readonly record struct ContentPart( string Path, int Start, int End, string Markup = "" )
    {
        public static ContentPart New( string markup ) => new( "", 0, 0, markup );

        public bool Holds( int offset ) => Start <= offset && offset < End;
    }

    private sealed record WrittenDocument( string Path, params ImmutableArray<ContentPart> Parts )
    {
        public IEnumerable<ContentPart> Runs => Parts.Where( part => part.Path.Length > 0 );
    }

    /// <summary>
    /// Writes documents of a staged book from runs of its documents as they were, and lets every reference in the book follow (#463). A link
    /// leads to the element in the document that holds it now. An element whose ID is taken where it came to gets another one, with every
    /// reference to it. A link to a document that is gone leads to where its content begins. Everything else stays as it is written.
    /// </summary>
    private sealed class ContentMove
    {
        /// <summary>The stem of the ID that the beginning of a joined document gets when it has none and a link leads to it.</summary>
        private const string BeginningId = "chapter";

        /// <summary>What a manifest item can state about the content of its document, with the elements that show it.</summary>
        private static readonly ( string Property, Func<SourceElement, bool> Shows )[] StatedContent = [
            ( ManifestProperties.MathMl, element => element.Namespace == XmlNamespaces.MathMl ),
            ( ManifestProperties.Svg, element => element.Namespace == XmlNamespaces.Svg ),
            ( ManifestProperties.Scripted, element => element.Local is HtmlTags.Script or HtmlTags.Form ||
                element.Attributes.Any( attribute => attribute.Name.StartsWith( MarkupAttributes.EventHandlerPrefix, StringComparison.Ordinal ) ) ),
            ( ManifestProperties.RemoteResources, element => element.Local is not ( HtmlTags.Anchor or HtmlTags.Area ) &&
                element.Attributes.Any( attribute => IsReference( attribute ) && Book.IsRemote( attribute.Value ) ) )
        ];

        private readonly Book _book;
        private readonly XDocument _package;
        private readonly ImmutableArray<WrittenDocument> _documents;
        private readonly string? _removed;
        private readonly ImmutableHashSet<string> _paths;
        private readonly Dictionary<string, ChapterContent> _origins;
        private readonly Dictionary<string, HashSet<string>> _statements;
        private readonly List<( string Path, int Offset, string Markup )> _additions;

        /// <summary>The document that holds each element now, and its ID there.</summary>
        private readonly Dictionary<( string Path, string Id ), ( string Path, string Id )> _holders = [];

        /// <summary>The elements that a second document repeats, such as the body of both halves of a split document.</summary>
        private readonly HashSet<( string To, string From, string Id )> _repeated = [];

        /// <summary>The document that took over the content of the removed one, and the ID of the element it begins with there.</summary>
        private readonly string _heir;
        private readonly Lazy<string?> _beginning;
        private Func<string, string>? _newId;

        /// <param name="book">The staged book.</param>
        /// <param name="package">Its package document, which is written with the changes that the caller made to it.</param>
        /// <param name="documents">The documents to write.</param>
        /// <param name="removed">A document whose content the others took over.</param>
        /// <param name="additions">Attributes that elements need where they come to, each at the end of the name of its element.</param>
        public ContentMove( Book book, XDocument package, ImmutableArray<WrittenDocument> documents, string? removed, IEnumerable<( string Path, int Offset, string Markup )> additions )
        {
            ( _book, _package, _documents, _removed ) = ( book, package, documents, removed );
            _additions = [ .. additions ];
            _paths = [ .. book.Resources.Keys, .. documents.Select( document => document.Path ) ];
            _origins = documents
                .SelectMany( document => document.Runs )
                .Select( run => run.Path )
                .Distinct( StringComparer.Ordinal )
                .ToDictionary( path => path, path => ChapterContent.Read( book, path ), StringComparer.Ordinal );
            _statements = _origins.Keys.ToDictionary( path => path, path => ManifestItems( book, package, path ).SelectMany( Statements ).ToHashSet( StringComparer.Ordinal ), StringComparer.Ordinal );
            foreach ( var document in documents )
            {
                HoldIds( document );
                DeclarePrefixes( document );
            }

            _heir = removed is null ? "" : documents.First( document => document.Runs.Any( run => run.Path == removed ) ).Path;
            _beginning = new( Beginning );
        }

        /// <summary>Writes the documents, the files whose references follow them, and the package.</summary>
        /// <param name="moved">The part whose place before and after is returned.</param>
        public ResourceMove Write( ContentPart moved )
        {
            var package = _book.PackagePath!;
            foreach ( var link in _package.Descendants().Where( element => element.Name.LocalName != EpubElements.Item ).Attributes( MarkupAttributes.Href ) )
            {
                link.Value = Follow( package, package, link.Value );
            }

            foreach ( var path in _book.Resources.Keys.Where( path => path != _book.PackagePath && !_origins.ContainsKey( path ) && _book.FindResource( path ) is { IsText: true } ).ToArray() )
            {
                var source = _book.GetResourceSource( path );
                var changes = Changes( path, new( path, 0, source.Length ), source, SourceXml.ReadWellFormed( source ) );
                if ( changes.Length > 0 )
                {
                    Put( path, SourceText.Splice( source, changes ) );
                }
            }

            // Every link is followed before the first document is written, because any of them can need an ID at the beginning of the removed one.
            var followed = _documents
                .SelectMany( document => document.Runs, ( document, run ) => ( document.Path, Run: run ) )
                .ToDictionary( written => written, written => Changes( written.Path, written.Run, _origins[ written.Run.Path ].Source, _origins[ written.Run.Path ].Elements ) );
            SourcePlace place = default;
            foreach ( var document in _documents )
            {
                var text = new StringBuilder();
                foreach ( var part in document.Parts )
                {
                    var start = text.Length;
                    text.Append( part.Path.Length == 0 ? part.Markup : Text( part, followed[ ( document.Path, part ) ] ) );
                    place = part == moved ? new( document.Path, start, text.Length - start ) : place;
                }

                SourceText.ValidateXhtml( text.ToString() );
                Put( document.Path, text.ToString() );
                StateContent( document, text.ToString() );
            }

            WritePackage();
            return new( new( moved.Path, moved.Start, moved.End - moved.Start ), place )
            {
                ChangedIds = _holders
                    .Where( holder => holder.Key.Path == moved.Path && holder.Key.Id != holder.Value.Id )
                    .ToImmutableDictionary( holder => holder.Key.Id, holder => holder.Value.Id, StringComparer.Ordinal )
            };
        }

        private static int NameEnd( SourceElement element ) => element.NameStart + element.Name.Length;

        private static IEnumerable<string> Statements( XElement item ) => ( ( string? ) item.Attribute( MarkupAttributes.Properties ) ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );

        private void Put( string path, string source ) => _book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( XmlSyntax.NormalizeEncoding( source ) ) ];

        private string NewId( string stem ) => ( _newId ??= EpubElementIds.Create( _book, [] ) )( stem );

        /// <summary>
        /// Notes the elements of a written document. The content that was there keeps its IDs. An element that a document before this one holds
        /// already is repeated, and references keep leading to the first.
        /// </summary>
        private void HoldIds( WrittenDocument document )
        {
            var taken = new HashSet<string>( StringComparer.Ordinal );
            foreach ( var run in document.Runs.OrderBy( run => run.Path != document.Path ) )
            {
                foreach ( var id in _origins[ run.Path ].Elements.Where( element => run.Holds( NameEnd( element ) ) ).Select( element => element.Id ).OfType<string>().Distinct( StringComparer.Ordinal ) )
                {
                    if ( _holders.ContainsKey( ( run.Path, id ) ) )
                    {
                        _repeated.Add( ( document.Path, run.Path, id ) );
                    }
                    else
                    {
                        _holders.Add( ( run.Path, id ), ( document.Path, taken.Add( id ) ? id : NewId( id ) ) );
                    }
                }
            }
        }

        /// <summary>Declares on the root of a document the namespace prefixes that content from other documents uses and does not declare itself.</summary>
        private void DeclarePrefixes( WrittenDocument document )
        {
            var home = document.Parts[ 0 ].Path;
            var root = _origins[ home ].Elements[ 0 ];
            var arriving = document.Runs
                .Where( run => run.Path != home )
                .SelectMany( run => _origins[ run.Path ].Elements.Where( element => run.Holds( NameEnd( element ) ) ) )
                .ToArray();
            var declared = arriving
                .SelectMany( element => element.Attributes )
                .Where( attribute => attribute.Namespace == XmlNamespaces.Xmlns )
                .Select( attribute => attribute.Local )
                .ToHashSet( StringComparer.Ordinal );
            var used = arriving
                .SelectMany( element => element.Attributes.Select( attribute => ( attribute.Name, attribute.Namespace ) ).Prepend( ( element.Name, element.Namespace ) ) )
                .Where( name => name.Name.Contains( ':' ) && name.Namespace is not ( XmlNamespaces.Xml or XmlNamespaces.Xmlns ) )
                .Select( name => ( Prefix: name.Name[ .. name.Name.IndexOf( ':' ) ], name.Namespace ) )
                .Where( name => !declared.Contains( name.Prefix ) )
                .Distinct();
            foreach ( var ( prefix, vocabulary ) in used )
            {
                var known = root.Attribute( prefix, XmlNamespaces.Xmlns );
                if ( known is null )
                {
                    _additions.Add( ( home, NameEnd( root ), $" {MarkupAttributes.Xmlns}:{prefix}=\"{SecurityElement.Escape( vocabulary )}\"" ) );
                }
                else if ( known != vocabulary )
                {
                    throw new InvalidDataException( ErrorText.Format( EpubNavigationErrors.TheDocumentsUseAPrefixDifferently, prefix, document.Path ) );
                }
            }
        }

        /// <summary>The first element that the removed document left to its heir gets an ID when it has none and the first link has to lead to it.</summary>
        private string? Beginning()
        {
            var first = _origins[ _removed! ].Elements
                .FirstOrDefault( element => _documents.Any( document => document.Path == _heir && document.Runs.Any( run => run.Path == _removed && run.Holds( NameEnd( element ) ) ) ) );
            if ( first is null )
                return null;
            if ( first.Id is { } own )
                return _holders[ ( _removed!, own ) ].Id;
            var id = NewId( BeginningId );
            _additions.Add( ( _removed!, NameEnd( first ), $" {MarkupAttributes.Id}=\"{id}\"" ) );
            return id;
        }

        /// <summary>A run of a source with the changes its attributes need and the attributes that its elements need.</summary>
        private string Text( ContentPart run, IEnumerable<( int Start, int Length, string Markup )> changes ) => SourceText.Splice( _origins[ run.Path ].Source[ run.Start .. run.End ],
            _additions
                .Where( addition => addition.Path == run.Path && run.Holds( addition.Offset ) )
                .Select( addition => ( Start: addition.Offset, Length: 0, addition.Markup ) )
                .Concat( changes )
                .OrderBy( edit => edit.Start )
                .Select( edit => ( edit.Start - run.Start, edit.Length, edit.Markup ) ) );

        /// <summary>The attributes of a run of a source that have to be different in the document <paramref name="to"/>.</summary>
        private ( int Start, int Length, string Markup )[] Changes( string to, ContentPart run, string source, IEnumerable<SourceElement> elements )
        {
            return [ .. elements
                .SelectMany( element => element.Attributes )
                .Where( attribute => run.Holds( attribute.Start ) )
                .Select( attribute => ( Attribute: attribute, Value: Value( attribute, run.Path, to ) ) )
                .Where( change => change.Value != change.Attribute.Value )
                .Select( change => change.Value is { } value ? Written( change.Attribute, value ) : Removed( change.Attribute ) ) ];

            ( int Start, int Length, string Markup ) Written( SourceAttribute attribute, string value ) =>
                ( attribute.ValueStart, attribute.ValueLength, XmlSyntax.EscapeQuoted( value, source[ attribute.ValueStart - 1 ] ) );

            // The blank before an attribute goes with it.
            static ( int Start, int Length, string Markup ) Removed( SourceAttribute attribute ) => ( attribute.Start - 1, attribute.End - attribute.Start + 1, "" );
        }

        /// <summary>The value of an attribute in the document its element is in now; null when nothing is left of it.</summary>
        private string? Value( SourceAttribute attribute, string from, string to )
        {
            if ( IsReference( attribute ) )
                return Follow( from, to, attribute.Value );
            if ( attribute.Namespace.Length == 0 && attribute.Local == MarkupAttributes.Id )
                return _holders.TryGetValue( ( from, attribute.Value ), out var holder ) && holder.Path == to ? holder.Id : attribute.Value;
            if ( attribute.Namespace.Length == 0 && HtmlGrammar.IdListAttributes.Contains( attribute.Local ) )
                return FollowIds( from, to, attribute.Value );
            return CssUrl().Replace( attribute.Value,
                url =>
            {
                var target = url.Groups[ "value" ].Value;
                return url.Value.Replace( target, Follow( from, to, target ), StringComparison.Ordinal );
            } );
        }

        /// <summary>A list of IDs, which can name only elements of its own document; null when it names none any more.</summary>
        private string? FollowIds( string from, string to, string value )
        {
            var ids = value.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries );
            string[] kept = [ .. ids
                .Select( id => !_holders.TryGetValue( ( from, id ), out var holder ) || _repeated.Contains( ( to, from, id ) ) ? id : holder.Path == to ? holder.Id : null )
                .OfType<string>() ];
            return kept.SequenceEqual( ids ) ? value : kept.Length == 0 ? null : string.Join( ' ', kept );
        }

        /// <summary>
        /// The reference in <paramref name="to"/> that leads where <paramref name="value"/> led in <paramref name="from"/>. One that still
        /// does, and one that leads to no file of the book, stay as they are written.
        /// </summary>
        private string Follow( string from, string to, string value )
        {
            if ( Target( from, value ) is not { } old )
                return value;
            var id = FragmentId( old.Suffix );
            var now = Holder( old.Path, id );
            if ( Target( to, value ) is { } read && ( read.Path, FragmentId( read.Suffix ) ) == now )
                return value;
            var suffix = now.Id == id ? old.Suffix : now.Id is null ? "" : "#" + Uri.EscapeDataString( now.Id );
            return now.Path == to && suffix.StartsWith( '#' ) ? suffix : Link( to, now.Path ) + suffix;
        }

        /// <summary>
        /// Where a link to a document or to an element of it leads now. A link to an element that the removed document did not have
        /// stays without a target, so it is still found as a broken one.
        /// </summary>
        private ( string Path, string? Id ) Holder( string path, string? id )
        {
            if ( id is not null && _holders.TryGetValue( ( path, id ), out var holder ) )
                return holder;
            if ( path != _removed )
                return ( path, id );
            var broken = id is not null && !_origins[ path ].Elements.Any( element => element.Id == id ) && !_holders.ContainsValue( ( _heir, id ) );
            return ( _heir, broken ? id : _beginning.Value );
        }

        private ( string Path, string Suffix )? Target( string from, string value ) => value.StartsWith( '#' ) ? ( from, value ) : Resolve( _paths, from, value );

        /// <summary>
        /// States on the manifest item of a written document what the items of the documents it came from stated, as far as its content still
        /// shows it. A statement whose reason cannot be seen in the document that made it goes with its content.
        /// </summary>
        private void StateContent( WrittenDocument document, string source )
        {
            var elements = SourceXml.ReadWellFormed( source );
            var origins = document.Runs.Select( run => run.Path ).ToHashSet( StringComparer.Ordinal );
            var stated = StatedContent
                .Where( content => origins.Any( origin => _statements[ origin ].Contains( content.Property ) &&
                    ( elements.Any( content.Shows ) || !_origins[ origin ].Elements.Any( content.Shows ) ) ) )
                .Select( content => content.Property );
            foreach ( var item in ManifestItems( _book, _package, document.Path ) )
            {
                string[] properties = [ .. Statements( item ).Where( property => !StatedContent.Any( content => content.Property == property ) ), .. stated ];
                if ( !properties.ToHashSet( StringComparer.Ordinal ).SetEquals( Statements( item ) ) )
                {
                    item.SetAttributeValue( MarkupAttributes.Properties, properties.Length == 0 ? null : string.Join( ' ', properties ) );
                }
            }
        }

        private void WritePackage()
        {
            if ( _removed is not null )
            {
                RemoveEntries( _book, _package, _removed );
                _book.Resources.Remove( _removed );
            }

            PackageDocument.Write( _book, _package );
        }
    }
}
