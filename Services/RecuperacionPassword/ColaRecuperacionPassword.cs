using System.Threading.Channels;

namespace NutriApi.Services.RecuperacionPassword;

public sealed class ColaRecuperacionPassword
{
    private readonly Channel<string> _canal =
        Channel.CreateBounded<string>(
            new BoundedChannelOptions(32)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            }
        );

    private readonly object _bloqueo = new();

    private readonly Dictionary<string, DateTimeOffset> _solicitudes =
        new(StringComparer.OrdinalIgnoreCase);

    private DateOnly _diaEnvios =
        DateOnly.FromDateTime(DateTime.UtcNow);

    private int _cantidadEnvios;

    public bool IntentarEncolar(string email)
    {
        lock (_bloqueo)
        {
            var ahora = DateTimeOffset.UtcNow;

            foreach (var clave in _solicitudes
                .Where(x => x.Value <= ahora)
                .Select(x => x.Key)
                .ToArray())
            {
                _solicitudes.Remove(clave);
            }

            if (
                _solicitudes.ContainsKey(email)
                || _solicitudes.Count >= 30
                || !_canal.Writer.TryWrite(email)
            )
            {
                return false;
            }

            _solicitudes[email] = ahora.AddMinutes(5);

            return true;
        }
    }

    public bool IntentarReservarEnvio()
    {
        lock (_bloqueo)
        {
            var hoy =
                DateOnly.FromDateTime(DateTime.UtcNow);

            if (_diaEnvios != hoy)
            {
                _diaEnvios = hoy;

                _cantidadEnvios = 0;
            }

            if (_cantidadEnvios >= 60)
            {
                return false;
            }

            _cantidadEnvios++;

            return true;
        }
    }

    public IAsyncEnumerable<string> LeerAsync(
        CancellationToken cancellationToken
    )
    {
        return _canal.Reader.ReadAllAsync(
            cancellationToken
        );
    }
}