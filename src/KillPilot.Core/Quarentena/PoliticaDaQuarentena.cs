namespace KillPilot.Core.Quarentena;

/// <summary>Regras de tempo da quarentena: 30 dias; o contador fica âmbar a partir do dia 7.</summary>
public static class PoliticaDaQuarentena
{
    public const int LimiteEmDias = 30;
    public const int AlertaAPartirDoDia = 7;

    /// <summary>Dias inteiros desde que o item entrou na quarentena (nunca negativo).</summary>
    public static int Dias(ItemQuarentena item, DateTime agoraUtc) =>
        Math.Max(0, (int)(agoraUtc - item.DataUtc).TotalDays);

    public static bool EmAlerta(ItemQuarentena item, DateTime agoraUtc) => Dias(item, agoraUtc) >= AlertaAPartirDoDia;

    public static string TextoDoContador(ItemQuarentena item, DateTime agoraUtc) =>
        $"Dia {Math.Min(Dias(item, agoraUtc), LimiteEmDias)} de {LimiteEmDias}";
}
