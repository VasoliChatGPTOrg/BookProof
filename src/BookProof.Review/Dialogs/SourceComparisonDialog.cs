using System.Globalization;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.Review;

/// <summary>One displayed row of a source comparison: a line of each side, or one line with its kind when inline.</summary>
public sealed record SourceComparisonRow( SourceDiffLine? Before, SourceDiffLine? After )
{
    public bool Changed => Before?.Kind is SourceLineKind.Removed || After?.Kind is SourceLineKind.Added;
}

/// <summary>
/// Shows the XHTML and CSS source comparison one changed file at a time, side by side or inline, with each side's line
/// numbers. Next and Previous move between changes and files; the comparison only reads the committed sources.
/// </summary>
public sealed class SourceComparisonDialog : DialogView
{
    private readonly ImmutableArray<SourceFileComparison> _files;
    private readonly ComboBox _file;
    private readonly RadioButton _sideBySide;
    private readonly ListBox _rows;
    private readonly TextBlock _position;

    public SourceComparisonDialog( ImmutableArray<SourceFileComparison> files )
    {
        _files = files;
        Classes.Add( StudioClasses.SourceComparisonDialog );
        Title = ReviewText.SourceComparisonTitle;
        _file = Forms.Register( "SourceComparisonFile",
            new ComboBox
            {
                ItemsSource = files.Select( file => ControlsText.Format( ReviewText.SourceComparisonFileEntry, FileCaption( file ), file.Changes.Length ) ).ToArray(),
                HorizontalAlignment = HorizontalAlignment.Stretch
            },
            ReviewText.SourceComparisonFileLabel );
        _sideBySide = Forms.Register( "SourceComparisonSideBySide", new RadioButton
        {
            Content = ReviewText.SideBySide,
            GroupName = "SourceComparisonView",
            IsChecked = true
        } );
        var inline = Forms.Register( "SourceComparisonInline", new RadioButton
        {
            Content = ReviewText.InlineView,
            GroupName = "SourceComparisonView"
        } );
        _rows = Forms.Register( "SourceComparisonRows", new ListBox(), ReviewText.SourceComparisonTitle );
        _position = Forms.Register( "SourceComparisonPosition", new TextBlock
        {
            Classes = { StudioClasses.Muted }
        } );
        _file.SelectionChanged += ( _, _ ) => ShowFile();
        _sideBySide.IsCheckedChanged += ( _, _ ) => ShowFile();
        Content = ChoiceForm(
            [
                DialogTitle( Title ),
                WrappedText( ReviewText.SourceComparisonExplanation ),
                _file,
                WrappingRow( _sideBySide,
                    inline,
                    Forms.ActionButton( "SourceComparisonPreviousFile", ReviewText.PreviousFile, () => MoveFile( - 1 ) ),
                    Forms.ActionButton( "SourceComparisonNextFile", ReviewText.NextFile, () => MoveFile( 1 ) ),
                    Forms.ActionButton( "SourceComparisonPreviousChange", ReviewText.PreviousChange, () => MoveChange( - 1 ) ),
                    Forms.ActionButton( "SourceComparisonNextChange", ReviewText.NextChange, () => MoveChange( 1 ) ) ),
                _position
            ],
            _rows,
            Forms.CancelButton() );
        _file.SelectedIndex = files.IsEmpty ? - 1 : 0;
    }

    /// <summary>The rows of the selected file as displayed; tests read them.</summary>
    public IReadOnlyList<SourceComparisonRow> Rows { get; private set; } = [];

    public SourceFileComparison? CurrentFile => _file.SelectedIndex >= 0 ? _files[ _file.SelectedIndex ] : null;

    private static string FileCaption( SourceFileComparison file ) => file switch
    {
        { BeforePath: null } => ControlsText.Format( ReviewText.SourceFileAdded, file.AfterPath ),
        { AfterPath: null } => ControlsText.Format( ReviewText.SourceFileRemoved, file.BeforePath ),
        _ when file.BeforePath != file.AfterPath => ControlsText.Format( ReviewText.SourceFilePaired, file.BeforePath, file.AfterPath ),
        _ => file.Path
    };

    private void ShowFile()
    {
        if ( CurrentFile is not { } file )
        {
            Rows = [];
            _rows.ItemsSource = Rows;
            return;
        }

        var sideBySide = _sideBySide.IsChecked == true;
        Rows = sideBySide ? SideBySide( file.Lines ) : [ .. file.Lines.Select( line => new SourceComparisonRow( line.Kind == SourceLineKind.Added ? null : line, line.Kind == SourceLineKind.Removed ? null : line ) ) ];
        _rows.ItemTemplate = new FuncDataTemplate<SourceComparisonRow?>( ( row, _ ) => row is null ? new TextBlock() : sideBySide ? SideBySideRow( row ) : InlineRow( row ) );
        _rows.ItemsSource = Rows;
        MoveChange( 0 );
    }

    /// <summary>Aligns each run of removed lines with the added lines that follow it.</summary>
    private static SourceComparisonRow[] SideBySide( ImmutableArray<SourceDiffLine> lines )
    {
        var rows = new List<SourceComparisonRow>();
        for ( var index = 0; index < lines.Length; )
        {
            if ( lines[ index ].Kind == SourceLineKind.Same )
            {
                rows.Add( new( lines[ index ], lines[ index ] ) );
                index ++;
                continue;
            }

            var removed = lines.Skip( index ).TakeWhile( line => line.Kind == SourceLineKind.Removed ).ToArray();
            var added = lines.Skip( index + removed.Length ).TakeWhile( line => line.Kind == SourceLineKind.Added ).ToArray();
            for ( var pair = 0; pair < Math.Max( removed.Length, added.Length ); pair ++ )
            {
                rows.Add( new( pair < removed.Length ? removed[ pair ] : null, pair < added.Length ? added[ pair ] : null ) );
            }

            index += removed.Length + added.Length;
        }

        return [ .. rows ];
    }

    private static Grid SideBySideRow( SourceComparisonRow row )
    {
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourceComparison.SideBySideColumns" )
        };
        grid.Children.Add( LineNumber( row.Before?.BeforeLine ) );
        Place( grid, Line( row.Before, SourceLineKind.Removed ), 0, 1 );
        Place( grid, LineNumber( row.After?.AfterLine ), 0, 2 );
        Place( grid, Line( row.After, SourceLineKind.Added ), 0, 3 );
        return grid;
    }

    private static Grid InlineRow( SourceComparisonRow row )
    {
        var line = row.Before ?? row.After!;
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourceComparison.InlineColumns" )
        };
        grid.Children.Add( LineNumber( line.BeforeLine ) );
        Place( grid, LineNumber( line.AfterLine ), 0, 1 );
        Place( grid, Line( line, line.Kind ), 0, 2 );
        return grid;
    }

    private static TextBlock LineNumber( int? line ) => new()
    {
        Text = line?.ToString( CultureInfo.CurrentCulture ) ?? "",
        Classes = { StudioClasses.SourceLineNumber }
    };

    /// <summary>A source line marked as removed or added when it differs; the marker is text, not only color.</summary>
    private static Border Line( SourceDiffLine? line, SourceLineKind changed )
    {
        var marked = line is not null && line.Kind == changed && changed != SourceLineKind.Same;
        var marker = !marked ? "  " : changed == SourceLineKind.Removed ? ReviewText.RemovedLineMarker : ReviewText.AddedLineMarker;
        var border = new Border
        {
            Child = new TextBlock
            {
                Text = line is null ? "" : marker + line.Text,
                FontFamily = Mono,
                FlowDirection = FlowDirection.LeftToRight
            }
        };
        border.Classes.Set( StudioClasses.SourceRemoved, marked && changed == SourceLineKind.Removed );
        border.Classes.Set( StudioClasses.SourceAdded, marked && changed == SourceLineKind.Added );
        return border;
    }

    private void MoveFile( int offset )
    {
        if ( _files.IsEmpty )
            return;
        _file.SelectedIndex = Math.Clamp( _file.SelectedIndex + offset, 0, _files.Length - 1 );
    }

    /// <summary>Selects the next or previous run of changed rows, or the first one when <paramref name="offset"/> is zero.</summary>
    private void MoveChange( int offset )
    {
        var starts = Enumerable.Range( 0, Rows.Count ).Where( index => Rows[ index ].Changed && ( index == 0 || !Rows[ index - 1 ].Changed ) ).ToArray();
        if ( starts.Length == 0 )
        {
            _position.Text = ReviewText.SourceComparisonNoChanges;
            return;
        }

        var current = Array.FindLastIndex( starts, start => start <= _rows.SelectedIndex );
        var next = offset == 0 || current < 0 && offset > 0 ? 0 : Math.Clamp( current + offset, 0, starts.Length - 1 );
        _rows.SelectedIndex = starts[ next ];
        _rows.ScrollIntoView( starts[ next ] );
        _position.Text = ControlsText.Format( ReviewText.SourceComparisonChangePosition, next + 1, starts.Length, _file.SelectedIndex + 1, _files.Length );
    }
}
