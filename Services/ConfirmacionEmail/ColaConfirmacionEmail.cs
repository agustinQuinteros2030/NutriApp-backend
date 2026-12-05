using System.Threading.Channels;

namespace NutriApi.Services.ConfirmacionEmail;

public sealed class ColaConfirmacionEmail
{
    private readonly ILogger<ColaConfirmacionEmail> _logger;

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

        if (!_cola.Writer.TryWrite(usuarioId))
        {
            _logger.LogWarning(
                "La cola de confirmación de correo está llena."
            );
        }
    }

    public IAsyncEnumerable<int> LeerAsync(
        CancellationToken cancellationToken
    )
    {
        return _cola.Reader.ReadAllAsync(
            cancellationToken
        );
    }
}