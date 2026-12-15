using Avalonia.Automation;

namespace Vipl.BookProof.Automation;

/// <summary>Labels for the same structure options as the print profile, supplied by its host.</summary>
public sealed record StructureDetectionLabels( string ChapterXpath,
    string ChapterMark,
    string BreakXpath,
    string StartXpath,
    string RemoveFirstImage,
    IReadOnlyList<string> Levels,
    Func<ChapterMark, string> MarkCaption );

/// <summary>What the structure detection review starts from: the print profile's structure settings, and the preview.</summary>
/// <param name="Preview">Previews the settings over copies of the Revision and changes nothing; it is refused with the reason when it cannot run.</param>
public sealed record StructureDetectionRequest( StructureReviewOptions Options, Func<StructureReviewOptions, CancellationToken, Task<StructureReviewPreview>> Preview );

/// <summary>
/// The matches of one structure preview. Structure detection stores settings for the print output instead of changing the
/// book, so every match the settings select is kept and none is decided on its own.
/// </summary>
public sealed class StructureDetectionSelection( StructureReviewPreview preview ) : ITransformSelection<StructureDetectionSelection>
{
    public StructureReviewPreview Preview => preview;

    public ImmutableSortedSet<int> Accepted { get; } = [ .. preview.Entries.Select( entry => entry.Number ) ];

    public int ChangeCount => preview.Entries.Length;

    public StructureDetectionSelection Accept( int number ) => this;

    public StructureDetectionSelection Reject( int number ) => this;

    public StructureDetectionSelection WithAll( bool accepted ) => this;

    public ( int Changes, int Matches )? Found( string ruleId ) => null;
}

/// <summary>
/// Reviews the structure settings of the print output over the whole Revision (#453): the chapter expression and how the
/// output marks each chapter start, the expression of the elements a page break precedes, where reading starts, whether the
/// first image is left out, and the contents level expressions. A preview lists every match in reading order with its
/// source anchor (document, line and column, element and fragment) and shows it in its source; it changes nothing. Apply
/// returns the previewed settings, which the owner stores in the print profile; the book is never changed.
/// </summary>
public sealed class StructureDetectionDialog : TransformReviewDialog<StructureDetectionSelection>
{
    /// <summary>The characters of source shown on each side of a match's start tag.</summary>
    private const int SourceContextCharacters = 160;

    private readonly Func<StructureReviewOptions, CancellationToken, Task<StructureReviewPreview>> _preview;
    private readonly TextBox _chapterXPath, _breakXPath, _startXPath;
    private readonly ComboBox _chapterMark;
    private readonly CheckBox _removeFirstImage;
    private readonly TextBox[] _levelXPaths;
    private readonly ListBox _unreadable;

    public StructureDetectionDialog( StructureDetectionRequest request, StructureDetectionLabels labels )
    {
        _preview = request.Preview;
        var start = request.Options.Detection;
        Classes.Add( StudioClasses.TransformRulesDialog );

        // Nothing is applied to the book: the button stores the previewed settings in the print profile.
        ApplyButton.Content = AutomationText.StructureApply;
        AutomationProperties.SetName( ApplyButton, AutomationText.StructureApply );
        _chapterXPath = XPathField( "StructureChapterXpath", start.ChapterXpath, labels.ChapterXpath );
        _chapterMark = Forms.ChoiceField( "StructureChapterMark",
            [ .. Enum.GetValues<ChapterMark>().Select( mark => new DialogOption<ChapterMark>( mark, labels.MarkCaption( mark ) ) ) ],
            start.ChapterMark,
            labels.ChapterMark );
        _chapterMark.SelectionChanged += ( _, _ ) => SettingsChanged();
        _breakXPath = XPathField( "StructureBreakXpath", start.BreakXpath, labels.BreakXpath );
        _startXPath = XPathField( "StructureStartXpath", start.StartXpath, labels.StartXpath );
        _removeFirstImage = Forms.Register( "StructureRemoveFirstImage", new CheckBox
        {
            Content = labels.RemoveFirstImage,
            IsChecked = start.RemoveFirstImage
        }, labels.RemoveFirstImage );
        _removeFirstImage.IsCheckedChanged += ( _, _ ) => SettingsChanged();
        _levelXPaths = [ .. request.Options.LevelXPaths.Select( ( expression, index ) => XPathField( "StructureLevelXpath" + ( index + 1 ), expression, labels.Levels[ index ] ) ) ];
        _unreadable = Forms.WrappedList( "PreparationNotes", AutomationText.StructureUnreadable );
        ComposeOptionsReview( AutomationText.StructureReviewTitle,
            AutomationText.StructureReviewHelp,
            AutomationText.StructureUnreadable,
            _unreadable,
            [
                Labeled( labels.ChapterXpath, _chapterXPath ),
                Labeled( labels.ChapterMark, _chapterMark ),
                Labeled( labels.BreakXpath, _breakXPath ),
                Labeled( labels.StartXpath, _startXPath ),
                _removeFirstImage,
                .. _levelXPaths.Select( ( field, index ) => Labeled( labels.Levels[ index ], field ) )
            ] );
    }

    protected override bool ReviewsChanges => false;

    /// <summary>The settings as the fields state them, expressions without surrounding whitespace.</summary>
    private StructureReviewOptions Options => new( new( Expression( _chapterXPath ),
        ( _chapterMark.SelectedItem as DialogOption<ChapterMark> )?.Value ?? ChapterMark.None,
        Expression( _breakXPath ),
        Expression( _startXPath ),
        _removeFirstImage.IsChecked == true ),
        [ .. _levelXPaths.Select( Expression ) ] );

    private StructureReviewPreview Preview => Selection!.Preview;

    protected override bool PreviewCurrent => Preview.Options == Options;

    protected override string Summary => ControlsText.Format( AutomationText.StructureSummary,
        Preview.Count( StructureReviewRole.Chapter ),
        Preview.Count( StructureReviewRole.PageBreak ),
        string.Join( AutomationText.StructureLevelCountSeparator, Preview.LevelCounts ),
        Preview.Unreadable.Length );

    protected override string PreviewLabel => AutomationText.PreparationPreview;

    protected override string PreviewRequired => AutomationText.StructurePreviewRequired;

    protected override string PreviewRunning => AutomationText.PreparationPreviewRunning;

    protected override string PreviewStale => AutomationText.StructurePreviewStale;

    protected override async Task<StructureDetectionSelection> PreviewAsync( CancellationToken ct ) => new( await _preview( Options, ct ) );

    /// <summary>Lists the documents the current preview could not read, or none while it is stale.</summary>
    protected override void PreviewEnded()
    {
        _unreadable.ItemsSource = Selection is not null && PreviewCurrent
            ? Preview.Unreadable.Select( problem => ControlsText.Format( AutomationText.PreparationDocumentNoteRow, problem.Path, problem.Message ) ).ToArray()
            : [];
    }

    /// <summary>A match's number, role, document, line and column, element, fragment and text.</summary>
    protected override string ChangeCaption( int number )
    {
        var entry = Preview.Entries[ number - 1 ];
        var match = entry.Match;
        return ControlsText.Format( AutomationText.StructureMatchRow, number, RoleCaption( entry ), match.Anchor.Path, match.Line, match.Column, match.Element, match.Anchor.Fragment, match.Excerpt );
    }

    protected override TextTransformComparison Comparison( int number )
    {
        var ( text, startTag ) = Preview.SourceAround( number, SourceContextCharacters );
        return new( Preview.Entries[ number - 1 ].Match.Anchor.Path, true, text, startTag, text, startTag );
    }

    protected override string CompareNote( int number, TextTransformComparison comparison )
    {
        var entry = Preview.Entries[ number - 1 ];
        var match = entry.Match;
        return ControlsText.Format( AutomationText.StructureMatchNote, number, RoleCaption( entry ), match.Anchor.Path, match.Line, match.Column, match.Element, match.Anchor.Fragment );
    }

    protected override object Choice() => Preview.Options;

    /// <summary>Marks the kept preview stale, or current again, once a setting changed; the documents it could not read follow it.</summary>
    private void SettingsChanged()
    {
        PreviewEnded();
        ShowReview();
    }

    private TextBox XPathField( string name, string expression, string label )
    {
        var field = Forms.TextField( name, expression, label );
        field.FontFamily = Mono;
        field.TextChanged += ( _, _ ) => SettingsChanged();
        return field;
    }

    private static string Expression( TextBox field ) => field.Text?.Trim() ?? "";

    /// <summary>What a match stands for in the output: a chapter start with its mark, a page break, the reading start, the image left out or a contents level.</summary>
    private string RoleCaption( StructureReviewEntry entry ) => entry.Role switch
    {
        StructureReviewRole.Chapter => ControlsText.Format( AutomationText.StructureRoleChapter, OutputCaption( entry.Mark! ) ),
        StructureReviewRole.PageBreak => ControlsText.Format( AutomationText.StructureRolePageBreak, OutputCaption( entry.Mark! ) ),
        StructureReviewRole.Start => AutomationText.StructureRoleStart,
        StructureReviewRole.RemovedImage => ControlsText.Format( AutomationText.StructureRoleRemovedImage, Preview.Output.RemovedImage!.Source ),
        _ => ControlsText.Format( AutomationText.StructureRoleLevel, entry.Level )
    };

    /// <summary>What the output places before a marked element: a rule above it, then the page it starts, if any.</summary>
    private static string OutputCaption( OutputMark mark )
    {
        var page = mark.Break switch
        {
            OutputBreak.Page => AutomationText.StructureBreakPage,
            OutputBreak.Recto => AutomationText.StructureBreakRecto,
            OutputBreak.Verso => AutomationText.StructureBreakVerso,
            _ => AutomationText.StructureBreakNone
        };
        return mark.Rule ? ControlsText.Format( AutomationText.StructureRuleAbove, page ) : page;
    }

    /// <summary>A chapter separator as the print setting names its choice.</summary>}
