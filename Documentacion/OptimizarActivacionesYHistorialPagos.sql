START TRANSACTION;
CREATE INDEX "IX_PagosPacientes_PacienteId_FechaPago_Id" ON "PagosPacientes" ("PacienteId", "FechaPago" DESC, "Id" DESC);

CREATE INDEX "IX_Dietas_ActivacionesPendientes" ON "Dietas" ("FechaActivacionProgramada", "Id") WHERE "Estado" = 1 AND "FechaActivacionProgramada" IS NOT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261223175743_OptimizarActivacionesYHistorialPagos', '10.0.16');

COMMIT;
