namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ChangeTypeAnalysis ChangeTypes => field ??= _owned.Add( new ChangeTypeAnalysis( () => Session, () => LiveComparison, () => _closed,
        report => Dialogs.ComparisonDetailsAsync( this, report ), OpenAnalyzedSourceAsync ) );

    private Task ShowChangeTypesAsync() => ChangeTypes.ShowAsync( GlobalStatus );
}
