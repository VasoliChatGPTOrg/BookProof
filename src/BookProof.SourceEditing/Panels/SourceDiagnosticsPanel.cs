using Avalonia.Automation;
using Avalonia.Controls.Templates;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

public sealed record SourceDiagnosticRow( SourceBuffer Buffer, string Source, SourceDiagnostic Diagnostic, bool IsDraft )
{
    public BookSide Side => Buffer.Side;

    public string Path => Buffer.Path;

    public bool IsCurrent( EditingSession session, Func<SourceBuffer, ImmutableArray<SourceDiagnostic>> findings ) =>
        MatchesBuffer( session ) && findings( Buffer ).Contains( Diagnostic );

    /// <summary>Opening a document can yield to a draft change or a replacement at the same path.</summary>
    public bool TrySelect( EditingSession session, TextEditor editor )
    {
        if ( !MatchesBuffer( session ) || editor.Text != Source )
            return false;
        editor.Select( Diagnostic.Offset, Diagnostic.Length );
        editor.CaretOffset = Diagnostic.Offset + Diagnostic.Length;
        editor.TextArea.Focus();
        return true;
    }

    private bool MatchesBuffer( EditingSession session ) =>
        ReferenceEquals( session.FindBuffer( Side, Path ), Buffer ) && Buffer.Draft == Source;

    public override string ToString() => ControlsText.Format( SourceEditingText.SourceFindingIdentity,
        Diagnostic.Severity == SourceDiagnosticSeverity.Error ? ControlsText.AccessibilityError : ControlsText.AccessibilityWarning,
        ControlsText.Format( SourceEditingText.SourceDiagnosticIdentity,
            IsDraft ? ControlsText.Draft : SourceEditingText.CommittedSource,
            Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision,
            Path,
            Diagnostic.Line,
            Diagnostic.Column,
            Diagnostic.Rule,
            Diagnostic.Message ) );
}

/// <summary>Preserves the selected diagnostic only for the same buffer, draft and range. Refresh never navigates.</summary>
public sealed class SourceDiagnosticsPanel
{
    private readonly SuppressionScope _setting = new();
    private readonly ListBox _diagnostics;

    public StackPanel Content { get; }

    public SourceDiagnosticsPanel( INameScope names, Action<SourceDiagnosticRow> navigate )
    {
        _diagnostics = RegisterControl( names, "StudioSourceDiagnostics", new ListBox
        {
            Classes = { StudioClasses.SourceDiagnostics },
            ItemTemplate = new FuncDataTemplate<SourceDiagnosticRow>( ( row, _ ) => DiagnosticText( row ) )
        } );
        AutomationProperties.SetName( _diagnostics, SourceEditingText.SourceSyntaxDiagnostics );
        Content = RegisterControl( names,
            "StudioSourceDiagnosticsPanel",
            new StackPanel
            {
                IsVisible = false,
                Children =
                {
                    new TextBlock
                    {
                        Text = SourceEditingText.SourceSyntaxErrorsSelectToOpenTheExactRange,
                        TextWrapping = TextWrapping.Wrap,
                        Classes = { StudioClasses.SourceDiagnosticsHeading }
                    },
                    _diagnostics
                }
            } );
        _diagnostics.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting.Suppressed && _diagnostics.SelectedItem is SourceDiagnosticRow row )
            {
                navigate( row );
            }
        };
    }

    public void Refresh( IEnumerable<SourceBuffer> buffers, Func<SourceBuffer, ImmutableArray<SourceDiagnostic>> findings )
    {
        var old = _diagnostics.SelectedItem as SourceDiagnosticRow;
        var rows = buffers
            .OrderBy( buffer => buffer.Path, StringComparer.Ordinal )
            .SelectMany( buffer => findings( buffer ).Select( diagnostic => new SourceDiagnosticRow( buffer, buffer.Draft, diagnostic, buffer.Modified ) ) )
            .ToArray();
        using ( _setting.Enter() )
        {
            using ListFocus keyboard = new( _diagnostics );
            _diagnostics.ItemsSource = rows;
            _diagnostics.SelectedItem = rows.FirstOrDefault( row => row == old );
        }
        Content.IsVisible = rows.Length > 0;
    }

    private static TextBlock DiagnosticText( SourceDiagnosticRow? row )
    {
        if ( row is null )
            return new TextBlock();
        var text = new TextBlock
        {
            Text = row.ToString(),
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.SourceDiagnostic }
        };
        AutomationProperties.SetName( text, row.ToString() );
        ToolTip.SetTip( text, row.ToString() );
        return text;
    }
}
