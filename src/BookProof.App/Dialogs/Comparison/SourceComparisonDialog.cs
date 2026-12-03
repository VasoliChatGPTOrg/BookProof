using Avalonia.Controls.Templates;

namespace Vipl.BookProof.App.Dialogs.Comparison;

/// <summary>One displayed row of a source comparison: a line of each side, or one line with its kind when inline.</summary>
internal sealed record SourceComparisonRow( SourceDiffLine? Before, SourceDiffLine? After, int Line )
{
    public bool Changed => Before?.Kind is SourceLineKind.Removed || After?.Kind is SourceLineKind.Added;
}

/// <summary>
/// Shows the XHTML and CSS source comparison one changed file at a time, side by side or inline, with each side's line
/// numbers. Next and Previous move between changes and files; the comparison only reads the committed sources.
/// </summary>
internal sealed class SourceComparisonDialog : StudioDialog
{
    private readonly ImmutableArray<SourceFileComparison> _files;
    private readonly ComboBox _file;
    private readonly RadioButton _sideBySide, _inline;
    private readonly ListBox _rows;
    private readonly TextBlock _position;

    internal SourceComparisonDialog( ImmutableArray<SourceFileComparison> files )
    {
        _files = files;
        Classes.Add( "studio-source-comparison-dialog" );
        Title = UiText.SourceComparisonTitle;
        _file = Register( "SourceComparisonFile",
            new ComboBox
            {
                ItemsSource = files.Select( file => UiText.Format( UiText.SourceComparisonFileEntry, FileCaption( file ), file.Changes.Length ) ).ToArray(),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
            },
            UiText.SourceComparisonFileLabel );
        _sideBySide = Register( "SourceComparisonSideBySide", new RadioButton
        {
            Content = UiText.SideBySide,
            GroupName = "SourceComparisonView",
            IsChecked = true
        } );
        _inline = Register( "SourceComparisonInline", new RadioButton
        {
            Content = UiText.InlineView,
            GroupName = "SourceComparisonView"
        } );
        _rows = Register( "SourceComparisonRows", new ListBox
        {
            Classes = { "studio-source-comparison" }
        }, UiText.SourceComparisonTitle );
        _position = Register( "SourceComparisonPosition", new TextBlock
        {
            Classes = { "studio-muted" }
        } );
        _file.SelectionChanged += ( _, _ ) => ShowFile();
        _sideBySide.IsCheckedChanged += ( _, _ ) => ShowFile();
        Content = new DockPanel
        {
            Classes = { "studio-dialog-panel" },
            Children =
            {
                Docked( new StackPanel
                {
                    Classes = { "studio-dialog-panel" },
                    Children =
                    {
                        DialogTitle( Title ),
                        WrappedText( UiText.SourceComparisonExplanation ),
                        _file,
                        StudioControls.Row( _sideBySide,
                            _inline,
                            ActionButton( "SourceComparisonPreviousFile", UiText.PreviousFile, () => MoveFile( - 1 ) ),
                            ActionButton( "SourceComparisonNextFile", UiText.NextFile, () => MoveFile( 1 ) ),
                            ActionButton( "SourceComparisonPreviousChange", UiText.PreviousChange, () => MoveChange( - 1 ) ),
                            ActionButton( "SourceComparisonNextChange", UiText.NextChange, () => MoveChange( 1 ) ) ),
                        _position
                    }
                },
                    Avalonia.Controls.Dock.Top ),
                Docked( StudioControls.Row( CancelButton() ), Avalonia.Controls.Dock.Bottom ),
                _rows
            }
        };
        _file.SelectedIndex = files.IsEmpty ? - 1 : 0;
    }

    /// <summary>The rows of the selected file as displayed; tests read them.</summary>
    internal IReadOnlyList<SourceComparisonRow> Rows { get; private set; } = [];

    internal SourceFileComparison? CurrentFile => _file.SelectedIndex >= 0 ? _files[ _file.SelectedIndex ] : null;

    private static string FileCaption( SourceFileComparison file ) => file switch
    {
        { BeforePath: null } => UiText.Format( UiText.SourceFileAdded, file.AfterPath ),
        { AfterPath: null } => UiText.Format( UiText.SourceFileRemoved, file.BeforePath ),
        _ when file.BeforePath != file.AfterPath => UiText.Format( UiText.SourceFilePaired, file.BeforePath, file.AfterPath ),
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
        Rows = sideBySide ? SideBySide( file.Lines ) : [ .. file.Lines.Select( ( line, index ) => new SourceComparisonRow( line.Kind == SourceLineKind.Added ? null : line, line.Kind == SourceLineKind.Removed ? null : line, index ) ) ];
        _rows.ItemTemplate = new FuncDataTemplate<SourceComparisonRow>( ( row, _ ) => row is null ? new TextBlock() : sideBySide ? SideBySideRow( row ) : InlineRow( row ) );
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
                rows.Add( new( lines[ index ], lines[ index ], index ) );
                index ++;
                continue;
            }

            var removed = lines.Skip( index ).TakeWhile( line => line.Kind == SourceLineKind.Removed ).ToArray();
            var added = lines.Skip( index + removed.Length ).TakeWhile( line => line.Kind == SourceLineKind.Added ).ToArray();
            for ( var pair = 0; pair < Math.Max( removed.Length, added.Length ); pair ++ )
            {
                rows.Add( new( pair < removed.Length ? removed[ pair ] : null, pair < added.Length ? added[ pair ] : null, index + pair ) );
            }

            index += removed.Length + added.Length;
        }

        return [ .. rows ];
    }

    private static Control SideBySideRow( SourceComparisonRow row )
    {
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourceComparison.SideBySideColumns" )
        };
        grid.Children.Add( LineNumber( row.Before?.BeforeLine ) );
        StudioControls.Place( grid, Line( row.Before, SourceLineKind.Removed ), 0, 1 );
        StudioControls.Place( grid, LineNumber( row.After?.AfterLine ), 0, 2 );
        StudioControls.Place( grid, Line( row.After, SourceLineKind.Added ), 0, 3 );
        return grid;
    }

    private static Control InlineRow( SourceComparisonRow row )
    {
        var line = row.Before ?? row.After!;
        var grid = new Grid
        {
            ColumnDefinitions = StudioLayout.Columns( "SourceComparison.InlineColumns" )
        };
        grid.Children.Add( LineNumber( line.BeforeLine ) );
        StudioControls.Place( grid, LineNumber( line.AfterLine ), 0, 1 );
        StudioControls.Place( grid, Line( line, line.Kind ), 0, 2 );
        return grid;
    }

    private static TextBlock LineNumber( int? line ) => new()
    {
        Text = line?.ToString( System.Globalization.CultureInfo.CurrentCulture ) ?? "",
        Classes = { "studio-source-line-number" }
    };

    /// <summary>A source line marked as removed or added when it differs; the marker is text, not only color.</summary>
    private static Control Line( SourceDiffLine? line, SourceLineKind changed )
    {
        var marked = line is not null && line.Kind == changed && changed != SourceLineKind.Same;
        var marker = !marked ? "  " : changed == SourceLineKind.Removed ? UiText.RemovedLineMarker : UiText.AddedLineMarker;
        var border = new Border
        {
            Classes = { "studio-source-line" },
            Child = new TextBlock
            {
                Text = line is null ? "" : marker + line.Text,
                FontFamily = Mono
            }
        };
        border.Classes.Set( "studio-source-removed", marked && changed == SourceLineKind.Removed );
        border.Classes.Set( "studio-source-added", marked && changed == SourceLineKind.Added );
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
            _position.Text = UiText.SourceComparisonNoChanges;
            return;
        }

        var current = Array.FindLastIndex( starts, start => start <= _rows.SelectedIndex );
        var next = offset == 0 || current < 0 && offset > 0 ? 0 : Math.Clamp( current + offset, 0, starts.Length - 1 );
        _rows.SelectedIndex = starts[ next ];
        _rows.ScrollIntoView( starts[ next ] );
        _position.Text = UiText.Format( UiText.SourceComparisonChangePosition, next + 1, starts.Length, _file.SelectedIndex + 1, _files.Length );
    }
}
