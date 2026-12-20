namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ChangeTypeAnalysis? _changeTypes;

    private Task ShowChangeTypesAsync()
    {
        _changeTypes ??= new( () => Session, () => LiveComparison, () => _closed,
            report => Dialogs.ComparisonDetailsAsync( this, report ), OpenAnalyzedSourceAsync );
        return _changeTypes.ShowAsync( GlobalStatus );
    }
}
