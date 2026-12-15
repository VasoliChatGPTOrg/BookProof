using Avalonia.Layout;
using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs;

internal sealed record StyleOptimizationSettings( StyleOptimizationScope Scope, StyleOptimizationMode Mode );

internal sealed record StyleOptimizationChoice( string? SuggestionId = null, string? Name = null );

internal sealed class StyleOptimizationOptionsDialog : StudioDialog
{
    internal StyleOptimizationOptionsDialog( bool currentAvailable, bool selectionAvailable )
    {
        Title = FormattingText.OptimizeStyles;
        Classes.Add( StudioClasses.StyleOptimizationOptions );
        DialogOption<StyleOptimizationScope>[] scopes =
        [
            .. selectionAvailable ? new[]
            {
                new DialogOption<StyleOptimizationScope>( StyleOptimizationScope.Selection, UiText.OptimizationSelection )
            } : [],
            .. currentAvailable ? new[]
            {
                new DialogOption<StyleOptimizationScope>( StyleOptimizationScope.CurrentHtml, UiText.OptimizationCurrentHtml )
            } : [],
            new( StyleOptimizationScope.EntireEpub, UiText.OptimizationEntireEpub )
        ];
        var scope = ChoiceField( "OptimizationScope", scopes, scopes[ 0 ].Value, UiText.OptimizationScope );
        var mode = ChoiceField( "OptimizationMode",
            [
                new( StyleOptimizationMode.Conservative, UiText.OptimizationConservative ),
                new( StyleOptimizationMode.Consolidate, UiText.OptimizationConsolidate ),
                new( StyleOptimizationMode.RefactorSuggestions, UiText.OptimizationRefactor )
        ],
            StyleOptimizationMode.Conservative,
            UiText.OptimizationMode );
        var preview = PrimaryButton( UiText.Preview, () => new StyleOptimizationSettings(
            ( ( DialogOption<StyleOptimizationScope> ) scope.SelectedItem! ).Value,
            ( ( DialogOption<StyleOptimizationMode> ) mode.SelectedItem! ).Value ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( UiText.OptimizationExplanation ) ],
            preview,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    Text( UiText.OptimizationScope ), scope, Text( UiText.OptimizationMode ), mode
                }
            } );
    }
}

internal sealed class StyleOptimizationPreviewDialog : StudioDialog
{
    private readonly StyleOptimizationPreview _preview;
    private readonly ComboBox _suggestions;
    private readonly ComboBox _files;
    private readonly TextBox _name;
    private readonly TextBox _before;
    private readonly TextBox _after;
    private readonly TextBox _css;
    private readonly Button _apply;

    internal StyleOptimizationPreviewDialog( StyleOptimizationPreview preview )
    {
        _preview = preview;
        Title = FormattingText.OptimizeStyles;
        Classes.Add( StudioClasses.StyleOptimizationPreview );
        var refactor = preview.Request.Mode == StyleOptimizationMode.RefactorSuggestions;
        _suggestions = Register( "OptimizationSuggestions", new ComboBox
        {
            ItemsSource = preview.Suggestions,
            SelectedItem = preview.Suggestions.FirstOrDefault(),
            IsVisible = refactor,
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, UiText.OptimizationRefactor );
        _name = TextField( "OptimizationName", preview.Suggestions.FirstOrDefault()?.Style.Name ?? "", UiText.OptimizationStyleName );
        _name.MaxLength = BookStyles.MaximumNameLength;
        _name.IsVisible = refactor;
        _css = SourceField( "OptimizationCss", UiText.Stylesheet );
        _css.IsVisible = refactor;
        _files = Register( "OptimizationFiles", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        }, UiText.OptimizationAffectedFiles );
        _before = SourceField( "OptimizationBefore", UiText.OptimizationBefore );
        _after = SourceField( "OptimizationAfter", UiText.OptimizationAfter );
        _apply = Register( "OptimizationApply",
            PrimaryButton( UiText.ApplyOptimization,
                () => refactor ? new StyleOptimizationChoice( ( _suggestions.SelectedItem as StyleRefactorSuggestion )?.Style.Id, _name.Text?.Trim() ) : new() ),
            UiText.ApplyOptimization );
        var summary = preview.Summary;
        var counts = UiText.Format( UiText.OptimizationSummary, summary.Properties, summary.RemovedSpans, summary.MergedSpans,
            summary.Rules, summary.Consolidated, summary.Skipped );
        var notices = string.Join( "\n", preview.Notices.Select( notice => notice.Path.Length == 0 ? notice.Message : notice.Path + ": " + notice.Message ) );
        Content = ScrollingForm( [ DialogTitle( Title ), WrappedText( counts ),
            WrappedText( refactor ? UiText.OptimizationRefactorApproval : UiText.OptimizationPreviewExplanation ) ],
            _apply,
            new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children =
                {
                    _suggestions,
                    _name,
                    _css,
                    Text( UiText.OptimizationAffectedFiles ),
                    _files,
                    Text( UiText.OptimizationBefore ),
                    _before,
                    Text( UiText.OptimizationAfter ),
                    _after,
                    WrappedText( notices )
                }
            } );
        _suggestions.SelectionChanged += ( _, _ ) => RefreshFiles();
        _files.SelectionChanged += ( _, _ ) => RefreshSource();
        _name.WhenTextChanges( RefreshSource );
        RefreshFiles();
    }

    private TextBox SourceField( string name, string label ) => Register( name, new TextBox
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
