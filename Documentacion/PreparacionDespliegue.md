# THRESH · Preparación del backend

## Validación local

Desde la raíz del repositorio, con .NET 10 y PowerShell, restaurá las dependencias si es una copia nueva y ejecutá la verificación.

```powershell
dotnet restore NutriApi.Tests/NutriApi.Tests.csproj
./Verificar-Despliegue.ps1
```

La verificación compila en Release, ejecuta una selección de pruebas y publica en una carpeta temporal nueva. Comprueba archivos de configuración, dependencias nativas de Linux y contenido de los datos iniciales. No aplica migraciones ni hace despliegues. Los filtros por nombre de archivo no sustituyen una revisión del contenido de la configuración.

## Índices de activación y pagos

La migración `20261223175743_OptimizarActivacionesYHistorialPagos` agrega dos índices. El primero cubre los pagos por paciente en orden de fecha e identificador descendentes. El segundo contiene solo borradores con activación programada y los ordena por fecha e identificador.

Antes de aplicar, verificá el destino y el historial de migraciones, la disponibilidad de un respaldo y el tiempo de mantenimiento. El [SQL generado](OptimizarActivacionesYHistorialPagos.sql) parte de `20261218201132_AgregarPlanificacionNutricionalDieta`. El script no es idempotente. Si el historial difiere, revisá las migraciones intermedias antes de continuar. Las creaciones de índices son transaccionales y pueden bloquear escrituras.

Para aplicar manualmente con la conexión del entorno de destino, después de revisar el SQL, usá una sola vía de aplicación. El comando de EF Core es el siguiente.

```powershell
dotnet ef database update 20261223175743_OptimizarActivacionesYHistorialPagos --context NutriAppDbContext --configuration Release
```

Si la nueva migración es la última aplicada, se puede revertir exclusivamente ese paso con el comando siguiente. Comprobá el historial antes de usarlo para evitar revertir migraciones posteriores.

```powershell
dotnet ef database update 20261218201132_AgregarPlanificacionNutricionalDieta --context NutriAppDbContext --configuration Release
```

El backend anterior puede ejecutarse con los dos índices presentes. Para revertir la aplicación, restaurá el artefacto anterior y verificá el servicio antes de decidir si corresponde eliminar los índices.

## Configuración de Render · Fase 64.15

La [plantilla de prueba](render.yaml) define un servicio Docker en la rama `refactor/modulo-dietas`. Para crear un servicio nuevo, una vez publicada la plantilla, seleccionar esa rama y la ruta `Documentacion/render.yaml` al crear el [Blueprint](https://render.com/docs/blueprint-spec). Revisar nombre, región cercana a PostgreSQL y plan antes de confirmar. Crear el Blueprint inicia el primer despliegue aunque los despliegues automáticos posteriores estén desactivados. Si ya existe el servicio, comparar y ajustar su configuración en el panel para evitar duplicarlo.

Usar una base de prueba con esquema actualizado, cuentas sintéticas y un remitente verificado. El arranque inicializa roles y ejecuta procesos de fondo. El [plan gratuito](https://render.com/docs/free) puede suspenderse después de 15 minutos sin tráfico entrante. Durante la suspensión no se procesan tareas programadas y al recrear el contenedor pueden perderse las claves.

Completar los campos `sync: false` en Render. Para un servicio existente, conservar las credenciales vigentes y configurar los nuevos campos manualmente. Nunca guardar valores privados en el YAML.

| Variable | Valor esperado |
|---|---|
| `ConnectionStrings__DefaultConnection` | Cadena Npgsql del entorno correcto con TLS y validación del certificado. Verificar acceso desde Render. El backend limita el pool a cinco conexiones por instancia. |
| `Jwt__Key` | Secreto Base64 estable de al menos 32 bytes decodificados. Usar claves distintas por entorno. Revisar también emisor y audiencia antes de admitir sesiones. |
| `Aplicacion__FrontendUrl` y `Cors__AllowedOrigins__0` | El mismo origen HTTPS exacto, sin ruta, barra final ni localhost. Agregar otros orígenes autorizados con índices consecutivos. |
| `Email__ApiKey` y `Email__FromEmail` | Credencial de Brevo y remitente verificado. El correo queda habilitado. Mantener los avisos de cuotas según la decisión operativa del entorno. |
| `InteligenciaArtificial__ApiKey` | Credencial de Groq para ambos módulos bajo demanda. |

Para producción con persistencia, elegir un plan de pago de una instancia y agregar al servicio, al mismo nivel que `envVars`, el siguiente bloque antes de sincronizar.

```yaml
    disk:
      name: thresh-keys
      mountPath: /var/data
      sizeGB: 1
```

Preparar el archivo secreto y las dos variables de Data Protection de la sección de enlaces antes de emitir enlaces reales. Verificar permisos del usuario del contenedor. Confirmar un respaldo y la versión del esquema antes de apuntar a la base definitiva.

Para cerrar HTTP-01, confirmar la cadena de entrada real con Render. Configurar `ProxyRender__ProxiesConfiables__0` y siguientes solo con IP o redes verificadas, y `ProxyRender__LimiteSaltos` con el número comprobado de saltos (1 a 8). Dejar ausente `ASPNETCORE_FORWARDEDHEADERS_ENABLED`. Hasta confirmar la cadena, omitir toda la sección de proxies y considerar que los límites por IP pueden agrupar a distintos clientes.

## Comprobaciones en Render

- Configurar la ruta de vida en `/health/live`. Una solicitud GET por HTTPS debe devolver 200, texto `Healthy` y directiva `no-store`. No informa versiones ni datos de infraestructura. No comprueba PostgreSQL, correo ni IA.
- Verificar con el dominio real que no haya bucles de redirección, que la IP y el esquema provengan de proxies confiables y que el origen del frontend pueda leer `ETag` y enviar `If-Match`.
- Confirmar con una cuenta de prueba que las lecturas autenticadas funcionan. Revisar tiempos de respuesta y errores durante el despliegue.
- Contrastar planes de consulta y uso de los índices con datos representativos. Mantener el índice simple de plantillas hasta verificar su uso. Evaluar los índices de pacientes, mensajes y notificaciones con esos resultados.

## Enlaces de cuenta entre despliegues

Para una única instancia en Render, montar un [disco persistente](https://render.com/docs/disks) en `/var/data`. Requiere un servicio de pago, impide escalar a varias instancias y puede causar una interrupción breve durante el despliegue. Verificar que el usuario del contenedor pueda escribir y que solo el servicio acceda al directorio.

Guardar como [archivo secreto de Render](https://render.com/docs/configure-environment-variables) un PEM dedicado con certificado X.509 y su clave privada RSA sin contraseña en el mismo archivo. Mantenerlo fuera del repositorio, la imagen y el disco de claves. Separar los entornos y respaldar el disco y el certificado por separado.

```text
DataProtection__DirectorioClaves=/var/data/thresh-keys
DataProtection__CertificadoPem=/etc/secrets/thresh.pem
```

Sin estas variables se conserva el comportamiento predeterminado y producción registra una advertencia. El almacenamiento efímero puede invalidar enlaces al recrear el contenedor. Una configuración parcial o un certificado incorrecto impiden el arranque. La comprobación local de claves no detecta si Render montó realmente el disco.

Al habilitar la configuración por primera vez cambia el identificador de aplicación. Reemitir los enlaces pendientes que usaban las claves anteriores. Para rotar el certificado, configurar también `DataProtection__CertificadoAnteriorPem` con la ruta del PEM previo. Las claves existentes siguen cifradas con el certificado original. Conservarlo hasta que se haya verificado una nueva clave activa y hayan pasado al menos 24 horas desde el vencimiento de la última clave protegida por el anterior. Conservar los certificados de respaldo para restauraciones. No borrar los XML ni cambiar el identificador durante los despliegues.

En un entorno de prueba, emitir enlaces de activación, confirmación y recuperación para cuentas separadas. Recrear el contenedor con el mismo disco y secretos y usar los enlaces dentro de su vigencia (24 horas para activación y confirmación, una hora para recuperación). Confirmar que los enlaces consumidos sigan invalidados.

## Operación de los procesos de fondo

| Proceso | Comportamiento a observar |
|---|---|
| Activación de dietas | Revisa pendientes cada 15 minutos después del ciclo anterior. Revalida el borrador dentro de la transacción del paciente. |
| Avisos de cuotas | Ciclo inicial y temporizador de seis horas. Lee lotes de hasta 40 candidatos y conserva el límite de 20 reservas por ciclo. La reserva se realiza por cuota y vencimiento antes de enviar. |
| Confirmación de correo | Cola en memoria de 32 posiciones. Descarta duplicados pendientes. Aplica un límite de 25 segundos por solicitud. |
| Recuperación de contraseña | Cola en memoria de 32 posiciones con deduplicación temporal y límites por instancia. |

Las colas en memoria se pierden al reiniciar. Una reserva de cuota cuyo envío quedó incierto requiere conciliación con el proveedor antes de cualquier reenvío. No registrar destinatarios, claves ni cuerpos de correo en los diagnósticos.
