START TRANSACTION;
ALTER TABLE "Comidas" ADD CONSTRAINT "AK_Comidas_DietaId_Id" UNIQUE ("DietaId", "Id");

CREATE TABLE "PlanificacionesNutricionalesDietas" (
    "DietaId" integer NOT NULL,
    "FechaCreacionUtc" timestamp with time zone NOT NULL,
    "FechaActualizacionUtc" timestamp with time zone NOT NULL,
    "VersionEsquema" integer NOT NULL,
    "Revision" uuid NOT NULL,
    "TieneDistribucion" boolean NOT NULL,
    "ContenidoJson" jsonb NOT NULL,
    CONSTRAINT "PK_PlanificacionesNutricionalesDietas" PRIMARY KEY ("DietaId"),
    CONSTRAINT "CK_PlanificacionesDietas_Contenido" CHECK (jsonb_typeof("ContenidoJson") = 'object' AND octet_length("ContenidoJson"::text) <= 131072),
    CONSTRAINT "CK_PlanificacionesDietas_Version" CHECK ("VersionEsquema" > 0),
    CONSTRAINT "FK_PlanificacionesNutricionalesDietas_Dietas_DietaId" FOREIGN KEY ("DietaId") REFERENCES "Dietas" ("Id") ON DELETE CASCADE
);

CREATE TABLE "PlanificacionesNutricionalesComidas" (
    "DietaId" integer NOT NULL,
    "ComidaId" integer NOT NULL,
    "ContenidoJson" jsonb NOT NULL,
    CONSTRAINT "PK_PlanificacionesNutricionalesComidas" PRIMARY KEY ("DietaId", "ComidaId"),
    CONSTRAINT "CK_PlanificacionesComidas_Contenido" CHECK (jsonb_typeof("ContenidoJson") = 'object' AND octet_length("ContenidoJson"::text) <= 16384),
    CONSTRAINT "FK_PlanificacionesNutricionalesComidas_Comidas_DietaId_ComidaId" FOREIGN KEY ("DietaId", "ComidaId") REFERENCES "Comidas" ("DietaId", "Id"),
    CONSTRAINT "FK_PlanificacionesNutricionalesComidas_PlanificacionesNutricio~" FOREIGN KEY ("DietaId") REFERENCES "PlanificacionesNutricionalesDietas" ("DietaId") ON DELETE CASCADE
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261218201132_AgregarPlanificacionNutricionalDieta', '10.0.16');

COMMIT;
