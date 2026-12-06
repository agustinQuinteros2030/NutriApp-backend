using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace NutriApi.Services.ConfirmacionEmail;

public sealed class ColaConfirmacionEmail
{
    private readonly ILogger<ColaConfirmacionEmail> _logger;

    private readonly object _bloqueo = new();

    private readonly HashSet<int> _pendientes = new();

    private readonly Channel<int> _cola =
        Channel.CreateBounded<int>(
            new BoundedChannelOptions(32)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            }
        );

    public ColaConfirmacionEmail(
        ILogger<ColaConfirmacionEmail> logger
    )
    {
        _logger = logger;
    }

    public void Encolar(int usuarioId)
    {
        if (usuarioId <= 0)
        {
            return;
        }

        lock (_bloqueo)
        {
            if (_pendientes.Contains(usuarioId))
            {
                return;
            }

            if (_cola.Writer.TryWrite(usuarioId))
            {
                _pendientes.Add(usuarioId);

                return;
            }
        }

        _logger.LogWarning(
            "La cola de confirmación de correo está llena."
        );
    }

    public async IAsyncEnumerable<int> LeerAsync(
        [EnumeratorCancellation]
        CancellationToken cancellationToken
    )
    {
        await foreach (
            var usuarioId in
                _cola.Reader.ReadAllAsync(cancellationToken)
        )
        {
            lock (_bloqueo)
            {
                _pendientes.Remove(usuarioId);
            }

            yield return usuarioId;
        }
    }
}