# THRESH · Planificación nutricional

Los ejemplos contienen solicitudes y respuestas completas con datos ficticios, obtenidas de los endpoints en un entorno de pruebas. Los IDs de alimentos del ejemplo deben reemplazarse por IDs del catálogo del nutricionista autenticado. [Ejemplos JSON](PlanificacionNutricional.ejemplos.json)

## Endpoints

| Método | Ruta | Solicitud | Respuesta 200 |
| --- | --- | --- | --- |
| GET | `/api/pacientes/{pacienteId}/planificacion-nutricional/contexto` | Sin cuerpo | `ContextoPlanificacionNutricionalDto` |
| POST | `/api/pacientes/{pacienteId}/planificacion-nutricional/calcular` | `SolicitudPlanificacionNutricionalDto` | `ResultadoPlanificacionNutricionalDto` |
| POST | `/api/pacientes/{pacienteId}/dietas/editor/previsualizar` | `GuardarDietaEditorDto` con planificación opcional | `PrevisualizacionDietaEditorDto` |
| POST | `/api/pacientes/{pacienteId}/dietas/{dietaId}/editor/previsualizar` | `GuardarDietaEditorDto` con planificación opcional | `PrevisualizacionDietaEditorDto` |
| POST | `/api/pacientes/{pacienteId}/dietas/editor` | `GuardarDietaEditorDto` con planificación opcional | `201` con `DietaEditorDto`, `Location` y `ETag` |
| GET | `/api/pacientes/{pacienteId}/dietas/{dietaId}/editor` | Sin cuerpo | `DietaEditorDto` con `ETag` |
| PUT | `/api/pacientes/{pacienteId}/dietas/{dietaId}/editor` | `GuardarDietaEditorDto` con planificación opcional e `If-Match` | `DietaEditorDto` con el `ETag` vigente |

Las rutas requieren el rol `Nutricionista` y un paciente propio. La API responde `401` sin autenticación, `403` con un rol distinto y `404` para un paciente o una dieta inexistente o inaccesible. La previsualización y el guardado conservan el `409` para dietas archivadas o incompatibles con el editor simple. Los errores de estructura reciben `400` con `errores`. El JSON malformado recibe la respuesta de validación de ASP.NET Core. Los endpoints de cálculo y previsualización devuelven los resultados parciales con `200` y diagnósticos.

Los DTOs enumeran todos los campos y su nulabilidad. [Contratos de planificación](../Dtos/dieta/PlanificacionNutricionalDtos.cs) · [Contratos del editor](../Dtos/dieta/GuardarDietaEditorDto.cs)

## Contexto y cálculo

- `pesoActual` usa la fecha local de Buenos Aires. El registro diario tiene prioridad cuando coincide con la fecha de una respuesta semanal. `pesoInicial` es una referencia de perfil sin fecha de medición. La altura se devuelve en centímetros y la edad se calcula a la fecha local a partir de la fecha de nacimiento.
- El modelo actual carece de campos para sexo de ecuación, grasa corporal, peso objetivo y factor de actividad. El contexto devuelve `null` para esos campos. Los objetivos vigentes provienen de la dieta activa dentro de su vigencia, si existe.
- Cada objeto de cálculo activa su etapa. `antropometria` solicita una comparación energética. Una etapa de `objetivoCalorico` que especifica `metodoEnergeticoId` también solicita esa comparación. `macronutrientes` y `distribucion` se pueden usar por separado. El contexto es una sugerencia para inicializar el formulario y sus valores se deben enviar explícitamente para usarlos en el cálculo.
- Los valores explícitos prevalecen. Si `macronutrientes.pesoKg` o `macronutrientes.objetivoCaloricoKcal` están ausentes, se usan el peso enviado en `antropometria` y el objetivo calculado en la solicitud, respectivamente. Cada objetivo ausente en `distribucion.objetivos` toma el resultado disponible de macros y, para las calorías, el de la etapa de objetivo calórico cuando corresponda. El cero explícito se conserva.
- Las unidades son kg, cm, años, kcal diarias, g y porcentajes de 0 a 100 según el campo. Los IDs de métodos y sus versiones provienen de `contexto.metodosEnergeticos`. Las modalidades publicadas usan camelCase y la entrada admite diferencias de mayúsculas en esos nombres.
- Los diagnósticos traen `codigo`, `campo`, `gravedad`, `mensaje`, `disponibilidad` y las claves de comida o menú cuando corresponden. El frontend puede usar `codigo` como identificador. Los subtotales y totales son campos distintos. La diferencia es valor calculado menos objetivo. Con objetivo cero está disponible la diferencia absoluta y los indicadores porcentuales quedan en `null`.

## Previsualización y claves

Incluí `planificacionNutricional` en el cuerpo de la previsualización para obtener el resultado del cálculo y `comparacionMenus` sobre el mismo candidato que usa el editor. Al omitir la propiedad o enviar `null`, la respuesta conserva el contrato anterior y omite `planificacionNutricional`. La previsualización conserva el comportamiento de cálculo progresivo. Validá los diagnósticos antes de guardar.

- Las referencias persistidas usan el ID validado por el editor. Las claves calculadas son `comida:{id}` y `menu:{id}`. Enviá `claveBorrador` únicamente para comidas o menús con `id: null`. Usá una clave estable de hasta 100 caracteres ASCII alfanuméricos, con `:`, `_`, `-` o `.` después del primer carácter. Los prefijos `comida:` y `menu:` están reservados. Las claves distinguen mayúsculas y minúsculas.
- La clave de comida es única en la dieta y la de menú es única en su comida. Conservá las claves al reordenar el contenido. Un borrador sin clave se puede calcular, pero queda sin correlación. Las referencias de planificación que ya no corresponden a una comida se informan como obsoletas. Las claves temporales nunca reemplazan un ID persistido ni sus validaciones.
- El servidor obtiene las membresías activas por lote, a partir de las relaciones persistidas del candidato y del catálogo autorizado. Una alternativa de alimento solo se calcula cuando las membresías del original y del destino están vigentes para el mismo grupo. El cliente envía los IDs de alimentos, sus cantidades y unidades según el contrato del editor.
- Los menús del editor simple son excluyentes. Cada reemplazo sustituye un alimento. Los extremos se calculan por nutriente, por comida y para el día. Un extremo diario queda indisponible cuando falta información de una opción relevante. El promedio de menús base es descriptivo. El límite vigente es de 20 comidas, 20 menús por comida, 50 alimentos por menú y 2000 alimentos por dieta.

## Guardado agregado y lectura histórica

| `operacionPlanificacionNutricional` | `planificacionNutricional` | Efecto al guardar |
| --- | --- | --- |
| Omitida o `null` | Omitida o `null` | Conservar si existe. Un alta queda manual. |
| Omitida o `null` | Configuración | Crear o reemplazar. |
| `conservar` | Omitida o `null` | Conservar si existe. |
| `reemplazar` | Configuración | Calcular en el servidor y guardar una nueva revisión. |
| `quitar` | Omitida o `null` | Quitar la planificación y conservar los objetivos efectivos salvo edición explícita. |

Las demás combinaciones devuelven `400`. El cuerpo de reemplazo acepta la misma configuración que el cálculo y los objetivos manuales del editor. Los resultados enviados por el cliente carecen de autoridad. El servidor aplica los objetivos disponibles del reparto o de las etapas anteriores, con la prioridad documentada arriba. Las calorías derivadas de macros se guardan como resultado y un objetivo calórico profesional conserva su valor independiente.

- Un objetivo calculado reemplaza el campo correspondiente de la dieta o comida. Los campos fuera del alcance del cálculo conservan los valores manuales enviados. Al reemplazar o al editar una dieta que tiene planificación, un objeto `objetivos` omitido o `null` conserva los objetivos previos de ese elemento. Si se envía el objeto, sus campos `null` se interpretan como borrados manuales. Con la operación `conservar`, modificar un objetivo gestionado devuelve `409 PlanificacionIncompatible`.
- Cada fila de distribución guardada debe resolver una comida del candidato. Un reparto completo debe incluir todas sus comidas. Si ya existe un reparto guardado, agregar o eliminar comidas requiere reemplazarlo o quitarlo. Cambiar el orden, el nombre o los menús conserva el snapshot. Una vez guardadas, todas las claves de distribución se leen como `comida:{id}`. Las rutas anteriores de objetivos y de alta o baja de comidas también rechazan cambios incompatibles.
- `referenciaPesoPlanificacion` es opcional en la previsualización y el reemplazo. Para verificar un peso del contexto, enviá `fecha`, `origen` y `pesoKg` del peso registrado. El backend comprueba la medición del paciente para esa fecha y aplica la misma prioridad diario/semanal. Si difiere, devuelve `400`. Los demás pesos explícitos se conservan como `Manual`, sin fecha. Un peso separado para macros es manual aunque el antropométrico tenga referencia verificada.
- Una configuración parcial válida se puede reemplazar o crear en un borrador. La lectura indica `completa`, `parcial`, `pendiente` o `noDisponible`. La activación conserva sus validaciones previas. El guardado requiere `If-Match` al editar. Sin el encabezado devuelve `428` y con un ETag vencido devuelve `412`. Un reemplazo exclusivo de planificación cambia el ETag.
- `DietaEditorDto.planificacionNutricional` es `null` para las dietas manuales. Si existe, contiene configuración, parámetros efectivos, procedencia verificable, métodos y versiones, resultados y objetivos aplicados. La lectura usa el snapshot guardado. Los cambios de perfil y de fórmulas no recalculan dietas anteriores. El contexto sigue mostrando los datos actuales.
- El archivado conserva la planificación. La eliminación física de una dieta en borrador elimina sus dependencias. Las copias, duplicaciones, plantillas, dietas generadas mediante IA y exportaciones siguen operando sobre los objetivos efectivos. Los parámetros personales de planificación se devuelven exclusivamente en el editor profesional.

## Migración

La migración aditiva guarda un snapshot tipado versión 1 en JSONB con clave primaria `DietaId`. La distribución usa filas con clave `(DietaId, ComidaId)` y una FK compuesta que verifica que cada comida pertenezca a la misma dieta. Los límites de tamaño se controlan en la aplicación y la base. [SQL de esta fase](AgregarPlanificacionNutricionalDieta.sql)

Comando manual desde la raíz de NutriApi, con la conexión del entorno de destino configurada.

```powershell
dotnet ef database update 20261218201132_AgregarPlanificacionNutricionalDieta --project NutriApi.csproj --startup-project NutriApi.csproj --context NutriAppDbContext --configuration Release
```
