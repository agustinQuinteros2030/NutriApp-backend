namespace NutriApi.Services.ConfirmacionEmail;

public sealed class LimitadorConfirmacionEmail
{
    private readonly object _bloqueo = new();

    private readonly Dictionary<int, DateTimeOffset>
        _solicitudes = new();

    private DateOnly _diaActual =
        DateOnly.FromDateTime(DateTime.UtcNow);

    private int _intentosDiarios;

    public bool IntentarReservar(int usuarioId)
    {
        lock (_bloqueo)
        {
            var ahora = DateTimeOffset.UtcNow;

            var hoy = DateOnly.FromDateTime(
                ahora.UtcDateTime
            );

            if (_diaActual != hoy)
            {
                _diaActual = hoy;

                _intentosDiarios = 0;
            }

            var expirados = _solicitudes
                .Where(x => x.Value <= ahora)
                .Select(x => x.Key)
                .ToArray();

            foreach (var id in expirados)
            {
                _solicitudes.Remove(id);
            }

            if (
                _solicitudes.ContainsKey(usuarioId)
                || _solicitudes.Count >= 30
                || _intentosDiarios >= 40
            )
            {
                return false;
            }

            _solicitudes[usuarioId] =
                ahora.AddMinutes(5);

            _intentosDiarios++;

            return true;
        }
    }
}