using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Contracts.Tests;

// #647 and #471. A separately packaged contribution keeps command identity and presentation
// while each host supplies its own captions, including after a language switch.
const StudioRibbonTab tab = StudioRibbonTab.Publishing;

var language = "en";

var first = Publish( key => language + "-" + key );

var second = Publish( key => "sr-" + key );

var original = first.Sections.Single().Create();

language = "de";

if ( first.Page.Title() != "de-title" || second.Page.Title() != "sr-title" || original.Caption != "en-group" )
    return 1;

Console.WriteLine( "PASS Workspace ribbon captions follow the current host language independently" );

var group = first.Sections.Single().Create();

if ( first.Page.Tab != tab || first.Sections.Single().Tab != tab || group.Caption != "de-group" ||
    group.Items is not [ RibbonColumn { Items: [ RibbonRow { Items: [ RibbonButton { Id: "export", Label: "de-button", Primary: true, Size: RibbonCommandSize.Large } ] } ] } ] )
    return 1;

Console.WriteLine( "PASS The command identity, hierarchy and emphasis survive localization" );

// #647 and #223 (0a615f82). Providers must compile with only the portable contract and retain their own activation check.
EditingSession owner = new();

PlaceSearchProvider files = new( SearchCategory.Files,
    ( session, request, _, _ ) =>
    Task.FromResult<IReadOnlyList<PlaceMatch>>( [ new( SearchCategory.Files, request.Query, "", new DocumentLocation( request.Side, request.Query ) )
    {
        CanOpen = current => ReferenceEquals( session, current )
    } ] ) );

SearchRequest request = new( BookSide.Original, null, false, FindScope.LoadedBooks, false, new(), "chapter.xhtml" );

var match = ( await files.FindAsync( owner, request, 1, CancellationToken.None ) ).Single();

if ( match.Target is not DocumentLocation { Side: BookSide.Original, Path: "chapter.xhtml" } || match.CanOpen?.Invoke( owner ) != true || match.CanOpen( new() ) )
    return 1;

Console.WriteLine( "PASS A search provider declares its target and lifetime without the ribbon renderer" );

return await new CustomWorkspaceSuite().Run();

static WorkspaceRibbon Publish( Func<string, string> text ) => new( new( tab, 140, () => text( "title" ) ),
    new RibbonSection( tab,
        "export",
        30,
        () => new( text( "group" ), 0,
            new RibbonColumn( new RibbonRow( new RibbonButton( "export", text( "button" ), "export-epub", RibbonCommandSize.Large, Primary: true ) ) ) ) ) );
