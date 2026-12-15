using Avalonia.Layout;

namespace Vipl.BookProof.Formatting;

public sealed record StyleOptimizationSettings( StyleOptimizationScope Scope, StyleOptimizationMode Mode );

public sealed record StyleOptimizationChoice( string? SuggestionId = null, string? Name = null );

public sealed class StyleOptimizationOptionsDialog : DialogView
{
    public StyleOptimizationOptionsDialog( bool currentAvailable, bool selectionAvailable )
    {
        Title = FormattingText.OptimizeStyles;
        Classes.Add( StudioClasses.StyleOptimizationOptions );
        DialogOption<StyleOptimizationScope>[] scopes =
        [
            .. selectionAvailable ? new[]
            {
                new DialogOption<StyleOptimizationScope>( StyleOptimizationScope.Selection, FormattingText.OptimizationSelection )
            } : [],
            .. currentAvailable ? new[]
            {
                new DialogOption<StyleOptimizationScope>( StyleOptimizationScope.CurrentHtml, FormattingText.OptimizationCurrentHtml )
            } : [],
            new( StyleOptimizationScope.EntireEpub, FormattingText.OptimizationEntireEpub )
        ];
        var scope = Forms.ChoiceField( "OptimizationScope", scopes, scopes[ 0 ].Value, FormattingText.OptimizationScope );
        var mode = Forms.ChoiceField( "OptimizationMode",
            [
                new( StyleOptimizationMode.Conservative, FormattingText.OptimizationConservative ),
                new( StyleOptimizationMode.Consolidate, FormattingText.OptimizationConsolidate ),
                new( StyleOptimizationMode.RefactorSuggestions, FormattingText.OptimizationRefactor )
        ],
            StyleOptimizationMode.Conservative,
            FormattingText.OptimizationMode );
        var preview = Forms.PrimaryButton( ControlsText.Preview, () => new StyleOptimizationSettings(
            ( ( DialogOption<StyleOptimizationScope> ) scope.SelectedItem! ).Value,
            ( ( DialogOption<StyleOptimizationMode> ) mode.SelectedItem! ).Value ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( FormattingText.OptimizationExplanation ) ],
            preview,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( FormattingText.OptimizationScope ), scope, Text( FormattingText.OptimizationMode ), mode
                }
            } );
    }
}

public sealed class StyleOptimizationPreviewDialog : DialogView
{
    private readonly StyleOptimizationPreview _preview;
    private readonly ComboBox _suggestions;
    private readonly ComboBox _files;
    private readonly TextBox _name;
    private readonly TextBox _before;
    private readonly TextBox _after;
    private readonly TextBox _css;
    private readonly Button _apply;

    public StyleOptimizationPreviewDialog( StyleOptimizationPreview preview )
    {
        _preview = preview;
        Title = FormattingText.OptimizeStyles;
        Classes.Add( StudioClasses.StyleOptimizationPreview );
        var refactor = preview.Request.Mode == StyleOptimizationMode.RefactorSuggestions;
        _suggestions = Forms.Register( "OptimizationSuggestions", new ComboBox
        {
            ItemsSource = preview.Suggestions,
            SelectedItem = preview.Suggestions.FirstOrDefault(),
            IsVisible = refactor,
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, FormattingText.OptimizationRefactor );
        _name = Forms.TextField( "OptimizationName", preview.Suggestions.FirstOrDefault()?.Style.Name ?? "", FormattingText.OptimizationStyleName );
        _name.MaxLength = BookStyles.MaximumNameLength;
        _name.IsVisible = refactor;
        _css = SourceField( "OptimizationCss", FormattingText.Stylesheet );
        _css.IsVisible = refactor;
        _files = Forms.Register( "OptimizationFiles", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, FormattingText.OptimizationAffectedFiles );
        _before = SourceField( "OptimizationBefore", FormattingText.OptimizationBefore );
        _after = SourceField( "OptimizationAfter", FormattingText.OptimizationAfter );
        _apply = Forms.Register( "OptimizationApply",
            Forms.PrimaryButton( FormattingText.ApplyOptimization,
                () => refactor ? new StyleOptimizationChoice( ( _suggestions.SelectedItem as StyleRefactorSuggestion )?.Style.Id, _name.Text?.Trim() ) : new() ),
            FormattingText.ApplyOptimization );
        var summary = preview.Summary;
        var counts = FormattingText.Format( FormattingText.OptimizationSummary, summary.Properties, summary.RemovedSpans, summary.MergedSpans,
            summary.Rules, summary.Consolidated, summary.Skipped );
        var notices = string.Join( "\n", preview.Notices.Select( notice => notice.Path.Length == 0 ? notice.Message : notice.Path + ": " + notice.Message ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( counts ),
            WrappedText( refactor ? FormattingText.OptimizationRefactorApproval : FormattingText.OptimizationPreviewExplanation ) ],
            _apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    _suggestions,
                    _name,
                    _css,
                    Text( FormattingText.OptimizationAffectedFiles ),
                    _files,
                    Text( FormattingText.OptimizationBefore ),
                    _before,
                    Text( FormattingText.OptimizationAfter ),
                    _after,
                    WrappedText( notices )
                }
            } );
        _suggestions.SelectionChanged += ( _, _ ) => RefreshFiles();
        _files.SelectionChanged += ( _, _ ) => RefreshSource();
        _name.WhenTextChanges( RefreshSource );
        RefreshFiles();
    }

    private TextBox SourceField( string name, string label ) => Forms.Register( name, new TextBox
    {
        IsReadOnly = true,
        AcceptsReturn = true,
        Classes = { StudioClasses.OptimizationSource }
    }, label );

    private void RefreshFiles()
    {
        var suggestion = _suggestions.SelectedItem as StyleRefactorSuggestion;
        var files = suggestion?.Files ?? _preview.Files;
        _files.ItemsSource = files;
        _files.SelectedItem = files.FirstOrDefault();
        _css.Text = suggestion?.Style.Css ?? "";
        RefreshSource();
    }

    private void RefreshSource()
    {
        var file = _files.SelectedItem as SourceFileTransformation;
        _before.Text = file?.Before ?? "";
        _after.Text = file?.After ?? "";
        _apply.IsEnabled = _preview.Request.Mode == StyleOptimizationMode.RefactorSuggestions
            ? _suggestions.SelectedItem is StyleRefactorSuggestion && !string.IsNullOrWhiteSpace( _name.Text )
            : !_preview.Files.IsEmpty;
    }
}
