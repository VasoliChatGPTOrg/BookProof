using Avalonia.Controls;

namespace BookProof.App;

internal sealed class InputGate
{
    private readonly Dictionary<Control, ( int Count, bool Enabled )> _held = [ ];
    internal bool IsLocked=>_held.Count > 0;
    internal event Action? Changed;
    internal IDisposable Lock( params Control[ ] controls )
    {
        foreach ( var control in controls )
        {
            var prior = _held.GetValueOrDefault( control, ( 0, control.IsEnabled ) );
            _held[ control ] = ( prior.Item1 + 1, prior.Item2 );
            control.IsEnabled = false;
        }
        Changed?.Invoke( );
        return new Lease( this, controls );
    }
    private sealed class Lease( InputGate owner, Control[ ] controls ):IDisposable
    {
        private InputGate? _owner = owner;
        public void Dispose( )
        {
            if ( Interlocked.Exchange( ref _owner, null ) is not { } gate )
                return;
            foreach ( var control in controls )
            {
                var held = gate._held[ control ];
                if ( held.Count > 1 )
                {
                    gate._held[ control ] = ( held.Count - 1, held.Enabled );
                }
                else
                {
                    gate._held.Remove( control );
                    control.IsEnabled = held.Enabled;
                }
            }
            gate.Changed?.Invoke( );
        }
    }
}
