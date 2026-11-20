using Avalonia.Automation;
using Avalonia.Controls.Templates;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using TextEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

internal sealed record SourceDiagnosticRow( SourceBuffer Buffer, string Source, SourceDiagnostic Diagnostic, bool IsDraft )
{
    public BookSide Side => Buffer.Side;

    public string Path => Buffer.Path;

    public override string ToString() => UiText.Format( UiText.SourceDiagnosticIdentity, IsDraft ? UiText.Draft : UiText.CommittedSource, SideCaption( Side ), Path, Diagnostic.Line, Diagnostic.Column, Diagnostic.Rule, Diagnostic.Message );
}

public sealed partial class StudioWindow
{
    private ListBox _sourceDiagnosticsControl = null!;
    private StackPanel _sourceDiagnosticsPanelControl = null!;

    internal readonly Dictionary<TextEditor, SourceEditorFeatures> SourceFeatures = [];

    private void AttachSourceFeatures( TextEditor editor, SourceBuffer buffer, SourceGrammar syntax )
    {
        var feature = new SourceEditorFeatures( this,
            editor,
            State.ViewFor( buffer.Side, buffer.Path ),
            syntax,
            () => !_closed && Session.Buffers.Contains( buffer ) && Views.IsCurrent( buffer, editor ),
            () => UpdateSourceFeatureContext( editor ),
            Options.Timing );
        SourceFeatures.Add( editor, feature );
        Views.Register( () =>
        {
            SourceFeatures.Remove( editor );
            feature.Dispose();
        } );
    }

    internal void UpdateSourceFeatureContext( TextEditor editor )
    {
        if ( !_closed && !_rendering && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var active ) && ReferenceEquals( active, editor ) )
        {
            UpdateDocumentStatus();
        }
    }

    private string? SourceFoldingUnavailable()
    {
        if ( SourceNavigationUnavailable( "source-go-line" ) is { } reason )
            return reason;
        var editor = Views[ State.ActiveSide ].Editors[ State.ActivePath! ];
        var feature = SourceFeatures.GetValueOrDefault( editor );
        if ( feature?.Manager is null )
            return UiText.EnableFoldingInCodeAndSplitPreferencesForThis;
        if ( feature.AnalysisError is not null )
            return feature.AnalysisError;
        return !feature.HasCurrentAnalysis ? UiText.SourceFoldingIsRefreshingRetryShortly : !feature.Manager.AllFoldings.Any() ? UiText.ThisSourceHasNoCompleteMultilineFoldableRegions : null;
    }

    private void ChangeSourceFolding( string command )
    {
        if ( Refused( SourceFoldingUnavailable() ) )
            return;
        var feature = SourceFeatures[ Views[ State.ActiveSide ].Editors[ State.ActivePath! ] ];
        feature.Fold( command );
        GlobalStatus.Text = UiText.Format( UiText.SourceFoldingUpdatedBookTextAndDraftHistoryUnchanged, feature.Truncated ? UiText.Format( UiText.SourceFoldingLimitSuffix, SourceLayout.MaximumRegions ) : "" );
    }

    private Control LiveCodeSurface( SourceBuffer buffer )
    {
        var editor = LiveCode( buffer );
        if ( !State.ViewFor( buffer.Side, buffer.Path ).ShowSourceOverview )
            return editor;
        var overview = new SourceOverview( editor,
            buffer,
            line =>
        {
            if ( _closed || _rendering || FileWriteInProgress || !Session.Buffers.Contains( buffer ) || !Views.IsCurrent( buffer, editor ) )
                return;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            var offset = editor.Document.GetLineByNumber( line ).Offset;
            editor.Select( offset, 0 );
            editor.CaretOffset = offset;
            editor.TextArea.Focus();
            RevealCodeCaret( buffer.Side, editor );
            GlobalStatus.Text = UiText.Format( UiText.SourceLineOverviewNavigation, buffer.Side, buffer.Path, line );
        } );
        Views.Register( overview.Dispose );
        return new Grid
        {
            ColumnDefinitions = new( "*,Auto" ),
            Children = { editor, AtOverview( overview ) }
        };
        static Control AtOverview( Control control )
        {
            Grid.SetColumn( control, 1 );
            return control;
        }
    }

    private bool _settingSourceDiagnostics;

    internal Task DiagnosticNavigationTask { get; private set; } = Task.CompletedTask;

    private Control BuildSourceDiagnostics()
    {
        var list = _sourceDiagnosticsControl = Named( "StudioSourceDiagnostics",
            new ListBox
            {
                Classes = { "studio-source-diagnostics" },
                ItemTemplate = new FuncDataTemplate<SourceDiagnosticRow>( ( row, _ ) =>
                        {
                            if ( row is null )
                                return new TextBlock();
                            var text = new TextBlock
                            {
                                Text = row.ToString(),
                                TextWrapping = TextWrapping.Wrap,
                                Classes = { "studio-source-diagnostic" }
                            };
                            AutomationProperties.SetName( text, row.ToString() );
                            ToolTip.SetTip( text, row.ToString() );
                            return text;
                        } )
            } );
        AutomationProperties.SetName( list, UiText.SourceSyntaxDiagnostics );
        list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_settingSourceDiagnostics && list.SelectedItem is SourceDiagnosticRow row )
            {
                DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( row );
            }
        };
        return _sourceDiagnosticsPanelControl = Named( "StudioSourceDiagnosticsPanel",
            new StackPanel
            {
                IsVisible = false,
                Children =
                {
                    new TextBlock
                {
                    Text = UiText.SourceSyntaxErrorsSelectToOpenTheExactRange,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-source-diagnostics-heading" }
                },
                    list
                }
            } );
    }

    private void UpdateSourceDiagnostics()
    {
        var list = _sourceDiagnosticsControl;
        var old = list.SelectedItem as SourceDiagnosticRow;
        var rows = Session.Buffers
            .Where( b => b.Diagnostic is not null )
            .OrderBy( b => b.Path, StringComparer.Ordinal )
            .Select( b => new SourceDiagnosticRow( b, b.Draft, b.Diagnostic!, b.Modified ) )
            .ToArray();
        _settingSourceDiagnostics = true;
        try
        {
            list.ItemsSource = rows;
            list.SelectedItem = rows.FirstOrDefault( r => r == old );
        }
        finally
        {
            _settingSourceDiagnostics = false;
        }
        _sourceDiagnosticsPanelControl.IsVisible = rows.Length > 0;
    }

    internal async Task NavigateSourceDiagnosticAsync( SourceDiagnosticRow row )
    {
        if ( FileWriteInProgress || _closed )
            return;
        var session = Session;
        try
        {
            var buffer = Session.FindBuffer( row.Side, row.Path );
            if ( buffer is null || !ReferenceEquals( buffer, row.Buffer ) || buffer.Draft != row.Source || buffer.Diagnostic != row.Diagnostic )
            {
                GlobalStatus.Text = UiText.SourceDiagnosticIsStaleSelectTheCurrentError;
                return;
            }
            State.ViewFor( row.Side, row.Path ).Editor = EditorView.Code;
            await OpenExplorerLocationAsync( new DocumentLocation( row.Side, row.Path )
            {
                SourceOffset = row.Diagnostic.Offset
            } );
            if ( !ReferenceEquals( session, Session ) || buffer.Draft != row.Source || !Views[ row.Side ].Editors.TryGetValue( row.Path, out var editor ) )
                return;
            editor.Select( row.Diagnostic.Offset, row.Diagnostic.Length );
            editor.CaretOffset = row.Diagnostic.Offset + row.Diagnostic.Length;
            editor.TextArea.Focus();
            RevealCodeCaret( row.Side, editor );
            GlobalStatus.Text = UiText.Format( UiText.SourceError, row.Side, row.Path, row.Diagnostic.Line, row.Diagnostic.Column );
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = UiText.Format( UiText.CouldNotOpenSourceDiagnosticMessage, ex.Message );
        }
    }

    private void ApplySourceTheme( TextEditor editor, SourceGrammar language )
    {
        var bindings = new[]
        {
            editor.Bind( TextEditor.BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.Bind( TextEditor.ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.Bind( TextEditor.LineNumbersForegroundProperty, this.GetResourceObservable( "Studio.Muted" ) ),
            editor.Bind( TextEditor.SearchResultsBrushProperty, this.GetResourceObservable( "Studio.Editor.Search" ) ),
            editor.TextArea.TextView.Bind( TextView.LinkTextForegroundBrushProperty, this.GetResourceObservable( "Studio.Syntax.Keyword" ) ),
            editor.TextArea.TextView.Bind( TextView.NonPrintableCharacterBrushProperty, this.GetResourceObservable( "Studio.Muted" ) ),
            editor.TextArea.Bind( TextArea.BackgroundProperty, this.GetResourceObservable( "Studio.Editor.Background" ) ),
            editor.TextArea.Bind( TextArea.ForegroundProperty, this.GetResourceObservable( "Studio.Editor.Foreground" ) ),
            editor.TextArea.Bind( TextArea.CaretBrushProperty, this.GetResourceObservable( "Studio.Editor.Caret" ) ),
            editor.TextArea.Bind( TextArea.SelectionBrushProperty, this.GetResourceObservable( "Studio.Editor.Selection" ) ),
            editor.TextArea.Bind( TextArea.SelectionForegroundProperty, this.GetResourceObservable( "Studio.Editor.SelectionInk" ) ),
            editor.TextArea.Bind( TextArea.SelectionBorderProperty, this.GetResourceObservable( "Studio.Editor.SelectionBorder" ) )
        };
        void UpdateSyntax()
        {
            if ( language == SourceGrammar.PlainText )
            {
                editor.SyntaxHighlighting = null;
                return;
            }
            var palette = SourceSyntax.Roles.ToDictionary( role => role, role =>
                this.FindResource( ActualThemeVariant, "Studio.Syntax." + role ) is ISolidColorBrush brush ? brush.Color : throw new InvalidDataException( UiText.Format( UiText.MissingSourceSyntaxColor, role ) ) );
            editor.SyntaxHighlighting = SourceSyntax.Get( language, palette );
        }
        void ThemeChanged( object? sender, EventArgs args ) => UpdateSyntax();
        UpdateSyntax();
        ActualThemeVariantChanged += ThemeChanged;
        Views.Register( () =>
        {
            ActualThemeVariantChanged -= ThemeChanged;
            foreach ( var binding in bindings )
            {
                binding.Dispose();
            }
        } );
    }
}
