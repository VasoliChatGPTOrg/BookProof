using AngleSharp.Html.Parser;
using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

var passed = 0;

var failed = 0;

// #647 and #573 (3022b5cc): a wide strip must not probe compact controls or create a More groups button.
var wide = RibbonLayout.Fit( [ new FullGroup(), new FullGroup() ], 204, 4, UnexpectedOverflow );

Check( wide.Width == 204 && wide.Groups.All( item => item is { Size: RibbonGroupSize.Full, InOverflow: false } ),
    "Full groups fit exactly including the gap" );

// #647 and #573: preserve the two reduction passes and the rightmost-first tie break of the original strip.
IRibbonGroupMetrics[] groups = [ new Metrics( 1 ), new Metrics( 3 ), new Metrics( 3 ) ];

var compact = RibbonLayout.Fit( groups, 288, 4, UnexpectedOverflow );

Check( compact.Width == 288 && compact.Groups.Select( item => item.Size ).SequenceEqual( [ RibbonGroupSize.Full, RibbonGroupSize.Full, RibbonGroupSize.Compact ] ),
    "The rightmost low priority group compacts first" );

var collapsed = RibbonLayout.Fit( groups, 247, 4, UnexpectedOverflow );

Check( collapsed.Width == 228 && collapsed.Groups.Select( item => item.Size ).SequenceEqual( [ RibbonGroupSize.Compact, RibbonGroupSize.Compact, RibbonGroupSize.Collapsed ] ),
    "All useful compact sizes precede the first collapsed group" );

// #573 and #647: touch captions may be wider than the commands they replace. Never increase width to reduce a group.
var longCaption = RibbonLayout.Fit( [ new Metrics( 0 ), new Metrics( 1, 110, 105 ) ], 184, 4, UnexpectedOverflow );

Check( longCaption.Width == 184 && longCaption.Groups[ 1 ].Size == RibbonGroupSize.Full, "A larger compact measurement is skipped" );

// #573: a phone must reserve the More groups button, retain one group and list moved groups in original order.
IRibbonGroupMetrics[] phone = [ new Metrics( 1 ), new Metrics( 3 ), new Metrics( 0 ), new Metrics( 2 ) ];

var overflow = RibbonLayout.Fit( phone, 160, 4, () => 28 );

Check( overflow.Width == 156 && overflow.Groups.Select( item => item.InOverflow ).SequenceEqual( [ false, true, false, true ] ),
    "The overflow button and gaps count toward the budget" );

var narrow = RibbonLayout.Fit( phone, 35, 4, () => 28 );

Check( narrow.Width == 35 && narrow.Groups.Count( item => !item.InOverflow ) == 1 && !narrow.Groups[ 2 ].InOverflow,
    "Even at the minimum width the most important group stays visible" );

var single = RibbonLayout.Fit( [ new Metrics( 0 ) ], 40, 4, UnexpectedOverflow );

Check( single.Groups.Single() is { Size: RibbonGroupSize.Collapsed, InOverflow: false } && single.Width == 40,
    "A single group never opens an empty overflow menu" );

// #239 (8891740c) and #647: a selection activates all matching ancestors, and changing panes clears stale matches.
var document = new HtmlParser().ParseDocument( "<table><tr><td><a role='doc-noteref' href='#note'><img id='target'></a></td></tr></table>"
    + "<aside role='doc-footnote'><p id='body'>Note</p></aside><a id='name'>Anchor</a><figure><span id='legend'>Figure</span></figure>" );

var context = new RibbonContext();

context.Update( document.GetElementById( "target" ), true );

Check( Matches( context, StudioRibbonTab.Table, StudioRibbonTab.Image, StudioRibbonTab.Footnote, StudioRibbonTab.Link, StudioRibbonTab.Source ),
    "A linked note image inside a table exposes every matching tab in Code" );

context.Update( document.GetElementById( "body" ), false );

Check( Matches( context, StudioRibbonTab.Footnote ), "Design inside a note discards the previous source and link contexts" );

context.Update( document.GetElementById( "name" ), false );

Check( Matches( context ), "An anchor without href has no link context" );

context.Update( document.GetElementById( "legend" ), false );

Check( Matches( context, StudioRibbonTab.Image ), "A figure caption belongs to the image context" );

context.Update( null, true );

Check( Matches( context, StudioRibbonTab.Source ), "A source caret with no element still offers the Source tab" );

context.Update( null, false );

Check( Matches( context ), "Leaving the document clears every contextual tab" );

Console.WriteLine( $"{passed} passed; {failed} failed." );

return failed == 0 ? 0 : 1;

static double UnexpectedOverflow() => throw new InvalidOperationException( "The strip measured overflow without needing it" );

static bool Matches( RibbonContext context, params StudioRibbonTab[] expected ) =>
    Enum.GetValues<StudioRibbonTab>().Where( context.Contains ).ToHashSet().SetEquals( expected );

void Check( bool condition, string message )
{
    if ( condition )
    {
        passed ++;
        Console.WriteLine( $"PASS {message}" );
    }
    else
    {
        failed ++;
        Console.Error.WriteLine( $"FAIL {message}" );
    }
}

internal sealed record Metrics( int Priority, double Compact = 80, double Collapsed = 60 ) : IRibbonGroupMetrics
{
    public double WidthFor( RibbonGroupSize size ) => size switch
    {
        RibbonGroupSize.Compact => Compact,
        RibbonGroupSize.Collapsed => Collapsed,
        _ => 100
    };
}

internal sealed class FullGroup : IRibbonGroupMetrics
{
    public int Priority => 0;

    public double WidthFor( RibbonGroupSize size ) => size == RibbonGroupSize.Full ? 100 : throw new InvalidOperationException( "A full group was compacted" );
}
