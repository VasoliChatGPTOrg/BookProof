using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using BookProof.Core;
using TextEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

internal sealed record SourceDiagnosticRow( SourceBuffer Buffer, string Source, SourceDiagnostic Diagnostic, bool IsDraft )
{
    public BookSide Side=>Buffer.Side;
    public string Path=>Buffer.Path;
    public override string ToString( )=>$"{( IsDraft ? "Draft":"Committed source" )} · {Side} · {Path} · {Diagnostic.Line}:{Diagnostic.Column} · {Diagnostic.Rule} · {Diagnostic.Message}";
}

public sealed partial class StudioWindow
{
    internal readonly Dictionary<TextEditor, SourceEditorFeatures> SourceFeatures = [ ];
    private void AttachSourceFeatures( TextEditor editor, SourceBuffer buffer, string? syntax )
    {
        var feature = new SourceEditorFeatures( this,
editor,
State.ViewFor( buffer.Side, buffer.Path ),
syntax == null ? null:syntax == "CSS",
( )=>! _closed && Session.Buffers.Contains( buffer ) && CodeEditors.TryGetValue( buffer.Side + ":" + buffer.Path, out var current ) && ReferenceEquals( current, editor ) );
        SourceFeatures.Add( editor, feature );
        RegisterViewCleanup( ( )=>
        {
            SourceFeatures.Remove( editor );
            feature.Dispose( );
        } );
    }
    internal void UpdateSourceFeatureContext( TextEditor editor )
    {
        if ( ! _closed && ! _rendering && State.ActivePath is { } path && CodeEditors.TryGetValue( State.ActiveSide + ":" + path, out var active ) && ReferenceEquals( active, editor ) )
        {
            UpdateDocumentStatus( );
        }
    }
    private string? SourceFoldingUnavailable( )
    {
        if ( SourceNavigationUnavailable( "source-go-line" ) is { } reason )
            return reason;
        var editor = CodeEditors[ State.ActiveSide + ":" + State.ActivePath ];
        var feature = SourceFeatures.GetValueOrDefault( editor );
        if ( feature?.Manager == null )
            return "Enable folding in Code and Split preferences for this XML/CSS resource.";
        if ( feature.AnalysisError != null )
            return feature.AnalysisError;
        return ! feature.HasCurrentAnalysis ? "Source folding is refreshing; retry shortly.":! feature.Manager.AllFoldings.Any( ) ? "This source has no complete multiline foldable regions.":null;
    }
    private void ChangeSourceFolding( string command )
    {
        if ( SourceFoldingUnavailable( ) is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var feature = SourceFeatures[ CodeEditors[ State.ActiveSide + ":" + State.ActivePath ] ];
        feature.Fold( command );
        GlobalStatus.Text = "Source folding updated · book text and draft history unchanged" + ( feature.Truncated ? $" · limited to {SourceLayout.MaximumRegions} regions":"" );
    }

    private Control LiveCodeSurface( SourceBuffer buffer )
    {
        var editor = LiveCode( buffer );
        if ( ! State.ViewFor( buffer.Side, buffer.Path ).ShowSourceOverview )
            return editor;
        var overview = new SourceOverview( editor,
buffer,
line=>
        {
            if ( _closed || _rendering || FileWriteInProgress || ! Session.Buffers.Contains( buffer ) || ! CodeEditors.TryGetValue( buffer.Side + ":" + buffer.Path, out var current ) || ! ReferenceEquals( current, editor ) )
                return;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            var offset = editor.Document.GetLineByNumber( line ).Offset;
            editor.Select( offset, 0 );
            editor.CaretOffset = offset;
            editor.TextArea.Focus( );
            RevealCodeCaret( buffer.Side, editor );
            GlobalStatus.Text = $"{buffer.Side} · {buffer.Path} · source line {line} · overview navigation";
        } );
        RegisterViewCleanup( overview.Dispose );
        return new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children =
            {
                editor,
                AtOverview( overview )
            }
        };
        static Control AtOverview( Control control )
        {
            Grid.SetColumn( control, 1 );
            return control;
        }
    }

    private bool _settingSourceDiagnostics;
    internal Task DiagnosticNavigationTask
    {
        get; private set;
    } = Task.CompletedTask;
    private Control BuildSourceDiagnostics( )
    {
        var list = Named( "StudioSourceDiagnostics",
new ListBox
{
    MaxHeight = 150,
    MinHeight = 48,
    ItemTemplate = new FuncDataTemplate<SourceDiagnosticRow>( ( row, _ )=>
            {
                if ( row == null )
                    return new TextBlock( );
                var text = new TextBlock
                {
                    Text = row.ToString( ),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness( 6, 3 )
                };
                AutomationProperties.SetName( text, row.ToString( ) );
                ToolTip.SetTip( text, row.ToString( ) );
                return text;
            } )
} );
        AutomationProperties.SetName( list, "Source syntax diagnostics" );
        list.SelectionChanged += ( _, _ )=>
        {
            if ( ! _settingSourceDiagnostics && list.SelectedItem is SourceDiagnosticRow row )
            {
                DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( row );
            }
        };
        return Named( "StudioSourceDiagnosticsPanel", new StackPanel
        {
            IsVisible = false,
            Children =
            {
                new TextBlock
                {
                    Text = "Source syntax errors · select to open the exact range. Draft/committed labels identify the checked text; profile checks remain separate.",
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness( 8, 0 )
                },
                list
            }
        } );
    }
    private void UpdateSourceDiagnostics( )
    {
        var list = this.FindControl<ListBox>( "StudioSourceDiagnostics" ) !;
        var old = list.SelectedItem as SourceDiagnosticRow;
        var rows = Session.Buffers.Where( b=>b.Diagnostic != null ).OrderBy( b=>b.Path, StringComparer.Ordinal ).Select( b=>new SourceDiagnosticRow( b, b.Draft, b.Diagnostic !, b.Modified ) ).ToArray( );
        _settingSourceDiagnostics = true;
        try
        {
            list.ItemsSource = rows;
            list.SelectedItem = rows.FirstOrDefault( r=>r == old );
        }
        finally
        {
            _settingSourceDiagnostics = false;
        }
        this.FindControl<StackPanel>( "StudioSourceDiagnosticsPanel" ) !.IsVisible = rows.Length > 0;
    }
    internal async Task NavigateSourceDiagnosticAsync( SourceDiagnosticRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        var session = Session;
        try
        {
            var buffer = Session.Buffers.FirstOrDefault( b=>b.Side == row.Side && b.Path == row.Path );
            if ( buffer == null || ! ReferenceEquals( buffer, row.Buffer ) || buffer.Draft != row.Source || buffer.Diagnostic != row.Diagnostic )
            {
                GlobalStatus.Text = "Source diagnostic is stale; select the current error.";
                return;
            }
            State.ViewFor( row.Side, row.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( row.Side, row.Path )
            {
                SourceOffset = row.Diagnostic.Offset
            } );
            if ( ! ReferenceEquals( session, Session ) || buffer.Draft != row.Source || ! CodeEditors.TryGetValue( row.Side + ":" + row.Path, out var editor ) )
                return;
            editor.Select( row.Diagnostic.Offset, row.Diagnostic.Length );
            editor.CaretOffset = row.Diagnostic.Offset + row.Diagnostic.Length;
            editor.TextArea.Focus( );
            RevealCodeCaret( row.Side, editor );
            GlobalStatus.Text = $"{row.Side} · {row.Path} · source error {row.Diagnostic.Line}:{row.Diagnostic.Column}";
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = "Could not open source diagnostic: " + ex.Message;
        }
    }

    private void ApplySourceTheme( TextEditor editor, string? language )
    {
        var bindings = new[ ]
        {
            editor.Bind( TextEditor.BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.Bind( TextEditor.ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.Bind( TextEditor.LineNumbersForegroundProperty, this.GetResourceObservable( "Studio.Muted" ) ),
            editor.Bind( TextEditor.SearchResultsBrushProperty, this.GetResourceObservable( "Studio.Editor.Search" ) ),
            editor.TextArea.TextView.Bind( TextView.LinkTextForegroundBrushProperty, this.GetResourceObservable( "Studio.Syntax.Keyword" ) ),
            editor.TextArea.Bind( TextArea.BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.TextArea.Bind( TextArea.ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.TextArea.Bind( TextArea.CaretBrushProperty, this.GetResourceObservable( "Studio.Editor.Caret" ) ),
            editor.TextArea.Bind( TextArea.SelectionBrushProperty, this.GetResourceObservable( "Studio.Editor.Selection" ) ),
            editor.TextArea.Bind( TextArea.SelectionForegroundProperty, this.GetResourceObservable( "Studio.Editor.SelectionInk" ) ),
            editor.TextArea.Bind( TextArea.SelectionBorderProperty, this.GetResourceObservable( "Studio.Editor.SelectionBorder" ) )
        };
        void UpdateSyntax( )
        {
            if ( language == null )
            {
                editor.SyntaxHighlighting = null;
                return;
            }
            var palette = SourceSyntax.Roles.ToDictionary( role=>role, role=>
                this.FindResource( ActualThemeVariant, "Studio.Syntax." + role ) is ISolidColorBrush brush ? brush.Color:throw new InvalidDataException( "Missing source syntax color: " + role ) );
            editor.SyntaxHighlighting = SourceSyntax.Get( language, palette );
        }
        void ThemeChanged( object? sender, EventArgs args )=>UpdateSyntax( );
        UpdateSyntax( );
        ActualThemeVariantChanged += ThemeChanged;
        RegisterViewCleanup( ( )=>
        {
            ActualThemeVariantChanged -= ThemeChanged;
            foreach ( var binding in bindings )
            {
                binding.Dispose( );
            }
        } );
    }
}
