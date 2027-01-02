using Avalonia.Automation;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Natural Design geometry and display-only adjustments for one text pane.</summary>
public sealed class DesignAlignment( Action geometryChanged )
{
    private const double LayoutTolerance = .5;
    private const double MarginMarkInset = 6;
    private readonly Dictionary<( string Path, int Start, int Length, string Kind ), int> _anchors = [];
    private readonly List<double> _tops = [];
    private readonly List<int> _sheets = [];
    private Dictionary<int, double> _spaces = [];
    private int[] _paired = [];

    /// <summary>Whether the pane has the same rows as its counterpart, with empty ones beside text that only one of them has.</summary>
    public bool Level { get; private set; }

    /// <summary>Takes a flow item as the place of a compared block. It keeps its row while the reader types, until the next comparison (#739).</summary>
    public void Register( int index, string path, int start, int length, string kind ) => _anchors.TryAdd( ( path, start, length, kind ), index );

    /// <summary>Drops the places of the compared blocks, which another comparison states anew. The rows stay until its matches are known.</summary>
    public void Forget() => _anchors.Clear();

    private int? IndexOf( ReadingBlock block ) =>
        _anchors.TryGetValue( ( block.Document, block.Start, block.Length, block.Kind ), out var index ) && index < _tops.Count ? index : null;

    public void BeginMeasure() => _sheets.Clear();

    public void RecordSheet( int sheet ) => _sheets.Add( sheet );

    public double Apply( List<Rect> positions, List<Rect> papers )
    {
        if ( _tops.Count != positions.Count || positions.Where( ( position, index ) => !LayoutValue.Unchanged( _tops[ index ], position.Y ) ).Any() )
        {
            _tops.Clear();
            _tops.AddRange( positions.Select( position => position.Y ) );
            geometryChanged();
        }
        if ( _spaces.Count == 0 )
            return 0;
        var preceding = 0d;
        var sheetOffset = 0d;
        var item = 0;
        for ( var sheet = 0; sheet < papers.Count; sheet ++ )
        {
            while ( item < positions.Count && _sheets[ item ] == sheet )
            {
                sheetOffset += _spaces.GetValueOrDefault( item );
                var position = positions[ item ];
                positions[ item ] = new( position.X, position.Y + preceding + sheetOffset, position.Width, position.Height );
                item ++;
            }
            var paper = papers[ sheet ];
            papers[ sheet ] = new( paper.X, paper.Y + preceding, paper.Width, paper.Height + sheetOffset );
            preceding += sheetOffset;
            sheetOffset = 0;
        }
        return preceding;
    }

    public static bool Align( DocumentFlowPanel original, DocumentFlowPanel revision, IReadOnlyList<( ReadingBlock Original, ReadingBlock Revision )> pairs )
    {
        var left = original.ComparisonAlignment!;
        var right = revision.ComparisonAlignment!;
        Dictionary<int, double> leftSpaces = [], rightSpaces = [];
        List<int> leftPaired = [], rightPaired = [];
        var leftOffset = 0d;
        var rightOffset = 0d;
        foreach ( var ( before, after ) in pairs )
        {
            if ( left.IndexOf( before ) is not { } a || right.IndexOf( after ) is not { } b ||
                leftPaired.Count > 0 && ( a <= leftPaired[ ^ 1 ] || b <= rightPaired[ ^ 1 ] ) )
                continue;
            leftPaired.Add( a );
            rightPaired.Add( b );
            var difference = left._tops[ a ] + leftOffset - right._tops[ b ] - rightOffset;
            switch ( difference )
            {
                case > LayoutTolerance:
                    rightSpaces.Add( b, difference );
                    rightOffset += difference;
                    break;
                case < - LayoutTolerance:
                    leftSpaces.Add( a, - difference );
                    leftOffset -= difference;
                    break;
            }
        }
        return left.Update( original, leftSpaces, [ .. leftPaired ], true ) | right.Update( revision, rightSpaces, [ .. rightPaired ], true );
    }

    public bool Clear( DocumentFlowPanel flow ) => Update( flow, [], [], false );

    private bool Update( DocumentFlowPanel flow, Dictionary<int, double> spaces, int[] paired, bool enabled )
    {
        if ( Level == enabled && _paired.SequenceEqual( paired ) && _spaces.Count == spaces.Count &&
            spaces.All( pair => _spaces.TryGetValue( pair.Key, out var height ) && LayoutValue.Unchanged( height, pair.Value ) ) )
            return false;
        _spaces = spaces;
        _paired = paired;
        Level = enabled;
        AutomationProperties.SetHelpText( flow, enabled ? DocumentSurfacesText.CompareAlignmentHelp : null );
        flow.InvalidateMeasure();
        return true;
    }

    /// <summary>The height of the empty rows before a flow item, which stand beside text that only the other pane has.</summary>
    public double SpaceBefore( int index ) => Level ? _spaces.GetValueOrDefault( index ) : 0;

    public bool IsPaired( int index ) => Array.BinarySearch( _paired, index ) >= 0;

    public void Draw( DrawingContext context, IReadOnlyList<Rect> positions, IBrush? ink )
    {
        if ( !Level || ink is null )
            return;
        using var opacity = context.PushOpacity( .65 );
        var pen = new Pen( ink, 1, DashStyle.Dot );
        var first = 0;
        foreach ( var next in _paired.Append( positions.Count ) )
        {
            if ( first < next && next <= positions.Count )
            {
                var top = positions[ first ];
                var x = top.Left - MarginMarkInset;
                context.DrawLine( pen, new( x, top.Top ), new( x, positions[ next - 1 ].Bottom ) );
            }
            first = next + 1;
        }
        foreach ( var ( index, height ) in _spaces )
        {
            if ( index >= positions.Count )
                continue;
            var position = positions[ index ];
            var middle = position.Top - height / 2;
            context.DrawLine( pen, new( position.Left, middle ), new( position.Right, middle ) );
        }
    }
}
