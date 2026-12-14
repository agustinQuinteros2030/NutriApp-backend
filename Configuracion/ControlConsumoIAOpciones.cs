namespace NutriApi.Configuracion;

public sealed class ControlConsumoIAOpciones
{
    public const string Seccion = "ControlConsumoIA";

    public int LimiteDiarioNutricionista { get; set; } = 5;

    public int LimiteMensualNutricionista { get; set; } = 30;

    public int LimiteDiarioGlobal { get; set; } = 20;

    public int LimiteMensualGlobal { get; set; } = 300;

    public bool EsValida()
    {
        return LimiteDiarioNutricionista is >= 1 and <= 1000

            && LimiteMensualNutricionista is >= 1 and <= 30000

            && LimiteDiarioGlobal is >= 1 and <= 10000

            && LimiteMensualGlobal is >= 1 and <= 300000

            && LimiteDiarioNutricionista
                <= LimiteMensualNutricionista

            && LimiteDiarioGlobal
                <= LimiteMensualGlobal

            && LimiteDiarioNutricionista
                <= LimiteDiarioGlobal

            && LimiteMensualNutricionista
                <= LimiteMensualGlobal;
    }
}