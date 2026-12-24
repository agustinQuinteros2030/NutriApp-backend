# Requiere dependencias ya restauradas. No usa credenciales de producción.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $casos = @(
        'PersistenciaClavesTests',
        'PreparacionDespliegueTests', 'ResilienciaCorreoTests', 'DiagnosticosSegurosTests',
        'PoolPostgreSqlTests', 'TimeoutsPostgreSqlTests', 'ProxyRenderTests',
        'ArranqueIATests', 'InicializadorRolesTests', 'AuthServiceTests.', 'SeguridadCuentaTests',
        'AutorizacionHttpTests.ContratosPortal_', 'AutorizacionHttpTests.CacheSensible_',
        'AutorizacionHttpTests.Aislamiento_', 'AutorizacionHttpTests.SesionExistente_',
        'AutorizacionHttpTests.LimitePrevioJwt_', 'AutorizacionHttpTests.PaginacionOpcional_',
        'AutorizacionHttpTests.EditorDietas_', 'AutorizacionHttpTests.PlanificacionGuardada_',
        'AutorizacionHttpTests.ParidadDietas_ActivacionProgramada',
        'AgendaTurnosTests', 'CuotaPacienteServiceTests', 'PagoPacienteServiceTests',
        'CancelacionDashboardCobrosTests', 'CancelacionMensajesNotificacionesTests',
        'CancelacionPacientesTurnosTests'
    )
    $filtro = ($casos | ForEach-Object { "FullyQualifiedName~$_" }) -join '|'
    dotnet test NutriApi.Tests/NutriApi.Tests.csproj -c Release --no-restore --filter $filtro
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas de preparación.' }

    $salida = Join-Path ([IO.Path]::GetTempPath()) ("thresh-" + [guid]::NewGuid())
    dotnet publish NutriApi.csproj -c Release --no-build --no-restore -o $salida /p:UseAppHost=false
    if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación local.' }

    $archivos = Get-ChildItem -LiteralPath $salida -Recurse -File -Force
    $privados = $archivos | Where-Object {
        $_.Name -match '^(secrets\.json|appsettings\..+\.json|\.env.*|NutriApi\.Tests.*|.*\.(pem|pfx|p12|key|http|trx|log))$' -or
        $_.FullName.Substring($salida.Length) -match '[/\\](publish-audit|TestResults|Documentacion|publish)[/\\]'
    }
    if ($privados) { throw 'Hay archivos privados o auxiliares en la publicación.' }
    if (@($archivos | Where-Object Name -eq 'appsettings.json').Count -ne 1) {
        throw 'Se esperaba un único appsettings.json.'
    }
    foreach ($ruta in 'NutriApi.dll','appsettings.json','runtimes/linux-x64/native') {
        if (!(Test-Path -LiteralPath (Join-Path $salida $ruta))) { throw "Falta $ruta." }
    }
    foreach ($archivo in Get-ChildItem DatosIniciales -Recurse -File -Filter '*.json') {
        $relativo = $archivo.FullName.Substring($PSScriptRoot.Length + 1)
        $destino = Join-Path $salida $relativo
        if ((Get-FileHash -LiteralPath $archivo.FullName).Hash -ne (Get-FileHash -LiteralPath $destino).Hash) {
            throw "El archivo publicado difiere de $relativo."
        }
    }
    git diff --check HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Hay errores de espacios en el diff.' }
    Write-Output "Paquete local verificado en $salida"
}
finally {
    Pop-Location
}
