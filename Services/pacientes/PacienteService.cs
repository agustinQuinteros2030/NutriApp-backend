using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Pacientes;
using NutriApi.Services.Pacientes;
using NutriApi.Services.ConfirmacionEmail;
using NutriApp.Data;
using NutriApp.Models.Pacientes;
using NutriApp.Models.Usuarios;

namespace NutriApi.Services.MiPerfil;

public class PacienteService : IPacienteService
{
    private readonly NutriAppDbContext _context;

    private readonly UserManager<UsuarioAplicacion> _userManager;

    private readonly ColaConfirmacionEmail _colaConfirmacionEmail;

    private readonly IServiceScopeFactory _scopeFactory;

    public PacienteService(
        NutriAppDbContext context,
        UserManager<UsuarioAplicacion> userManager,
        ColaConfirmacionEmail colaConfirmacionEmail,
        IServiceScopeFactory scopeFactory
    )
    {
        _context = context;

        _userManager = userManager;

        _colaConfirmacionEmail = colaConfirmacionEmail;

        _scopeFactory = scopeFactory;
    }

    // ==========================================
    // CREAR
    // ==========================================

    public async Task<ResultadoPaciente<PacienteDetalleDto>>
     CrearAsync(
         int nutricionistaId,
         CrearPacienteDto dto
     )
    {
        var email = dto.Email.Trim().ToLowerInvariant();

        var strategy =
            _context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var context =
                scope.ServiceProvider
                    .GetRequiredService<NutriAppDbContext>();

            var userManager =
                scope.ServiceProvider
                    .GetRequiredService<
                        UserManager<UsuarioAplicacion>>();

            // ==========================================
            // VALIDAR EMAIL
            // ==========================================

            var usuarioExistente =
                await userManager.FindByEmailAsync(email);

            if (usuarioExistente is not null)
            {
                return new ResultadoPaciente<PacienteDetalleDto>
                {
                    Exitoso = false,

                    Error = "Ya existe un usuario con ese email.",

                    TipoError = TipoErrorPaciente.Validacion,
                };
            }

            // ==========================================
            // CREAR PACIENTE
            // ==========================================

            var paciente = new Paciente
            {
                Nombre = dto.Nombre.Trim(),

                Apellido = dto.Apellido.Trim(),

                Email = email,

                UserName = email,

                PhoneNumber = dto.Telefono?.Trim(),

                FechaNacimiento = dto.FechaNacimiento,

                NutricionistaId = nutricionistaId,

                Activo = true,

                EmailConfirmed = false,

                FechaCreacion = DateTime.UtcNow,
            };

            await using var transaction =
                await context.Database.BeginTransactionAsync();

            var resultadoCreacion =
                await userManager.CreateAsync(paciente);

            if (!resultadoCreacion.Succeeded)
            {
                return new ResultadoPaciente<PacienteDetalleDto>
                {
                    Exitoso = false,

                    Error = string.Join(
                        " | ",
                        resultadoCreacion.Errors.Select(
                            e => e.Description
                        )
                    ),

                    TipoError = TipoErrorPaciente.Validacion,
                };
            }

            // ==========================================
            // ASIGNAR ROL
            // ==========================================

            var resultadoRol =
                await userManager.AddToRoleAsync(
                    paciente,
                    Roles.Paciente
                );

            if (!resultadoRol.Succeeded)
            {
                return new ResultadoPaciente<PacienteDetalleDto>
                {
                    Exitoso = false,

                    Error = "No se pudo asignar el rol Paciente.",

                    TipoError = TipoErrorPaciente.ErrorInterno,
                };
            }

            // ==========================================
            // CREAR PERFIL NUTRICIONAL
            // ==========================================

            var perfil = new PerfilPaciente
            {
                PacienteId = paciente.Id,

                ObjetivoNutricional = dto.ObjetivoNutricional,

                TipoActividad = dto.TipoActividad,

                PesoInicial = dto.PesoInicial,

                Altura = dto.Altura,

                FechaInicio =
                    dto.FechaInicio
                    ?? DateOnly.FromDateTime(DateTime.UtcNow),

                ActividadDescripcion =
                    dto.ActividadDescripcion?.Trim(),

                ObservacionesGenerales =
                    dto.ObservacionesGenerales?.Trim(),

                FechaCreacion = DateTime.UtcNow,
            };

            context.PerfilesPacientes.Add(perfil);

            await context.SaveChangesAsync();

            // ==========================================
            // CONFIRMAR TRANSACCIÓN
            // ==========================================

            await transaction.CommitAsync();

            return new ResultadoPaciente<PacienteDetalleDto>
            {
                Exitoso = true,

                TipoError = TipoErrorPaciente.Ninguno,

                Datos = MapearDetalle(paciente, perfil),
            };
        });
    }

    // ==========================================
    // LISTAR
    // ==========================================

    public async Task<List<PacienteListadoDto>>
        ObtenerTodosAsync(
            int nutricionistaId,
            string? buscar,
            CancellationToken cancellationToken = default,
            PaginacionOpcional? paginacion = null
        )
    {
        var query = _context
            .Pacientes.AsNoTracking()
            .Where(p =>
                p.NutricionistaId == nutricionistaId
            );

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var termino = buscar.Trim();

            query = query.Where(p =>
                EF.Functions.ILike(
                    p.Nombre,
                    $"%{termino}%"
                )
                || EF.Functions.ILike(
                    p.Apellido,
                    $"%{termino}%"
                )
                || (
                    p.Email != null
                    && EF.Functions.ILike(
                        p.Email,
                        $"%{termino}%"
                    )
                )
            );
        }

        return await query
            .OrderBy(p => p.Apellido)
            .ThenBy(p => p.Nombre)
            .Paginar(paginacion, p => p.Id)
            .Select(p => new PacienteListadoDto
            {
                Id = p.Id,

                Nombre = p.Nombre,

                Apellido = p.Apellido,

                Email = p.Email ?? string.Empty,

                Telefono = p.PhoneNumber,

                Activo = p.Activo,

                AvatarId = p.AvatarId,

                ObjetivoNutricional =
                    p.Perfil != null
                        ? p.Perfil.ObjetivoNutricional.ToString()
                        : string.Empty,
            })
            .ToListAsync(cancellationToken);
    }

    // ==========================================
    // DETALLE
    // ==========================================

    public async Task<ResultadoPaciente<PacienteDetalleDto>>
        ObtenerPorIdAsync(
            int nutricionistaId,
            int pacienteId,
            CancellationToken cancellationToken = default
        )
    {
        var paciente = await _context
            .Pacientes.AsNoTracking()
            .Include(p => p.Perfil)
            .FirstOrDefaultAsync(
                p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId,
                cancellationToken
            );

        if (paciente is null)
        {
            return NoEncontrado();
        }

        return new ResultadoPaciente<PacienteDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(
                paciente,
                paciente.Perfil
            ),

            TipoError = TipoErrorPaciente.Ninguno,
        };
    }

    // ==========================================
    // EDITAR
    // ==========================================
    public async Task<ResultadoPaciente<PacienteDetalleDto>>
    EditarAsync(
        int nutricionistaId,
        int pacienteId,
        EditarPacienteDto dto
    )
    {
        var paciente = await _context
            .Pacientes.Include(p => p.Perfil)
            .FirstOrDefaultAsync(p =>
                p.Id == pacienteId
                && p.NutricionistaId == nutricionistaId
            );

        if (paciente is null)
        {
            return NoEncontrado();
        }

        var email = dto.Email.Trim().ToLowerInvariant();

        var emailModificado = !string.Equals(
            paciente.Email,
            email,
            StringComparison.OrdinalIgnoreCase
        );

        // ==========================================
        // VALIDAR Y PREPARAR NUEVO EMAIL
        // ==========================================

        if (emailModificado)
        {
            var usuarioConEmail =
                await _userManager.FindByEmailAsync(email);

            if (
                usuarioConEmail is not null
                && usuarioConEmail.Id != paciente.Id
            )
            {
                return new ResultadoPaciente<PacienteDetalleDto>
                {
                    Exitoso = false,

                    Error = "Ya existe un usuario con ese email.",

                    TipoError = TipoErrorPaciente.Validacion,
                };
            }

            paciente.Email = email;

            paciente.UserName = email;

            paciente.EmailConfirmed = false;
        }

        // ==========================================
        // ACTUALIZAR DATOS PERSONALES
        // ==========================================

        paciente.Nombre = dto.Nombre.Trim();

        paciente.Apellido = dto.Apellido.Trim();

        paciente.PhoneNumber = dto.Telefono?.Trim();

        paciente.FechaNacimiento = dto.FechaNacimiento;

        // ==========================================
        // ACTUALIZAR PERFIL
        // ==========================================

        if (paciente.Perfil is null)
        {
            paciente.Perfil = new PerfilPaciente
            {
                PacienteId = paciente.Id,

                FechaCreacion = DateTime.UtcNow,
            };
        }

        paciente.Perfil.ObjetivoNutricional =
            dto.ObjetivoNutricional;

        paciente.Perfil.TipoActividad =
            dto.TipoActividad;

        paciente.Perfil.PesoInicial =
            dto.PesoInicial;

        paciente.Perfil.Altura =
            dto.Altura;

        paciente.Perfil.FechaInicio =
            dto.FechaInicio;

        paciente.Perfil.ActividadDescripcion =
            dto.ActividadDescripcion?.Trim();

        paciente.Perfil.ObservacionesGenerales =
            dto.ObservacionesGenerales?.Trim();

        paciente.Perfil.FechaActualizacion =
            DateTime.UtcNow;

        // ==========================================
        // PERSISTENCIA ATÓMICA
        // ==========================================

        var resultado = emailModificado
            ? await _userManager.UpdateSecurityStampAsync(paciente)
            : await _userManager.UpdateAsync(paciente);

        if (!resultado.Succeeded)
        {
            var conflictoConcurrencia = resultado.Errors.Any(e =>
                e.Code == "ConcurrencyFailure"
            );

            return new ResultadoPaciente<PacienteDetalleDto>
            {
                Exitoso = false,

                Error = conflictoConcurrencia
                    ? "Los datos del paciente fueron modificados por otra "
                        + "operación. Actualizá los datos e intentá nuevamente."
                    : "No se pudieron actualizar los datos del paciente.",

                TipoError = TipoErrorPaciente.Validacion,
            };
        }



        // ==========================================
        // VERIFICACIÓN AUTOMÁTICA DE NUEVO EMAIL
        // ==========================================

        if (
            emailModificado
            && paciente.Activo
            && !string.IsNullOrWhiteSpace(
                paciente.PasswordHash
            )
        )
        {
            _colaConfirmacionEmail.Encolar(
                paciente.Id
            );
        }

        return new ResultadoPaciente<PacienteDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(
                paciente,
                paciente.Perfil
            ),

            TipoError = TipoErrorPaciente.Ninguno,
        };
    }

    // ==========================================
    // ACTIVAR / DESACTIVAR
    // ==========================================

    public async Task<ResultadoPaciente<bool>>
        CambiarEstadoAsync(
            int nutricionistaId,
            int pacienteId,
            bool activo
        )
    {
        var paciente = await _context.Pacientes
            .FirstOrDefaultAsync(p =>
                p.Id == pacienteId
                && p.NutricionistaId == nutricionistaId
            );

        if (paciente is null)
        {
            return new ResultadoPaciente<bool>
            {
                Exitoso = false,

                Error = "Paciente no encontrado.",

                TipoError = TipoErrorPaciente.NoEncontrado,
            };
        }

        if (paciente.Activo == activo)
        {
            return new ResultadoPaciente<bool>
            {
                Exitoso = true,
                Datos = true,
                TipoError = TipoErrorPaciente.Ninguno,
            };
        }

        paciente.Activo = activo;

        // Invalidar JWT emitidos anteriormente.

        var resultado =
            await _userManager.UpdateSecurityStampAsync(
                paciente
            );

        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(
                "No se pudo actualizar el estado "
                + "de seguridad del paciente."
            );
        }

        return new ResultadoPaciente<bool>
        {
            Exitoso = true,
            Datos = true,
            TipoError = TipoErrorPaciente.Ninguno,
        };
    }

    // ==========================================
    // HELPERS
    // ==========================================

    private static ResultadoPaciente<PacienteDetalleDto>
        NoEncontrado()
    {
        return new ResultadoPaciente<PacienteDetalleDto>
        {
            Exitoso = false,

            Error = "Paciente no encontrado.",

            TipoError = TipoErrorPaciente.NoEncontrado,
        };
    }

    private static PacienteDetalleDto MapearDetalle(
        Paciente paciente,
        PerfilPaciente? perfil
    )
    {
        return new PacienteDetalleDto
        {
            Id = paciente.Id,

            Nombre = paciente.Nombre,

            Apellido = paciente.Apellido,

            Email = paciente.Email ?? string.Empty,

            Telefono = paciente.PhoneNumber,

            FechaNacimiento = paciente.FechaNacimiento,

            Activo = paciente.Activo,

            AvatarId = paciente.AvatarId,

            ObjetivoNutricional =
                perfil?.ObjetivoNutricional.ToString()
                ?? string.Empty,

            TipoActividad =
                perfil?.TipoActividad.ToString()
                ?? string.Empty,

            PesoInicial = perfil?.PesoInicial,

            Altura = perfil?.Altura,

            FechaInicio = perfil?.FechaInicio,

            ActividadDescripcion =
                perfil?.ActividadDescripcion,

            ObservacionesGenerales =
                perfil?.ObservacionesGenerales,

            FechaCreacion = paciente.FechaCreacion,
        };
    }
}